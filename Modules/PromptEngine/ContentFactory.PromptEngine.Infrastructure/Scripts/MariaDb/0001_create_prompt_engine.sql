CREATE TABLE IF NOT EXISTS prompt_blocks (
    id CHAR(36) NOT NULL PRIMARY KEY,
    slot VARCHAR(32) NOT NULL,
    content TEXT NOT NULL,
    content_types_json JSON NOT NULL,
    version INT NOT NULL DEFAULT 1,
    created_at DATETIME(6) NOT NULL,
    updated_at DATETIME(6) NOT NULL,
    INDEX ix_prompt_blocks_slot (slot)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS variation_axes (
    id CHAR(36) NOT NULL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    applies_to_json JSON NOT NULL,
    values_json JSON NOT NULL,
    version INT NOT NULL DEFAULT 1,
    created_at DATETIME(6) NOT NULL,
    updated_at DATETIME(6) NOT NULL,
    UNIQUE KEY uq_variation_axes_name (name)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS prompt_recipes (
    id CHAR(36) NOT NULL PRIMARY KEY,
    content_type VARCHAR(32) NOT NULL,
    slots_json JSON NOT NULL,
    version INT NOT NULL DEFAULT 1,
    created_at DATETIME(6) NOT NULL,
    updated_at DATETIME(6) NOT NULL,
    INDEX ix_prompt_recipes_type_version (content_type, version)
) ENGINE=InnoDB;
