-- @no-transaction
-- @contract since=v0.1.19
-- @lock-timeout 2
-- 003-closed-vocabularies-and-inquiries — columns and tables for what the desk filters, orders and guards by.
--
-- It first refuses, naming the place and the count, any row the new shape cannot hold; nothing changes then. Rows
-- move, never drop: enquiries, their activity, the automation settings and the announced stories leave `metadata` for
-- tables of their own. Plans repeated for one draft revision, channel and time are cancelled but one: the furthest
-- along in delivery stays, then the oldest. A cancelled plan's waiting delivery is settled with it.
--
-- Reads and saves go on beside it: every statement commits alone, none shuts two tables, indexes build concurrently and
-- checks are validated after they are added. A stopped run is safe to run again: the runner first drops an invalid
-- index this file names.
--
-- An earlier image still serving between this step and its restart answers 500 to a new plan, a slot fill and a sync
-- that adds a product (each lacks a column now), 404 to an enquiry sent before, and shows the default automation
-- settings, whose changes it then loses. Its other routes answer as before, and the host takes over the enquiries it
-- saves and settles the deliveries it leaves waiting under a cancelled plan.

DO $$
DECLARE
    posting       CONSTANT TEXT[] := ARRAY['instagram', 'telegram', 'whatsapp', 'x'];
    channels      CONSTANT TEXT[] := ARRAY['instagram', 'telegram', 'x', 'whatsapp', 'blog', 'atlas', 'wear',
                                           'catalogue'];
    locales       CONSTANT TEXT[] := ARRAY['uz', 'ru', 'en'];
    draft_states  CONSTANT TEXT[] := ARRAY['draft', 'approved'];
    plan_states   CONSTANT TEXT[] := ARRAY['planned', 'queued', 'running', 'published', 'failed', 'unknown',
                                           'cancelled'];
    send_states   CONSTANT TEXT[] := ARRAY['queued', 'running', 'held', 'published', 'failed', 'unknown', 'cancelled'];
    job_kinds     CONSTANT TEXT[] := ARRAY['card', 'image'];
    job_states    CONSTANT TEXT[] := ARRAY['queued', 'running', 'completed', 'failed', 'unknown'];
    lead_states   CONSTANT TEXT[] := ARRAY['new', 'contacted', 'qualified', 'closed'];
    problems      TEXT;
