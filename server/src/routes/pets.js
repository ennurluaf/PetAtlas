// /api/pets: list, create/update, delete, and the pet's photo.
// Every query has "user_id = ?" with req.userId, so a user can only ever touch their own pets.

const express = require('express');
const pool = require('../db');
const { upload, storedPath, removeStored, discardUpload } = require('../uploads');
const { httpError, requireGuid, text, dateOnly, changedAt, optionalNumber } = require('../util');

const router = express.Router();
const GENDERS = ['Male', 'Female', 'Unknown'];

// The columns the app gets. "AS weightKg" renames them to camelCase,
// so a row can be sent as JSON exactly as MySQL returns it.
const SELECT_PET = `
  SELECT id, name, owner, DATE_FORMAT(birthday, '%Y-%m-%d') AS birthday, gender,
         weight_kg AS weightKg, photo_file_name AS photoFileName,
         changed_at AS changedAt, deleted_at AS deletedAt
  FROM pets`;

async function findPet(userId, id) {
  const [rows] = await pool.execute(`${SELECT_PET} WHERE id = ? AND user_id = ?`, [id, userId]);
  return rows[0] || null;
}

/** Checks the JSON body. The photo is not part of it: it has its own endpoint below. */
function readPet(body = {}) {
  const weightKg = optionalNumber(body.weightKg, 'weightKg');
  if (weightKg !== null && (weightKg <= 0 || weightKg >= 100000)) {
    throw httpError(400, 'weightKg must be more than 0');   // the CHECK constraint would refuse it anyway
  }
  return {
    name: text(body.name, 'name', 100, { required: true }),
    owner: text(body.owner, 'owner', 100),
    birthday: dateOnly(body.birthday, 'birthday'),
    gender: GENDERS.includes(body.gender) ? body.gender : 'Unknown',
    weightKg,
    changedAt: changedAt(body.changedAt),
  };
}

/**
 * Creates the pet, or updates it if the id already exists ("upsert").
 * POST and PUT both use this, so the app can safely send the same change twice
 * (for example after a timeout where it never saw the answer). That's called "idempotent".
 * Returns the server's current version of the pet, which the app then keeps.
 */
async function savePet(userId, id, body) {
  const pet = readPet(body);
  const values = [pet.name, pet.owner, pet.birthday, pet.gender, pet.weightKg, pet.changedAt];

  const [rows] = await pool.execute('SELECT user_id FROM pets WHERE id = ?', [id]);
  const existing = rows[0];

  if (!existing) {
    await pool.execute(
      `INSERT INTO pets (name, owner, birthday, gender, weight_kg, changed_at, id, user_id)
       VALUES (?, ?, ?, ?, ?, ?, ?, ?)`,
      [...values, id, userId]
    );
  } else if (existing.user_id !== userId) {
    throw httpError(404, 'Pet not found');   // someone else's id: behave as if it doesn't exist
  } else {
    // Last write wins: "changed_at <= ?" only overwrites the row when this change is at least as new
    // as the one already stored. If the server's copy is newer, nothing happens and the app gets
    // the newer copy back. An edit made after a delete brings the pet back (deleted_at = NULL).
    await pool.execute(
      `UPDATE pets
       SET name = ?, owner = ?, birthday = ?, gender = ?, weight_kg = ?, changed_at = ?, deleted_at = NULL
       WHERE id = ? AND user_id = ? AND changed_at <= ?`,
      [...values, id, userId, pet.changedAt]
    );
  }
  return findPet(userId, id);
}

// ---------- GET /api/pets ----------
router.get('/', async (req, res) => {
  const [rows] = await pool.execute(
    `${SELECT_PET} WHERE user_id = ? AND deleted_at IS NULL ORDER BY name`,
    [req.userId]
  );
  res.json(rows);
});

// ---------- POST /api/pets  (the id is in the body, made by the app) ----------
router.post('/', async (req, res) => {
  res.json(await savePet(req.userId, requireGuid(req.body?.id), req.body));
});

// ---------- PUT /api/pets/:id ----------
router.put('/:id', async (req, res) => {
  res.json(await savePet(req.userId, requireGuid(req.params.id), req.body));
});

// ---------- DELETE /api/pets/:id?changedAt=2026-11-13T08:15:00.000Z ----------
// A soft delete: the row stays, with deleted_at filled in, so other devices hear about it.
router.delete('/:id', async (req, res) => {
  const id = requireGuid(req.params.id);
  const at = changedAt(req.query.changedAt);

  // A transaction: either all three updates happen, or none do.
  const connection = await pool.getConnection();
  let oldPhoto = null;
  try {
    await connection.beginTransaction();

    const [rows] = await connection.execute(
      'SELECT photo_path FROM pets WHERE id = ? AND user_id = ? AND deleted_at IS NULL AND changed_at <= ? FOR UPDATE',
      [id, req.userId, at]
    );

    if (rows.length > 0) {
      oldPhoto = rows[0].photo_path;
      await connection.execute(
        `UPDATE pets SET deleted_at = ?, changed_at = ?, photo_path = NULL, photo_file_name = NULL
         WHERE id = ? AND user_id = ?`,
        [new Date(), at, id, req.userId]
      );
      // ON DELETE SET NULL only works for real deletes, so do the same by hand.
      // This also changes the events' updated_at, so other devices get the change through /api/sync.
      await connection.execute('UPDATE events SET pet_id = NULL WHERE pet_id = ? AND user_id = ?', [id, req.userId]);
      await connection.execute('UPDATE documents SET pet_id = NULL WHERE pet_id = ? AND user_id = ?', [id, req.userId]);
    }

    await connection.commit();
  } catch (error) {
    await connection.rollback();
    throw error;
  } finally {
    connection.release();
  }

  await removeStored(oldPhoto);
  res.status(204).end();   // also 204 when it was already deleted: the result is the same
});

// ---------- PUT /api/pets/:id/photo  (multipart: a file field named "photo", optional "fileName") ----------
router.put('/:id/photo', upload.single('photo'), async (req, res) => {
  if (!req.file) throw httpError(400, 'Send the photo as a file field named "photo"');

  try {
    const id = requireGuid(req.params.id);
    const fileName = text(req.body.fileName || req.file.originalname, 'fileName', 100, { required: true });

    const [rows] = await pool.execute(
      'SELECT photo_path FROM pets WHERE id = ? AND user_id = ? AND deleted_at IS NULL',
      [id, req.userId]
    );
    if (rows.length === 0) throw httpError(404, 'Pet not found');

    await pool.execute(
      'UPDATE pets SET photo_path = ?, photo_file_name = ? WHERE id = ? AND user_id = ?',
      [storedPath(req.file), fileName, id, req.userId]
    );
    await removeStored(rows[0].photo_path);   // the old photo isn't needed any more
    res.json(await findPet(req.userId, id));
  } catch (error) {
    await discardUpload(req.file);
    throw error;
  }
});

// ---------- DELETE /api/pets/:id/photo ----------
router.delete('/:id/photo', async (req, res) => {
  const id = requireGuid(req.params.id);
  const [rows] = await pool.execute('SELECT photo_path FROM pets WHERE id = ? AND user_id = ?', [id, req.userId]);
  if (rows.length > 0) {
    await pool.execute(
      'UPDATE pets SET photo_path = NULL, photo_file_name = NULL WHERE id = ? AND user_id = ?',
      [id, req.userId]
    );
    await removeStored(rows[0].photo_path);
  }
  res.status(204).end();
});

module.exports = router;
