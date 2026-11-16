// File uploads (documents and pet photos) with multer.
//
// Files are saved as  uploads/<userId>/<random id>  on the server's disk.
// The random name is chosen by the server, never taken from the upload, so a file name
// like "../../etc/passwd" can't write anywhere else. MySQL only stores that relative path
// ("7/9b1e...") plus the real file name and size.

const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const multer = require('multer');

const UPLOAD_DIR = path.resolve(__dirname, '..', process.env.UPLOAD_DIR || 'uploads');
const MAX_FILE_BYTES = 25 * 1024 * 1024;   // 25 MB

const storage = multer.diskStorage({
  destination(req, file, callback) {
    const folder = path.join(UPLOAD_DIR, String(req.userId));   // req.userId comes from requireAuth
    fs.mkdir(folder, { recursive: true }, (error) => callback(error, folder));
  },
  filename(req, file, callback) {
    callback(null, crypto.randomUUID());
  },
});

const upload = multer({
  storage,
  limits: { fileSize: MAX_FILE_BYTES, files: 1, fields: 10 },
});

/** The path to store in MySQL for an uploaded file, e.g. '7/9b1e2c...'. */
function storedPath(file) {
  return path.relative(UPLOAD_DIR, file.path).split(path.sep).join('/');
}

/** The full path on disk for a path stored in MySQL. Refuses anything outside uploads/. */
function absolutePath(stored) {
  const full = path.resolve(UPLOAD_DIR, stored);
  if (!full.startsWith(UPLOAD_DIR + path.sep)) throw new Error(`Bad stored path: ${stored}`);
  return full;
}

/** Deletes a stored file. A file that is already gone is fine. */
async function removeStored(stored) {
  if (!stored) return;
  try {
    await fs.promises.unlink(absolutePath(stored));
  } catch (error) {
    if (error.code !== 'ENOENT') console.warn(`Could not delete ${stored}: ${error.message}`);
  }
}

/** Throws away a file multer just saved, when the request fails or loses a conflict. */
async function discardUpload(file) {
  if (file) await removeStored(storedPath(file));
}

/** The MIME type the phone sent, if it looks like one ('application/pdf'); otherwise a safe default. */
function mimeType(file) {
  const type = file && file.mimetype;
  return typeof type === 'string' && /^[\w.+-]+\/[\w.+-]+$/.test(type) && type.length <= 100
    ? type
    : 'application/octet-stream';
}

module.exports = { upload, storedPath, absolutePath, removeStored, discardUpload, mimeType, UPLOAD_DIR };
