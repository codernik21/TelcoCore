# TelcoCore
Telecom event router. Polls EDR (usage) records from PostgreSQL and fans them out to per-system SQS queues with dead-letter handling and idempotent consumers.
.NET 8 | AWS SQS | PostgreSQL | Terraform | Docker | LocalStack

## How it works
1. EdrPollerService polls edr_staging_records every 5 s (EdrPoller:IntervalSeconds), up to 100 rows, oldest first.
2. Each EDR is published to 4 queues: DCBS, FraudDetection, CRM, Analytics.
3. A per-system delivered flag is set only after a successful publish, so a failed system is retried without re-sending to the others.
4. Every attempt is written to an audit table (SUCCESS or FAILED with the error).
5. One EdrConsumerService per queue receives up to 10 messages, inserts (edr_id, system) into processed_edrs with ON CONFLICT DO NOTHING, then deletes the message. Duplicates are acked and skipped.
6. Unparseable messages are not deleted. After maxReceiveCount they move to the queue's DLQ (3-10 receives, set per system in Terraform).

## Delivery guarantee
At-least-once from poller to queue, effectively-once per system through the dedup table.

## Run locally
cp .env.example .env
docker-compose up -d
dotnet run --project Telco.Subscriber.Api

## Infrastructure
Terraform/Environments/aws-dev: 4 queues, 4 DLQs, redrive policies, tags, outputs.

## Known limitations
- Publish and flag update are not atomic (dual write). Duplicates are possible and handled by the consumer.
- Single poller instance. Running 2 needs FOR UPDATE SKIP LOCKED.
- No backoff or max-attempts at the poller for permanently failing records.
- Consumer business logic is a stub: the dedup insert is the unit of work.