BEGIN
    WITH documents (place, json) AS (
        SELECT 'drafts', json FROM {{schema}}.drafts
        UNION ALL SELECT 'draft_revisions', json FROM {{schema}}.draft_revisions
        UNION ALL SELECT 'publication_operations.snapshot', json #> '{snapshot,draft}'
            FROM {{schema}}.publication_operations
    ),
    stored (place, value, allowed) AS (
        SELECT 'schedules.status', status, plan_states FROM {{schema}}.schedules
        UNION ALL SELECT 'schedules.json status', json ->> 'status', plan_states FROM {{schema}}.schedules
        UNION ALL SELECT 'schedules.json channel', COALESCE(json ->> 'channel', '(none)'), posting
            FROM {{schema}}.schedules
        UNION ALL SELECT 'generation_jobs.kind', kind, job_kinds FROM {{schema}}.generation_jobs
        UNION ALL SELECT 'generation_jobs.json kind', json ->> 'kind', job_kinds FROM {{schema}}.generation_jobs
        UNION ALL SELECT 'generation_jobs.status', status, job_states FROM {{schema}}.generation_jobs
        UNION ALL SELECT 'generation_jobs.json status', json ->> 'status', job_states FROM {{schema}}.generation_jobs
        UNION ALL SELECT 'delivery_connections.verification_status', verification_status,
            ARRAY['not-verified', 'verified', 'verification-failed'] FROM {{schema}}.delivery_connections
        UNION ALL SELECT 'publication_operations.provider', provider, posting FROM {{schema}}.publication_operations
        UNION ALL SELECT 'publication_operations.status', status, send_states FROM {{schema}}.publication_operations
        UNION ALL SELECT 'publication_operations.json status', json ->> 'status', send_states
            FROM {{schema}}.publication_operations
        UNION ALL SELECT 'metric_read_attempts.purpose', purpose, ARRAY['metrics', 'reconciliation']
            FROM {{schema}}.metric_read_attempts
        UNION ALL SELECT 'source_analyses.status', status,
            ARRAY['pending', 'unavailable', 'failed', 'unknown', 'ready', 'reviewed'] FROM {{schema}}.source_analyses
        UNION ALL SELECT 'source_analyses.locale', locale, locales FROM {{schema}}.source_analyses
        UNION ALL SELECT place || ' status', json ->> 'status', draft_states FROM documents
        UNION ALL SELECT place || ' locale', json ->> 'locale', locales FROM documents
        UNION ALL SELECT place || ' channels', channel, posting
            FROM documents, jsonb_array_elements_text(
                CASE jsonb_typeof(json -> 'channels') WHEN 'array' THEN json -> 'channels' ELSE '[]' END) AS channel
        UNION ALL SELECT 'automation settings locale', json ->> 'defaultLocale', locales
            FROM {{schema}}.metadata WHERE id = 'setting:automation'
        UNION ALL SELECT 'automation settings channels', channel, posting
            FROM {{schema}}.metadata, jsonb_array_elements_text(
                CASE jsonb_typeof(json -> 'defaultChannels') WHEN 'array' THEN json -> 'defaultChannels' ELSE '[]' END)
                AS channel
            WHERE id = 'setting:automation'
        UNION ALL SELECT 'automation settings slots', slot ->> 'channel', posting
            FROM {{schema}}.metadata, jsonb_array_elements(
                CASE jsonb_typeof(json -> 'slots') WHEN 'array' THEN json -> 'slots' ELSE '[]' END) AS slot
            WHERE id = 'setting:automation'
        UNION ALL SELECT 'channel strategies', json ->> 'channel', channels
            FROM {{schema}}.metadata WHERE starts_with(id, 'operations:channel:')
        UNION ALL SELECT 'engagement observations', json #>> '{observation,channel}', channels
            FROM {{schema}}.metadata WHERE starts_with(id, 'operations:engagement:')
        UNION ALL SELECT 'enquiries status', json ->> 'status', lead_states
            FROM {{schema}}.metadata WHERE starts_with(id, 'inquiry:')
        UNION ALL SELECT 'enquiries contact method', json ->> 'contactMethod', ARRAY['email', 'telegram', 'phone']
            FROM {{schema}}.metadata WHERE starts_with(id, 'inquiry:')
        UNION ALL SELECT 'enquiry activity status', json ->> 'status', lead_states
            FROM {{schema}}.metadata WHERE starts_with(id, 'inquiry-activity:')
    ),
    outside (place, total, examples) AS (
        SELECT place, count(*), left(string_agg(DISTINCT quote_literal(value), ', '), 200)
        FROM stored WHERE value <> ALL (allowed) GROUP BY place
    ),
    -- An enquiry's own words never enter a message: these name the place and the count alone.
    unfit (place, total) AS (
        SELECT 'enquiries without a required field or longer than their column', count(*)
        FROM {{schema}}.metadata
        WHERE starts_with(id, 'inquiry:') AND NOT COALESCE(
            length(json ->> 'fingerprint') <= 64 AND length(json ->> 'name') <= 200
            AND json ->> 'contactMethod' IS NOT NULL AND length(json ->> 'contact') <= 200
            AND json ->> 'message' IS NOT NULL AND length(json ->> 'sourcePath') <= 500
            AND length(COALESCE(json ->> 'productId', '')) <= 200 AND jsonb_typeof(json -> 'consent') = 'boolean'
            AND json ->> 'status' IS NOT NULL AND pg_input_is_valid(json ->> 'revision', 'integer')
            AND length(COALESCE(json ->> 'assignedTo', '')) <= 200 AND length(COALESCE(json ->> 'nextStep', '')) <= 500
            AND pg_input_is_valid(json ->> 'createdAt', 'timestamptz')
            AND pg_input_is_valid(COALESCE(json ->> 'updatedAt', 'now'), 'timestamptz')
            AND pg_input_is_valid(COALESCE(json ->> 'followUpAt', 'now'), 'timestamptz'), FALSE)
        UNION ALL
        SELECT 'enquiry activity without its enquiry or a required field, or longer than its column', count(*)
        FROM {{schema}}.metadata AS activity
        WHERE starts_with(activity.id, 'inquiry-activity:') AND NOT COALESCE(
            EXISTS (SELECT 1 FROM {{schema}}.metadata AS inquiry WHERE inquiry.id
                = 'inquiry:' || substring(activity.id FROM '^inquiry-activity:(.+):[0-9]{10}$'))
            AND lpad(json ->> 'revision', 10, '0') = right(activity.id, 10)
            AND length(json ->> 'actor') <= 200 AND json ->> 'status' IS NOT NULL
            AND length(COALESCE(json ->> 'assignedTo', '')) <= 200 AND length(COALESCE(json ->> 'nextStep', '')) <= 500
            AND pg_input_is_valid(json ->> 'recordedAt', 'timestamptz')
            AND pg_input_is_valid(COALESCE(json ->> 'followUpAt', 'now'), 'timestamptz'), FALSE)
        UNION ALL
        SELECT 'drafts with an unreadable time', count(*) FROM {{schema}}.drafts
        WHERE NOT (pg_input_is_valid(COALESCE(json ->> 'updatedAt', 'now'), 'timestamptz')
            AND pg_input_is_valid(COALESCE(json ->> 'archivedAt', 'now'), 'timestamptz'))
        UNION ALL
        SELECT 'assets with an unreadable time', count(*) FROM {{schema}}.assets
        WHERE NOT (pg_input_is_valid(COALESCE(json ->> 'createdAt', 'now'), 'timestamptz')
            AND pg_input_is_valid(COALESCE(json ->> 'archivedAt', 'now'), 'timestamptz'))
        UNION ALL
        SELECT 'automation settings whose channels or slots are no list', count(*) FROM {{schema}}.metadata
        WHERE id = 'setting:automation' AND (COALESCE(jsonb_typeof(json -> 'defaultChannels'), 'array') <> 'array'
            OR COALESCE(jsonb_typeof(json -> 'slots'), 'array') <> 'array')
        UNION ALL
        SELECT 'announced stories that are no map of addresses to draft ids', count(*) FROM {{schema}}.metadata
        WHERE id = 'setting:blog-announced' AND (jsonb_typeof(json) <> 'object'
            OR jsonb_path_exists(json, '$.* ? (@.type() != "string")'))
        UNION ALL
        SELECT 'plans sharing a draft, channel and time after delivery started', COALESCE(sum(total), 0)
        FROM (
            SELECT count(*) AS total FROM {{schema}}.schedules WHERE status NOT IN ('planned', 'queued', 'cancelled')
            GROUP BY draft_id, draft_revision, json ->> 'channel', scheduled_at HAVING count(*) > 1) AS started
    )
    SELECT string_agg(problem, '; ' ORDER BY problem) INTO problems
    FROM (
        SELECT format('%s: %s row(s) outside the vocabulary (%s)', place, total, examples) FROM outside
        UNION ALL SELECT format('%s: %s row(s)', place, total) FROM unfit WHERE total > 0) AS found (problem);

    IF problems IS NOT NULL THEN
        RAISE EXCEPTION 'Marketing rows the new schema cannot hold, nothing changed: %', problems
            USING HINT = 'Correct these rows, then apply again.';
    END IF;
