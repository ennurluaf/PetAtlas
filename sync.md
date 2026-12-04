# How PetAtlas syncs

PetAtlas works **offline first**. The app never waits for the server: every screen reads from
and writes to a copy of your data on the phone. The server is only used to **back up** that copy
and to **share** it between your devices.

```
 Phone                                                       Server (Node.js + MySQL)
┌──────────────────────────────────────────┐
│ Pages (pets, calendar, documents, ...)   │
│        │ read / write                    │
│        ▼                                 │
│ Local backup  (AppDataDirectory/backup/) │
│   pets.json  events.json  documents.json │
│   files/ (photos, documents)  meta.json  │
│   pending-changes.json  ◄── the queue    │   1. send the queue   ┌────────────────┐
│        │                                 │ ────────────────────► │  REST API      │
│        └──────────── SyncService ────────│ ◄──────────────────── │  /api/...      │
│                                          │   2. get what changed └────────────────┘
└──────────────────────────────────────────┘
```

## What works offline

Everything except creating an account:

| You can, without internet | How |
|---|---|
| Log in | With your own email and password. See [Logging in offline](#logging-in-offline). |
| See pets, appointments and documents | Read from the local backup. |
| Open documents, see pet photos | The files are downloaded during every sync, so they are on the phone. |
| Add, edit and delete pets, appointments and documents | Saved in the backup **and** added to the queue. |
| Change settings (theme, reminders) | Settings are stored only on the phone. |

The banner at the top of each tab tells you when you're offline and how many changes are waiting.

## The queue (`pending-changes.json`)

Every change is first **written to the queue on the phone**, and only then sent to the server.
If the app is closed, the phone restarts or the server is down, the change is still in the queue
and is sent at the next sync.

- **One entry per item.** If you edit the same appointment five times offline, only the newest
  version waits in the queue.
- **Deletes are kept in order** after the changes before them.
- **Sent oldest first.** A pet created offline reaches the server before the appointment that
  belongs to it.
- **Errors that mean "try again later" keep the change in the queue.** These are: no connection, a
  timeout, server errors (5xx, for example when the database is down), 408 and 429.
- **Changes the server can never accept are dropped,** so they don't block everything behind them.
  These are 400 (invalid data), 404 (the item belongs to someone else) and 413 (file too big).
- **A refused login** (401) stops sending. The queue is kept, and the app asks you to log in again.

## When the app syncs

A sync has two steps:

1. **Send the queue** to the server, oldest change first.
2. **Download what changed.** `/api/snapshot` sends everything; `/api/sync?since=…` sends only what
   changed since the last sync. Then new or changed files are downloaded.

| # | Moment | What happens | Where in the code |
|---|---|---|---|
| 1 | **App start** (already logged in) | Full sync: queue + snapshot. The tabs show the backup straight away. | `App.CreateWindow` → `SyncService.StartAsync` |
| 2 | **Logging in online** | Full sync. **Everything you did offline is sent first.** | `LoginPage` → `SyncService.OnLoggedInAsync` → `StartAsync` |
| 3 | **Server reachable again after an offline login** | The app logs in on the server by itself (password kept in memory), then syncs. | `SyncService.EnsureTokenAsync` |
| 4 | **Right after every change** (save a pet, add an appointment, delete a document, ...) | Queue only. | `PetService` / `CalendarEventService` / `DocumentService` → `SyncService.ChangesWaiting` |
| 5 | **Network comes back** (Wi-Fi or mobile data connected) | Queue + changes. | `SyncService.OnConnectivityChanged` |
| 6 | **Timer: offline or changes waiting** | Tries again every **30 seconds** while the app is open. | `SyncService.OnTimerTick` |
| 7 | **Timer: everything sent** | Queue + changes every **2 minutes**, to get edits made on your other devices. | `SyncService.OnTimerTick` |
| 8 | **Switching tabs** | Queue + changes, if the last attempt is more than **30 seconds** ago. | `AppShell.OnNavigated` → `SyncService.SyncIfStale` |
| 9 | **App goes to the background** (home button, another app, screen off) | Queue only, if something is waiting. The timer pauses. Android may stop a background app at any time, so this is the last chance. | `App.OnSleep` → `SyncService.OnAppSleeping` |
| 10 | **App comes back** (after a phone call, from the app switcher) | Queue + changes. The timer restarts. | `App.OnResume` → `SyncService.OnAppResumed` |
| 11 | **Pull down to refresh** on any tab | Queue + changes. | `OnRefreshing` in each page |
| 12 | **"Sync now"** in Profile | Queue + changes. Shows a message if the server can't be reached. | `ProfilePage.OnSyncTapped` |
| 13 | **Server address changed** in Profile | Queue + changes, to the new address. | `ProfilePage.OnServerTapped` |
| 14 | **Logging out** | First tries to send waiting changes. Only then asks what to do. | `ProfilePage.OnLogoutTapped` |

Only one sync runs at a time (`syncGate`). The timer and tab switches skip their turn while a sync is
still busy, so they never pile up.

In a Debug build, every sync writes its reason to the Output window, for example
`Sync (changes only): timer: changes waiting`.

## Offline today, online tomorrow: an example

1. **Monday, no internet.** You log in offline. You add an appointment "Vet" for Luna, edit Kiwi's
   weight and add a document. The banner says *"Offline – showing data from 30 Nov, 18:05"* and
   *"3 changes waiting to sync"*.
2. **You close the app.** The 3 changes are in `pending-changes.json` on the phone.
3. **Tuesday, Wi-Fi is back.** You open the app and log in again. Because the app was restarted, it
   needs the password again (see [Logging in offline](#logging-in-offline)). This time the server
   answers, so moment 2 runs:
   - The appointment, Kiwi's new weight and the document file are sent, oldest first.
   - The snapshot is downloaded, including anything you changed on another device in the meantime.
4. The banner disappears. Your other devices get the changes at their next sync (moments 5 to 12).

Steps 3 and 4 also happen without restarting the app: if you stay logged in, moments 3, 5 and 6 send
the queue as soon as the server can be reached.

## Conflicts: last write wins

Every item carries `changedAt`, the moment it was changed **on the phone**, not the moment it
reached the server. When two devices change the same item, the server keeps the version with the
newest `changedAt`. It then sends its version back, and that version replaces the phone's copy.

- You edit Luna offline on Monday. Your tablet edits Luna online on Tuesday. On Wednesday your phone
  comes online and sends Monday's edit. The server **keeps Tuesday's** version, because it's newer,
  and the phone gets Tuesday's version back.
- A `changedAt` in the future (wrong phone clock) is capped at the server's current time, so it can't
  win forever.
- Deleting is also a change with a time. A delete is kept as `deletedAt` on the server (a "soft
  delete"), so other devices learn about it at their next sync.
- **Your waiting changes always win on your phone.** While a change is in the queue, data from the
  server never overwrites that item locally. After the change is sent, the server's answer decides.
- Two documents with the same name: the server renames the second one to `Notes (2).txt`, and the
  phone renames its file to match.

## Logging in offline

After every successful login on the server, the phone stores a **hash** of your password
(PBKDF2-SHA256, 100,000 rounds, random salt), encrypted in SecureStorage. The password itself is
never saved.

- **No internet, or the server is down:** the login page checks the typed password against that hash
  and opens your data from the backup.
- **Only the last account used on this phone** can log in offline: that's the only account whose data
  is on the phone.
- **While the app stays open,** the password is kept in memory. As soon as the server can be reached,
  the app logs in by itself and syncs (moment 3).
- **After the app restarts,** it asks for the password again. This works offline too.
- **The server refuses the password later** (changed on another device, or the account was deleted):
  the app shows the login page. Your waiting changes are kept.
- **Creating an account** always needs the server.

## Logging out

**Log out** keeps your data on the phone, so you can log in again later, also offline. Waiting
changes are sent at that next login.

**Log out and remove data from this phone** deletes:

- the backup,
- the queue,
- the offline login.

If changes are still waiting, the app warns you first. Logging in as a **different** account on the
same phone also removes the previous account's data, because the backup can only belong to one account.

## Where to look in the code

| File | What it does |
|---|---|
| `Services/SyncService.cs` | All sync moments, sending the queue, downloading, applying server data |
| `Services/LocalBackup.cs` | The files in `backup/`, the queue, the lock around the data |
| `Services/AtomicFile.cs` | Writes `file.tmp` first, then renames it, so a file is never half written |
| `Services/OfflineLogin.cs` | The password hash for logging in offline |
| `Services/ApiClient.cs` | HTTP calls, the login token, timeouts (5 s for data, 2 min for files) |
| `Controls/SyncBanner.xaml(.cs)` | The "Offline / changes waiting" banner |
| `server/src/routes/sync.js` | `/api/sync` and `/api/snapshot` on the server |
