INSERT INTO edr_staging_records (id, subscriber_id, event_type, event_timestamp, data_volume_bytes, duration_seconds)
VALUES ('11111111-1111-4111-8111-111111111111', 'synthetic-subscriber-001', 'DATA', now(), 4096, 60)
ON CONFLICT DO NOTHING;
