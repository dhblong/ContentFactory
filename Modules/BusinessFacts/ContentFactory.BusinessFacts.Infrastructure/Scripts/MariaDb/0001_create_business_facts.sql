CREATE TABLE IF NOT EXISTS business_profiles (
    id         CHAR(36)     NOT NULL,
    name       VARCHAR(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    info_json  MEDIUMTEXT   NOT NULL,
    created_at DATETIME(6)  NOT NULL,
    updated_at DATETIME(6)  NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_business_profiles_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS business_facts (
    id            CHAR(36)      NOT NULL,
    profile_id    CHAR(36)      NOT NULL,
    position      INT           NOT NULL,
    kind          VARCHAR(20)   NOT NULL,
    name          VARCHAR(200)  NOT NULL,
    content       TEXT          NOT NULL,
    used_for      VARCHAR(1000) NOT NULL,
    link          VARCHAR(500)  NULL,
    review_before DATE          NULL,
    active        BOOLEAN       NOT NULL,
    created_at    DATETIME(6)   NOT NULL,
    updated_at    DATETIME(6)   NOT NULL,
    PRIMARY KEY (id),
    KEY ix_business_facts_profile (profile_id, position),
    CONSTRAINT fk_business_facts_profile FOREIGN KEY (profile_id) REFERENCES business_profiles (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
