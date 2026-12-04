# PetAtlas test users

Three test accounts with sample pets, appointments and documents, for trying out the app.
These are **test accounts only**: the `.test` domain can never be a real email address,
and the passwords are public, so never use them on a server that others can reach.

## Logins

| Name | Email | Password | Pets |
|---|---|---|---|
| Emma Janssen | `emma@petatlas.test` | `Emma-Test-2026` | Luna (Maine Coon cat), Kiwi (cockatiel) |
| Lucas Weber | `lucas@petatlas.test` | `Lucas-Test-2026` | Biscuit (dog), Blue (betta fish) |
| Sofia Costa | `sofia@petatlas.test` | `Sofia-Test-2026` | Peanut (guinea pig) |

## What each account has

**Emma** (user id 9001)
- Pets: **Luna**, cat, female, born 14 Mar 2020, 6.8 kg · **Kiwi**, cockatiel, male, born 2 Jul 2022, 0.09 kg
- Appointments: Annual check-up (Vet, in 2 days) · Nail and wing trim (Grooming, in 6 days) · Deworming tablet (Medication, in 13 days) · Pet sitter handover (Other, 3 days **ago**: shows that past events aren't "upcoming")
- Documents: `Luna vaccination record.pdf` · `Kiwi feeding schedule.csv`

**Lucas** (user id 9002)
- Pets: **Biscuit**, dog, male, born 24 Dec 2019, 7.4 kg · **Blue**, betta fish, male, no birthday or weight (shows the "Unknown" / "Not set" texts)
- Appointments: Vaccination booster (Vet, tomorrow) · Aquarium water change (Other, in 4 days) · Dog park meetup (Social, in 5 days) · Bath and haircut (Grooming, in 9 days)
- Documents: `Biscuit vet notes.txt` · `Aquarium water log.csv`

**Sofia** (user id 9003)
- Pets: **Peanut**, guinea pig, female, born 9 May 2023, 1.05 kg
- Appointments: Buy hay and pellets (Personal, **today**) · Team meeting (Work, tomorrow, no pet) · Dental check (Vet, in 3 days)
- Documents: `Peanut care checklist.md` · `Pet insurance policy.txt` (not linked to a pet)

Appointment dates are relative to the day you create the sample data, so there is always something upcoming.

## Creating and clearing

**With the buttons:** open the server's page in a browser **on the server computer**,
`http://127.0.0.1:3080/`, and use *Create sample data* or *Clear sample data* under "Test data".
The section only shows when `.env` has `ENABLE_SAMPLE_DATA=true`.

**From the command line** (in the `server` folder):

```bash
npm run sample:create
npm run sample:clear
```

**Plain SQL** (data only; photos and documents won't download, because SQL can't copy files):

```bash
mysql -u<user> -p petatlas_api < sample-data/sample-data.sql
mysql -u<user> -p petatlas_api < sample-data/clear-sample-data.sql
```

*Create* first clears the old sample data, so you can press it again any time to start fresh.
Changes you made while testing are then gone.

## How it works

| What | Where |
|---|---|
| The SQL | `sample-data/sample-data.sql`, `sample-data/clear-sample-data.sql` |
| Pet photos (originals) | `uploads/pets/` |
| Documents (originals) | `sample-data/documents/` |
| Copies the server uses | `uploads/sample/photos/`, `uploads/sample/documents/` |
| The code behind the buttons | `src/sampleData.js`, `src/routes/dev.js`, `scripts/sample-data.js` |

- The files are **copied** to `uploads/sample/`, because the server deletes a pet's photo file when you delete the pet in the app. The originals stay, so the sample data can be made again.
- Clearing deletes the three users. Their pets, events and documents go with them (`ON DELETE CASCADE`), and so do the files they uploaded from the app (`uploads/9001/` and so on).
- The test users have fixed ids (9001–9003). Because of that, new real accounts get ids after 9003; that's harmless.
- After clearing, the app gets "This account no longer exists" and shows the login page. Log out first if you have unsynced changes you care about (on a test account you probably don't).
