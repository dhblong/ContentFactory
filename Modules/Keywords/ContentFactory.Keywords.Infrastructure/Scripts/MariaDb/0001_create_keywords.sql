-- text_key và tên nhóm dùng utf8mb4_bin: utf8mb4_unicode_ci coi "đèn" và "đen" là một, sai với tiếng Việt.
-- text_key đã được chuẩn hóa (NFC + chữ thường + gộp khoảng trắng) trước khi lưu.
CREATE TABLE IF NOT EXISTS keywords (
    id                   BIGINT       NOT NULL AUTO_INCREMENT,
    text                 VARCHAR(80)  NOT NULL,
    text_key             VARCHAR(80)  CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    avg_monthly_searches INT          NULL,
    competition          VARCHAR(10)  NULL,
    competition_index    TINYINT      NULL,
    low_bid_micros       BIGINT       NULL,
    high_bid_micros      BIGINT       NULL,
    source               VARCHAR(20)  NOT NULL,
    metrics_updated_at   DATETIME(6)  NULL,
    created_at           DATETIME(6)  NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_keywords_text_key (text_key)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS keyword_groups (
    id   INT          NOT NULL AUTO_INCREMENT,
    name VARCHAR(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_keyword_groups_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS keyword_group_members (
    keyword_id BIGINT NOT NULL,
    group_id   INT    NOT NULL,
    PRIMARY KEY (keyword_id, group_id),
    KEY ix_keyword_group_members_group (group_id),
    CONSTRAINT fk_keyword_group_members_keyword FOREIGN KEY (keyword_id) REFERENCES keywords (id) ON DELETE CASCADE,
    CONSTRAINT fk_keyword_group_members_group FOREIGN KEY (group_id) REFERENCES keyword_groups (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS keyword_lsi (
    id                   BIGINT       NOT NULL AUTO_INCREMENT,
    keyword_id           BIGINT       NOT NULL,
    text                 VARCHAR(80)  NOT NULL,
    text_key             VARCHAR(80)  CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    avg_monthly_searches INT          NULL,
    source               VARCHAR(10)  NOT NULL,
    created_at           DATETIME(6)  NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_keyword_lsi_text_key (keyword_id, text_key),
    CONSTRAINT fk_keyword_lsi_keyword FOREIGN KEY (keyword_id) REFERENCES keywords (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
