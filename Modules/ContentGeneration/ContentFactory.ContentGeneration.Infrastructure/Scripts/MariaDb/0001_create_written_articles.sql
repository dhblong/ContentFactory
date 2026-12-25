-- topic_id và campaign_id thuộc module Campaigns nên không có khóa ngoại.
CREATE TABLE IF NOT EXISTS generated_articles (
    campaign_id    CHAR(36)      NOT NULL,
    topic_id       CHAR(36)      NOT NULL,
    variant        INT           NOT NULL,
    position       INT           NOT NULL,
    status         VARCHAR(20)   NOT NULL,
    system_prompt  MEDIUMTEXT    NOT NULL,
    user_prompt    MEDIUMTEXT    NOT NULL,
    main_keyword   VARCHAR(500)  NULL,
    word_count     INT           NULL,
    social         BOOLEAN       NOT NULL,
    error          VARCHAR(1000) NULL,
    current_number INT           NULL,
    lease_owner    CHAR(36)      NULL,
    lease_until    DATETIME(6)   NULL,
    updated_at     DATETIME(6)   NOT NULL,
    PRIMARY KEY (campaign_id, topic_id, variant),
    KEY ix_generated_articles_lease (lease_owner)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS generated_article_versions (
    campaign_id      CHAR(36)       NOT NULL,
    topic_id         CHAR(36)       NOT NULL,
    variant          INT            NOT NULL,
    number           INT            NOT NULL,
    title            TEXT           NULL,
    meta             TEXT           NULL,
    body             MEDIUMTEXT     NOT NULL,
    prompt           MEDIUMTEXT     NOT NULL,
    prompt_hash      CHAR(64)       NOT NULL,
    ai_name          VARCHAR(100)   NOT NULL,
    model            VARCHAR(200)   NOT NULL,
    input_tokens     BIGINT         NOT NULL,
    output_tokens    BIGINT         NOT NULL,
    tokens_estimated BOOLEAN        NOT NULL,
    input_price      DECIMAL(18, 6) NULL,
    output_price     DECIMAL(18, 6) NULL,
    attempts         INT            NOT NULL,
    created_at       DATETIME(6)    NOT NULL,
    PRIMARY KEY (campaign_id, topic_id, variant, number),
    CONSTRAINT fk_generated_article_versions FOREIGN KEY (campaign_id, topic_id, variant)
        REFERENCES generated_articles (campaign_id, topic_id, variant) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Mỗi lần gọi AI có phản hồi là một dòng, kể cả khi bài lỗi; mức trần tính từ đây.
CREATE TABLE IF NOT EXISTS generation_usage (
    id            BIGINT         NOT NULL AUTO_INCREMENT,
    campaign_id   CHAR(36)       NOT NULL,
    ai_name       VARCHAR(100)   NOT NULL,
    model         VARCHAR(200)   NOT NULL,
    input_tokens  BIGINT         NOT NULL,
    output_tokens BIGINT         NOT NULL,
    estimated     BOOLEAN        NOT NULL,
    cost_usd      DECIMAL(18, 8) NULL,
    created_at    DATETIME(6)    NOT NULL,
    PRIMARY KEY (id),
    KEY ix_generation_usage_campaign (campaign_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS generation_settings (
    campaign_id CHAR(36)       NOT NULL,
    ai_name     VARCHAR(100)   NULL,
    parallel    INT            NOT NULL,
    cap_usd     DECIMAL(18, 4) NULL,
    cap_tokens  BIGINT         NULL,
    PRIMARY KEY (campaign_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
