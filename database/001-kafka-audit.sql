-- Apply to an existing TelcoCore database only when Kafka is enabled.
ALTER TABLE edr_audit_logs ADD COLUMN IF NOT EXISTS kafka_published_at timestamptz;
CREATE INDEX IF NOT EXISTS ix_audit_kafka_pending ON edr_audit_logs (created_at) WHERE kafka_published_at IS NULL;
CREATE TABLE IF NOT EXISTS kafka_delivery_events (
    id uuid PRIMARY KEY,
    edr_id uuid NOT NULL,
    downstream_system text NOT NULL,
    status text NOT NULL CHECK (status IN ('SUCCESS', 'FAILED')),
    created_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS kafka_audit_quarantine (
    topic text NOT NULL,
    partition_id integer NOT NULL,
    message_offset bigint NOT NULL,
    quarantined_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (topic, partition_id, message_offset)
);
