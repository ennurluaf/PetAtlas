// The MySQL connection pool. A pool keeps a few connections open and lends one out
// for each query, which is much faster than connecting again for every request.

const mysql = require('mysql2/promise');

const options = {
  host: process.env.DB_HOST || '127.0.0.1',
  port: Number(process.env.DB_PORT || 3306),
  user: process.env.DB_USER,
  password: process.env.DB_PASSWORD,
  database: process.env.DB_NAME || 'petatlas_api',
  charset: 'utf8mb4',
  timezone: 'Z',          // JavaScript Dates are sent to and read from MySQL as UTC
  decimalNumbers: true,   // DECIMAL columns (weight_kg) come back as numbers, not strings
};

const pool = mysql.createPool({ ...options, connectionLimit: 10 });

// Every new connection uses UTC too, so CURRENT_TIMESTAMP (updated_at) and the
// times we pass in from JavaScript are on the same clock.
pool.on('connection', (connection) => {
  connection.query("SET time_zone = '+00:00'");
});

/**
 * Runs a whole .sql file (several statements) on its own connection.
 * Only for our own trusted files (the sample data): multipleStatements is switched off
 * for the normal pool on purpose, because it makes SQL injection much more dangerous.
 */
async function runSqlFile(sqlText) {
  const connection = await mysql.createConnection({ ...options, multipleStatements: true });
  try {
    await connection.query(sqlText);
  } finally {
    await connection.end();
  }
}

module.exports = pool;
module.exports.runSqlFile = runSqlFile;
