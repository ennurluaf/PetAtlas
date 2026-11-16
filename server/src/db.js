// The MySQL connection pool. A pool keeps a few connections open and lends one out
// for each query, which is much faster than connecting again for every request.

const mysql = require('mysql2/promise');

const pool = mysql.createPool({
  host: process.env.DB_HOST || '127.0.0.1',
  port: Number(process.env.DB_PORT || 3306),
  user: process.env.DB_USER,
  password: process.env.DB_PASSWORD,
  database: process.env.DB_NAME || 'petatlas_api',
  connectionLimit: 10,
  charset: 'utf8mb4',
  timezone: 'Z',          // JavaScript Dates are sent to and read from MySQL as UTC
  decimalNumbers: true,   // DECIMAL columns (weight_kg) come back as numbers, not strings
});

// Every new connection uses UTC too, so CURRENT_TIMESTAMP (updated_at) and the
// times we pass in from JavaScript are on the same clock.
pool.on('connection', (connection) => {
  connection.query("SET time_zone = '+00:00'");
});

module.exports = pool;
