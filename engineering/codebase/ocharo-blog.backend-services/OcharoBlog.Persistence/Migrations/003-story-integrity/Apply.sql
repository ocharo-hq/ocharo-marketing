-- @contract since=v0.1.19
-- 003-story-integrity — the rules Editorial's saves promise, held by the database: known statuses, bounded keys, a
-- topic behind every live story, a story behind every revision, one live edition per language, revision-checked topics.
--
-- It first refuses rows no rule can correct, then corrects the ones earlier releases could write, each story as a new
-- revision, and drops none. The lengths are `KeyBounds` in the code. `live_topic`, `publication`, `language`,
-- `translation_key` and `cover_sha256` are computed from the story, so an insert never names them; `live_topic` is
-- empty for an archived story, so its topic may be deleted. `article_slugs` keeps the addresses renamed stories left;
-- `adopt_earlier_renames` fills it from the history here, and again when the next release starts.
--
-- A contract: v0.1.18 may write rows the checks refuse. Each correction raises a warning with its count and keys, which
-- the server's log keeps. `import-sqlite` runs this file over the rows it copies, so name no table outside the schema.
-- lint-allow: index-concurrently the file rewrites `articles` under a lock it already holds, and corrects rows first

-- Every table it changes, before it reads one. It waits only while it holds none, so neither an open save nor a page
-- being read can deadlock with it, and a page waits half a second for a try. After five seconds the runner tries again.
DO $$
DECLARE
    deadline CONSTANT TIMESTAMPTZ := clock_timestamp() + INTERVAL '5 seconds';
BEGIN
    LOOP
        BEGIN
            SET LOCAL lock_timeout = '500ms';
            LOCK TABLE {{schema}}.articles IN ACCESS EXCLUSIVE MODE;
            LOCK TABLE
                {{schema}}.article_revisions,
                {{schema}}.topics,
                {{schema}}.site_settings,
                {{schema}}.media_blobs
                IN ACCESS EXCLUSIVE MODE NOWAIT;
            EXIT;
        EXCEPTION
            WHEN lock_not_available THEN
                IF clock_timestamp() > deadline THEN
                    RAISE;
                END IF;
                PERFORM pg_sleep(0.1);
        END;
    END LOOP;
END;
$$;

DO $$
DECLARE
    unknown_statuses    BIGINT;
    overlong_topics     BIGINT;
    overlong_groups     BIGINT;
    orphaned_revisions  BIGINT;
    malformed_images    BIGINT;
    malformed_covers    BIGINT;
BEGIN
    SELECT count(*) INTO unknown_statuses
    FROM {{schema}}.articles
    WHERE status NOT IN ('draft', 'scheduled', 'published', 'archived');

    SELECT (SELECT count(*) FROM {{schema}}.topics WHERE char_length(key) > 40)
        + (SELECT count(*) FROM {{schema}}.articles WHERE char_length(topic) > 40)
    INTO overlong_topics;

    SELECT count(*) INTO overlong_groups
    FROM {{schema}}.articles
    WHERE char_length(json ->> 'translationKey') > 90;

    SELECT count(*) INTO orphaned_revisions
    FROM {{schema}}.article_revisions AS revision
    WHERE NOT EXISTS (SELECT 1 FROM {{schema}}.articles AS story WHERE story.id = revision.article_id);

    SELECT count(*) INTO malformed_images
    FROM {{schema}}.media_blobs
    WHERE char_length(sha256) <> 64;

    SELECT count(*) INTO malformed_covers
    FROM {{schema}}.articles
    WHERE char_length(json -> 'cover' ->> 'mediaSha256') <> 64;

    IF unknown_statuses + overlong_topics + overlong_groups + orphaned_revisions + malformed_images
        + malformed_covers > 0 THEN
        RAISE EXCEPTION USING
            ERRCODE = 'check_violation',
            MESSAGE = format(
                '003-story-integrity refused; nothing changed. Correct first: %s stories of unknown status, '
                || '%s topic keys over 40 characters, %s translation keys over 90 characters, '
                || '%s revisions without their story, %s images without a SHA-256 key, '
                || '%s story covers without a SHA-256 key.',
                unknown_statuses, overlong_topics, overlong_groups, orphaned_revisions, malformed_images,
                malformed_covers);
    END IF;
