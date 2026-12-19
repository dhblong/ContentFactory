CREATE TABLE IF NOT EXISTS seo_audits (
    id               BIGINT        NOT NULL AUTO_INCREMENT,
    source_type      VARCHAR(20)   NOT NULL,
    source_id        CHAR(36)      NOT NULL,
    url              VARCHAR(2048) NOT NULL,
    url_hash         CHAR(64)      NOT NULL,
    focus_keyword    VARCHAR(200)  NULL,
    keyword_is_guess BOOLEAN       NOT NULL,
    score            TINYINT       NOT NULL,
    rules_version    INT           NOT NULL,
    audited_at       DATETIME(6)   NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_seo_audits_source_url (source_id, url_hash)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS seo_audit_checks (
    audit_id  BIGINT       NOT NULL,
    rule_code VARCHAR(50)  NOT NULL,
    result    VARCHAR(16)  NOT NULL,
    detail    VARCHAR(500) NULL,
    PRIMARY KEY (audit_id, rule_code),
    CONSTRAINT fk_seo_audit_checks_audit FOREIGN KEY (audit_id) REFERENCES seo_audits (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS seo_source_summaries (
    source_id     CHAR(36)    NOT NULL,
    source_type   VARCHAR(20) NOT NULL,
    avg_score     INT         NOT NULL,
    good_count    INT         NOT NULL,
    ok_count      INT         NOT NULL,
    bad_count     INT         NOT NULL,
    rules_version INT         NOT NULL,
    PRIMARY KEY (source_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS seo_focus_keywords (
    host       VARCHAR(255) NOT NULL,
    url_hash   CHAR(64)     NOT NULL,
    keyword    VARCHAR(200) NOT NULL,
    updated_at DATETIME(6)  NOT NULL,
    PRIMARY KEY (host, url_hash)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
