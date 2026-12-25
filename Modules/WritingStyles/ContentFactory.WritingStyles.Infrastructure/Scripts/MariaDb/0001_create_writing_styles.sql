CREATE TABLE IF NOT EXISTS writing_styles (
    id         CHAR(36)     NOT NULL,
    name       VARCHAR(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    guide_json MEDIUMTEXT   NOT NULL,
    created_at DATETIME(6)  NOT NULL,
    updated_at DATETIME(6)  NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_writing_styles_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS writing_samples (
    id         CHAR(36)      NOT NULL,
    style_id   CHAR(36)      NOT NULL,
    title      VARCHAR(300)  NOT NULL,
    content    MEDIUMTEXT    NOT NULL,
    source     TEXT          NULL,
    included   BOOLEAN       NOT NULL,
    word_count INT           NOT NULL,
    created_at DATETIME(6)   NOT NULL,
    updated_at DATETIME(6)   NOT NULL,
    PRIMARY KEY (id),
    KEY ix_writing_samples_style (style_id, created_at),
    CONSTRAINT fk_writing_samples_style FOREIGN KEY (style_id) REFERENCES writing_styles (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
