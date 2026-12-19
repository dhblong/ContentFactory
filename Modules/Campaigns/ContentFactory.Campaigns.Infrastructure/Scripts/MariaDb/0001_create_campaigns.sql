CREATE TABLE IF NOT EXISTS campaigns (
    id                 CHAR(36)      NOT NULL,
    name               VARCHAR(200)  NOT NULL,
    goal               VARCHAR(1000) NULL,
    content_type       VARCHAR(20)   NOT NULL,
    language           VARCHAR(10)   NOT NULL,
    tone               VARCHAR(1000) NULL,
    variants_per_topic INT           NOT NULL,
    status             VARCHAR(20)   NOT NULL,
    created_at         DATETIME(6)   NOT NULL,
    updated_at         DATETIME(6)   NOT NULL,
    version            INT           NOT NULL,
    PRIMARY KEY (id),
    KEY ix_campaigns_updated_at (updated_at)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS campaign_topics (
    id          CHAR(36)     NOT NULL,
    campaign_id CHAR(36)     NOT NULL,
    text        VARCHAR(500) NOT NULL,
    position    INT          NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_campaign_topics_position (campaign_id, position),
    CONSTRAINT fk_campaign_topics_campaign FOREIGN KEY (campaign_id) REFERENCES campaigns (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
