ALTER TABLE generated_article_versions
    ADD COLUMN IF NOT EXISTS source VARCHAR(20) NOT NULL DEFAULT 'Written';

-- Quyết định chỉ có hiệu lực khi reviewed_number còn bằng current_number: có bản mới là bài tự về "Chưa duyệt".
ALTER TABLE generated_articles
    ADD COLUMN IF NOT EXISTS review_decision VARCHAR(20) NOT NULL DEFAULT 'Pending',
    ADD COLUMN IF NOT EXISTS review_note     TEXT        NULL,
    ADD COLUMN IF NOT EXISTS reviewed_number INT         NULL,
    ADD COLUMN IF NOT EXISTS reviewed_at     DATETIME(6) NULL;

ALTER TABLE generation_settings
    ADD COLUMN IF NOT EXISTS review_ai_name       VARCHAR(100) NULL,
    ADD COLUMN IF NOT EXISTS review_threshold     INT          NOT NULL DEFAULT 80,
    ADD COLUMN IF NOT EXISTS review_after_writing BOOLEAN      NOT NULL DEFAULT FALSE;

CREATE TABLE IF NOT EXISTS generated_article_scores (
    campaign_id CHAR(36)     NOT NULL,
    topic_id    CHAR(36)     NOT NULL,
    variant     INT          NOT NULL,
    number      INT          NOT NULL,
    points      INT          NOT NULL,
    findings    MEDIUMTEXT   NOT NULL,
    claims      MEDIUMTEXT   NOT NULL,
    guide_hash  CHAR(64)     NOT NULL,
    ai_name     VARCHAR(100) NOT NULL,
    created_at  DATETIME(6)  NOT NULL,
    PRIMARY KEY (campaign_id, topic_id, variant, number),
    CONSTRAINT fk_generated_article_scores FOREIGN KEY (campaign_id, topic_id, variant, number)
        REFERENCES generated_article_versions (campaign_id, topic_id, variant, number) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
