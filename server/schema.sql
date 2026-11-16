-- PetAtlas server database (MySQL 8.0.16+ / 8.4)
--
-- Run as root:   mysql -uroot -p < schema.sql
-- Safe to run again: tables are only created when missing, categories are updated in place.
--
-- Time columns are DATETIME(3) (milliseconds) and always hold UTC:
-- the Node server sets "time_zone = '+00:00'" on every connection (see src/db.js).
--
-- Three time columns on pets, events and documents:
--   changed_at  when the user made the change ON THE PHONE (sent by the app).
--               Used for "last write wins": an older change never overwrites a newer one.
--   updated_at  when the SERVER stored the row (set by MySQL automatically).
--               Used by GET /api/sync?since=... to find rows another device hasn't seen yet.
--   deleted_at  NULL = active. Deleting only fills this in (a "soft delete"),
--               so other devices can learn about the delete through /api/sync.
--
-- Why two "update" times? A phone can be offline for hours. If its change (made at 10:00)
-- only reaches the server at 12:00, a device that last synced at 11:00 must still get it.
-- updated_at (12:00) makes sure it does; changed_at (10:00) decides who wins a conflict.

CREATE DATABASE IF NOT EXISTS petatlas_api
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_0900_ai_ci;

USE petatlas_api;

-- ---------- Users ----------
CREATE TABLE IF NOT EXISTS users (
    id             INT UNSIGNED  NOT NULL AUTO_INCREMENT PRIMARY KEY,
    email          VARCHAR(255)  NOT NULL,
    password_hash  CHAR(60)      NOT NULL,                  -- bcrypt hash, never the password itself
    name           VARCHAR(100)  NOT NULL DEFAULT '',
    created_at     DATETIME(3)   NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    CONSTRAINT uq_users_email UNIQUE (email)
) ENGINE = InnoDB;

-- ---------- Event categories (fixed list, shared by all users) ----------
CREATE TABLE IF NOT EXISTS event_categories (
    id     TINYINT UNSIGNED NOT NULL PRIMARY KEY,
    name   VARCHAR(20)      NOT NULL,
    color  CHAR(7)          NOT NULL,                       -- '#RRGGBB', same colors as Colors.xaml
    CONSTRAINT uq_event_categories_name UNIQUE (name)
) ENGINE = InnoDB;

-- The four general categories, plus the four the app's appointment form uses
-- (Vet, Grooming, Medication, Other), so no event ever loses its category.
INSERT INTO event_categories (id, name, color) VALUES
    (1, 'Health',     '#D64550'),
    (2, 'Personal',   '#C27C0E'),
    (3, 'Work',       '#2F6FD6'),
    (4, 'Social',     '#2E9A5C'),
    (5, 'Vet',        '#D64550'),
    (6, 'Grooming',   '#C27C0E'),
    (7, 'Medication', '#D64550'),
    (8, 'Other',      '#6E7F80')
AS new
ON DUPLICATE KEY UPDATE name = new.name, color = new.color;

-- ---------- Pets ----------
-- id is a GUID made by the app (e.g. '3f2b8c1e-...'), so a pet can be created offline.
CREATE TABLE IF NOT EXISTS pets (
    id               CHAR(36)      NOT NULL PRIMARY KEY,
    user_id          INT UNSIGNED  NOT NULL,
    name             VARCHAR(100)  NOT NULL,
    owner            VARCHAR(100)  NOT NULL DEFAULT '',
    birthday         DATE          NULL,                    -- NULL = unknown
    gender           ENUM('Male', 'Female', 'Unknown') NOT NULL DEFAULT 'Unknown',
    weight_kg        DECIMAL(7, 2) NULL,                    -- NULL = not set
    photo_file_name  VARCHAR(100)  NULL,                    -- the photo's name in the app
    photo_path       VARCHAR(255)  NULL,                    -- where the photo is in uploads/ (never sent to the app)
    changed_at       DATETIME(3)   NOT NULL,
    created_at       DATETIME(3)   NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    updated_at       DATETIME(3)   NOT NULL DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3),
    deleted_at       DATETIME(3)   NULL,
    INDEX ix_pets_user_updated (user_id, updated_at),
    CONSTRAINT fk_pets_user FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT chk_pets_weight CHECK (weight_kg IS NULL OR weight_kg > 0)
) ENGINE = InnoDB;

-- ---------- Calendar events ----------
CREATE TABLE IF NOT EXISTS events (
    id           CHAR(36)          NOT NULL PRIMARY KEY,
    user_id      INT UNSIGNED      NOT NULL,
    pet_id       CHAR(36)          NULL,                    -- optional: the pet this is for
    category_id  TINYINT UNSIGNED  NOT NULL,
    title        VARCHAR(200)      NOT NULL,
    start_at     DATETIME          NOT NULL,                -- wall-clock time as entered in the app (not UTC)
    location     VARCHAR(200)      NOT NULL DEFAULT '',
    notes        TEXT              NOT NULL,
    changed_at   DATETIME(3)       NOT NULL,
    created_at   DATETIME(3)       NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    updated_at   DATETIME(3)       NOT NULL DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3),
    deleted_at   DATETIME(3)       NULL,
    INDEX ix_events_user_updated (user_id, updated_at),
    INDEX ix_events_user_start (user_id, start_at),
    CONSTRAINT fk_events_user FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_events_pet FOREIGN KEY (pet_id) REFERENCES pets (id) ON DELETE SET NULL,
    CONSTRAINT fk_events_category FOREIGN KEY (category_id) REFERENCES event_categories (id)
) ENGINE = InnoDB;

-- ---------- Documents (metadata only; the files are in the server's uploads/ folder) ----------
CREATE TABLE IF NOT EXISTS documents (
    id           CHAR(36)          NOT NULL PRIMARY KEY,
    user_id      INT UNSIGNED      NOT NULL,
    pet_id       CHAR(36)          NULL,
    file_name    VARCHAR(255)      NOT NULL,                -- e.g. 'Vaccination record.pdf'
    mime_type    VARCHAR(100)      NOT NULL DEFAULT 'application/octet-stream',
    size_bytes   BIGINT UNSIGNED   NOT NULL DEFAULT 0,
    stored_path  VARCHAR(255)      NULL,                    -- where the file is in uploads/ (never sent to the app)
    changed_at   DATETIME(3)       NOT NULL,
    created_at   DATETIME(3)       NOT NULL DEFAULT CURRENT_TIMESTAMP(3),
    updated_at   DATETIME(3)       NOT NULL DEFAULT CURRENT_TIMESTAMP(3) ON UPDATE CURRENT_TIMESTAMP(3),
    deleted_at   DATETIME(3)       NULL,

    -- "One user can't have two files with the same name" must only count files that aren't deleted,
    -- otherwise a deleted 'Notes.txt' would block creating a new 'Notes.txt' forever.
    -- This generated column holds the name for active rows and NULL for deleted ones.
    -- A UNIQUE index ignores NULLs, so only active names have to be unique.
    active_file_name VARCHAR(255) AS (IF(deleted_at IS NULL, file_name, NULL)) STORED,

    INDEX ix_documents_user_updated (user_id, updated_at),
    CONSTRAINT uq_documents_user_name UNIQUE (user_id, active_file_name),
    CONSTRAINT fk_documents_user FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_documents_pet FOREIGN KEY (pet_id) REFERENCES pets (id) ON DELETE SET NULL
) ENGINE = InnoDB;