END
$$;

-- plans:begin -- `import-sqlite` runs this part over the plans and deliveries it copies, too.
-- A cancelled plan's delivery never goes out: one that was not sent is cancelled with its plan; one that may have been
-- is `unknown`, for an operator to settle. Returns how many it settled. Locks a plan before its delivery, as every save
-- does. The host runs it after its restart for a plan an earlier image cancelled meanwhile.
CREATE OR REPLACE FUNCTION {{schema}}.settle_cancelled_plans() RETURNS INTEGER LANGUAGE plpgsql AS $$
DECLARE
    settled INTEGER;
BEGIN
    WITH cancelled AS (
        SELECT plan.id, plan.json ->> 'message' AS message
        FROM {{schema}}.schedules AS plan
        WHERE plan.status = 'cancelled' AND EXISTS (
            SELECT 1 FROM {{schema}}.publication_operations AS waiting
            WHERE waiting.schedule_id = plan.id AND waiting.status IN ('queued', 'held', 'running'))
        ORDER BY plan.id FOR UPDATE
    )
    UPDATE {{schema}}.publication_operations AS operation
    SET status = CASE WHEN operation.dispatch_started_at IS NULL THEN 'cancelled' ELSE 'unknown' END,
        claim_token = NULL,
        lease_expires_at = NULL,
        json = operation.json - 'nextAttemptAt' || CASE WHEN operation.dispatch_started_at IS NULL
            THEN jsonb_build_object('status', 'cancelled', 'phase', 'cancelled',
                'message', COALESCE(cancelled.message, 'Cancelled with its plan.'))
            ELSE jsonb_build_object('status', 'unknown', 'phase', 'reconciliation_required',
                'message', 'Its plan was cancelled after sending began. Check the channel, then confirm whether the '
                    || 'post went out; it is never sent again by itself.') END
    FROM cancelled
    WHERE operation.schedule_id = cancelled.id AND operation.status IN ('queued', 'held', 'running');
    GET DIAGNOSTICS settled = ROW_COUNT;
    RETURN settled;
