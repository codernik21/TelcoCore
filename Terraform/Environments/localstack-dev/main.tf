# terraform/environments/localstack-dev/main.tf

# --- DLQs (created first — main queues reference their ARNs) ---
resource "aws_sqs_queue" "dlq" {
  for_each = var.queue_config

  name                      = "telcocore-${each.key}-dlq-${var.environment}"
  message_retention_seconds = var.dlq_message_retention_seconds

  tags = {
    System      = each.key
    Environment = var.environment
    Project     = "TelcoCore"
    Role        = "DLQ"
  }
}

# --- Main queues, each with its own redrive policy to its own DLQ ---
resource "aws_sqs_queue" "main" {
  for_each = var.queue_config

  name                       = "telcocore-${each.key}-queue-${var.environment}"
  visibility_timeout_seconds = var.visibility_timeout_seconds
  message_retention_seconds  = var.message_retention_seconds

  redrive_policy = jsonencode({
    deadLetterTargetArn = aws_sqs_queue.dlq[each.key].arn
    maxReceiveCount      = each.value.max_receive_count
  })

  tags = {
    System      = each.key
    Environment = var.environment
    Project     = "TelcoCore"
    Role        = "Main"
  }
}

# --- Outputs: queue URLs your .NET config will consume ---
output "queue_urls" {
  value = { for k, q in aws_sqs_queue.main : k => q.id }
}

output "dlq_urls" {
  value = { for k, q in aws_sqs_queue.dlq : k => q.id }
}

output "queue_arns" {
  value = { for k, q in aws_sqs_queue.main : k => q.arn }
}