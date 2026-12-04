-- PetAtlas sample data: 3 test users, 5 pets, 11 events, 6 documents.
-- Logins: see TEST-USERS.md in this folder.
--
-- Easiest: use the "Create sample data" button on the server's page (http://127.0.0.1:3080/)
-- or run  npm run sample:create  in the server folder. Those also copy the photo and
-- document FILES into uploads/sample/, which plain SQL can't do.
--
-- By hand (data only; photos and documents then can't be downloaded):
--   mysql -u<user> -p petatlas_api < sample-data/sample-data.sql
--
-- Safe to run again: it first removes the old test users (and, through ON DELETE CASCADE,
-- everything they own). Only these three test accounts are touched, never real users.

SET time_zone = '+00:00';

-- ---------- Start clean: remove the test users and everything they own ----------
DELETE FROM users WHERE email IN ('emma@petatlas.test', 'lucas@petatlas.test', 'sofia@petatlas.test');

-- ---------- Users ----------
-- Fixed ids (9001-9003): a login token stays valid after re-creating the sample data.
-- password_hash = bcrypt (12 rounds) of the passwords in TEST-USERS.md.
SET @emma = 9001, @lucas = 9002, @sofia = 9003;

INSERT INTO users (id, email, password_hash, name) VALUES
    (@emma,  'emma@petatlas.test',  '$2b$12$Lo0OqbjABgYYjy2k9Ojp2.PnTAYii/6N7ZaDlGpFTnxyedH1EtH4m', 'Emma Janssen'),
    (@lucas, 'lucas@petatlas.test', '$2b$12$6p9e/Th/3paEEvB1K8/uVO8Ia74AdMZ4T9d2YUen9KMggXYPa2quC', 'Lucas Weber'),
    (@sofia, 'sofia@petatlas.test', '$2b$12$KHlSgsEruw/1eOVwAHYjT.U/5//bCWkz.XJSDKb915XT85ll0dtPO', 'Sofia Costa');

-- ---------- Pets ----------
-- photo_path is where the photo is inside uploads/ (copied there from uploads/pets/ by the seeder).
-- photo_file_name is the name the app gives its copy.
-- Blue has no weight: a betta weighs about 3 g, which DECIMAL(7,2) would round to 0.00,
-- and the CHECK constraint (weight_kg > 0) rightly refuses that.
INSERT INTO pets (id, user_id, name, owner, birthday, gender, weight_kg, photo_file_name, photo_path, changed_at) VALUES
    ('00000000-5eed-4000-a000-000000000001', @emma,  'Luna',    'Emma Janssen', '2020-03-14', 'Female', 6.80, 'sample-luna.jpg',      'sample/photos/luna.jpg',      UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-a000-000000000002', @emma,  'Kiwi',    'Emma Janssen', '2022-07-02', 'Male',   0.09, 'sample-kiwi.jpg',      'sample/photos/kiwi.jpg',      UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-a000-000000000003', @lucas, 'Biscuit', 'Lucas Weber',  '2019-12-24', 'Male',   7.40, 'sample-biscuit.webp',  'sample/photos/biscuit.webp',  UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-a000-000000000004', @lucas, 'Blue',    'Lucas Weber',  NULL,         'Male',   NULL, 'sample-blue.jpg',      'sample/photos/blue.jpg',      UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-a000-000000000005', @sofia, 'Peanut',  'Sofia Costa',  '2023-05-09', 'Female', 1.05, 'sample-peanut.webp',   'sample/photos/peanut.webp',   UTC_TIMESTAMP(3));

-- ---------- Events ----------
-- Dates are relative to today, so there are always upcoming appointments to see.
-- start_at is the wall-clock time shown in the app.
INSERT INTO events (id, user_id, pet_id, category_id, title, start_at, location, notes, changed_at) VALUES
    -- Emma
    ('00000000-5eed-4000-b000-000000000001', @emma, '00000000-5eed-4000-a000-000000000001',
        (SELECT id FROM event_categories WHERE name = 'Vet'), 'Annual check-up',
        TIMESTAMP(CURDATE() + INTERVAL 2 DAY, '09:30:00'), 'Dierenkliniek Centrum', 'Bring the vaccination booklet.', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000002', @emma, '00000000-5eed-4000-a000-000000000002',
        (SELECT id FROM event_categories WHERE name = 'Grooming'), 'Nail and wing trim',
        TIMESTAMP(CURDATE() + INTERVAL 6 DAY, '14:00:00'), 'Bird Corner', '', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000003', @emma, '00000000-5eed-4000-a000-000000000001',
        (SELECT id FROM event_categories WHERE name = 'Medication'), 'Deworming tablet',
        TIMESTAMP(CURDATE() + INTERVAL 13 DAY, '08:00:00'), 'Home', 'Half a tablet, hidden in food.', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000004', @emma, NULL,
        (SELECT id FROM event_categories WHERE name = 'Other'), 'Pet sitter handover',
        TIMESTAMP(CURDATE() - INTERVAL 3 DAY, '18:00:00'), 'Home', 'A past event: it should not show as upcoming.', UTC_TIMESTAMP(3)),
    -- Lucas
    ('00000000-5eed-4000-b000-000000000005', @lucas, '00000000-5eed-4000-a000-000000000003',
        (SELECT id FROM event_categories WHERE name = 'Vet'), 'Vaccination booster',
        TIMESTAMP(CURDATE() + INTERVAL 1 DAY, '10:15:00'), 'Vet Clinic Nord', '', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000006', @lucas, '00000000-5eed-4000-a000-000000000004',
        (SELECT id FROM event_categories WHERE name = 'Other'), 'Aquarium water change',
        TIMESTAMP(CURDATE() + INTERVAL 4 DAY, '19:00:00'), 'Home', 'Change 25% and test the pH.', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000007', @lucas, '00000000-5eed-4000-a000-000000000003',
        (SELECT id FROM event_categories WHERE name = 'Social'), 'Dog park meetup',
        TIMESTAMP(CURDATE() + INTERVAL 5 DAY, '16:30:00'), 'City park', '', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000008', @lucas, '00000000-5eed-4000-a000-000000000003',
        (SELECT id FROM event_categories WHERE name = 'Grooming'), 'Bath and haircut',
        TIMESTAMP(CURDATE() + INTERVAL 9 DAY, '11:00:00'), 'Happy Paws Grooming', '', UTC_TIMESTAMP(3)),
    -- Sofia
    ('00000000-5eed-4000-b000-000000000009', @sofia, '00000000-5eed-4000-a000-000000000005',
        (SELECT id FROM event_categories WHERE name = 'Personal'), 'Buy hay and pellets',
        TIMESTAMP(CURDATE(), '17:00:00'), 'Pet shop', '', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000010', @sofia, NULL,
        (SELECT id FROM event_categories WHERE name = 'Work'), 'Team meeting',
        TIMESTAMP(CURDATE() + INTERVAL 1 DAY, '09:00:00'), 'Office', 'An event without a pet.', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-b000-000000000011', @sofia, '00000000-5eed-4000-a000-000000000005',
        (SELECT id FROM event_categories WHERE name = 'Vet'), 'Dental check',
        TIMESTAMP(CURDATE() + INTERVAL 3 DAY, '15:45:00'), 'Small Animal Vet', 'Teeth seemed a bit long.', UTC_TIMESTAMP(3));

-- ---------- Documents ----------
-- stored_path is where the file is inside uploads/ (copied there from sample-data/documents/).
-- The seeder corrects size_bytes after copying, in case Git changed the line endings.
INSERT INTO documents (id, user_id, pet_id, file_name, mime_type, size_bytes, stored_path, changed_at) VALUES
    ('00000000-5eed-4000-c000-000000000001', @emma,  '00000000-5eed-4000-a000-000000000001',
        'Luna vaccination record.pdf', 'application/pdf', 44251, 'sample/documents/Luna vaccination record.pdf', UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-c000-000000000002', @emma,  '00000000-5eed-4000-a000-000000000002',
        'Kiwi feeding schedule.csv',   'text/csv',        448,   'sample/documents/Kiwi feeding schedule.csv',   UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-c000-000000000003', @lucas, '00000000-5eed-4000-a000-000000000003',
        'Biscuit vet notes.txt',       'text/plain',      413,   'sample/documents/Biscuit vet notes.txt',       UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-c000-000000000004', @lucas, '00000000-5eed-4000-a000-000000000004',
        'Aquarium water log.csv',      'text/csv',        227,   'sample/documents/Aquarium water log.csv',      UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-c000-000000000005', @sofia, '00000000-5eed-4000-a000-000000000005',
        'Peanut care checklist.md',    'text/markdown',   390,   'sample/documents/Peanut care checklist.md',    UTC_TIMESTAMP(3)),
    ('00000000-5eed-4000-c000-000000000006', @sofia, NULL,
        'Pet insurance policy.txt',    'text/plain',      470,   'sample/documents/Pet insurance policy.txt',    UTC_TIMESTAMP(3));