END;
$$;

-- Ranked before any other write to a plan: a row's age is the age of the transaction that wrote it. A plan whose
-- authorization was held ranks below one nobody authorized yet. One statement, so no worker claims a repeat between
-- its plan and its delivery.
DO $$
BEGIN
    WITH ranked AS (
        SELECT plan.id, row_number() OVER (
            PARTITION BY plan.draft_id, plan.draft_revision, plan.json ->> 'channel', plan.scheduled_at
            ORDER BY plan.status NOT IN ('planned', 'queued') DESC, plan.status = 'queued' DESC,
                EXISTS (SELECT 1 FROM {{schema}}.publication_operations AS held
                    WHERE held.schedule_id = plan.id AND held.status = 'held'),
                age(plan.xmin) DESC, plan.ctid) AS place
        FROM {{schema}}.schedules AS plan
        WHERE plan.status <> 'cancelled'
    )
    UPDATE {{schema}}.schedules AS plan
    SET status = 'cancelled',
        json = plan.json || jsonb_build_object('status', 'cancelled',
            'message', 'Cancelled by an upgrade: another plan already holds this draft, channel and time.')
    FROM ranked
    WHERE ranked.id = plan.id AND ranked.place > 1;

    PERFORM {{schema}}.settle_cancelled_plans();
END
$$;
-- plans:end

-- The channel a plan posts to, until now only in its document. Filled again once the check refuses a plan without it.
ALTER TABLE {{schema}}.schedules ADD COLUMN IF NOT EXISTS channel TEXT;
UPDATE {{schema}}.schedules SET channel = json ->> 'channel' WHERE channel IS NULL;
ALTER TABLE {{schema}}.schedules
    DROP CONSTRAINT IF EXISTS ck_schedules_channel,
    DROP CONSTRAINT IF EXISTS ck_schedules_status,
    ADD CONSTRAINT ck_schedules_channel CHECK (
        channel IS NOT NULL AND channel IN ('instagram', 'telegram', 'whatsapp', 'x')) NOT VALID,
    ADD CONSTRAINT ck_schedules_status CHECK (
        status IN ('planned', 'queued', 'running', 'published', 'failed', 'unknown', 'cancelled')) NOT VALID;
UPDATE {{schema}}.schedules SET channel = json ->> 'channel' WHERE channel IS NULL;
ALTER TABLE {{schema}}.schedules
    VALIDATE CONSTRAINT ck_schedules_channel,
    VALIDATE CONSTRAINT ck_schedules_status;
ALTER TABLE {{schema}}.schedules ALTER COLUMN channel SET NOT NULL;

-- One live plan per draft revision, channel and time.
CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS ux_schedules_live_slot
    ON {{schema}}.schedules (draft_id, draft_revision, channel, scheduled_at) WHERE status <> 'cancelled';

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_metric_read_attempts_schedule_id_attempted_at
    ON {{schema}}.metric_read_attempts (schedule_id, attempted_at);

-- `source` tells a feed's product from a seed, `withdrawn_at` when its feed stopped listing it.
ALTER TABLE {{schema}}.products
    ADD COLUMN IF NOT EXISTS source TEXT,
    ADD COLUMN IF NOT EXISTS withdrawn_at TIMESTAMPTZ;
UPDATE {{schema}}.products
SET source = CASE
    WHEN json ->> 'sourceRevision' LIKE 'catalogue:%' THEN 'catalogue'
    WHEN json ->> 'sourceRevision' LIKE 'platform:%' THEN 'platform'
    ELSE 'seed' END
