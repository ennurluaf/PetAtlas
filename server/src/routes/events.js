// /api/events: works exactly like pets.js (upsert + last write wins + soft delete).

const express = require('express');
const pool = require('../db');
const { httpError, requireGuid, optionalGuid, text, localDateTime, changedAt } = require('../util');

const router = express.Router();

// start_at is a wall-clock time ("09:30 on 14 Nov"), sent without a time zone on purpose:
// an appointment at 09:30 stays at 09:30, whatever time zone the phone is in.
const SELECT_EVENT = `
  SELECT e.id, e.title, DATE_FORMAT(e.start_at, '%Y-%m-%dT%H:%i:%s') AS start, e.location,
         c.name AS category, e.pet_id AS petId, e.notes,
         e.changed_at AS changedAt, e.deleted_at AS deletedAt
  FROM events e
  JOIN event_categories c ON c.id = e.category_id`;

// Small pieces of SQL used inside INSERT and UPDATE:
// - the pet only counts if it belongs to this user and isn't deleted, otherwise "no pet" (NULL);
// - an unknown category name becomes 'Other'.
const PET_OF_USER = '(SELECT p.id FROM pets p WHERE p.id = ? AND p.user_id = ? AND p.deleted_at IS NULL)';
const CATEGORY_ID = `COALESCE((SELECT c.id FROM event_categories c WHERE c.name = ?),
                              (SELECT c.id FROM event_categories c WHERE c.name = 'Other'))`;

async function findEvent(userId, id) {
  const [rows] = await pool.execute(`${SELECT_EVENT} WHERE e.id = ? AND e.user_id = ?`, [id, userId]);
  return rows[0] || null;
}

function readEvent(body = {}) {
  return {
    title: text(body.title, 'title', 200, { required: true }),
    start: localDateTime(body.start, 'start'),
    location: text(body.location, 'location', 200),
    category: text(body.category, 'category', 20),
    petId: optionalGuid(body.petId, 'petId'),
    notes: text(body.notes, 'notes', 10000),
    changedAt: changedAt(body.changedAt),
  };
}

async function saveEvent(userId, id, body) {
  const e = readEvent(body);
  const [rows] = await pool.execute('SELECT user_id FROM events WHERE id = ?', [id]);
  const existing = rows[0];

  if (!existing) {
    await pool.execute(
      `INSERT INTO events (id, user_id, title, start_at, location, category_id, pet_id, notes, changed_at)
       VALUES (?, ?, ?, ?, ?, ${CATEGORY_ID}, ${PET_OF_USER}, ?, ?)`,
      [id, userId, e.title, e.start, e.location, e.category, e.petId, userId, e.notes, e.changedAt]
    );
  } else if (existing.user_id !== userId) {
    throw httpError(404, 'Event not found');
  } else {
    await pool.execute(
      `UPDATE events
       SET title = ?, start_at = ?, location = ?, category_id = ${CATEGORY_ID}, pet_id = ${PET_OF_USER},
           notes = ?, changed_at = ?, deleted_at = NULL
       WHERE id = ? AND user_id = ? AND changed_at <= ?`,
      [e.title, e.start, e.location, e.category, e.petId, userId, e.notes, e.changedAt, id, userId, e.changedAt]
    );
  }
  return findEvent(userId, id);
}

// ---------- GET /api/events ----------
router.get('/', async (req, res) => {
  const [rows] = await pool.execute(
    `${SELECT_EVENT} WHERE e.user_id = ? AND e.deleted_at IS NULL ORDER BY e.start_at`,
    [req.userId]
  );
  res.json(rows);
});

// ---------- POST /api/events ----------
router.post('/', async (req, res) => {
  res.json(await saveEvent(req.userId, requireGuid(req.body?.id), req.body));
});

// ---------- PUT /api/events/:id ----------
router.put('/:id', async (req, res) => {
  res.json(await saveEvent(req.userId, requireGuid(req.params.id), req.body));
});

// ---------- DELETE /api/events/:id?changedAt=... ----------
router.delete('/:id', async (req, res) => {
  const at = changedAt(req.query.changedAt);
  await pool.execute(
    `UPDATE events SET deleted_at = ?, changed_at = ?
     WHERE id = ? AND user_id = ? AND deleted_at IS NULL AND changed_at <= ?`,
    [new Date(), at, requireGuid(req.params.id), req.userId, at]
  );
  res.status(204).end();
});

module.exports = router;
