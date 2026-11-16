// /api/documents: metadata in MySQL, the file itself in uploads/ (see ../uploads.js).
// Uploads are multipart/form-data: a file field named "file" plus text fields
// id, fileName, petId and changedAt.

const express = require('express');
const pool = require('../db');
const { upload, storedPath, removeStored, discardUpload, mimeType } = require('../uploads');
const { httpError, requireGuid, optionalGuid, text, changedAt } = require('../util');

const router = express.Router();

const SELECT_DOCUMENT = `
  SELECT id, pet_id AS petId, file_name AS fileName, mime_type AS mimeType, size_bytes AS sizeBytes,
         changed_at AS changedAt, deleted_at AS deletedAt
  FROM documents`;

const PET_OF_USER = '(SELECT p.id FROM pets p WHERE p.id = ? AND p.user_id = ? AND p.deleted_at IS NULL)';

async function findDocument(userId, id) {
  const [rows] = await pool.execute(`${SELECT_DOCUMENT} WHERE id = ? AND user_id = ?`, [id, userId]);
  return rows[0] || null;
}

/** Removes characters that aren't allowed in file names on phones and PCs. */
function cleanFileName(name) {
  const cleaned = name.replace(/[\\/:*?"<>|\x00-\x1f]/g, '_').replace(/^[.\s]+|[.\s]+$/g, '');
  return cleaned.length > 0 ? cleaned : 'Untitled';
}

/** 'Notes.txt', 2 -> 'Notes (2).txt' */
function numberedName(fileName, number) {
  const dot = fileName.lastIndexOf('.');
  return dot > 0
    ? `${fileName.slice(0, dot)} (${number})${fileName.slice(dot)}`
    : `${fileName} (${number})`;
}

function isNameTaken(error) {
  return error.code === 'ER_DUP_ENTRY' && String(error.sqlMessage).includes('uq_documents_user_name');
}

/** Upsert, like savePet. The file is optional when updating (e.g. only moving it to another pet). */
async function saveDocument(userId, id, body = {}, file) {
  try {
    const doc = {
      fileName: cleanFileName(text(body.fileName || file?.originalname, 'fileName', 200, { required: true })),
      petId: optionalGuid(body.petId, 'petId'),
      changedAt: changedAt(body.changedAt),
    };

    const [rows] = await pool.execute('SELECT user_id, changed_at, stored_path FROM documents WHERE id = ?', [id]);
    const existing = rows[0];

    if (existing && existing.user_id !== userId) throw httpError(404, 'Document not found');
    if (!existing && !file) throw httpError(400, 'Send the file as a field named "file"');

    if (existing && existing.changed_at > doc.changedAt) {
      // Last write wins: the server's copy is newer. Throw this upload away, return the newer copy.
      await discardUpload(file);
      return findDocument(userId, id);
    }

    const newPath = file ? storedPath(file) : null;
    const size = file ? file.size : null;
    const mime = file ? mimeType(file) : null;

    // Two devices can each create a "Notes.txt" while offline. Instead of failing,
    // the second one becomes "Notes (2).txt", like when copying a file on a PC.
    for (let attempt = 1; ; attempt++) {
      const fileName = attempt === 1 ? doc.fileName : numberedName(doc.fileName, attempt);
      try {
        if (existing) {
          // COALESCE(?, column) keeps the old value when no new file was sent (the ? is NULL)
          await pool.execute(
            `UPDATE documents
             SET file_name = ?, pet_id = ${PET_OF_USER}, changed_at = ?, deleted_at = NULL,
                 stored_path = COALESCE(?, stored_path), size_bytes = COALESCE(?, size_bytes),
                 mime_type = COALESCE(?, mime_type)
             WHERE id = ? AND user_id = ?`,
            [fileName, doc.petId, userId, doc.changedAt, newPath, size, mime, id, userId]
          );
        } else {
          await pool.execute(
            `INSERT INTO documents (id, user_id, pet_id, file_name, mime_type, size_bytes, stored_path, changed_at)
             VALUES (?, ?, ${PET_OF_USER}, ?, ?, ?, ?, ?)`,
            [id, userId, doc.petId, userId, fileName, mime, size, newPath, doc.changedAt]
          );
        }
        break;
      } catch (error) {
        if (isNameTaken(error) && attempt < 100) continue;
        throw error;
      }
    }

    if (newPath && existing?.stored_path && existing.stored_path !== newPath) {
      await removeStored(existing.stored_path);   // the replaced version of the file
    }
    return findDocument(userId, id);
  } catch (error) {
    await discardUpload(file);
    throw error;
  }
}

// ---------- GET /api/documents ----------
router.get('/', async (req, res) => {
  const [rows] = await pool.execute(
    `${SELECT_DOCUMENT} WHERE user_id = ? AND deleted_at IS NULL ORDER BY file_name`,
    [req.userId]
  );
  res.json(rows);
});

// ---------- POST /api/documents  (multipart; the id is a form field) ----------
router.post('/', upload.single('file'), async (req, res) => {
  let id;
  try {
    id = requireGuid(req.body?.id);
  } catch (error) {
    await discardUpload(req.file);
    throw error;
  }
  res.json(await saveDocument(req.userId, id, req.body, req.file));
});

// ---------- PUT /api/documents/:id  (multipart; the file is optional) ----------
router.put('/:id', upload.single('file'), async (req, res) => {
  let id;
  try {
    id = requireGuid(req.params.id);
  } catch (error) {
    await discardUpload(req.file);
    throw error;
  }
  res.json(await saveDocument(req.userId, id, req.body, req.file));
});

// ---------- DELETE /api/documents/:id?changedAt=... ----------
router.delete('/:id', async (req, res) => {
  const id = requireGuid(req.params.id);
  const at = changedAt(req.query.changedAt);

  const [rows] = await pool.execute(
    'SELECT stored_path FROM documents WHERE id = ? AND user_id = ? AND deleted_at IS NULL AND changed_at <= ?',
    [id, req.userId, at]
  );
  if (rows.length > 0) {
    await pool.execute(
      'UPDATE documents SET deleted_at = ?, changed_at = ?, stored_path = NULL WHERE id = ? AND user_id = ?',
      [new Date(), at, id, req.userId]
    );
    await removeStored(rows[0].stored_path);
  }
  res.status(204).end();
});

module.exports = router;