WHERE source IS NULL;
ALTER TABLE {{schema}}.products
    DROP CONSTRAINT IF EXISTS ck_products_source,
    DROP CONSTRAINT IF EXISTS ck_products_withdrawn_at,
    ADD CONSTRAINT ck_products_source CHECK (
        source IS NOT NULL AND source IN ('seed', 'catalogue', 'platform')) NOT VALID,
    ADD CONSTRAINT ck_products_withdrawn_at CHECK (withdrawn_at IS NULL OR source <> 'seed') NOT VALID;
UPDATE {{schema}}.products
SET source = CASE
    WHEN json ->> 'sourceRevision' LIKE 'catalogue:%' THEN 'catalogue'
    WHEN json ->> 'sourceRevision' LIKE 'platform:%' THEN 'platform'
    ELSE 'seed' END
WHERE source IS NULL;
ALTER TABLE {{schema}}.products
    VALIDATE CONSTRAINT ck_products_source,
    VALIDATE CONSTRAINT ck_products_withdrawn_at;
ALTER TABLE {{schema}}.products ALTER COLUMN source SET NOT NULL;

ALTER TABLE {{schema}}.generation_jobs
    DROP CONSTRAINT IF EXISTS ck_generation_jobs_kind,
    DROP CONSTRAINT IF EXISTS ck_generation_jobs_status,
    ADD CONSTRAINT ck_generation_jobs_kind CHECK (kind IN ('card', 'image')) NOT VALID,
    ADD CONSTRAINT ck_generation_jobs_status CHECK (
        status IN ('queued', 'running', 'completed', 'failed', 'unknown')) NOT VALID;
ALTER TABLE {{schema}}.generation_jobs
    VALIDATE CONSTRAINT ck_generation_jobs_kind,
    VALIDATE CONSTRAINT ck_generation_jobs_status;

ALTER TABLE {{schema}}.delivery_connections
    DROP CONSTRAINT IF EXISTS ck_delivery_connections_verification_status,
    ADD CONSTRAINT ck_delivery_connections_verification_status CHECK (
        verification_status IN ('not-verified', 'verified', 'verification-failed')) NOT VALID;
ALTER TABLE {{schema}}.delivery_connections
    VALIDATE CONSTRAINT ck_delivery_connections_verification_status;

ALTER TABLE {{schema}}.publication_operations
    DROP CONSTRAINT IF EXISTS ck_publication_operations_provider,
    DROP CONSTRAINT IF EXISTS ck_publication_operations_status,
    ADD CONSTRAINT ck_publication_operations_provider CHECK (
        provider IN ('instagram', 'telegram', 'whatsapp', 'x')) NOT VALID,
    ADD CONSTRAINT ck_publication_operations_status CHECK (
        status IN ('queued', 'running', 'held', 'published', 'failed', 'unknown', 'cancelled')) NOT VALID;
ALTER TABLE {{schema}}.publication_operations
    VALIDATE CONSTRAINT ck_publication_operations_provider,
    VALIDATE CONSTRAINT ck_publication_operations_status;

ALTER TABLE {{schema}}.metric_read_attempts
    DROP CONSTRAINT IF EXISTS ck_metric_read_attempts_purpose,
    ADD CONSTRAINT ck_metric_read_attempts_purpose CHECK (purpose IN ('metrics', 'reconciliation')) NOT VALID;
ALTER TABLE {{schema}}.metric_read_attempts
    VALIDATE CONSTRAINT ck_metric_read_attempts_purpose;

ALTER TABLE {{schema}}.source_analyses
    DROP CONSTRAINT IF EXISTS ck_source_analyses_status,
    DROP CONSTRAINT IF EXISTS ck_source_analyses_locale,
    ADD CONSTRAINT ck_source_analyses_status CHECK (
        status IN ('pending', 'unavailable', 'failed', 'unknown', 'ready', 'reviewed')) NOT VALID,
    ADD CONSTRAINT ck_source_analyses_locale CHECK (locale IN ('uz', 'ru', 'en')) NOT VALID;
ALTER TABLE {{schema}}.source_analyses
    VALIDATE CONSTRAINT ck_source_analyses_status,
    VALIDATE CONSTRAINT ck_source_analyses_locale;