END;
$$;

-- A live story whose topic was deleted gets the topic back under its key, as its pages already name it.
DO $$
DECLARE
    total BIGINT;
    keys  TEXT;
BEGIN
    WITH missing AS (
        SELECT used.topic, row_number() OVER (ORDER BY used.topic)::INTEGER AS place
        FROM (SELECT DISTINCT topic FROM {{schema}}.articles WHERE status <> 'archived') AS used
        WHERE NOT EXISTS (SELECT 1 FROM {{schema}}.topics AS held WHERE held.key = used.topic)
    ), tail AS (
        SELECT COALESCE(max(sort_order), -1) AS sort_order FROM {{schema}}.topics
    ), restored AS (
        INSERT INTO {{schema}}.topics (key, sort_order, json)
        SELECT
            missing.topic,
            tail.sort_order + missing.place,
            jsonb_build_object(
                'key', missing.topic,
                'name', missing.topic,
                'short', missing.topic,
                'description', '',
                'sortOrder', tail.sort_order + missing.place)
        FROM missing
        CROSS JOIN tail
        RETURNING key
    )
    SELECT count(*), string_agg(key, ', ' ORDER BY key) INTO total, keys FROM restored;

    IF total > 0 THEN
        RAISE WARNING '003-story-integrity: % deleted topics put back, each named by its key: %', total, keys;
    END IF;
END;
$$;

-- Unbounded: an address left before the bound existed may be longer than 90 characters.
CREATE TABLE IF NOT EXISTS {{schema}}.article_slugs (
    slug        TEXT COLLATE "C" NOT NULL,
    article_id  UUID             NOT NULL,
    replaced_at TIMESTAMPTZ      NOT NULL,

    CONSTRAINT pk_article_slugs PRIMARY KEY (slug),
    CONSTRAINT fk_article_slugs_article_id FOREIGN KEY (article_id) REFERENCES {{schema}}.articles (id)
);

CREATE INDEX IF NOT EXISTS ix_article_slugs_article_id ON {{schema}}.article_slugs (article_id);

-- A translation could take an address over 90 characters, which no later save accepted: cut it to a free one. The links
-- to it move further down, with those of every renamed story.
DO $$
DECLARE
    story     RECORD;
    suffix    TEXT;
    candidate TEXT;
    attempt   INTEGER;
BEGIN
    FOR story IN
        SELECT id, slug FROM {{schema}}.articles WHERE char_length(slug) > 90 ORDER BY created_at, id
    LOOP
        attempt := 1;
        LOOP
            suffix := CASE WHEN attempt = 1 THEN '' ELSE '-' || attempt::TEXT END;
            candidate := rtrim(left(story.slug, 90 - char_length(suffix)), '-') || suffix;
            EXIT WHEN NOT EXISTS (SELECT 1 FROM {{schema}}.articles AS held WHERE held.slug = candidate);
            attempt := attempt + 1;
        END LOOP;

        UPDATE {{schema}}.articles AS renamed
        SET slug = candidate,
            json = jsonb_set(renamed.json, '{slug}', to_jsonb(candidate)),
            revision = renamed.revision + 1,
            updated_at = now()
        WHERE renamed.id = story.id;

        INSERT INTO {{schema}}.article_revisions (id, article_id, revision, saved_at, summary, json)
        SELECT
            uuidv7(),
            saved.id,
            saved.revision,
            saved.updated_at,
            'Shortened the address to 90 characters',
            saved.json
        FROM {{schema}}.articles AS saved
        WHERE saved.id = story.id;

        INSERT INTO {{schema}}.article_slugs (slug, article_id, replaced_at)
        VALUES (story.slug, story.id, now())
        ON CONFLICT (slug) DO UPDATE SET article_id = excluded.article_id, replaced_at = excluded.replaced_at;

        RAISE WARNING '003-story-integrity: the address % shortened to %', story.slug, candidate;
    END LOOP;
