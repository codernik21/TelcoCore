variable "environment" {
  description = "Deployment environment"
  type        = string
  default     = "dev"
}

variable "queue_config" {
  description = "Per-system queue config: visibility timeout and DLQ max receive count"
  type = map(object({
    max_receive_count = number
  }))
  default = {
    dcbs           = { max_receive_count = 5 }
    frauddetection = { max_receive_count = 3 }
    crm            = { max_receive_count = 5 }
    analytics      = { max_receive_count = 10 }
  }
}

variable "visibility_timeout_seconds" {
  description = "Visibility timeout for all main queues"
  type        = number
  default     = 30
}

variable "message_retention_seconds" {
  description = "Message retention for main queues (4 days)"
  type        = number
  default     = 345600
}

variable "dlq_message_retention_seconds" {
  description = "Message retention for DLQs (14 days — max allowed)"
  type        = number
  default     = 1209600
}