-- `is_product_unverified` marks an enquiry saved while the catalogue could not confirm its piece.
CREATE TABLE IF NOT EXISTS {{schema}}.inquiries (
    id                    TEXT COLLATE "C" NOT NULL,
    fingerprint           VARCHAR(64)      NOT NULL,
    name                  VARCHAR(200)     NOT NULL,
    contact_method        TEXT             NOT NULL,
    contact               VARCHAR(200)     NOT NULL,
    message               TEXT             NOT NULL,
    source_path           VARCHAR(500)     NOT NULL,
    product_id            VARCHAR(200),
    is_product_unverified BOOLEAN          NOT NULL,
    has_consent           BOOLEAN          NOT NULL,
    status                TEXT             NOT NULL,
    revision              INTEGER          NOT NULL,
    note                  TEXT,
    assigned_to           VARCHAR(200),
    follow_up_at          TIMESTAMPTZ,
    next_step             VARCHAR(500),
    created_at            TIMESTAMPTZ      NOT NULL,
    updated_at            TIMESTAMPTZ,

    CONSTRAINT pk_inquiries PRIMARY KEY (id),
    CONSTRAINT ck_inquiries_contact_method CHECK (contact_method IN ('email', 'telegram', 'phone')),
    CONSTRAINT ck_inquiries_status CHECK (status IN ('new', 'contacted', 'qualified', 'closed'))
);

CREATE INDEX IF NOT EXISTS ix_inquiries_created_at ON {{schema}}.inquiries (created_at DESC, id);
CREATE INDEX IF NOT EXISTS ix_inquiries_status_created_at ON {{schema}}.inquiries (status, created_at DESC, id);
CREATE INDEX IF NOT EXISTS ix_inquiries_follow_up_at
    ON {{schema}}.inquiries (follow_up_at, id) WHERE follow_up_at IS NOT NULL;

-- One row per follow-up, keyed by the enquiry revision it made; it goes with its enquiry.
CREATE TABLE IF NOT EXISTS {{schema}}.inquiry_activities (
    inquiry_id   TEXT COLLATE "C" NOT NULL,
    revision     INTEGER          NOT NULL,
    recorded_at  TIMESTAMPTZ      NOT NULL,
    actor        VARCHAR(200)     NOT NULL,
    status       TEXT             NOT NULL,
    note         TEXT,
    assigned_to  VARCHAR(200),
    follow_up_at TIMESTAMPTZ,
    next_step    VARCHAR(500),

    CONSTRAINT pk_inquiry_activities PRIMARY KEY (inquiry_id, revision),
    CONSTRAINT fk_inquiry_activities_inquiry_id FOREIGN KEY (inquiry_id)
        REFERENCES {{schema}}.inquiries (id) ON DELETE CASCADE,
    CONSTRAINT ck_inquiry_activities_status CHECK (status IN ('new', 'contacted', 'qualified', 'closed'))
);

-- The workspace's one set of automation settings, with the revision a save checks.
CREATE TABLE IF NOT EXISTS {{schema}}.automation_settings (
    id       INTEGER NOT NULL,
    revision INTEGER NOT NULL,
    json     JSONB   NOT NULL,

    CONSTRAINT pk_automation_settings PRIMARY KEY (id),
    CONSTRAINT ck_automation_settings_id CHECK (id = 1)
);

-- The draft announcing each Blog story, one row per story, so two announcements never overwrite each other.
CREATE TABLE IF NOT EXISTS {{schema}}.announced_stories (
    link     TEXT COLLATE "C" NOT NULL,
    draft_id TEXT COLLATE "C" NOT NULL,

    CONSTRAINT pk_announced_stories PRIMARY KEY (link)
);

