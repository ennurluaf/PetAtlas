# PetAtlas server

A small REST API (Node.js + Express) between the PetAtlas app and MySQL.

```
MAUI app (HttpClient) --HTTPS + JSON--> Node/Express (this folder) --mysql2--> MySQL (127.0.0.1 only)
```

The app never sees the database: no MySQL password in the APK, and port 3306 is never opened to the network.

## Files

| File | What it does |
|---|---|
| `schema.sql` | Creates the `petatlas_api` database: `users`, `event_categories`, `pets`, `events`, `documents` |
| `src/index.js` | Starts Express, mounts the routes, turns every error into `{ "error": "..." }` |
| `src/db.js` | The mysql2 connection pool (UTC everywhere) |
| `src/auth.js` | `POST /api/register`, `POST /api/login` (bcrypt + JWT), and the `requireAuth` middleware |
| `src/uploads.js` | multer: uploaded files go to `uploads/<userId>/<random id>` |
| `src/util.js` | Input checks (GUIDs, text lengths, dates) |
| `src/routes/pets.js` | `GET/POST /api/pets`, `PUT/DELETE /api/pets/:id`, `PUT/DELETE /api/pets/:id/photo` |
| `src/routes/events.js` | `GET/POST /api/events`, `PUT/DELETE /api/events/:id` |
| `src/routes/documents.js` | `GET/POST /api/documents`, `PUT/DELETE /api/documents/:id` (multipart) |
| `src/routes/files.js` | `GET /api/files/:id` downloads a document (document id) or a pet photo (pet id) |
| `src/routes/sync.js` | `GET /api/snapshot` (everything) and `GET /api/sync?since=<ISO time>` (changes, deletes included) |

### The rules every route follows

- **Only your own rows**: every query has `user_id = ?` with the id from the token.
- **Only `?` placeholders**: values are never pasted into SQL text (no SQL injection).
- **Upsert**: `POST` and `PUT` both mean "create, or update if the id exists". Sending the same change twice is harmless, which matters because the app retries after timeouts.
- **Last write wins**: every item has `changed_at`, the time the user made the change on the phone. The server only overwrites a row when the incoming `changedAt` is at least as new, and always answers with its current version.
- **Soft delete**: `DELETE` fills in `deleted_at` and keeps the row, so `/api/sync` can tell other devices about it.

`updated_at` (set by MySQL) and `changed_at` (set by the phone) are different on purpose; `schema.sql` explains why at the top.

## Running it on your PC

You need Node.js 20+ and MySQL 8.

```bash
cd server
npm install

# 1. Database + a MySQL user that can only read and write rows
mysql -uroot -p < schema.sql
mysql -uroot -p -e "CREATE USER 'petatlas_api'@'localhost' IDENTIFIED BY 'pick-a-password';
                    GRANT SELECT, INSERT, UPDATE, DELETE ON petatlas_api.* TO 'petatlas_api'@'localhost';"

# 2. Settings
cp .env.example .env       # then fill in DB_PASSWORD and JWT_SECRET
node -e "console.log(require('crypto').randomBytes(48).toString('hex'))"   # a good JWT_SECRET

# 3. Start
npm run dev                # restarts when you change code; "npm start" for a normal run
curl http://127.0.0.1:3080/api/health      # -> {"ok":true}
```

> **This PC:** steps 1 and 2 are already done. The database `petatlas_api` and the MySQL user exist,
> `server/.env` is filled in, and the password is in `%USERPROFILE%\mysql\credentials.txt`.
> Start MySQL first (`%USERPROFILE%\mysql\start-mysql.cmd`), then `npm run dev`.
> Port 3000 is used by another project on this PC, which is why PetAtlas uses **3080**.

### Pointing the app at it

| Running the app on | Server address | What to do |
|---|---|---|
| Android emulator | `http://10.0.2.2:3080/` | Nothing: this is the Debug default. `HOST=127.0.0.1` in `.env` is fine. |
| A real phone (same Wi-Fi) | `http://<PC IP>:3080/` | 1. `ipconfig` and find the PC's IPv4 address. 2. Set `HOST=0.0.0.0` in `.env` and restart. 3. Allow port 3080 in the Windows firewall (as admin): `netsh advfirewall firewall add rule name="PetAtlas API" dir=in action=allow protocol=TCP localport=3080`. 4. Type the address in the "Server" field on the login page, or later under *My Profile → About → Server*. (Or set `PhoneUrl` in `Services/AppConfig.cs` as the default.) The PC's IP can change when the router hands out a new one; a DHCP reservation in the router keeps it fixed. |
| Release build | `https://your-domain/` | Set `ProductionUrl` in `Services/AppConfig.cs`. |

Android blocks plain `http://`. Debug builds allow it for any address (`UsesCleartextTraffic` in `Platforms/Android/MainApplication.cs`), so a new PC IP needs no rebuild. Release builds only allow HTTPS.

## Deploying on Ubuntu (24.04)

### 1. Install the software

```bash
sudo apt update
sudo apt install -y mysql-server nginx certbot python3-certbot-nginx
curl -fsSL https://deb.nodesource.com/setup_22.x | sudo -E bash -
sudo apt install -y nodejs
```

### 2. MySQL: local connections only

On Ubuntu, MySQL only listens on 127.0.0.1 by default. Check it:

