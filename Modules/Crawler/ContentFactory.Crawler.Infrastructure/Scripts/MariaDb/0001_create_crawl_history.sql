CREATE TABLE IF NOT EXISTS crawl_sites (
    id         CHAR(36)     NOT NULL,
    host       VARCHAR(255) NOT NULL,
    created_at DATETIME(6)  NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_crawl_sites_host (host)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS crawl_runs (
    id                    CHAR(36)      NOT NULL,
    site_id               CHAR(36)      NOT NULL,
    start_url             VARCHAR(2048) NOT NULL,
    max_pages             INT           NOT NULL,
    max_depth             INT           NOT NULL,
    threads               INT           NOT NULL,
    delay_ms              INT           NOT NULL,
    respect_robots        BOOLEAN       NOT NULL,
    status                VARCHAR(20)   NOT NULL,
    error                 VARCHAR(1000) NULL,
    started_at            DATETIME(6)   NOT NULL,
    finished_at           DATETIME(6)   NOT NULL,
    pages_crawled         INT           NOT NULL,
    avg_response_ms       INT           NOT NULL,
    error_count           INT           NOT NULL,
    redirect_count        INT           NOT NULL,
    missing_title_count   INT           NOT NULL,
    duplicate_title_count INT           NOT NULL,
    missing_meta_count    INT           NOT NULL,
    missing_h1_count      INT           NOT NULL,
    noindex_count         INT           NOT NULL,
    PRIMARY KEY (id),
    KEY ix_crawl_runs_site_started (site_id, started_at),
    CONSTRAINT fk_crawl_runs_site FOREIGN KEY (site_id) REFERENCES crawl_sites (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS crawl_pages (
    id               BIGINT        NOT NULL AUTO_INCREMENT,
    run_id           CHAR(36)      NOT NULL,
    url              VARCHAR(2048) NOT NULL,
    url_hash         CHAR(64)      NOT NULL,
    depth            INT           NOT NULL,
    status_code      INT           NULL,
    error            VARCHAR(1000) NULL,
    response_ms      INT           NOT NULL,
    content_type     VARCHAR(200)  NULL,
    title            VARCHAR(1000) NULL,
    meta_description VARCHAR(2000) NULL,
    first_h1         VARCHAR(1000) NULL,
    h1_count         INT           NOT NULL,
    word_count       INT           NOT NULL,
    canonical        VARCHAR(2048) NULL,
    noindex          BOOLEAN       NOT NULL,
    redirect_to      VARCHAR(2048) NULL,
    inlinks          INT           NOT NULL,
    issues           INT           NOT NULL,
    headings_json    MEDIUMTEXT    NOT NULL,
    PRIMARY KEY (id),
    UNIQUE KEY ux_crawl_pages_run_url (run_id, url_hash),
    CONSTRAINT fk_crawl_pages_run FOREIGN KEY (run_id) REFERENCES crawl_runs (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS crawl_links (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    run_id          CHAR(36)      NOT NULL,
    source_url_hash CHAR(64)      NOT NULL,
    target_url      VARCHAR(2048) NOT NULL,
    PRIMARY KEY (id),
    KEY ix_crawl_links_run (run_id),
    CONSTRAINT fk_crawl_links_run FOREIGN KEY (run_id) REFERENCES crawl_runs (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
