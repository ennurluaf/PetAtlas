// Starts the PetAtlas API: npm start  (or npm run dev to restart on every code change)

require('dotenv').config();   // reads .env into process.env, before anything else uses it

const express = require('express');
const cors = require('cors');
const multer = require('multer');
const pool = require('./db');
const auth = require('./auth');

if (!process.env.JWT_SECRET || process.env.JWT_SECRET.length < 32) {
  console.error('JWT_SECRET is missing or shorter than 32 characters. Set it in .env (see .env.example).');
  process.exit(1);
}

const app = express();

app.set('trust proxy', 'loopback');   // in production nginx (on the same machine) forwards the requests
app.disable('x-powered-by');          // don't advertise which framework runs here
app.use(cors());                      // only matters for browsers; the phone app doesn't need it
app.use(express.json({ limit: '1mb' }));

// ---------- Routes that work without logging in ----------
// public/index.html: a page about the project, at http://<server>/
app.use(express.static(require('path').join(__dirname, '..', 'public')));
app.get('/api/health', (req, res) => res.json({ ok: true }));
app.use('/api', auth.router);         // POST /api/register, POST /api/login
app.use('/api/dev', require('./routes/dev'));   // sample data buttons (only with ENABLE_SAMPLE_DATA=true)

// ---------- Everything below needs "Authorization: Bearer <token>" ----------
app.use('/api', auth.requireAuth);
app.use('/api/pets', require('./routes/pets'));
app.use('/api/events', require('./routes/events'));
app.use('/api/documents', require('./routes/documents'));
app.use('/api/files', require('./routes/files'));
app.use('/api', require('./routes/sync'));   // GET /api/sync, GET /api/snapshot

// ---------- Unknown URL ----------
app.use((req, res) => res.status(404).json({ error: 'Not found' }));

// ---------- Errors ----------
// Express 5 sends errors thrown in async route handlers here automatically.
// The app always gets JSON like { "error": "..." }. Details of server errors are only
// written to the log, because they can reveal how the server works.
app.use((error, req, res, next) => {
  let status = error.status || error.statusCode || 500;
  let message = error.message;

  if (error instanceof multer.MulterError) {
    status = error.code === 'LIMIT_FILE_SIZE' ? 413 : 400;
    message = error.code === 'LIMIT_FILE_SIZE' ? 'The file is too big (max 25 MB)' : error.message;
  }

  if (status >= 500) {
    console.error(`${req.method} ${req.originalUrl}:`, error);
    message = 'Something went wrong on the server';
  }
  res.status(status).json({ error: message });
});

// ---------- Start ----------
const port = Number(process.env.PORT || 3080);
const host = process.env.HOST || '127.0.0.1';

pool.query('SELECT 1')
  .then(() => {
    // Express 5 calls this both when listening works and when it fails (then with the error)
    app.listen(port, host, (error) => {
      if (error) {
        console.error(`Can't listen on ${host}:${port} (${error.code}). Is another program using that port?`);
        process.exit(1);
      }
      // 0.0.0.0 means "every network card of this computer"; it's not an address you can open.
      // So print the addresses that do work.
      const addresses = host === '0.0.0.0'
        ? ['127.0.0.1', ...Object.values(require('os').networkInterfaces()).flat()
            .filter((a) => a && a.family === 'IPv4' && !a.internal).map((a) => a.address)]
        : [host];
      console.log('PetAtlas API running. Open it at:');
      for (const address of addresses) console.log(`  http://${address}:${port}/`);
    });
  })
  .catch((error) => {
    console.error(`Can't connect to MySQL (${error.code || error.message}). Check DB_* in .env and that MySQL is running.`);
    process.exit(1);
  });
