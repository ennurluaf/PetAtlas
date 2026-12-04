// Creates and clears the sample data (3 test users with pets, events and documents).
//
// The SQL is in sample-data/*.sql. SQL alone can't put files on the disk, so this file also:
//   - copies the pet photos from uploads/pets/ to uploads/sample/photos/
//   - copies the documents from sample-data/documents/ to uploads/sample/documents/
// Copies, because the server deletes a pet's photo file when the pet (or photo) is deleted
// in the app; the originals must survive that so the sample data can be made again.
//
// Used by the buttons on the server's page (routes/dev.js) and by "npm run sample:create/clear".

const fs = require('fs/promises');
const path = require('path');
const pool = require('./db');
const { UPLOAD_DIR } = require('./uploads');

const SAMPLE_FOLDER = path.resolve(__dirname, '..', 'sample-data');
const SAMPLE_UPLOADS = path.join(UPLOAD_DIR, 'sample');

// The same accounts as in sample-data.sql and TEST-USERS.md
const TEST_USERS = [
  { email: 'emma@petatlas.test', password: 'Emma-Test-2026', name: 'Emma Janssen', pets: 'Luna (cat), Kiwi (cockatiel)' },
  { email: 'lucas@petatlas.test', password: 'Lucas-Test-2026', name: 'Lucas Weber', pets: 'Biscuit (dog), Blue (betta fish)' },
  { email: 'sofia@petatlas.test', password: 'Sofia-Test-2026', name: 'Sofia Costa', pets: 'Peanut (guinea pig)' },
];
const TEST_EMAILS = TEST_USERS.map((u) => u.email);

// Photo in uploads/pets/  ->  name in uploads/sample/photos/ (as used in sample-data.sql)
const PHOTOS = [
  ['OIP.jpg', 'luna.jpg'],          // Maine Coon cat
  ['OIP (1).jpg', 'kiwi.jpg'],      // cockatiel
  ['OIP (1).webp', 'biscuit.webp'], // small dog
  ['OIP (2).jpg', 'blue.jpg'],      // betta fish
  ['OIP.webp', 'peanut.webp'],      // guinea pig
];

let busy = false;   // two clicks at the same time would get in each other's way

async function createSampleData() {
  return once(async () => {
    await clear();
    await copyFiles();
    await pool.runSqlFile(await fs.readFile(path.join(SAMPLE_FOLDER, 'sample-data.sql'), 'utf8'));
    await fixDocumentSizes();
    return status();
  });
}

async function clearSampleData() {
  return once(async () => {
    const removed = await clear();
    return { ...(await status()), removedUsers: removed };
  });
}

/** How much sample data there is now, plus the logins (shown on the server's page). */
async function status() {
  const [[counts]] = await pool.query(
    `SELECT (SELECT COUNT(*) FROM users WHERE email IN (?)) AS users,
            (SELECT COUNT(*) FROM pets p JOIN users u ON u.id = p.user_id WHERE u.email IN (?) AND p.deleted_at IS NULL) AS pets,
            (SELECT COUNT(*) FROM events e JOIN users u ON u.id = e.user_id WHERE u.email IN (?) AND e.deleted_at IS NULL) AS events,
            (SELECT COUNT(*) FROM documents d JOIN users u ON u.id = d.user_id WHERE u.email IN (?) AND d.deleted_at IS NULL) AS documents`,
    [TEST_EMAILS, TEST_EMAILS, TEST_EMAILS, TEST_EMAILS]
  );
  return { ...counts, logins: TEST_USERS };
}

// ---------- Helpers ----------

async function once(work) {
  if (busy) {
    const error = new Error('Busy with the sample data, try again in a moment');
    error.status = 409;
    throw error;
  }
  busy = true;
  try {
    return await work();
  } finally {
    busy = false;
  }
}

/** Deletes the test users (their rows go with them) and their files. Returns how many users. */
async function clear() {
  const [users] = await pool.query('SELECT id FROM users WHERE email IN (?)', [TEST_EMAILS]);
  await pool.runSqlFile(await fs.readFile(path.join(SAMPLE_FOLDER, 'clear-sample-data.sql'), 'utf8'));

  // Files the test users uploaded from the app, and the copied sample files
  for (const { id } of users) {
    await fs.rm(path.join(UPLOAD_DIR, String(id)), { recursive: true, force: true });
  }
  await fs.rm(SAMPLE_UPLOADS, { recursive: true, force: true });
  return users.length;
}

async function copyFiles() {
  await fs.mkdir(path.join(SAMPLE_UPLOADS, 'photos'), { recursive: true });
  for (const [source, target] of PHOTOS) {
    await fs.copyFile(path.join(UPLOAD_DIR, 'pets', source), path.join(SAMPLE_UPLOADS, 'photos', target));
  }

  await fs.mkdir(path.join(SAMPLE_UPLOADS, 'documents'), { recursive: true });
  for (const name of await fs.readdir(path.join(SAMPLE_FOLDER, 'documents'))) {
    await fs.copyFile(path.join(SAMPLE_FOLDER, 'documents', name), path.join(SAMPLE_UPLOADS, 'documents', name));
  }
}

/** The app compares sizes to see whether a file changed, so they must match the real files. */
async function fixDocumentSizes() {
  const [documents] = await pool.query(
    `SELECT d.id, d.stored_path FROM documents d JOIN users u ON u.id = d.user_id WHERE u.email IN (?)`,
    [TEST_EMAILS]
  );
  for (const document of documents) {
    const { size } = await fs.stat(path.join(UPLOAD_DIR, document.stored_path));
    await pool.execute('UPDATE documents SET size_bytes = ? WHERE id = ?', [size, document.id]);
  }
}

module.exports = { createSampleData, clearSampleData, status };
