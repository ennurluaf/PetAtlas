// GET /api/snapshot           everything the user has now (the app's backup is made from this)
// GET /api/sync?since=<ISO>   every row changed after that time, deleted rows included

const express = require('express');
const pool = require('../db');
const { httpError } = require('../util');

const router = express.Router();

// A row saved at the exact moment of the previous sync could otherwise be missed.
// Asking for a few extra seconds costs nothing: getting a row twice is harmless.
const OVERLAP_MS = 5000;

const QUERIES = {
  pets: `
    SELECT id, name, owner, DATE_FORMAT(birthday, '%Y-%m-%d') AS birthday, gender,
           weight_kg AS weightKg, photo_file_name AS photoFileName,
           changed_at AS changedAt, deleted_at AS deletedAt
    FROM pets WHERE user_id = ?`,
  events: `
    SELECT e.id, e.title, DATE_FORMAT(e.start_at, '%Y-%m-%dT%H:%i:%s') AS start, e.location,
           c.name AS category, e.pet_id AS petId, e.notes,
           e.changed_at AS changedAt, e.deleted_at AS deletedAt
    FROM events e JOIN event_categories c ON c.id = e.category_id
    WHERE e.user_id = ?`,
  documents: `
    SELECT id, pet_id AS petId, file_name AS fileName, mime_type AS mimeType, size_bytes AS sizeBytes,
           changed_at AS changedAt, deleted_at AS deletedAt
    FROM documents WHERE user_id = ?`,
};

// The extra condition for each table (events has the alias "e")
const ACTIVE = { pets: 'deleted_at IS NULL', events: 'e.deleted_at IS NULL', documents: 'deleted_at IS NULL' };
const CHANGED = { pets: 'updated_at > ?', events: 'e.updated_at > ?', documents: 'updated_at > ?' };

/**
 * Runs the three queries inside one read-only transaction, so pets, events and documents
 * are all read at the same moment (a pet can't be half-saved between two queries).
 */
async function readAll(userId, condition, extraParams = []) {
  const connection = await pool.getConnection();
  try {
    await connection.query('START TRANSACTION READ ONLY');
    const [[{ now }]] = await connection.query('SELECT UTC_TIMESTAMP(3) AS now');

    const result = { serverTime: now };
    for (const table of Object.keys(QUERIES)) {
      const [rows] = await connection.execute(
        `${QUERIES[table]} AND ${condition[table]}`,
        [userId, ...extraParams]
      );
      result[table] = rows;
    }

    await connection.query('COMMIT');
    return result;
  } finally {
    connection.release();
  }
}

router.get('/snapshot', async (req, res) => {
  res.json(await readAll(req.userId, ACTIVE));
});

router.get('/sync', async (req, res) => {
  const since = new Date(req.query.since);
  if (!req.query.since || Number.isNaN(since.getTime())) {
    throw httpError(400, 'Add ?since=<ISO date and time>, for example ?since=2026-11-13T08:15:00Z');
  }
  res.json(await readAll(req.userId, CHANGED, [new Date(since.getTime() - OVERLAP_MS)]));
});

module.exports = router;
