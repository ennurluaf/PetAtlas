// Accounts and login tokens.
//
// How it works:
// 1. POST /api/register or /api/login checks the email + password and returns a JWT ("token").
// 2. The app stores the token and sends it with every other request:
//        Authorization: Bearer eyJhbGciOi...
// 3. requireAuth (below) checks the token's signature. Only this server knows JWT_SECRET,
//    so nobody can make or change a token. Inside the token is the user's id ("sub"),
//    which becomes req.userId. Every query then filters on that id.

const express = require('express');
const bcrypt = require('bcrypt');
const jwt = require('jsonwebtoken');
const pool = require('./db');
const { httpError, text } = require('./util');

const TOKEN_LIFETIME = '30d';
const BCRYPT_ROUNDS = 12;          // higher = slower to guess passwords, also slower to log in
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const router = express.Router();

function makeToken(user) {
  return jwt.sign({ sub: String(user.id) }, process.env.JWT_SECRET, {
    algorithm: 'HS256',
    expiresIn: TOKEN_LIFETIME,
  });
}

function loginResponse(user) {
  return {
    token: makeToken(user),
    user: { id: user.id, email: user.email, name: user.name },
  };
}

function readCredentials(body = {}) {
  const email = text(body.email, 'email', 255, { required: true }).toLowerCase();
  if (!EMAIL.test(email)) throw httpError(400, 'Enter a valid email address');

  if (typeof body.password !== 'string' || body.password.length < 8 || body.password.length > 72) {
    // bcrypt only uses the first 72 bytes, so longer passwords are refused instead of silently cut off
    throw httpError(400, 'The password must be 8 to 72 characters');
  }
  return { email, password: body.password };
}

// ---------- POST /api/register  { email, password, name } ----------
router.post('/register', async (req, res) => {
  const { email, password } = readCredentials(req.body);
  const name = text(req.body.name, 'name', 100);

  const passwordHash = await bcrypt.hash(password, BCRYPT_ROUNDS);
  try {
    const [result] = await pool.execute(
      'INSERT INTO users (email, password_hash, name) VALUES (?, ?, ?)',
      [email, passwordHash, name]
    );
    res.status(201).json(loginResponse({ id: result.insertId, email, name }));
  } catch (error) {
    if (error.code === 'ER_DUP_ENTRY') throw httpError(409, 'There is already an account with this email');
    throw error;
  }
});

// ---------- POST /api/login  { email, password } ----------
router.post('/login', async (req, res) => {
  const { email, password } = readCredentials(req.body);

  const [rows] = await pool.execute(
    'SELECT id, email, name, password_hash FROM users WHERE email = ?',
    [email]
  );
  const user = rows[0];

  // bcrypt.compare hashes the typed password the same way and compares the results.
  // The same message for "no such email" and "wrong password" doesn't reveal which emails exist.
  if (!user || !(await bcrypt.compare(password, user.password_hash))) {
    throw httpError(401, 'Wrong email or password');
  }
  res.json(loginResponse(user));
});

// ---------- Middleware for all other /api routes ----------
async function requireAuth(req, res, next) {
  const header = req.get('Authorization') || '';
  const [scheme, token] = header.split(' ');
  if (scheme !== 'Bearer' || !token) {
    return next(httpError(401, 'Log in first'));
  }

  try {
    const payload = jwt.verify(token, process.env.JWT_SECRET, { algorithms: ['HS256'] });
    req.userId = Number(payload.sub);
    if (!Number.isInteger(req.userId)) throw new Error('bad subject');
  } catch {
    return next(httpError(401, 'Your login has expired. Log in again.'));
  }

  // A valid token for an account that was deleted (e.g. "Clear sample data") must not work:
  // without this check, saving would fail on the foreign key and look like a server error.
  const [rows] = await pool.execute('SELECT 1 FROM users WHERE id = ?', [req.userId]);
  if (rows.length === 0) return next(httpError(401, 'This account no longer exists. Log in again.'));
  next();
}

module.exports = { router, requireAuth };
