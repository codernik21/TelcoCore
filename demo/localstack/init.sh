#!/usr/bin/env bash
set -euo pipefail
for queue in dcbs fraud crm analytics; do
  dlq_url=$(awslocal sqs create-queue --queue-name "telcocore-${queue}-dlq" --query QueueUrl --output text)
  arn=$(awslocal sqs get-queue-attributes --queue-url "$dlq_url" --attribute-names QueueArn --query Attributes.QueueArn --output text)
  attrs=$(printf '{"RedrivePolicy":"{\\"deadLetterTargetArn\\":\\"%s\\",\\"maxReceiveCount\\":5}"}' "$arn")
  awslocal sqs create-queue --queue-name "telcocore-${queue}" --attributes "$attrs"
done