END;
$$;

-- Two live editions in one language: the published one, else the oldest, keeps the group; the others stand alone.
DO $$
DECLARE
    total BIGINT;
    slugs TEXT;
BEGIN
    WITH ranked AS (
        SELECT id, row_number() OVER (
            PARTITION BY json ->> 'translationKey', COALESCE(json ->> 'language', 'en')
            ORDER BY (status = 'published') DESC, published_at NULLS LAST, created_at, id) AS place
        FROM {{schema}}.articles
        WHERE status <> 'archived' AND (json ->> 'translationKey') IS NOT NULL
    ), unlinked AS (
        UPDATE {{schema}}.articles AS story
        SET json = jsonb_set(story.json, '{translationKey}', 'null'::JSONB),
            revision = story.revision + 1,
            updated_at = now()
        FROM ranked
        WHERE ranked.id = story.id AND ranked.place > 1
        RETURNING story.id, story.slug, story.revision, story.updated_at, story.json
    ), saved AS (
        INSERT INTO {{schema}}.article_revisions (id, article_id, revision, saved_at, summary, json)
        SELECT
            uuidv7(),
            unlinked.id,
            unlinked.revision,
            unlinked.updated_at,
            'Unlinked: another edition holds this language',
            unlinked.json
        FROM unlinked
    )
    SELECT count(*), string_agg(slug, ', ' ORDER BY slug) INTO total, slugs FROM unlinked;

    IF total > 0 THEN
        RAISE WARNING '003-story-integrity: % second editions of a language unlinked: %', total, slugs;
    END IF;
END;
$$;

-- The name an upload without a usable name already gets.
DO $$
DECLARE
    total BIGINT;
    keys  TEXT;
BEGIN
    WITH renamed AS (
        UPDATE {{schema}}.media_blobs SET file_name = 'image' WHERE char_length(file_name) > 150 RETURNING sha256
    )
    SELECT count(*), string_agg(sha256, ', ' ORDER BY sha256) INTO total, keys FROM renamed;

    IF total > 0 THEN
        RAISE WARNING '003-story-integrity: % images with a name over 150 characters renamed: %', total, keys;
    END IF;
END;
$$;

ALTER TABLE {{schema}}.topics
    ADD COLUMN IF NOT EXISTS revision INTEGER NOT NULL DEFAULT 1;

ALTER TABLE {{schema}}.articles
    ADD COLUMN IF NOT EXISTS live_topic TEXT COLLATE "C"
        GENERATED ALWAYS AS (CASE WHEN status <> 'archived' THEN topic END) STORED,
    ADD COLUMN IF NOT EXISTS publication VARCHAR(16) COLLATE "C"
        GENERATED ALWAYS AS (COALESCE(json ->> 'publication', 'blog')) STORED,
    ADD COLUMN IF NOT EXISTS language VARCHAR(16) COLLATE "C"
        GENERATED ALWAYS AS (COALESCE(json ->> 'language', 'en')) STORED,
    ADD COLUMN IF NOT EXISTS translation_key VARCHAR(90) COLLATE "C"
        GENERATED ALWAYS AS (json ->> 'translationKey') STORED,
    ADD COLUMN IF NOT EXISTS cover_sha256 VARCHAR(64) COLLATE "C"
        GENERATED ALWAYS AS (json -> 'cover' ->> 'mediaSha256') STORED;

-- Takes over what a rename of an earlier release left: the story's former address, read from the history, and the links
-- and the featured story that still name it, each linking story as a new revision. Run below, and by the host as it
-- starts, for a rename v0.1.18 made after this file. Returns how many addresses and links it took over; a second run
-- finds none.
CREATE OR REPLACE FUNCTION {{schema}}.adopt_earlier_renames() RETURNS INTEGER
    LANGUAGE plpgsql
    SET lock_timeout = '5s'
AS $$
DECLARE
    adopted  INTEGER;
    linking  INTEGER;
    keys     TEXT;
