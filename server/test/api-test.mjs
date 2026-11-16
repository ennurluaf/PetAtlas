// End-to-end test of the PetAtlas API. Start the server, then: node test/api-test.mjs http://127.0.0.1:3080
import { randomUUID } from 'node:crypto';

const BASE = process.argv[2] || 'http://127.0.0.1:3000';
let failures = 0;
const check = (name, ok, extra = '') => {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${ok ? '' : '  ' + extra}`);
  if (!ok) failures++;
};

async function call(method, path, { token, json, form, raw } = {}) {
  const headers = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  let body;
  if (json !== undefined) { headers['Content-Type'] = 'application/json'; body = JSON.stringify(json); }
  if (form) body = form;
  if (raw !== undefined) { headers['Content-Type'] = 'application/json'; body = raw; }
  const res = await fetch(BASE + path, { method, headers, body });
  const type = res.headers.get('content-type') || '';
  const data = type.includes('json') ? await res.json() : await res.text();
  return { status: res.status, data };
}

const iso = (msAgo = 0) => new Date(Date.now() - msAgo).toISOString();
const emailA = `a-${randomUUID()}@test.local`, emailB = `b-${randomUUID()}@test.local`;

check('health', (await call('GET', '/api/health')).data.ok === true);

const regA = await call('POST', '/api/register', { json: { email: emailA, password: 'password-a1', name: 'Alice' } });
check('register A', regA.status === 201 && regA.data.token, JSON.stringify(regA));
const regB = await call('POST', '/api/register', { json: { email: emailB, password: 'password-b1', name: 'Bob' } });
const A = regA.data.token, B = regB.data.token;

check('register duplicate email -> 409', (await call('POST', '/api/register', { json: { email: emailA.toUpperCase(), password: 'password-a1' } })).status === 409);
check('short password -> 400', (await call('POST', '/api/register', { json: { email: 'x@y.zz', password: 'short' } })).status === 400);
check('login wrong password -> 401', (await call('POST', '/api/login', { json: { email: emailA, password: 'wrong-pass' } })).status === 401);
const login = await call('POST', '/api/login', { json: { email: emailA, password: 'password-a1' } });
check('login ok', login.status === 200 && login.data.user.name === 'Alice');
check('no token -> 401', (await call('GET', '/api/pets')).status === 401);
check('bad token -> 401', (await call('GET', '/api/pets', { token: 'abc.def.ghi' })).status === 401);
check('bad JSON -> 400', (await call('POST', '/api/pets', { token: A, raw: '{nope' })).status === 400);

const t0 = (await call('GET', '/api/snapshot', { token: A })).data.serverTime;

// ---------- pets + last write wins ----------
const petId = randomUUID();
let r = await call('POST', '/api/pets', { token: A, json: { id: petId, name: 'Luna', owner: 'Alice', birthday: '2021-04-18T00:00:00', gender: 'Female', weightKg: 4.2, changedAt: iso(60000) } });
check('create pet', r.status === 200 && r.data.name === 'Luna' && r.data.birthday === '2021-04-18' && r.data.weightKg === 4.2, JSON.stringify(r));
r = await call('POST', '/api/pets', { token: A, json: { id: petId, name: 'Luna', owner: 'Alice', birthday: '2021-04-18', gender: 'Female', weightKg: 4.2, changedAt: iso(60000) } });
check('same POST again is harmless (idempotent)', r.status === 200 && r.data.name === 'Luna');
check('weight 0 -> 400', (await call('POST', '/api/pets', { token: A, json: { id: randomUUID(), name: 'X', weightKg: 0 } })).status === 400);
check('non-GUID id -> 400', (await call('POST', '/api/pets', { token: A, json: { id: '123', name: 'X' } })).status === 400);
r = await call('PUT', `/api/pets/${petId}`, { token: A, json: { name: 'OLD EDIT', changedAt: iso(120000) } });
check('older edit loses (LWW)', r.data.name === 'Luna', JSON.stringify(r.data));
r = await call('PUT', `/api/pets/${petId}`, { token: A, json: { name: 'Luna B', gender: 'Female', weightKg: 4.5, changedAt: iso(1000) } });
check('newer edit wins (LWW)', r.data.name === 'Luna B' && r.data.weightKg === 4.5, JSON.stringify(r.data));
r = await call('PUT', `/api/pets/${petId}`, { token: A, json: { name: 'Future', changedAt: '2099-01-01T00:00:00Z' } });
check('future changedAt is limited to now', new Date(r.data.changedAt) < new Date('2098-01-01'), JSON.stringify(r.data));

// ---------- users are separated ----------
check('B sees no pets', (await call('GET', '/api/pets', { token: B })).data.length === 0);
check("B can't overwrite A's pet -> 404", (await call('PUT', `/api/pets/${petId}`, { token: B, json: { name: 'Hacked' } })).status === 404);
check("B can't download A's pet photo -> 404", (await call('GET', `/api/files/${petId}`, { token: B })).status === 404);

// ---------- photo ----------
let form = new FormData();
form.append('fileName', 'abc123.jpg');
form.append('photo', new Blob([Buffer.from('fake-jpeg-bytes')], { type: 'image/jpeg' }), 'abc123.jpg');
r = await call('PUT', `/api/pets/${petId}/photo`, { token: A, form });
check('upload pet photo', r.status === 200 && r.data.photoFileName === 'abc123.jpg', JSON.stringify(r));
r = await call('GET', `/api/files/${petId}`, { token: A });
check('download pet photo', r.data === 'fake-jpeg-bytes', JSON.stringify(r));

// ---------- events ----------
const eventId = randomUUID();
r = await call('POST', '/api/events', { token: A, json: { id: eventId, title: 'Vaccination', start: '2026-11-20T09:30:00', location: 'Vet', category: 'Vet', petId, notes: '', changedAt: iso() } });
check('create event', r.status === 200 && r.data.start === '2026-11-20T09:30:00' && r.data.category === 'Vet' && r.data.petId === petId, JSON.stringify(r));
r = await call('POST', '/api/events', { token: B, json: { id: randomUUID(), title: 'Sneaky', start: '2026-11-20T09:30', category: 'Nonsense', petId } });
check("B linking A's pet gets no pet, unknown category -> Other", r.data.petId === null && r.data.category === 'Other', JSON.stringify(r.data));

// ---------- documents ----------
const docId = randomUUID(), docId2 = randomUUID();
form = new FormData();
form.append('id', docId); form.append('fileName', 'Notes.txt'); form.append('changedAt', iso());
form.append('file', new Blob(['hello world'], { type: 'text/plain' }), 'Notes.txt');
r = await call('POST', '/api/documents', { token: A, form });
check('upload document', r.status === 200 && r.data.fileName === 'Notes.txt' && r.data.sizeBytes === 11, JSON.stringify(r));

form = new FormData();
form.append('id', docId2); form.append('fileName', 'Notes.txt'); form.append('changedAt', iso());
form.append('file', new Blob(['second']), 'Notes.txt');
r = await call('POST', '/api/documents', { token: A, form });
check('same name is renamed to "Notes (2).txt"', r.data.fileName === 'Notes (2).txt', JSON.stringify(r.data));

form = new FormData();
form.append('fileName', 'Notes.txt'); form.append('changedAt', iso());
form.append('file', new Blob(['hello again, edited']), 'Notes.txt');
r = await call('PUT', `/api/documents/${docId}`, { token: A, form });
check('replace document content', r.data.sizeBytes === 19, JSON.stringify(r.data));
check('download document', (await call('GET', `/api/files/${docId}`, { token: A })).data === 'hello again, edited');

const noFile = new FormData(); noFile.append('id', randomUUID()); noFile.append('fileName', 'x.txt');
check('new document without file -> 400', (await call('POST', '/api/documents', { token: A, form: noFile })).status === 400);

// ---------- snapshot ----------
r = await call('GET', '/api/snapshot', { token: A });
check('snapshot has 1 pet, 1 event, 2 documents', r.data.pets.length === 1 && r.data.events.length === 1 && r.data.documents.length === 2, JSON.stringify(r.data));
check('snapshot never exposes server paths', !JSON.stringify(r.data).includes('stored_path') && !JSON.stringify(r.data).includes('photo_path'));

// ---------- deletes + sync ----------
const beforeDelete = r.data.serverTime;
check('delete pet -> 204', (await call('DELETE', `/api/pets/${petId}?changedAt=${encodeURIComponent(iso())}`, { token: A })).status === 204);
check('delete document -> 204', (await call('DELETE', `/api/documents/${docId}?changedAt=${encodeURIComponent(iso())}`, { token: A })).status === 204);
r = await call('GET', `/api/sync?since=${encodeURIComponent(beforeDelete)}`, { token: A });
const syncedPet = r.data.pets.find((p) => p.id === petId);
const syncedEvent = r.data.events.find((e) => e.id === eventId);
const syncedDoc = r.data.documents.find((d) => d.id === docId);
check('sync returns the deleted pet with deletedAt', syncedPet && syncedPet.deletedAt, JSON.stringify(r.data.pets));
check('sync returns the event, now without pet', syncedEvent && syncedEvent.petId === null, JSON.stringify(r.data.events));
check('sync returns the deleted document', syncedDoc && syncedDoc.deletedAt);
check('deleted photo is gone', (await call('GET', `/api/files/${petId}`, { token: A })).status === 404);

r = await call('GET', `/api/sync?since=${encodeURIComponent(t0)}`, { token: B });
check("B's sync doesn't contain A's rows", r.data.pets.length === 0 && r.data.documents.length === 0 && r.data.events.length === 1);
check('sync without since -> 400', (await call('GET', '/api/sync', { token: A })).status === 400);

form = new FormData();
form.append('id', randomUUID()); form.append('fileName', 'Notes.txt');
form.append('file', new Blob(['new notes']), 'Notes.txt');
r = await call('POST', '/api/documents', { token: A, form });
check('name of a deleted document can be used again', r.data.fileName === 'Notes.txt', JSON.stringify(r.data));

check('unknown route -> 404', (await call('GET', '/api/nope', { token: A })).status === 404);

console.log(failures === 0 ? '\nAll tests passed' : `\n${failures} test(s) failed`);
process.exit(failures === 0 ? 0 : 1);
