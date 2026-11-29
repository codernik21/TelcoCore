# TelcoCore
Telecom event router: polls EDR records and fans them out to per-system SQS queues with dead-letter handling. .NET 8, AWS SQS, PostgreSQL, Terraform, Docker.

## What it does
- EdrPollerService polls every [5] seconds and publishes events (SqsEdrPublisher; NoOp publisher when SQS is disabled).
- Fan-out to 4 queues: DCBS, fraud detection, CRM, analytics.
- Each queue has its own DLQ with a redrive policy (max receive 3-10 per system).
- EdrConsumerService consumes messages [idempotency / retry behaviour: fill in].

## Stack
.NET 8 (Api, Application, Core, Infrastructure) | AWS SQS | PostgreSQL | Terraform (aws-dev, localstack-dev) | Docker, docker-compose | LocalStack for local runs

## Run locally
docker-compose up -d   # [add exact steps]
dotnet run --project Telco.Subscriber.Api

## Infrastructure
cd Terraform/Environments/aws-dev && terraform init && terraform plan

## Architecture
See docs/ADR-001-TelcoCore-Architecture.md