-- One row per write a client named with an id of its own, so a request sent again after a lost answer creates nothing
-- twice and pays for nothing twice. `running` outside its own transaction is a paid call; one older than its lease, and
-- `unknown`, is one whose outcome is lost. The id counts within the organization the person is signed in to.
-- `result_json` keeps the ids of what the write made, never its words; only a paid text, which has no other home, is
-- kept itself. The host deletes completed rows after 30 days; the other two stay, as a person may still ask about them.
CREATE TABLE IF NOT EXISTS {{schema}}.write_operations (
    organization_id UUID        NOT NULL,
    id              UUID        NOT NULL,
    type            TEXT        NOT NULL,
    fingerprint     VARCHAR(64) NOT NULL,
    status          TEXT        NOT NULL,
    result_json     JSONB,
    started_at      TIMESTAMPTZ NOT NULL,

    CONSTRAINT pk_write_operations PRIMARY KEY (organization_id, id),
    CONSTRAINT ck_write_operations_type CHECK (type IN ('draft-create', 'draft-duplicate', 'product-drafts-create',
        'story-draft-create', 'slot-fill', 'asset-upload', 'card-render', 'image-generation', 'text-assist')),
    CONSTRAINT ck_write_operations_status CHECK (status IN ('running', 'completed', 'unknown')),
    CONSTRAINT ck_write_operations_result_json CHECK (status <> 'completed' OR result_json IS NOT NULL)
);

-- The instants the lists order by and leave archived rows out by. The default serves an image that writes only `json`.
ALTER TABLE {{schema}}.drafts
    ADD COLUMN IF NOT EXISTS updated_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    ADD COLUMN IF NOT EXISTS archived_at TIMESTAMPTZ;
ALTER TABLE {{schema}}.assets
    ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    ADD COLUMN IF NOT EXISTS archived_at TIMESTAMPTZ;

-- A row stored before its time was recorded sorts last.
UPDATE {{schema}}.assets SET created_at = 'epoch' WHERE json ->> 'createdAt' IS NULL AND created_at <> 'epoch';
UPDATE {{schema}}.drafts SET updated_at = 'epoch' WHERE json ->> 'updatedAt' IS NULL AND updated_at <> 'epoch';

-- Takes over whatever an earlier image keeps in the old places: run below for the rows it left, and by the host after
-- its restart for the ones written in between. Returns how many enquiries it took over; a second run finds none.
-- Locks assets before drafts, as a save does, and each in id order.
CREATE OR REPLACE FUNCTION {{schema}}.adopt_earlier_rows() RETURNS INTEGER LANGUAGE plpgsql AS $$
DECLARE
    adopted INTEGER := 0;
    homes   JSONB := '{}'; -- the reference each enquiry had -> the one it is kept under, null for a dropped repeat
    earlier RECORD;
    home    TEXT;
    number  INTEGER;
