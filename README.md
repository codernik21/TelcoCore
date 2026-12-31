# TelcoCore

Telecom EDR (usage-event) routing and operational diagnostics. A personal engineering project using synthetic data, not a client implementation.

.NET 8 / ASP.NET Core · PostgreSQL / Dapper · AWS SQS · Kafka · OAuth 2.0 / OpenID Connect / JWT / RBAC · Serilog / OpenTelemetry · LLM API / RAG · Docker · Terraform · Azure DevOps

## Architecture

```mermaid
flowchart LR
    DB[(PostgreSQL EDRs)] --> Poller[EDR poller]
    Poller --> SQS[Four SQS queues]
    SQS --> Consumers[Idempotent consumers]
    SQS -. poison .-> DLQ[Dead-letter queues]
    Consumers --> DB
    Poller --> Audit[(Delivery audit)]
    Audit --> Relay[Kafka audit relay]
    Relay --> Kafka[Kafka audit topic]
    Kafka --> Projection[Idempotent audit projection]
    Projection --> DB
    User[Operations user] --> IdP[OIDC identity provider]
    IdP -. access token .-> API[ASP.NET Core operations API]
    User --> API
    API --> Audit
    API --> RAG[Runbook retrieval]
    RAG --> LLM[Configured LLM API]
    API -. telemetry .-> OTel[OpenTelemetry collector]
    Poller -. telemetry .-> OTel
    Relay -. telemetry .-> OTel
    OTel --> Jaeger[Jaeger tracing]
```

## Design

- **SQS:** the poller reads up to 100 staged EDRs every 5 seconds and sends to DCBS, FraudDetection, CRM and Analytics. Only undelivered destinations are retried. Consumers deduplicate by EDR ID and destination before acknowledging; malformed messages redrive to DLQs.
- **Kafka:** the database-backed relay publishes a minimal audit event after an SQS delivery attempt is recorded. It marks the audit row published after broker acknowledgement. The Kafka consumer commits offsets after an idempotent database projection (audit ID primary key), or durable poison-message quarantine. Kafka does not replace SQS.
- **Security:** access tokens from an external OIDC issuer are validated for issuer, signature, audience and expiry. Swagger uses OIDC authorization code with PKCE. The API uses realm roles: viewer reads audit status, operator/admin can also query the assistant. With no issuer configured, protected endpoints fail closed. HTTP issuer metadata is allowed only explicitly in Development; use HTTPS in real deployments.
- **Observability:** structured Serilog logs with trace/span IDs; OpenTelemetry HTTP/worker spans and delivery counters exported over OTLP when configured. Trace context propagates through SQS message attributes and Kafka headers (relay starts a separate trace; audit/EDR IDs correlate it with earlier attempts).
- **RAG:** read-only assistant retrieves up to three relevant synthetic Markdown runbooks using token-overlap ranking. It sends only those excerpts and the operator's question to a configurable OpenAI-compatible chat completions endpoint and returns the retrieved sources. Unconfigured model or irrelevant query returns an explicit non-generated response. No customer lookup, automatic remediation, embeddings, or vector database. Model citations are advisory; verify against the returned documents.

## Run the isolated demo

Prerequisites: .NET 8 SDK, Docker Compose, a Bash shell (or Git Bash on Windows). Ports 5433, 4566, 9092, 8081, 4317, 16686 and 5080 must be available.

1. Copy `.env.demo.example` to `.env.demo`; replace both placeholder passwords. Start dependencies:

```bash
docker compose --env-file .env.demo -f docker-compose.demo.yml up -d --wait
```

2. In the Keycloak admin console at http://localhost:8081, log in as `demo-admin` using the password chosen above. In the **telcocore** realm, create users, set non-temporary passwords, and assign the `viewer` or `operator` realm role in Role mapping. The realm imports the Swagger public client, token audience and roles mapper; no demo passwords are committed. Wait until the realm is available.

3. In your host shell (replace the database password with your local value):

