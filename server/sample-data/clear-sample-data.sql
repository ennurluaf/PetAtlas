-- Removes the PetAtlas sample data: the 3 test users and everything they own.
-- Pets, events and documents go with them (ON DELETE CASCADE). Real users are never touched.
--
-- Easiest: the "Clear sample data" button on the server's page, or  npm run sample:clear
-- (those also delete the copied files in uploads/sample/ and the test users' uploads).
--
-- By hand:  mysql -u<user> -p petatlas_api < sample-data/clear-sample-data.sql

DELETE FROM users WHERE email IN ('emma@petatlas.test', 'lucas@petatlas.test', 'sofia@petatlas.test');
