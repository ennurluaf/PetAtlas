// GET /api/files/:id downloads a file:
//   - a document's id  -> that document's file
//   - a pet's id       -> that pet's photo
// The ids are GUIDs, so a document and a pet never share an id.

const express = require('express');
const pool = require('../db');
const { absolutePath } = require('../uploads');
const { httpError, requireGuid } = require('../util');

const router = express.Router();

router.get('/:id', async (req, res) => {
  const id = requireGuid(req.params.id);

  const [documents] = await pool.execute(
    'SELECT file_name AS name, stored_path AS path FROM documents WHERE id = ? AND user_id = ? AND deleted_at IS NULL',
    [id, req.userId]
  );
  let file = documents[0];

  if (!file) {
    const [pets] = await pool.execute(
      'SELECT photo_file_name AS name, photo_path AS path FROM pets WHERE id = ? AND user_id = ? AND deleted_at IS NULL',
      [id, req.userId]
    );
    file = pets[0];
  }

  if (!file || !file.path) throw httpError(404, 'File not found');

  // nosniff: browsers must not guess the type (stops an uploaded .html from running as a web page)
  res.set('X-Content-Type-Options', 'nosniff');
  res.download(absolutePath(file.path), file.name, (error) => {
    if (error && !res.headersSent) res.status(404).json({ error: 'File not found' });
  });
});

module.exports = router;
