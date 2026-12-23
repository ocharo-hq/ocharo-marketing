-- 003-closed-vocabularies-and-inquiries — the inverse: writes the moved rows back into `metadata` as the documents an
-- older image reads, then drops the tables, columns, indexes and checks 003 added.
--
-- Five things have no older home and are lost: an enquiry's unverified-piece mark, the settings' revision, a product's
-- withdrawn mark, which the next catalogue sync finds again, the document of a finished card, which nothing reads, and
-- the operation ids of writes, which an older image never asks for.
-- A plan the apply cancelled stays cancelled, and so does what it settled of a cancelled plan's delivery.

DO $$
BEGIN
    PERFORM set_config('TimeZone', 'UTC', TRUE);

    IF to_regclass('{{schema}}.inquiries') IS NOT NULL THEN
        INSERT INTO {{schema}}.metadata (id, json)
        SELECT 'inquiry:' || id, jsonb_build_object('id', id, 'fingerprint', fingerprint, 'name', name,
            'contactMethod', contact_method, 'contact', contact, 'message', message, 'sourcePath', source_path,
            'productId', product_id, 'consent', has_consent, 'createdAt', created_at, 'status', status,
            'revision', revision, 'note', note, 'updatedAt', updated_at, 'assignedTo', assigned_to,
            'followUpAt', follow_up_at, 'nextStep', next_step)
        FROM {{schema}}.inquiries
        ON CONFLICT (id) DO UPDATE SET json = EXCLUDED.json;
    END IF;

    IF to_regclass('{{schema}}.inquiry_activities') IS NOT NULL THEN
        INSERT INTO {{schema}}.metadata (id, json)
        SELECT 'inquiry-activity:' || inquiry_id || ':' || lpad(revision::TEXT, 10, '0'), jsonb_build_object(
            'revision', revision, 'recordedAt', recorded_at, 'actor', actor, 'status', status, 'note', note,
            'assignedTo', assigned_to, 'followUpAt', follow_up_at, 'nextStep', next_step)
        FROM {{schema}}.inquiry_activities
        ON CONFLICT (id) DO UPDATE SET json = EXCLUDED.json;
    END IF;

    IF to_regclass('{{schema}}.automation_settings') IS NOT NULL THEN
        INSERT INTO {{schema}}.metadata (id, json)
        SELECT 'setting:automation', json - 'revision' FROM {{schema}}.automation_settings
        ON CONFLICT (id) DO UPDATE SET json = EXCLUDED.json;
    END IF;

    IF to_regclass('{{schema}}.announced_stories') IS NOT NULL THEN
        INSERT INTO {{schema}}.metadata (id, json)
        SELECT 'setting:blog-announced', jsonb_object_agg(link, draft_id) FROM {{schema}}.announced_stories
        HAVING count(*) > 0
        ON CONFLICT (id) DO UPDATE SET json = EXCLUDED.json;
    END IF;
END
$$;

DROP FUNCTION IF EXISTS {{schema}}.adopt_earlier_rows();
DROP FUNCTION IF EXISTS {{schema}}.settle_cancelled_plans();
DROP TABLE IF EXISTS {{schema}}.write_operations;
DROP TABLE IF EXISTS {{schema}}.announced_stories;
DROP TABLE IF EXISTS {{schema}}.automation_settings;
DROP TABLE IF EXISTS {{schema}}.inquiry_activities;
DROP TABLE IF EXISTS {{schema}}.inquiries;

ALTER TABLE {{schema}}.source_analyses
    DROP CONSTRAINT IF EXISTS ck_source_analyses_locale,
    DROP CONSTRAINT IF EXISTS ck_source_analyses_status;
ALTER TABLE {{schema}}.metric_read_attempts DROP CONSTRAINT IF EXISTS ck_metric_read_attempts_purpose;
ALTER TABLE {{schema}}.publication_operations
    DROP CONSTRAINT IF EXISTS ck_publication_operations_status,
    DROP CONSTRAINT IF EXISTS ck_publication_operations_provider;
ALTER TABLE {{schema}}.delivery_connections DROP CONSTRAINT IF EXISTS ck_delivery_connections_verification_status;
ALTER TABLE {{schema}}.generation_jobs
    DROP CONSTRAINT IF EXISTS ck_generation_jobs_status,
    DROP CONSTRAINT IF EXISTS ck_generation_jobs_kind;
ALTER TABLE {{schema}}.schedules
    DROP CONSTRAINT IF EXISTS ck_schedules_status,
    DROP CONSTRAINT IF EXISTS ck_schedules_channel;
ALTER TABLE {{schema}}.products
    DROP CONSTRAINT IF EXISTS ck_products_withdrawn_at,
    DROP CONSTRAINT IF EXISTS ck_products_source,
    DROP COLUMN IF EXISTS withdrawn_at,
    DROP COLUMN IF EXISTS source;

ALTER TABLE {{schema}}.assets
    DROP COLUMN IF EXISTS archived_at,
    DROP COLUMN IF EXISTS created_at;
ALTER TABLE {{schema}}.drafts
    DROP COLUMN IF EXISTS archived_at,
    DROP COLUMN IF EXISTS updated_at;

DROP INDEX IF EXISTS {{schema}}.ix_metric_read_attempts_schedule_id_attempted_at;
DROP INDEX IF EXISTS {{schema}}.ux_schedules_live_slot;
ALTER TABLE {{schema}}.schedules DROP COLUMN IF EXISTS channel;
