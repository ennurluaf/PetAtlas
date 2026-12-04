// The sample data from the command line (no ENABLE_SAMPLE_DATA needed: you're on the server):
//   npm run sample:create
//   npm run sample:clear

require('dotenv').config({ quiet: true });

const pool = require('../src/db');
const { createSampleData, clearSampleData } = require('../src/sampleData');

const action = process.argv[2];

(async () => {
  if (action === 'create') {
    const result = await createSampleData();
    console.log(`Sample data created: ${result.users} users, ${result.pets} pets, ${result.events} events, ${result.documents} documents.`);
    console.log('Logins:');
    for (const login of result.logins) console.log(`  ${login.email}  /  ${login.password}`);
  } else if (action === 'clear') {
    const result = await clearSampleData();
    console.log(`Sample data cleared (${result.removedUsers} test users removed).`);
  } else {
    console.log('Usage: node scripts/sample-data.js create|clear');
    process.exitCode = 1;
  }
})()
  .catch((error) => {
    console.error('Failed:', error.message);
    process.exitCode = 1;
  })
  .finally(() => pool.end());
