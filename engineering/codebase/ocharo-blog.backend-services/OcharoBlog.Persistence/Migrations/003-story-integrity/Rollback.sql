-- 003-story-integrity — the inverse: drops what 003 added: the constraints, indexes, computed columns, topic revisions,
-- former addresses and the function that finds them. The rows it corrected stay corrected; each story's earlier
-- revision still holds what it changed.

-- The tables first, taken as Apply takes them.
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
            IF to_regclass('{{schema}}.article_slugs') IS NOT NULL THEN
                LOCK TABLE {{schema}}.article_slugs IN ACCESS EXCLUSIVE MODE NOWAIT;
            END IF;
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

DROP FUNCTION IF EXISTS {{schema}}.adopt_earlier_renames();
DROP TABLE IF EXISTS {{schema}}.article_slugs;

DROP INDEX IF EXISTS {{schema}}.ix_articles_published_cover_sha256;
DROP INDEX IF EXISTS {{schema}}.ix_articles_published;
DROP INDEX IF EXISTS {{schema}}.ix_articles_live_topic;
DROP INDEX IF EXISTS {{schema}}.ux_articles_translation_key_language;

ALTER TABLE {{schema}}.media_blobs
    DROP CONSTRAINT IF EXISTS ck_media_blobs_file_name_length,
    DROP CONSTRAINT IF EXISTS ck_media_blobs_sha256_length;

ALTER TABLE {{schema}}.article_revisions
    DROP CONSTRAINT IF EXISTS fk_article_revisions_article_id;

ALTER TABLE {{schema}}.articles
    DROP CONSTRAINT IF EXISTS fk_articles_live_topic,
    DROP CONSTRAINT IF EXISTS ck_articles_topic_length,
    DROP CONSTRAINT IF EXISTS ck_articles_slug_length,
    DROP CONSTRAINT IF EXISTS ck_articles_status;
ALTER TABLE {{schema}}.articles
    DROP COLUMN IF EXISTS cover_sha256,
    DROP COLUMN IF EXISTS translation_key,
    DROP COLUMN IF EXISTS language,
    DROP COLUMN IF EXISTS publication,
    DROP COLUMN IF EXISTS live_topic;

ALTER TABLE {{schema}}.topics
    DROP CONSTRAINT IF EXISTS ck_topics_key_length;
ALTER TABLE {{schema}}.topics
    DROP COLUMN IF EXISTS revision;
