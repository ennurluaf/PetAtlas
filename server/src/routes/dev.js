// /api/dev/sample-data: the "Create sample data" and "Clear sample data" buttons on the server's page.
//
//   GET    /api/dev/sample-data   how much sample data there is, and the test logins
//   POST   /api/dev/sample-data   (re)create it
//   DELETE /api/dev/sample-data   remove it
//
// Two locks, because these change the database without logging in:
//   1. ENABLE_SAMPLE_DATA=true must be in .env (leave it out on a real server).
//   2. Only requests from the server computer itself are accepted (a browser on that PC).
// They only ever touch the three @petatlas.test accounts.

const express = require('express');
const { createSampleData, clearSampleData, status } = require('../sampleData');
const { httpError } = require('../util');

const router = express.Router();

const LOOPBACK = new Set(['127.0.0.1', '::1', '::ffff:127.0.0.1']);

router.use((req, res, next) => {
  if (process.env.ENABLE_SAMPLE_DATA !== 'true') return next(httpError(404, 'Not found'));
  if (!LOOPBACK.has(req.ip)) return next(httpError(403, 'Only allowed from the server computer itself'));
  next();
});

router.get('/sample-data', async (req, res) => res.json(await status()));
router.post('/sample-data', async (req, res) => res.json(await createSampleData()));
router.delete('/sample-data', async (req, res) => res.json(await clearSampleData()));

module.exports = router;
