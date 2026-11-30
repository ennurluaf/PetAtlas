  , PetAtlas database (MySQL 8.x)
-- Everything the app stores except the documents themselves (those stay as files on the device).
--
-- Run as root:   mysql -uroot -p < docs/schema/petatlas_mysql.sql
-- Safe to run again: tables are only created when missing.

CREATE DATABASE IF NOT EXISTS petatlas
    CHARACTER SET utf8mb4
    COLLATE utf8mb4_0900_ai_ci;

USE petatlas;

-- ---------- Profile settings (one row, id = 1) ----------
CREATE TABLE IF NOT EXISTS user_settings (
    id                 TINYINT UNSIGNED NOT NULL PRIMARY KEY DEFAULT 1,
    user_name          VARCHAR(40)  NOT NULL DEFAULT 'Joey',
    theme              TINYINT      NOT NULL DEFAULT 0,      -- 0 = system, 1 = light, 2 = dark (MAUI AppTheme)
    reminders_enabled  BOOLEAN      NOT NULL DEFAULT TRUE,
    reminder_time      TINYINT      NOT NULL DEFAULT 1,      -- 0 = 15 min, 1 = 1 hour, 2 = 1 day before
    updated_at         TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CONSTRAINT chk_settings_single_row CHECK (id = 1),
    CONSTRAINT chk_settings_theme CHECK (theme BETWEEN 0 AND 2),
    CONSTRAINT chk_settings_reminder CHECK (reminder_time BETWEEN 0 AND 2)
) ENGINE = InnoDB;

INSERT IGNORE INTO user_settings (id) VALUES (1);

-- ---------- Pets ----------
CREATE TABLE IF NOT EXISTS pets (
    id               VARCHAR(64)   NOT NULL PRIMARY KEY,
    name             VARCHAR(100)  NOT NULL,
    owner            VARCHAR(100)  NOT NULL DEFAULT '',
    birthday         DATE          NULL,                     -- NULL = unknown
    gender           ENUM('Male', 'Female', 'Unknown') NOT NULL DEFAULT 'Unknown',
    weight_kg        DECIMAL(7, 2) NULL,                     -- NULL = not set
    photo_file_name  VARCHAR(100)  NULL,                     -- name of the cached file on the device
    created_at       TIMESTAMP     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at       TIMESTAMP     NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CONSTRAINT chk_pets_weight CHECK (weight_kg IS NULL OR weight_kg > 0)
) ENGINE = InnoDB;

-- Photo bytes live in their own table so listing pets never loads images.
CREATE TABLE IF NOT EXISTS pet_photos (
    pet_id      VARCHAR(64)  NOT NULL PRIMARY KEY,
    file_name   VARCHAR(100) NOT NULL,
    data        LONGBLOB     NOT NULL,
    updated_at  TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CONSTRAINT fk_pet_photos_pet FOREIGN KEY (pet_id) REFERENCES pets (id) ON DELETE CASCADE
) ENGINE = InnoDB;

-- ---------- Calendar events ----------
CREATE TABLE IF NOT EXISTS events (
    id          VARCHAR(64)  NOT NULL PRIMARY KEY,
    title       VARCHAR(200) NOT NULL,
    start_at    DATETIME     NOT NULL,                       -- local time, as entered in the app
    location    VARCHAR(200) NOT NULL DEFAULT '',
    category    ENUM('Health', 'Personal', 'Work', 'Social', 'Vet', 'Grooming', 'Medication', 'Other')
                             NOT NULL DEFAULT 'Other',
    pet_id      VARCHAR(64)  NULL,
    notes       TEXT         NOT NULL,
    created_at  TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at  TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    INDEX ix_events_start (start_at),
    CONSTRAINT fk_events_pet FOREIGN KEY (pet_id) REFERENCES pets (id) ON DELETE SET NULL
) ENGINE = InnoDB;

-- ---------- Sample data (only added once) ----------
INSERT IGNORE INTO pets (id, name, owner, birthday, gender, weight_kg)
VALUES ('sample-luna', 'Luna', 'Joey', '2021-04-18', 'Female', 4.20);