BEGIN
    -- Pages go on reading; a save, which locks a story first, waits its turn or is waited for.
    LOCK TABLE {{schema}}.articles IN EXCLUSIVE MODE;

    DELETE FROM {{schema}}.article_slugs AS former
    USING {{schema}}.articles AS held
    WHERE held.slug = former.slug;

    -- The last story to leave an address keeps it.
    INSERT INTO {{schema}}.article_slugs AS known (slug, article_id, replaced_at)
    SELECT DISTINCT ON (step.slug) step.slug, step.article_id, step.replaced_at
    FROM (
        SELECT
            article_id,
            json ->> 'slug' AS slug,
            lead(json ->> 'slug') OVER later AS next_slug,
            lead(saved_at) OVER later AS replaced_at
        FROM {{schema}}.article_revisions
        WINDOW later AS (PARTITION BY article_id ORDER BY revision)
    ) AS step
    WHERE step.next_slug <> step.slug
        AND NOT EXISTS (SELECT 1 FROM {{schema}}.articles AS held WHERE held.slug = step.slug)
    ORDER BY step.slug, step.replaced_at DESC, step.article_id
    ON CONFLICT (slug) DO UPDATE SET article_id = excluded.article_id, replaced_at = excluded.replaced_at
        WHERE known.replaced_at < excluded.replaced_at;
    GET DIAGNOSTICS adopted = ROW_COUNT;

    WITH named AS (
        SELECT
            story.id,
            story.slug AS own_slug,
            field.name,
            COALESCE(renamed.slug, item.slug) AS slug,
            min(item.place) AS place,
            bool_or(renamed.id IS NOT NULL) AS is_moved
        FROM {{schema}}.articles AS story
        CROSS JOIN (VALUES ('relatedSlugs'), ('textileSlugs')) AS field (name)
        CROSS JOIN LATERAL jsonb_array_elements_text(
            CASE jsonb_typeof(story.json -> field.name) WHEN 'array' THEN story.json -> field.name ELSE '[]'::JSONB END)
            WITH ORDINALITY AS item (slug, place)
        LEFT JOIN {{schema}}.article_slugs AS former ON former.slug = item.slug
        LEFT JOIN {{schema}}.articles AS renamed ON renamed.id = former.article_id
        GROUP BY story.id, story.slug, field.name, COALESCE(renamed.slug, item.slug)
    ), moved AS (
        SELECT id, name, COALESCE(jsonb_agg(slug ORDER BY place) FILTER (WHERE slug <> own_slug), '[]'::JSONB) AS slugs
        FROM named
        GROUP BY id, name
        HAVING bool_or(is_moved)
    ), fields AS (
        SELECT id, jsonb_object_agg(name, slugs) AS json FROM moved GROUP BY id
    ), relinked AS (
        UPDATE {{schema}}.articles AS story
        SET json = story.json || fields.json,
            revision = story.revision + 1,
            updated_at = now()
        FROM fields
        WHERE fields.id = story.id
        RETURNING story.id, story.slug, story.revision, story.updated_at, story.json
    ), saved AS (
        INSERT INTO {{schema}}.article_revisions (id, article_id, revision, saved_at, summary, json)
        SELECT
            uuidv7(),
            relinked.id,
            relinked.revision,
            relinked.updated_at,
            'Linked renamed stories by their current addresses',
            relinked.json
        FROM relinked
    )
    SELECT count(*), string_agg(slug, ', ' ORDER BY slug) INTO linking, keys FROM relinked;

    IF linking > 0 THEN
        adopted := adopted + linking;
        RAISE WARNING '003-story-integrity: % stories linked to the current address of a renamed one: %', linking, keys;
    END IF;

    UPDATE {{schema}}.site_settings AS site
    SET json = jsonb_set(site.json, '{featuredSlug}', to_jsonb(renamed.slug)),
        revision = site.revision + 1
    FROM {{schema}}.article_slugs AS former
    JOIN {{schema}}.articles AS renamed ON renamed.id = former.article_id
    WHERE former.slug = site.json ->> 'featuredSlug'
    RETURNING renamed.slug INTO keys;

    IF FOUND THEN
        adopted := adopted + 1;
        RAISE WARNING '003-story-integrity: the featured story moved to its current address %', keys;
    END IF;

    RETURN adopted;
