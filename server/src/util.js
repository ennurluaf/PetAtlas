// Small helpers for checking what the app sends. Anything that comes from a request
// is "untrusted input": we check its type and length before it goes near the database.

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** An Error that the error handler in index.js turns into a response with this status code. */
function httpError(status, message) {
  const error = new Error(message);
  error.status = status;
  return error;
}

/** Checks that an id from the URL or body is a GUID like '3f2b8c1e-5d0a-4c4b-9a8e-0c1d2e3f4a5b'. */
function requireGuid(value, field = 'id') {
  if (typeof value !== 'string' || !GUID.test(value)) {
    throw httpError(400, `${field} must be a GUID`);
  }
  return value.toLowerCase();
}

/** Same as requireGuid, but empty/missing means null (e.g. "no pet"). */
function optionalGuid(value, field) {
  if (value === undefined || value === null || value === '') return null;
  return requireGuid(value, field);
}

/** A string with a maximum length. Missing becomes '' (or an error when required). */
function text(value, field, maxLength, { required = false } = {}) {
  if (value === undefined || value === null) value = '';
  if (typeof value !== 'string') throw httpError(400, `${field} must be text`);
  value = value.trim();
  if (required && value.length === 0) throw httpError(400, `${field} is required`);
  if (value.length > maxLength) throw httpError(400, `${field} is longer than ${maxLength} characters`);
  return value;
}

/** '2021-04-18' or '2021-04-18T00:00:00' -> '2021-04-18'. Missing -> null. */
function dateOnly(value, field) {
  if (value === undefined || value === null || value === '') return null;
  const match = typeof value === 'string' && value.match(/^(\d{4}-\d{2}-\d{2})/);
  if (!match || Number.isNaN(Date.parse(match[1]))) throw httpError(400, `${field} must be a date (YYYY-MM-DD)`);
  return match[1];
}

/**
 * A wall-clock time without a time zone, like '2026-11-14T09:30:00' (events.start_at).
 * Returned as '2026-11-14 09:30:00', the format MySQL expects.
 */
function localDateTime(value, field) {
  const match = typeof value === 'string' && value.match(/^(\d{4}-\d{2}-\d{2})[T ](\d{2}:\d{2})(:\d{2})?/);
  if (!match) throw httpError(400, `${field} must be a date and time (YYYY-MM-DDTHH:MM:SS)`);
  return `${match[1]} ${match[2]}${match[3] || ':00'}`;
}

/**
 * The time the user made a change on their phone (an ISO time like '2026-11-13T08:15:00.000Z').
 * A phone with its clock set in the future would always "win" conflicts, so times in the
 * future are limited to the server's current time.
 */
function changedAt(value) {
  const now = new Date();
  if (value === undefined || value === null || value === '') return now;
  const time = new Date(value);
  if (Number.isNaN(time.getTime())) throw httpError(400, 'changedAt must be an ISO date and time');
  return time > now ? now : time;
}

/** A number, or null when missing. */
function optionalNumber(value, field) {
  if (value === undefined || value === null || value === '') return null;
  const number = Number(value);
  if (!Number.isFinite(number)) throw httpError(400, `${field} must be a number`);
  return number;
}

module.exports = { httpError, requireGuid, optionalGuid, text, dateOnly, localDateTime, changedAt, optionalNumber };