```bash
grep -E '^\s*bind-address' /etc/mysql/mysql.conf.d/mysqld.cnf    # should say 127.0.0.1
sudo ss -ltnp | grep 3306                                         # should show 127.0.0.1:3306, not 0.0.0.0
```

Then create the database and user:

```bash
sudo mysql < schema.sql
sudo mysql -e "CREATE USER 'petatlas_api'@'localhost' IDENTIFIED BY 'a-long-random-password';
               GRANT SELECT, INSERT, UPDATE, DELETE ON petatlas_api.* TO 'petatlas_api'@'localhost';"
```

### 3. The Node app, as its own user

```bash
sudo useradd --system --create-home --shell /usr/sbin/nologin petatlas
sudo mkdir -p /opt/petatlas-server
sudo cp -r package.json package-lock.json src schema.sql .env.example /opt/petatlas-server/
cd /opt/petatlas-server
sudo npm ci --omit=dev
sudo cp .env.example .env && sudo nano .env      # DB_PASSWORD, JWT_SECRET, HOST=127.0.0.1, PORT=3080
sudo mkdir -p uploads
sudo chown -R petatlas:petatlas /opt/petatlas-server
sudo chmod 600 .env                               # only the petatlas user can read the secrets
```

### 4a. Keep it running with systemd (recommended)

`/etc/systemd/system/petatlas.service`:

```ini
[Unit]
Description=PetAtlas API
After=network.target mysql.service

[Service]
User=petatlas
WorkingDirectory=/opt/petatlas-server
ExecStart=/usr/bin/node src/index.js
Restart=on-failure
Environment=NODE_ENV=production
NoNewPrivileges=true

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now petatlas
sudo systemctl status petatlas
journalctl -u petatlas -f          # the server's log
```

### 4b. Or with pm2

```bash
sudo npm install -g pm2
sudo -u petatlas pm2 start /opt/petatlas-server/src/index.js --name petatlas --cwd /opt/petatlas-server
sudo -u petatlas pm2 save
sudo env PATH=$PATH pm2 startup systemd -u petatlas --hp /home/petatlas   # start again after a reboot
```

### 5. nginx in front, with HTTPS

`/etc/nginx/sites-available/petatlas`:

```nginx
server {
    listen 80;
    server_name petatlas.example.com;

    client_max_body_size 26m;        # uploads up to 25 MB (the server's own limit)

    location / {
        proxy_pass http://127.0.0.1:3080;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

```bash
sudo ln -s /etc/nginx/sites-available/petatlas /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d petatlas.example.com     # free certificate, renews itself; redirects HTTP to HTTPS
```

### 6. Firewall: only SSH and the web

```bash
sudo ufw allow OpenSSH
sudo ufw allow 'Nginx Full'      # 80 + 443. Never 3306 (MySQL) or 3080 (Node).
sudo ufw enable
```

Check: `curl https://petatlas.example.com/api/health` gives `{"ok":true}`.

**Backups:** back up the database (`mysqldump petatlas_api`) **and** the `uploads/` folder together; one is useless without the other.

## Test plan

Use the emulator, and a second device for the last test (a second emulator, or the Windows version of the app).
To look at the database: `mysql -upetatlas_api -p petatlas_api`.

**1. Create data online**
1. Start the server and the app. Tap *No account yet? Create one* and register.
2. Add a pet with a photo, an appointment for that pet, and a note in Documents.
3. Within a few seconds the rows are in MySQL:
   `SELECT name, photo_file_name, updated_at FROM pets; SELECT title, pet_id FROM events; SELECT file_name, size_bytes FROM documents;`
   The photo and the note are in `server/uploads/<user id>/`.

**2. Airplane mode + restart: everything still there**
1. Turn on airplane mode (emulator: swipe down → airplane icon, or `adb shell cmd connectivity airplane-mode enable`).
2. Close the app completely (swipe it away in the recent apps) and start it again.
3. Expected: no login page; the dashboard, calendar, pet (with photo) and note all appear. Opening the note shows its text.
   The banner says *Offline – showing data from …*.

**3. Change something offline, then reconnect**
1. Still offline: rename the pet and edit the note's text.
2. Expected: the banner shows *2 changes waiting to sync*. MySQL still has the old values.
3. Turn airplane mode off. Within a few seconds (or pull down to refresh) the banner disappears, and MySQL has the new name;
   the note's `size_bytes` changed and the file in `uploads/` has the new text.
4. Extra: close the app while offline with changes waiting, reconnect, start the app. The changes are sent at startup.

**4. Delete on one device, gone on the other**
1. Log in with the same account on a second device. It shows the same pet, appointment and note.
2. Delete the appointment on device A.
3. On device B, pull down to refresh (or restart the app). The appointment is gone.
4. In MySQL the row still exists, with `deleted_at` filled in: `SELECT title, deleted_at FROM events;`

**5. Conflict (last write wins)**
1. Put both devices in airplane mode. Rename the pet to "A" on device A, then (later) to "B" on device B.
2. Reconnect A first, then B. Both end up with "B": B's change was made later, whatever order they arrive in.

**Server-only tests:** `node test/api-test.mjs http://127.0.0.1:3080` (server running) runs 40 checks against the API
(login, last write wins, users can't see each other's data, uploads, soft deletes, sync).