END;
$$;

SELECT {{schema}}.adopt_earlier_renames();

ALTER TABLE {{schema}}.topics
    DROP CONSTRAINT IF EXISTS ck_topics_key_length;
ALTER TABLE {{schema}}.topics
    ADD CONSTRAINT ck_topics_key_length CHECK (char_length(key) <= 40) NOT VALID;
ALTER TABLE {{schema}}.topics
    VALIDATE CONSTRAINT ck_topics_key_length;

ALTER TABLE {{schema}}.articles
    DROP CONSTRAINT IF EXISTS ck_articles_status,
    DROP CONSTRAINT IF EXISTS ck_articles_slug_length,
    DROP CONSTRAINT IF EXISTS ck_articles_topic_length,
    DROP CONSTRAINT IF EXISTS fk_articles_live_topic;
ALTER TABLE {{schema}}.articles
    ADD CONSTRAINT ck_articles_status CHECK (status IN ('draft', 'scheduled', 'published', 'archived')) NOT VALID,
    ADD CONSTRAINT ck_articles_slug_length CHECK (char_length(slug) <= 90) NOT VALID,
    ADD CONSTRAINT ck_articles_topic_length CHECK (char_length(topic) <= 40) NOT VALID,
    ADD CONSTRAINT fk_articles_live_topic FOREIGN KEY (live_topic) REFERENCES {{schema}}.topics (key) NOT VALID;
ALTER TABLE {{schema}}.articles
    VALIDATE CONSTRAINT ck_articles_status,
    VALIDATE CONSTRAINT ck_articles_slug_length,
    VALIDATE CONSTRAINT ck_articles_topic_length,
    VALIDATE CONSTRAINT fk_articles_live_topic;

-- Deferred: v0.1.18, which serves until the deploy switches, inserts a new story's revision ahead of the story.
ALTER TABLE {{schema}}.article_revisions
    DROP CONSTRAINT IF EXISTS fk_article_revisions_article_id;
ALTER TABLE {{schema}}.article_revisions
    ADD CONSTRAINT fk_article_revisions_article_id
        FOREIGN KEY (article_id) REFERENCES {{schema}}.articles (id) DEFERRABLE INITIALLY DEFERRED NOT VALID;
ALTER TABLE {{schema}}.article_revisions
    VALIDATE CONSTRAINT fk_article_revisions_article_id;

ALTER TABLE {{schema}}.media_blobs
    DROP CONSTRAINT IF EXISTS ck_media_blobs_sha256_length,
    DROP CONSTRAINT IF EXISTS ck_media_blobs_file_name_length;
ALTER TABLE {{schema}}.media_blobs
    ADD CONSTRAINT ck_media_blobs_sha256_length CHECK (char_length(sha256) = 64) NOT VALID,
    ADD CONSTRAINT ck_media_blobs_file_name_length CHECK (char_length(file_name) <= 150) NOT VALID;
ALTER TABLE {{schema}}.media_blobs
    VALIDATE CONSTRAINT ck_media_blobs_sha256_length,
    VALIDATE CONSTRAINT ck_media_blobs_file_name_length;

CREATE UNIQUE INDEX IF NOT EXISTS ux_articles_translation_key_language
    ON {{schema}}.articles (translation_key, language)
    WHERE translation_key IS NOT NULL AND status <> 'archived';

CREATE INDEX IF NOT EXISTS ix_articles_live_topic ON {{schema}}.articles (live_topic);

CREATE INDEX IF NOT EXISTS ix_articles_published
    ON {{schema}}.articles (publication, language, published_at DESC, slug)
    WHERE status = 'published';

CREATE INDEX IF NOT EXISTS ix_articles_published_cover_sha256
    ON {{schema}}.articles (cover_sha256)
    WHERE status = 'published';