BEGIN
    WITH stale AS (
        SELECT id FROM {{schema}}.assets
        WHERE abs(extract(epoch FROM created_at - (json ->> 'createdAt')::TIMESTAMPTZ)) > 0.001
            OR (archived_at IS NULL) <> (json ->> 'archivedAt' IS NULL)
        ORDER BY id FOR UPDATE
    )
    UPDATE {{schema}}.assets AS asset
    SET created_at = COALESCE((json ->> 'createdAt')::TIMESTAMPTZ, created_at),
        archived_at = (json ->> 'archivedAt')::TIMESTAMPTZ
    FROM stale WHERE asset.id = stale.id;

    WITH stale AS (
        SELECT id FROM {{schema}}.drafts
        WHERE abs(extract(epoch FROM updated_at - (json ->> 'updatedAt')::TIMESTAMPTZ)) > 0.001
            OR (archived_at IS NULL) <> (json ->> 'archivedAt' IS NULL)
        ORDER BY id FOR UPDATE
    )
    UPDATE {{schema}}.drafts AS draft
    SET updated_at = COALESCE((json ->> 'updatedAt')::TIMESTAMPTZ, updated_at),
        archived_at = (json ->> 'archivedAt')::TIMESTAMPTZ
    FROM stale WHERE draft.id = stale.id;

    -- A finished card needs its preset, never again the document it was drawn from.
    UPDATE {{schema}}.generation_jobs SET payload_json = payload_json - 'html'
    WHERE kind = 'card' AND status NOT IN ('queued', 'running') AND payload_json ->> 'html' IS NOT NULL;

    -- Read from the deleted row, so a change made meanwhile is never lost. A repeat of an enquiry already taken over
    -- is dropped; other words under a used reference, or a repeat followed up since, get the next free reference:
    -- `<reference>-<fingerprint's first 8>`, then the same with `-2`, `-3` and so on.
    FOR earlier IN
        DELETE FROM {{schema}}.metadata WHERE starts_with(id, 'inquiry:')
        RETURNING substring(id FROM 9) AS reference, json
    LOOP
        home := earlier.reference;
        number := 0;
        LOOP
            INSERT INTO {{schema}}.inquiries (id, fingerprint, name, contact_method, contact, message, source_path,
                product_id, is_product_unverified, has_consent, status, revision, note, assigned_to, follow_up_at,
                next_step, created_at, updated_at)
            SELECT home, json ->> 'fingerprint', json ->> 'name', json ->> 'contactMethod', json ->> 'contact',
                json ->> 'message', json ->> 'sourcePath', json ->> 'productId', FALSE, (json ->> 'consent')::BOOLEAN,
                json ->> 'status', (json ->> 'revision')::INTEGER, json ->> 'note', json ->> 'assignedTo',
                (json ->> 'followUpAt')::TIMESTAMPTZ, json ->> 'nextStep', (json ->> 'createdAt')::TIMESTAMPTZ,
                (json ->> 'updatedAt')::TIMESTAMPTZ
            FROM (SELECT earlier.json) AS taken
            ON CONFLICT (id) DO NOTHING;
            IF FOUND THEN
                adopted := adopted + 1;
                EXIT;
            END IF;

            IF (earlier.json ->> 'revision')::INTEGER = 1 AND EXISTS (SELECT FROM {{schema}}.inquiries
                WHERE id = home AND fingerprint = earlier.json ->> 'fingerprint') THEN
                home := NULL;
                EXIT;
            END IF;

            number := number + 1;
            home := earlier.reference || '-' || left(earlier.json ->> 'fingerprint', 8)
                || CASE WHEN number = 1 THEN '' ELSE '-' || number END;
        END LOOP;

        homes := homes || jsonb_build_object(earlier.reference, home);
    END LOOP;

    -- A follow-up goes where its enquiry went, never to another one that holds the same reference.
    WITH taken AS (
        DELETE FROM {{schema}}.metadata AS activity
        USING jsonb_each_text(homes) AS home (reference, inquiry_id)
        WHERE starts_with(activity.id, 'inquiry-activity:')
            AND home.reference = substring(activity.id FROM '^inquiry-activity:(.+):[0-9]{10}$')
        RETURNING home.inquiry_id, activity.json
    )
    INSERT INTO {{schema}}.inquiry_activities (inquiry_id, revision, recorded_at, actor, status, note, assigned_to,
        follow_up_at, next_step)
    SELECT inquiry_id, (json ->> 'revision')::INTEGER, (json ->> 'recordedAt')::TIMESTAMPTZ, json ->> 'actor',
        json ->> 'status', json ->> 'note', json ->> 'assignedTo', (json ->> 'followUpAt')::TIMESTAMPTZ,
        json ->> 'nextStep'
    FROM taken
    WHERE inquiry_id IS NOT NULL
    ON CONFLICT (inquiry_id, revision) DO NOTHING;

    -- Settings already taken over win: the earlier image shows and saves the defaults once they are gone.
    WITH taken AS (DELETE FROM {{schema}}.metadata WHERE id = 'setting:automation' RETURNING json)
    INSERT INTO {{schema}}.automation_settings (id, revision, json) SELECT 1, 1, json FROM taken
    ON CONFLICT (id) DO NOTHING;

    WITH taken AS (DELETE FROM {{schema}}.metadata WHERE id = 'setting:blog-announced' RETURNING json)
    INSERT INTO {{schema}}.announced_stories (link, draft_id)
    SELECT story.key, story.value FROM taken, jsonb_each_text(taken.json) AS story
    ON CONFLICT (link) DO NOTHING;

    RETURN adopted;
END;
$$;

SELECT {{schema}}.adopt_earlier_rows();

-- The lists: rows in use and archived ones, newest first.
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_drafts_updated_at_id
    ON {{schema}}.drafts (updated_at DESC, id) WHERE archived_at IS NULL;
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_drafts_archived_updated_at_id
    ON {{schema}}.drafts (updated_at DESC, id) WHERE archived_at IS NOT NULL;
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_assets_created_at_id
    ON {{schema}}.assets (created_at DESC, id) WHERE archived_at IS NULL;
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_assets_archived_created_at_id
    ON {{schema}}.assets (created_at DESC, id) WHERE archived_at IS NOT NULL;
