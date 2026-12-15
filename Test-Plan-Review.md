# Test Plan Review — ChannelGuru (branch `feature-scrum-master`)

Reviewed: `Test plan (1) (1).xlsx` (11 DB, 67 Console, 43 WinForms manual tests; AT_001–AT_154 MSTests) against the current code.
Out of scope as requested: **schedule management (incl. any schedule AVL tree)** and **API keys** (no API-key code exists).

---

## 1. Problems in the current plan (fix before finalising)

| # | Problem | Evidence | Action |
|---|---|---|---|
| P1 | 3 MSTests marked **Pass** do not exist in the code | `AT_133 PuttingAnExistingIdDoesNotAddACopy`, `AT_134 passwordListsEveryFailedRule`, `AT_135 invalidRoleIsRejectedOnUpdate` — no such methods in `TvProgrammeSchedule.Tests` | Write them (see N1–N3) or remove the rows. Never mark unrun tests Pass. |
| P2 | Console manual tests can no longer be run | The console entry point (`Program.cs`) was deleted in `0ebe361`; Core is now a class library and `MainMenu` is never called. Only the WinForms app runs. | Mark TC_APP_001–067 as *Retired – superseded by WinForms/MSTest*, or restore a console host. Don't report them as current passes. |
| P3 | DB tests don't match the current schema | TC_DB_001 inserts `BroadcastDate` on a programme (column no longer exists) and omits `duration_minutes` (now NOT NULL). TC_DB_011 assumes end > start; schema is now `end_time <> start_time` (overnight allowed). | Re-write TC_DB_001; move TC_DB_010/011 to the deferred schedule set. |
| P4 | TC_WIN_001 "A non-Admin is refused" contradicts the app | `LoginForm` has no Admin check; Viewer/Scheduler sign in and get role-limited pages (`WelcomePage`, `DashboardForm`). | Replace with the role matrix tests W1–W3. |
| P5 | WinForms coverage is mostly unexecuted | 37 of 43 TC_WIN tests are *Not run* (14% pass rate on the summary sheet). The WinForms app is now the only UI. | Execute them; they are now the main manual suite. |
| P6 | Traceability is broken | Most MSTest descriptions say "Same as above"; most Executed dates blank; AT_076 missing; "Related manual test" links point at the wrong tests (e.g. AT_039 *Login_WrongPassword* → TC_APP_031 *Reports an ID that doesn't exist*; AT_057 → TC_APP_029 *series filter*). TC_APP_009/018/029/039/050/051/060 have test data in the Status column. | Fill descriptions/dates, renumber or note AT_076, fix links, fix column shift. |
| P7 | HT-01…HT-23 and NF-01…NF-05 are referenced but not defined in the workbook | They are only in `ChannelGuru-Functionality-and-Hash-Table-Test-Guide.docx`. | Add them as a manual sheet, or link the guide. |
| P8 | Summary sheet is stale | Bug counts show 0 but B_001 is Fixed; automated totals blank; sprint review empty. | Update. |
| P9 | "Programme hash table" does not exist | Programmes are held in `ProgrammeAvlTree` (AT_101–109), rebuilt on every `ProgrammeService.GetAllAsync`. Hash tables exist only for Channels, Genres, Users (+ generic `IntHashTable`). | State this in the plan so nobody expects a programme hash-table test. |

### Scope classification

**Implemented, must be covered:** Channels (CRUD, timezone normalisation, genre assignment), Genres, Series, Programmes (CRUD, filtering, duration, AVL catalogue), Users (CRUD, enable/disable, roles, change password, legacy-password upgrade at startup), Authentication/Permissions, Channel/Genre/User hash tables with snapshot cache + Refresh, DB connectivity, WinForms UI.

**Deferred (schedule — exclude from this round's sign-off):** TC_DB_010–011, TC_APP_049–067, TC_WIN_012, TC_WIN_024–031, AT_075, AT_077–079, AT_110, AT_113, AT_118–124.
Keep AT_004, AT_016, AT_052, AT_136–137: they test programme/channel/user rules that only *read* the schedule table.

**Not implemented (no tests expected):** API keys, schedule AVL tree, login lockout/rate limiting, server-side session invalidation (see A3).

---

## 2. Recommended additional tests

Type: **MS** = MSTest (in-memory DB unless stated), **M** = manual.

### Hash tables

| ID | Type | What it verifies |
|---|---|---|
| N1 | MS | (AT_133) `UserHashTable.Put` with an existing ID replaces the user; `Count` unchanged; `ToArray` has one entry for that ID. |
| N2 | MS | (AT_134) A password breaking all rules (e.g. `"abc"`) throws one `ArgumentException` whose message lists length, uppercase, digit and symbol. |
| N3 | MS | (AT_135) `UserService.UpdateAsync` with `(UserRole)99` throws "The selected role is invalid." and the DB row is unchanged. |
| H1 | MS | `UserHashTable.Put(1, user with UserId = 2)` throws "Key must match the user ID." (untested guard). |
| H2 | MS | Resize boundary: capacity 8, insert keys 8, 16, 24, 32, 40, 48 (all collide in bucket 0); 6th insert crosses 75% → capacity 16; every key still found, `Count` = 6. Repeat for `IntHashTable` and `UserHashTable`. |
| H3 | MS | Delete then re-insert the same ID works; deleting a missing ID returns false and `Count` is unchanged (Int, Channel, Genre tables). |
| H4 | MS | `ChannelHashTable.Update` to a channel number already used by another channel is rejected and the table is unchanged; updating a channel keeping its own number succeeds. |
| H5 | MS | Copy semantics for users: modifying a `UserRecord` returned by `UserService.GetByIdAsync/GetAllAsync` does not change the next read (AT_094 only covers channels/genres). |
| H6 | MS | `int.MaxValue` as an ID inserts, finds and deletes correctly (no negative bucket index). |

### Refresh, consistency and concurrency

| ID | Type | What it verifies |
|---|---|---|
| R1 | MS | **Two service instances** (as two WinForms pages each create their own `ChannelService`): delete a channel via A; B still returns it until `RefreshAsync`; afterwards B matches the DB. Repeat for Genre and User services. |
| R2 | MS | Stale-cache eviction: B (stale) calls `UpdateAsync`/`DeleteAsync` on a row A already deleted → returns false **and** B no longer lists that row (code path `cache?.Delete(id)` is untested). |
| R3 | MS | Concurrent `UserService.AddAsync` ×20 including 5 duplicate usernames → exactly one row per username, duplicates throw, cache IDs = DB IDs. (Only genres are tested concurrently today, AT_149.) |
| R4 | MS | Concurrent `ChannelService.AddAsync` with the same channel number → one succeeds, the rest throw, cache = DB. |
| R5 | MS | After any failed write (duplicate name, invalid timezone, user deleting self) the next read reloads and matches the DB, for Genre and User services (AT_143 covers channels only). |
| R6 | MS | Failed refresh keeps the last good snapshot for Genre and User services (AT_150 covers channels only). |
| R7 | MS | `ChangePasswordAsync` updates the user cache but the cached record's `Password` stays empty. |
| R8 | MS | `ProgrammeService`: parallel `GetAllAsync`/`GetByIdAsync` while `AddAsync`/`DeleteAsync` run complete without exceptions and the final list equals the DB (the tree has no lock and is set to null during reload). |
| R9 | M | Two copies of the app open on the real SQL DB: edit/delete a channel, genre and user in copy 1; copy 2 is stale until its page-header **Refresh**, then correct. Also check Refresh on My Profile. |
| R10 | M | In copy 2, edit a record that copy 1 just deleted → friendly "no longer exists" message, no crash, list updates. |
| R11 | M | Two copies add a channel with the same number at nearly the same time → the second gets a handled error (SQL unique constraint), not a crash. In-memory tests can't prove this. |
| R12 | M | Change a row directly in SSMS → appears after Refresh on Channels, Genres, Users (map to HT-10…HT-13 in the guide). |

### Authentication, passwords and security

| ID | Type | What it verifies |
|---|---|---|
| A1 | MS | `UserService.ChangePasswordAsync`: success (old password fails, new works); wrong current password → error and hash unchanged; weak new password rejected; disabled user rejected. **No automated test exists today.** |
| A2 | MS | `UpgradeLegacyPasswordsAsync` (runs on every WinForms start, `Program.cs:48`): plain-text row is hashed and can log in; current-format hashes untouched; legacy `100000.salt.hash` rows not re-hashed; returns the count; a second run returns 0. **Untested.** |
| A3 | MS + M | Signed-in session after an admin disables, deletes or demotes that user: `AuthenticationService.CurrentUser` keeps the old role, so permissions stay until logout. MSTest pins current behaviour; manual test with two app copies. Record as a known risk or fix. |
| A4 | M | Username case at login on the real SQL DB (`admin` vs `Admin`). SQL Server is usually case-insensitive, the in-memory DB is not, so MSTests can't show real behaviour. Decide the expected result. |
| A5 | MS | Accepted symbols: the rule only accepts `!@#$%^&*(),.?"':{}|<>`. `Password-1`, `Pass_word1`, `Passw0rd+` are **rejected**. Add DataRows to pin this and confirm it's intended (the UI hint just says "a symbol"). |
| A6 | MS | Passwords with leading/trailing spaces: username is trimmed at login, password is not. Register `"  Passw0rd!  "` → must log in only with the exact spaces. |
| A7 | MS | `UserRepository.GetByUsername` returns null (login fails, no exception) for: blank stored password, role text not Viewer/Scheduler/Admin, username > 50 chars. (Rows like this can be inserted via SSMS.) |
| A8 | MS | Stored hash with a changed iteration count (`PBKDF2-SHA256-v1$1$…`) or a stored value longer than 512 chars → `VerifyPassword` is false. Check whether AT_038/AT_087 already include this; add it if not. |
| A9 | M | Very long password (≈10,000 chars) at login and change-password → UI stays responsive, clear result. No maximum length exists; decide whether to add one. |
| A10 | M | Password never visible: not in Users grid, not in error messages, Show-password toggle resets after failed login (extends TC_WIN_008, TC_APP_018). |

### WinForms (manual) — role matrix and gaps

| ID | Type | What it verifies |
|---|---|---|
| W1 | M | **Viewer**: can open Channels, Genres, Series, Programmes, My Profile read-only (Save/Delete disabled); Users page not shown. |
| W2 | M | **Scheduler**: can edit Programmes, Genres and Series; Channels read-only; no Users page. |
| W3 | M | **Admin**: full access, including Users and channel genre assignment. |
| W4 | M | Channel genre assignment: tick several genres, save, reopen; untick all → saves with none (AT_144–147 in the UI). |
| W5 | M | Timezone entry accepts `GMT+4`, `utc+05:30`, `+4` and saves the list form; invalid offset (e.g. `UTC+7`) shows a message. |
| W6 | M | Delete blocked with a clear message: genre used by programmes, series with episodes, channel with broadcasts, user who created broadcasts. |
| W7 | M | DB unavailable after sign-in (stop SQL Server) → each page shows an error and the app does not crash; Refresh works once SQL is back. |
| W8 | M | Edit user: admin cannot change own username or role; disabled user cannot sign in (UI side of AT_051–055, AT_065–066). |

---

## 3. Priority order

1. P1–P4 (the plan currently reports passes that are false or untestable).
2. A1, A2, A3 (security code with no tests or a real gap).
3. R1–R5, R9–R11 (refresh/concurrency for users and channels).
4. Run the 37 unexecuted WinForms tests plus W1–W8.
5. Everything else.