```bash
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS=http://localhost:5080
export ConnectionStrings__TelcoCoreDb='Host=localhost;Port=5433;Database=telcocore_demo;Username=telco;Password=YOUR_LOCAL_PASSWORD'
export AWS_ACCESS_KEY_ID=test AWS_SECRET_ACCESS_KEY=test AWS_REGION=us-east-1
export Aws__ServiceUrl=http://localhost:4566
export Authentication__Authority=http://localhost:8081/realms/telcocore
export Authentication__RequireHttpsMetadata=false
export Kafka__Enabled=true
export Telemetry__OtlpEndpoint=http://localhost:4317
dotnet run --no-launch-profile --project Telco.Subscriber.Api
```

The LocalStack test/test credentials are dummy values only. The demo database seeds one synthetic usage record. Services bind to loopback; do not expose this local stack publicly.

4. Open http://localhost:5080/swagger. Use **Authorize** with the `openid` scope (OIDC authorization code + PKCE), sign in, and call:

| Method | Endpoint | Access |
|---|---|---|
| GET | /health/live | Public liveness |
| GET | /api/operations/edrs/11111111-1111-4111-8111-111111111111 | viewer, operator, admin |
| POST | /api/operations/assist | operator, admin |

Assistant body: `{"question":"How should I investigate Kafka audit delivery retries?"}`. Without a token expect 401; a viewer token should receive 403 on assist. A successful audit lookup should show four successful enqueue attempts after processing.

5. Inspect Jaeger at http://localhost:16686 (service TelcoCore). Collector metrics are written to its debug exporter. Inspect the durable Kafka projection:

```bash
docker compose --env-file .env.demo -f docker-compose.demo.yml exec postgres \
  psql -U telco -d telcocore_demo -c 'SELECT downstream_system,status,count(*) FROM kafka_delivery_events GROUP BY 1,2;'
docker compose --env-file .env.demo -f docker-compose.demo.yml logs otel
```

6. **Optional LLM:** configure `AI__Endpoint` (full HTTPS chat completions URL, or loopback HTTP in Development), `AI__Model` (provider model ID) and `AI__ApiKey` (secret, if required), then restart the API. Use a local model or an authorized provider; questions go to that provider, so never enter actual subscriber/customer data, logs or credentials. The retrieval-only response remains available without provider credentials. Validate that the response has `generated: true` and review its source excerpts.

For the original AWS deployment, keep `docker-compose.yml` and Terraform configuration; enable Kafka only after applying `database/001-kafka-audit.sql` and configuring the broker. The demo bootstrap is not a production migration. Do not use the no-op SQS publisher for real delivery; disable EDR processing with `EdrProcessing__Enabled=false` for API-only testing.

## CI/CD and verification

```bash
dotnet build TelcoCore.sln -c Release
dotnet test TelcoCore.Tests/TelcoCore.Tests.csproj -c Release
```

Tests exercise JWT/RBAC behavior, public liveness, runbook ranking and the destination retry decision using synthetic inputs. They do not constitute a live Kafka/SQS/LLM integration test.

`azure-pipelines.yml` restores, builds, tests, publishes test results, builds a Docker image and publishes a versioned image artifact. Optional main-branch deployment requires an Azure DevOps project connected to this repo, a self-hosted Docker agent pool named `TelcoCore-Dev`, an environment named `telcocore-demo` (configure approvals), and a pipeline variable `TelcoCoreEnvFile` pointing to an agent-local environment file. Configure database, reachable SQS/Kafka/issuer endpoints, telemetry and secrets there; Docker-container addresses differ from host-local demo addresses. Select deployDemo only for that dedicated environment. The demo deployment replaces one container then performs a liveness check; it is not a production-grade rolling deployment. GitHub Actions additionally verifies builds/tests on feature branches and PRs.

## Known limitations

- Original SQS publish, database flag update and audit insertion are not atomic; crashes can cause duplicates or gaps. Consumers deduplicate; this is not exactly-once business delivery.
- Kafka relay is at-least-once; crash between broker ack and DB marker may duplicate an event. Projection deduplicates by audit ID. Single poller and relay instance assumed.
- No poller exponential backoff, horizontal locking, live business fulfillment, or production Kafka TLS/SASL configuration; local demo broker is unauthenticated.
- RAG relevance is lexical, not semantic; generated answers require human review. No proprietary data or autonomous actions.
- Local Docker dependencies and .NET 8 are retained for compatibility with this repository; review supported versions, security patches and deployment hardening before any production use.
