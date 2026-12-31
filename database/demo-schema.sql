-- Synthetic local database only. Not a production migration.
CREATE TABLE IF NOT EXISTS edr_staging_records (
    id uuid PRIMARY KEY,
    subscriber_id text NOT NULL,
    event_type text NOT NULL,
    event_timestamp timestamptz NOT NULL,
    data_volume_bytes bigint NOT NULL DEFAULT 0,
    duration_seconds integer NOT NULL DEFAULT 0,
    dcbs_delivered boolean NOT NULL DEFAULT false,
    fraud_delivered boolean NOT NULL DEFAULT false,
    crm_delivered boolean NOT NULL DEFAULT false,
    analytics_delivered boolean NOT NULL DEFAULT false
);
CREATE TABLE IF NOT EXISTS edr_audit_logs (
    id uuid PRIMARY KEY,
    edr_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    downstream_system text NOT NULL,
    action text NOT NULL,
    status text NOT NULL,
    error_message text
);
CREATE TABLE IF NOT EXISTS processed_edrs (
    edr_id uuid NOT NULL,
    downstream_system text NOT NULL,
    PRIMARY KEY (edr_id, downstream_system)
);
