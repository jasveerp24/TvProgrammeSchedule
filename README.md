# ChannelGuru

**ChannelGuru** is a Windows desktop application for planning and managing a television schedule. You keep a catalogue of programmes (films and series episodes), group episodes into series, organise everything by genre, define channels, and then place programmes on a channel's timeline. The app prevents double-booking, respects each series' licence window, and supports three levels of user access.

The catalogue can be filled automatically from [TMDB](https://www.themoviedb.org/) (The Movie Database), either from a fixed, versioned list of titles or by an optional **Gemini AI agent** that turns a plain-English request such as "10 anime films rated 7+" into a reviewed import proposal.

---

## Project links

- **GitHub repository:** [View the source code](https://github.com/jasveerp24/TvProgrammeSchedule)
- **GitHub commit history:** [View project commits](https://github.com/jasveerp24/TvProgrammeSchedule/commits/main/)
- **Azure DevOps project:** [Open project overview](https://dev.azure.com/TvProgrammeSchedulingSystem/TV%20Programme%20Scheduling%20System/)
- **Work items:** [View recently updated work items](https://dev.azure.com/TvProgrammeSchedulingSystem/TV%20Programme%20Scheduling%20System/_workitems/recentlyupdated/)
- **Boards:** [View the Stories board](https://dev.azure.com/TvProgrammeSchedulingSystem/TV%20Programme%20Scheduling%20System/_boards/board/t/TV%20Programme%20Scheduling%20System%20Team/Stories)
- **Backlog:** [View the Stories backlog](https://dev.azure.com/TvProgrammeSchedulingSystem/TV%20Programme%20Scheduling%20System/_backlogs/backlog/TV%20Programme%20Scheduling%20System%20Team/Stories)

To link to an individual GitHub commit, replace `COMMIT_ID` with the commit's full or abbreviated hash:

```markdown
[View this commit](https://github.com/jasveerp24/TvProgrammeSchedule/commit/COMMIT_ID)
```

For example, a commit with the hash `a1b2c3d` would use:

```markdown
[View this commit](https://github.com/jasveerp24/TvProgrammeSchedule/commit/a1b2c3d)
```

---

## Contents

**Getting started:** [Setup, API keys, database and tests](#start-here-setup-api-keys-database-and-tests)

1. [Features](#1-features)
2. [Quick start](#2-quick-start)
3. [What you need installed](#3-what-you-need-installed)
4. [Get the code and build it](#4-get-the-code-and-build-it)
5. [Set up LocalDB](#5-set-up-localdb)
6. [Create the database](#6-create-the-database)
7. [Connection string and configuration files](#7-connection-string-and-configuration-files)
8. [API keys and the .env file](#8-api-keys-and-the-env-file)
9. [Run the app](#9-run-the-app)
10. [Using ChannelGuru](#10-using-channelguru)
11. [Fill the catalogue](#11-fill-the-catalogue)
12. [How the AI agent works](#12-how-the-ai-agent-works)
13. [Setup tool command reference](#13-setup-tool-command-reference)
14. [Scheduling rules and data rules](#14-scheduling-rules-and-data-rules)
15. [Database design](#15-database-design)
16. [Architecture](#16-architecture)
17. [Project structure](#17-project-structure)
18. [Files the app creates on your computer](#18-files-the-app-creates-on-your-computer)
19. [Run the tests](#19-run-the-tests)
20. [Troubleshooting](#20-troubleshooting)
21. [Security notes](#21-security-notes)
22. [Team](#team)
23. [Acknowledgements and data attribution](#acknowledgements-and-data-attribution)

---

## Start here: setup, API keys, database, and tests

Follow this section when setting up ChannelGuru on a new Windows PC. The detailed explanations are linked throughout and remain in their relevant sections below.

### 1. Install the prerequisites

Install or make sure you have:

- **Windows 10 or 11** (the application uses Windows Forms).
- **.NET 10 SDK**.
- **Git**.
- **SQL Server Express LocalDB**.
- **`sqlcmd`** or SQL Server Management Studio (SSMS), to create the database.
- Internet access for TMDB imports, artwork downloads, and optional Gemini features.

Check the command-line tools in PowerShell:

```powershell
dotnet --version
git --version
sqllocaldb versions
sqlcmd -?
```

The .NET version should be 10.x. If `sqlcmd` is missing, install it with `winget install Microsoft.Sqlcmd`. See [What you need installed](#3-what-you-need-installed) for more detail.

### 2. Download the project and build it

Run these commands in PowerShell:

```powershell
git clone https://github.com/jasveerp24/TvProgrammeSchedule.git
cd TvProgrammeSchedule
git switch main
dotnet restore TvProgrammeSchedule.slnx
dotnet build TvProgrammeSchedule.slnx
```

Run all commands in this README from the repository root (the folder containing `TvProgrammeSchedule.slnx`), unless stated otherwise.

### 3. Configure the external APIs

ChannelGuru uses two external services for catalogue features. **TMDB is required for imports and artwork/rating refreshes. Gemini is optional** and is only needed for the AI-assisted import functions. Normal scheduling and local catalogue management do not require either API key.

**TMDB Read Access Token (required for TMDB imports):**

1. Create an account at [TMDB](https://www.themoviedb.org/signup) and verify your email.
2. Open [TMDB API settings](https://www.themoviedb.org/settings/api) and request API access.
3. Copy the long **API Read Access Token** (it starts with `eyJ`). Do not use the shorter API Key.

**Gemini API key (optional):**

1. Open [Google AI Studio API keys](https://aistudio.google.com/apikey).
2. Create an API key and copy it. The free tier has usage limits; no Gemini key is needed for **Run without AI**.

**Create the local `.env` file:**

```powershell
Copy-Item .env.example .env
notepad .env
```

Add your own values after the equals signs, without quotation marks:

```ini
TMDB_READ_ACCESS_TOKEN=your-tmdb-read-access-token
GEMINI_API_KEY=your-gemini-api-key
```

If you do not plan to use the AI agent, leave `GEMINI_API_KEY` blank. Keep `.env` local: never commit it, share it, or paste API keys into screenshots or chat. Check that Git ignores it:

```powershell
git check-ignore -v .env
git status
```

The `.env` file is read when the application starts, so restart the app after changing a key. See [API keys and the .env file](#8-api-keys-and-the-env-file) for model settings, token behaviour, and further details.

### 4. Start LocalDB and create the database

Start the default LocalDB instance:

```powershell
sqllocaldb info MSSQLLocalDB
sqllocaldb start MSSQLLocalDB
```

If the instance does not exist, create it first:

```powershell
sqllocaldb create MSSQLLocalDB
sqllocaldb start MSSQLLocalDB
```

Create the application database by running the supplied SQL script once on a new install:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -i "TvProgrammeSchedule.Core\Data\TvProgrammeSchedulingSystem.sql"
```

The script creates `TvProgrammeSchedulingSystem`, its tables and indexes, sample records, and the demo Admin account. It is designed for a new, empty database; do not rerun it against an existing populated database. See [Create the database](#6-create-the-database) for the SSMS method and reset instructions.

**Team setup warning:** check the local connection configuration before using the Setup console tool. The current `appsettings.Local.json` may contain a team member's machine-specific SQL Server name and can override the normal setting. Follow [Connection string and configuration files](#7-connection-string-and-configuration-files); do not commit your machine-specific connection string.

### 5. Run the automated tests

From the repository root, run:

```powershell
dotnet test
```

This runs the automated MSTest suite that does not require live network services or API keys. Tests needing live Gemini, live TMDB, or SQL Server are skipped unless explicitly enabled. To run those optional groups, set the relevant environment variable in the same PowerShell window first:

```powershell
# Optional: live Gemini tests (uses your Gemini key and quota)
$env:RUN_LIVE_GEMINI = "1"

# Optional: live TMDB tests (uses your TMDB token)
$env:RUN_LIVE_TMDB = "1"

# Optional: SQL Server integration tests (use a dedicated test database)
$env:TVSCHEDULE_TEST_SQLSERVER = "Server=(localdb)\MSSQLLocalDB;Database=ChannelGuruTest;Integrated Security=True;TrustServerCertificate=True"

dotnet test
```

Use a separate test database such as `ChannelGuruTest`. **Never point the test setting at `TvProgrammeSchedulingSystem` or `master`**, because integration tests create and modify test data. To run a specific test group:

```powershell
dotnet test TvProgrammeSchedule.Tests --filter "FullyQualifiedName~AgentImportEndToEndTests"
```

The environment variables only apply to the current PowerShell window. Live tests may consume API quota or take longer. See [Run the tests](#19-run-the-tests) for the test categories and further notes.

### 6. Launch and sign in

```powershell
dotnet run --project TvProgrammeSchedule.WinForms
```

Alternatively, open `TvProgrammeSchedule.slnx` in Visual Studio, set `TvProgrammeSchedule.WinForms` as the startup project, and press F5.

Use the local demonstration account created by the SQL script:

| Username | Password | Role |
| --- | --- | --- |
| `Tommy` | `12345678` | Admin |

This shared account is for coursework demonstration and local testing only. Do not reuse these credentials outside this project or in a real deployment.

### 7. Optional: populate the catalogue

After configuring the TMDB token, validate it and check the supplied sample manifest before importing:

```powershell
dotnet run --project TvProgrammeSchedule.Setup -- --validate-token
dotnet run --project TvProgrammeSchedule.Setup -- --seed-status CatalogueManifests\channelguru-sample-v1.json
```

To import the sample catalogue, run:

```powershell
dotnet run --project TvProgrammeSchedule.Setup -- --seed CatalogueManifests\channelguru-sample-v1.json
```

Review the summary and type `IMPORT` when prompted. Alternatively, use **Catalogue Manager → Import Agent** in the app. The AI-assisted option requires the Gemini key; **Run without AI** does not. Imports do not overwrite existing records. See [Fill the catalogue](#11-fill-the-catalogue) for the full and sample manifests and the in-app workflow.

---

## 1. Features

**Scheduling**
- Day-by-day timeline of every channel, with a red current-time marker, live-broadcast highlighting and a **Now** button that jumps to the present.
- Add a broadcast by choosing a channel, date, programme and start time. The **end time is calculated** from the programme's duration; you never type it.
- Broadcasts can run **past midnight** (for example 23:00 + 2 h 50 ends at 01:50 the next day) and the overlap check understands this.
- Change a broadcast's start time or delete it from the details panel.
- Overlaps on the same channel are rejected, including overlaps with a broadcast that started the day before.
- A series' episodes can only be scheduled **inside the series' licence window** (start and end date).

**Catalogue**
- **Programmes**: films and series episodes with title, description, genre, duration, audience rating, artwork, and season and episode numbers.
- **Series**: name, description, licence window, primary genre, audience rating, artwork. Whether a series is *active* is calculated from today's date, never stored.
- **Genres**: name and description, with bundled fallback artwork for 29 genres.
- **Channels**: name, channel number, timezone (UTC offsets such as `UTC+4` or `UTC+5:30`) and the genres each channel carries.
- Card view and list view for programmes and series.
- Artwork from TMDB, bundled genre defaults, or your own uploaded JPEG/PNG (up to 5 MB, stored in the database).

**Users and roles**
- Three roles: **Viewer**, **Scheduler**, **Admin** (see the [permissions table](#roles-and-permissions)).
- Admins add, edit, enable, disable and delete users from **User Management**.
- Every user can change their own password from **My Profile**.
- Passwords are hashed with PBKDF2-SHA256. A username is temporarily locked after 3 wrong passwords.

**Catalogue Manager (Admin only)**
- **Import Agent tab**: describe what you want, let Gemini propose an import, review it, then approve.
- **Artwork tab**: refresh missing TMDB artwork and series genres, manage the local image cache, browse the bundled default genre artwork.
- **Import History tab**: every completed import, newest first.
- Connection checks for the database, the TMDB token and the Gemini key.

**Personalisation (Settings)**
- Interface animations, animated login background, logo glow.
- Current-time marker, highlighting of live broadcasts, auto-jump to the current time, 12-hour or 24-hour clock.
- Default landing page, card or list view for programmes and series, tooltips.
- Saved per user on each computer.

---

## 2. Quick start

For the complete first-time setup (including API keys, database creation and tests), follow [Start here](#start-here-setup-api-keys-database-and-tests). If you already have the tools in [section 3](#3-what-you-need-installed), the short setup is these commands, run from the repository root in PowerShell:

```powershell
git clone https://github.com/jasveerp24/TvProgrammeSchedule.git
cd TvProgrammeSchedule
git switch main
dotnet build TvProgrammeSchedule.slnx

sqllocaldb start MSSQLLocalDB
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -i "TvProgrammeSchedule.Core\Data\TvProgrammeSchedulingSystem.sql"

Copy-Item .env.example .env
notepad .env        # paste your Gemini key (optional) and TMDB token

dotnet run --project TvProgrammeSchedule.WinForms
```

Sign in with the demo Admin account created by the SQL script:

| Username | Password | Role |
| --- | --- | --- |
| `Tommy` | `12345678` | Admin |

This is a shared coursework account for local demonstration and testing only. Do not use these credentials for a real deployment or any other system. The password is stored in the SQL script as a PBKDF2-SHA256 hash, not as plain text.

The rest of this document explains each step, how the app works, and what to do when something goes wrong.

---

## 3. What you need installed

| Tool | Why | Check it is installed |
| --- | --- | --- |
| Windows 10 or 11 | The app is WinForms (`net10.0-windows`) and runs on Windows only | - |
| .NET 10 SDK | Builds and runs every project | `dotnet --version` shows 10.x |
| Git | Gets the code | `git --version` |
| SQL Server Express LocalDB | The database the app uses by default | `sqllocaldb versions` |
| SQL Server Management Studio (SSMS) or `sqlcmd` | Runs the database script | `sqlcmd -?` |
| Visual Studio 2022 or later (optional) | Running and debugging; needs the ".NET desktop development" workload | - |
| Internet access | Needed only for TMDB imports, artwork downloads and the Gemini agent | - |

LocalDB comes with Visual Studio's "Data storage and processing" workload, or with the SQL Server Express installer (choose the LocalDB feature). If `sqlcmd` is missing, install it with:

```powershell
winget install Microsoft.Sqlcmd
```

---

## 4. Get the code and build it

```powershell
git clone https://github.com/jasveerp24/TvProgrammeSchedule.git
cd TvProgrammeSchedule
git switch main
dotnet build TvProgrammeSchedule.slnx
```

The solution `TvProgrammeSchedule.slnx` has four projects:

| Project | Type | What it is |
| --- | --- | --- |
| `TvProgrammeSchedule.Core` | Class library (`net10.0`) | Data access, business rules, in-memory data structures, TMDB client, security, and the AI agent |
| `TvProgrammeSchedule.WinForms` | Windows app (`net10.0-windows`) | The desktop user interface |
| `TvProgrammeSchedule.Setup` | Console app (`net10.0`) | A command-line tool that fills the catalogue from a manifest |
| `TvProgrammeSchedule.Tests` | MSTest project | The automated tests |

Every command in this guide runs from the **repository root** (the folder that holds `TvProgrammeSchedule.slnx`) unless it says otherwise.

---

## 5. Set up LocalDB

The app expects a LocalDB instance named `MSSQLLocalDB`, which is the default one LocalDB creates. Its server name, in the app and in SSMS, is `(localdb)\MSSQLLocalDB`.

1. Check the instance exists and see its state:

   ```powershell
   sqllocaldb info MSSQLLocalDB
   ```

2. If it says the instance does not exist, create it:

   ```powershell
   sqllocaldb create MSSQLLocalDB
   ```

3. Start it:

   ```powershell
   sqllocaldb start MSSQLLocalDB
   ```

`sqllocaldb info MSSQLLocalDB` should now show `State: Running`.

LocalDB stops by itself after a few minutes with no connections and starts again automatically the next time the app, SSMS or `sqlcmd` connects, so you normally never start it by hand after this.

---

## 6. Create the database

One script, `TvProgrammeSchedule.Core/Data/TvProgrammeSchedulingSystem.sql`, does everything for a new install:

- creates the `TvProgrammeSchedulingSystem` database,
- creates all tables, constraints and indexes,
- inserts a little sample data (1 channel, 2 genres, 2 series, 3 programmes, 3 scheduled broadcasts),
- creates the demo Admin account **Tommy**.

Run it **once** on a new install. It runs inside a single transaction, so if anything fails nothing is changed. If the tables already exist it stops with `Run this only on a new, empty TvProgrammeSchedulingSystem database.` and changes nothing.

> **Note on the sample data:** the two sample series have short licence windows (*Breaking Bad* to 12 Dec 2026, *The Office* to 10 Dec 2026). Once those dates pass you cannot schedule their episodes until an Admin extends the dates on the **Series** page. This is the licence-window rule working as designed.

### From a terminal (sqlcmd)

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -i "TvProgrammeSchedule.Core\Data\TvProgrammeSchedulingSystem.sql"
```

`-S` is the server, `-E` signs in with your Windows account, `-i` is the script file. It ends with `ChannelGuru database created. Sign in as the Tommy demo Admin.` Check the database is there:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -Q "SELECT name FROM sys.databases"
```

### From SSMS

1. Open SSMS and connect with:
   - Server type: Database Engine
   - Server name: `(localdb)\MSSQLLocalDB`
   - Authentication: Windows Authentication
   - Encrypt: Mandatory, and tick **Trust server certificate**
2. Choose **File > Open > File...** and pick `TvProgrammeSchedule.Core\Data\TvProgrammeSchedulingSystem.sql`.
3. Click **Execute** (or press F5). The Messages tab ends with `ChannelGuru database created...`.
4. In Object Explorer, right-click **Databases** and choose **Refresh**. `TvProgrammeSchedulingSystem` now appears.

### Starting again from empty

This deletes all data in the database and cannot be undone:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -Q "DROP DATABASE TvProgrammeSchedulingSystem"
```

Then run the script again.

---

## 7. Connection string and configuration files

With LocalDB nothing needs changing. The connection string is in `TvProgrammeSchedule.WinForms/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "TvScheduleDatabase": "Server=(localdb)\\MSSQLLocalDB;Database=TvProgrammeSchedulingSystem;Integrated Security=True;TrustServerCertificate=True;"
  }
}
```

To use a different SQL Server (for example a full SQL Server instance on your PC), change `Server=` in `appsettings.json` on your machine and **do not commit that change**.

### How each program finds its settings

| Program | Where it reads the connection string |
| --- | --- |
| The WinForms app | `appsettings.json` in its build folder (the build copies it there), then an optional `appsettings.Local.json` in the same folder, which wins if present. The build copies only `appsettings.json`, so in practice only `appsettings.json` is used. |
| The Setup tool | The **source** folder `TvProgrammeSchedule.WinForms/`, which it finds from the current folder (so run it from the repository root). It reads `appsettings.json` and then an optional `appsettings.Local.json`, which wins. |

> **Watch out:** `TvProgrammeSchedule.WinForms/appsettings.Local.json` is currently **committed** with one team member's server name (`DESKTOP-UIPLH6B`). Because its value wins for the Setup tool, `--seed` on any other PC tries to reach that PC and fails. Before using the Setup tool, set the server in `appsettings.Local.json` to the same value as `appsettings.json`, and do not commit it. **Better:** the team removes the file from git (`git rm --cached`) and adds it to `.gitignore`.

---

## 8. API keys and the .env file

The catalogue features need two values. Each person uses their own. They live in a `.env` file that git never commits.

| Value | Needed for | Required? |
| --- | --- | --- |
| Gemini API key | **Run AI Agent** and **Fill form** only | Optional. Without it everything else works, including **Run without AI**. |
| TMDB read access token | Every TMDB import, artwork refresh and rating refresh | Required for any import |

### Get a Gemini API key (free)

1. Go to [Google AI Studio API keys](https://aistudio.google.com/apikey) and sign in with a Google account.
2. Click **Create API key** and copy the key.
3. No billing is needed. The free tier allows a limited number of requests per day; AI Studio shows your usage. The default model is `gemini-3.5-flash`. Each agent run may make up to **8 tool calls** (10 for **Fill form**), and every tool call is a further round trip to Gemini, so a busy run uses several requests of your daily quota.

### Get a TMDB read access token (free)

1. Create an account at [themoviedb.org](https://www.themoviedb.org/signup) and verify your email.
2. Go to [Settings > API](https://www.themoviedb.org/settings/api) and request an API key (choose Developer and fill in the short form).
3. On the same page, copy the **API Read Access Token**: the long value that starts with `eyJ`. Do **not** use the short "API Key"; the app sends the read access token as a Bearer token.

### Create your .env from .env.example

The repository root has `.env.example`:

```ini
# Copy this file to .env and fill in your own values. Never commit .env.
GEMINI_API_KEY=
TMDB_READ_ACCESS_TOKEN=

# Optional Gemini configuration. This project uses the Lite model for team testing.
GEMINI_MODEL=gemini-3.5-flash-lite
GEMINI_REASONING_EFFORT=
```

1. Copy it to `.env` in the repository root (next to `TvProgrammeSchedule.slnx`):

   ```powershell
   Copy-Item .env.example .env
   notepad .env
   ```

2. Paste your values after the `=` signs, with no quotes and no spaces, then save:

   ```ini
   GEMINI_API_KEY=your-gemini-key
   TMDB_READ_ACCESS_TOKEN=your-tmdb-read-access-token
   ```

3. Check git ignores it. The first command prints the `.gitignore` rule that matches; the second must **not** list `.env`:

   ```powershell
   git check-ignore -v .env
   git status
   ```

### All settings

| Name | Meaning | Default |
| --- | --- | --- |
| `GEMINI_API_KEY` | Your Gemini API key | none (AI agent disabled) |
| `TMDB_READ_ACCESS_TOKEN` | Your TMDB API Read Access Token | none (imports unavailable) |
| `GEMINI_MODEL` | Gemini model name. The team configuration uses `gemini-3.5-flash-lite`; leave it blank to use the code default. | `gemini-3.5-flash` |
| `GEMINI_REASONING_EFFORT` | Blank, or `low`. Any other value makes the agent stop with an error. | blank |

Leave the two optional settings blank unless you have a reason to change them.

### How the app finds the keys

- At start-up the app and the Setup tool look for the **nearest `.env`**, starting in their own build folder and going up folder by folder, and read the first one they find. The copy in the repository root is therefore found when you run from Visual Studio or with `dotnet run`.
- A real **Windows environment variable** with the same name wins over `.env`.
- Lines starting with `#` and blank lines in `.env` are ignored.
- **Restart ChannelGuru after changing `.env`.** Keys are read once at start-up. There is no in-app way to type or change a token; Catalogue Manager only shows whether each key is configured and verified.
- Never paste keys in chat, screenshots, code or commits. If one leaks, delete it in AI Studio or TMDB and create a new one.

---

## 9. Run the app

**From Visual Studio:** open `TvProgrammeSchedule.slnx`, right-click `TvProgrammeSchedule.WinForms`, choose **Set as Startup Project**, then press F5.

**From a terminal:**

```powershell
dotnet run --project TvProgrammeSchedule.WinForms
```

### What happens at start-up

1. `.env` is loaded.
2. `appsettings.json` (and the optional `appsettings.Local.json`) is read. If the connection string is missing you get a "Configuration error" box.
3. The app checks it can reach the database. If not, it shows a **"Database error"** box with the reason and closes.
4. The app checks the artwork columns exist. If not, it shows **"Database upgrade required"** and closes. Drop the database and recreate it from the current script ([Starting again from empty](#starting-again-from-empty)).
5. In the background, any user password still stored as plain text (for example a user inserted by hand in SSMS) is converted to a hash. Already-hashed rows are skipped, so this is safe on every start. The sign-in button waits for this to finish.
6. The sign-in window opens.

### Signing in

- For the coursework demo, sign in with username **Tommy** and password **`12345678`**. This is the Admin account inserted by the SQL script. It is intended for local testing only; do not reuse it outside the project.
- After **3 wrong passwords in a row**, that username is locked for **30 seconds**, even for the correct password. The lock is kept in memory, so closing the app clears it.
- After sign-in you land on the page you chose as your default landing page (Home by default).

---

## 10. Using ChannelGuru

### The dashboard

The left menu has these entries:

| Section | Entry | Who sees it |
| --- | --- | --- |
| Workspace | **Home**, **TV Schedule** | Everyone |
| Catalogue | **Programmes**, **Series**, **Genres**, **Channels** | Everyone (editing depends on role) |
| Administration | **User Management** | Shown to everyone with a lock icon; opens for Admins only |
| Administration | **Catalogue Manager** | Admins only (hidden for others) |
| Footer | **Settings**, **About / Credits** | Everyone |

The account menu gives access to **My Profile** (change your password) and sign-out.

### Roles and permissions

| Action | Viewer | Scheduler | Admin |
| --- | :---: | :---: | :---: |
| Sign in, view schedule, programmes, series, genres, channels | Yes | Yes | Yes |
| Add, move and delete broadcasts on the schedule | - | Yes | Yes |
| Add, edit and delete programmes and series | - | Yes | Yes |
| Add, edit and delete genres | - | Yes | Yes |
| Add, edit and delete channels (and their genres) | - | - | Yes |
| User Management | - | - | Yes |
| Catalogue Manager (AI agent, imports, artwork, history) | - | - | Yes |
| Change your own password | Yes | Yes | Yes |
| Settings | Yes | Yes | Yes |

Genres, programmes and series all use the same "manage programmes" permission. The rules are enforced in `TvProgrammeSchedule.Core/Services/Permissions.cs`: scheduling, programmes, series and genres need Scheduler or Admin; channels, users and the Catalogue Manager need Admin.

### TV Schedule

- Pick a day with the **‹** and **›** buttons; every channel appears as a column on a time axis.
- Click a broadcast to see its details on the right: time, channel, genre, audience rating, duration and description.
- **Add Broadcast** (Scheduler or Admin): choose channel, date, programme and start time. The end time label tells you what will happen: "from duration", "next day", or a warning if the programme has no duration.
- **Change times** moves the broadcast to a new start time; the end time follows from the duration.
- **Delete** removes the broadcast.
- **Now** jumps the timeline to the current time.
- The schedule refreshes from the database so changes made on another PC appear.

### Programmes

A programme is either a **film** (no series) or an **episode** (belongs to a series). Fields: title (max 150 characters), description (max 500), genre, duration (1 minute to 23 h 59 min), audience rating and vote count (from TMDB), artwork, and for episodes the season and episode numbers (each 1 or more). A film cannot have a season or episode number. The same season-and-episode pair cannot be added twice to one series.

### Series

Fields: name (max 150 characters), description (max 500), **start and end date** (the supplier's licence window; either may be empty meaning "no limit"; the end cannot be before the start), primary genre, audience rating, artwork. A series is **active** when today falls inside its window.

### Genres

Name (unique) and description (max 255). A genre cannot be deleted while a series uses it as its primary genre.

### Channels

Name (unique, max 100), channel number (unique, positive), timezone, and the genres the channel carries (each genre only once). A channel with scheduled broadcasts cannot be deleted until those broadcasts are removed. Timezones are entered in a normalised `UTC+H` or `UTC+H:MM` form; `GMT` is accepted and converted, and `UTC` becomes `UTC+0`.

### User Management (Admin)

- **Add User**: username (max 50 characters, unique) and password, plus a role.
- Edit a user, **disable** or re-enable an account, or delete it.
- Guard rails: you cannot change your own username or role, disable your own account, or delete your own account while signed in. A user who has created schedule entries **cannot be deleted**; disable the account instead.

**Password rules** (also shown as live hints in the app): at least 8 characters, with an uppercase letter, a lowercase letter, a digit, and a symbol from `! @ # $ % ^ & * ( ) , . ? " ' : { } | < >`.

### My Profile

Change your own password. You must enter your current password first.

### Settings

Preferences are saved automatically **on this computer** (see [Files the app creates](#18-files-the-app-creates-on-your-computer)). Device-wide options (animations, login background, logo glow) apply to everyone using the PC; schedule and workspace options belong to the signed-in account. **Restore defaults** resets them. Animations are also switched off automatically when Windows has menu animations disabled or high-contrast mode on.

### Catalogue Manager (Admin)

Three tabs:

| Tab | What it does |
| --- | --- |
| **Import Agent** | Build an import: choose criteria, optionally describe what you want, review a proposal, approve. Details in [section 12](#12-how-the-ai-agent-works). |
| **Artwork** | **Refresh missing artwork** retrieves missing TMDB images and series genres (existing artwork and schedules are preserved). **Clear local cache** empties the on-disk image cache and shows its size. **Browse** shows the 29 bundled default genre images. |
| **Import History** | One row per completed import: version, source, date, and the numbers of movies, series and episodes added. |

A **Check connections** button verifies the database, the TMDB token and (when used) Gemini. The status labels read "Missing token in .env", "Configured, not verified", "Verified" or "Token rejected". Gemini is verified only when an agent run actually uses it.

---

## 11. Fill the catalogue

The SQL script adds only a handful of sample records. There are two ways to import real movies and series from TMDB. Both need the TMDB token, and **neither ever overwrites** existing programmes, schedules or channel assignments. Imports skip anything already present.

### Option 1: the Setup tool with a packaged manifest

A **manifest** is a fixed, versioned list of TMDB IDs. The `CatalogueManifests/` folder holds two:

| Manifest | Movies | Series | Episodes |
| --- | --- | --- | --- |
| `channelguru-v1.json` (full catalogue) | 200 | 30 | 300 |
| `channelguru-sample-v1.json` (small sample) | 12 | 3 | 8 |

Both cover release dates from 2015-01-01 to 2026-11-22.

Run these from the repository root:

1. Check the TMDB token works:

   ```powershell
   dotnet run --project TvProgrammeSchedule.Setup -- --validate-token
   ```

2. See what is missing, **without changing anything and without calling TMDB**:

   ```powershell
   dotnet run --project TvProgrammeSchedule.Setup -- --seed-status CatalogueManifests\channelguru-v1.json
   ```

3. Install it. The tool downloads only the missing titles from TMDB, shows a summary, asks you to type `IMPORT` to confirm, and then saves everything **and** the seed-history record in one transaction:

   ```powershell
   dotnet run --project TvProgrammeSchedule.Setup -- --seed CatalogueManifests\channelguru-v1.json
   ```

Running `--seed` again with the same manifest makes no changes: it reports that the dataset is already installed. To try things out quickly, use `channelguru-sample-v1.json` instead of the full manifest.

If a run is interrupted, check the **Import History** tab (or `--seed-status`) before retrying: a database commit that already completed is not undone.

### Option 2: the Import Agent tab in the app

1. Sign in as an Admin and open **Catalogue Manager**.
2. On the **Import Agent** tab, choose the **content type** (Movies, TV Series or Both), the **years** (2010 up to the current year), the **genres** for movies and for series (none selected means all genres), and how many **movies**, **series** and **episodes per series** you want.
3. Optionally describe what you want in the details box, for example `Spider-Man, Japanese anime, rating 7+` or `highly rated, English only`. You can also type a whole request in one sentence (for example `10 anime films rated 7+`) and click **Fill form** to have the AI fill the form for you to check.
4. Click **Run AI Agent** (needs the Gemini key) or **Run without AI** (uses only the form's numbers, years and genres; the details text is ignored).
5. Review the proposal. **Details** explains it, and **Titles & artwork** lists the exact titles. Then click **Approve import**, **Adjust** to change the criteria, or **Cancel**. **Nothing is written to the database until you approve.**

Form limits: 1 to 200 movies, 1 to 30 series, 1 to 12 episodes per series, at most 300 episodes in total (series × episodes), details text up to 300 characters.

Each run is logged in `%LOCALAPPDATA%\ChannelGuru\agent-runs.jsonl`, and every import appears on the **Import History** tab.

---

## 12. How the AI agent works

The agent is deliberately constrained so that it can propose but never act on its own.

1. **The form is validated in C# first** (counts, years, genre IDs, description length) before anything is sent to Gemini.
2. The form is sent to **Gemini** (model `gemini-3.5-flash` by default, through Google's OpenAI-compatible endpoint, orchestrated with Microsoft Semantic Kernel) together with a strict system prompt. The prompt says the **form always wins**: the agent keeps the form's content type, years and counts and never proposes more titles than requested.
3. Gemini turns the free-text description into filters: minimum rating (for example "highly rated" means 7, with at least 100 votes), original language codes, and a match such as a title list, cast, keyword or theme, movie collection, studio, network, anime or family films. It can also create separate **movie picks** ("all Deadpool movies" plus "2 movies with Tom Holland") and **series picks** ("Demon Slayer, season 3 episode 10"). Anything it cannot express as a filter goes into a "not applied" note shown to you.
4. Gemini has only two tools: **`count_available`** (how many new titles match the filters, using TMDB) and **`propose_import`** (record the final proposal). It may make **at most 8 tool calls** per run (10 for **Fill form**). A call over the limit is blocked and the run ends, so one run cannot burn through your daily quota.
5. The whole run has a **2-minute time limit**.
6. The proposal is turned into a concrete manifest of TMDB IDs and previewed from TMDB. It is held **in memory** only.
7. You review it. Only **Approve import** writes to the database, in a single transaction. The episode total is computed in code, never trusted from the model, and instructions hidden in the description that try to break the rules are ignored.
8. The run (criteria, every tool call, proposal, your decision, approved titles) is appended as one JSON line to the run log. No keys or tokens are stored in it.

If Gemini is rate-limited, over quota or temporarily unavailable (HTTP 503), the tab tells you and you can use **Run without AI**.

---

### Optional Developer Utility — Catalogue Setup

The `TvProgrammeSchedule.Setup` project is a standalone console utility for catalogue preparation, maintenance and performance evaluation.

It supports:

- Importing predefined TMDB catalogue datasets.
- Creating and validating catalogue manifests.
- Checking dataset installation status.
- Refreshing TMDB audience ratings.
- Validating TMDB API credentials.
- Comparing sequential and parallel API retrieval performance.

The Setup project shares the application's Core services but runs independently of the Windows Forms application.

**Running Setup is not required to use ChannelGuru.** Administrators can import and manage catalogue records through the integrated Catalogue Manager, with or without AI assistance.

To preview a catalogue using the optional utility, run this command from the repository root:

```powershell
dotnet run --project TvProgrammeSchedule.Setup -- --preview
```

## 13. Setup tool command reference

Run from the repository root:

```powershell
dotnet run --project TvProgrammeSchedule.Setup -- <command> [arguments]
```

Everything after the `--` goes to the tool. Running it with no arguments does the same as `--preview`.

| Command | What it does | Writes to SQL? |
| --- | --- | --- |
| `--validate-token` | Checks the TMDB read access token works | No |
| `--preview` (or no arguments) | Retrieves the small sample selection from TMDB and shows what would be imported | No |
| `--import` | Same selection as `--preview`, then asks you to type `IMPORT` and saves it | Yes, after confirmation |
| `--create-manifest <version> <file.json>` | Builds a new small-sample manifest | No (writes the JSON file) |
| `--create-full-manifest <version> <file.json>` | Selects the full balanced catalogue (200 movies, 30 series, 300 episodes). The manifest is saved only if every target is reached | No (writes the JSON file) |
| `--manifest-check <file.json>` | Checks a manifest's structure only; does not contact TMDB | No |
| `--manifest-preview <file.json>` | Retrieves exactly the manifest's IDs from TMDB and shows a summary | No |
| `--seed-status <file.json>` | Reports whether the dataset is installed and what is missing | No |
| `--seed <file.json>` | Installs a manifest: downloads missing titles, asks for `IMPORT`, commits catalogue and seed history together | Yes, after confirmation |
| `--manifest-import <file.json>` | Same as `--seed` | Yes, after confirmation |
| `--refresh-ratings` | Updates only TMDB audience ratings and vote counts; asks you to type `REFRESH` | Yes, after confirmation |
| `--compare-retrieval <file.json>` | Compares sequential and concurrent TMDB retrieval for a manifest (a diagnostic) | No |

Any other arguments print the usage line and exit with code 2. Network requests time out after 30 seconds each; the TMDB client allows 4 requests at once, retries twice, and honours TMDB's `Retry-After` hint (never waiting more than 30 seconds).

**Creating your own manifest** is a team activity: generate one, review the IDs, agree on them, then commit the JSON file. A manifest looks like this:

```json
{
  "datasetVersion": "channelguru-sample-v1",
  "minimumDate": "2015-01-01",
  "maximumDate": "2026-11-22",
  "movieIds": [131634, 372058, 153518],
  "series": [
    {
      "seriesId": 76331,
      "episodes": [
        { "episodeId": 1478215, "seasonNumber": 1, "episodeNumber": 1 },
        { "episodeId": 1487962, "seasonNumber": 1, "episodeNumber": 2 }
      ]
    }
  ]
}
```

The `datasetVersion` is the key in the `seed_history` table, which is how the tool knows a dataset is already installed.

---

## 14. Scheduling rules and data rules

These rules are enforced in code (and, where possible, again by the database).

**Broadcast rules**

| Rule | Detail |
| --- | --- |
| Start time | Between 00:00 and 23:59 |
| End time | Always computed: start time + the programme's duration. A programme with no duration cannot be scheduled. |
| Past midnight | If the end is earlier than the start, the broadcast ends the next day |
| Overlaps | A channel cannot have two overlapping broadcasts. The check includes broadcasts from the day before that run past midnight and broadcasts the next day. |
| Same slot | The database also forbids two broadcasts with the same channel, date and start time |
| Licence window | An episode can only be scheduled on dates inside its series' start and end dates |
| Concurrency | Every change that can affect the timetable takes one **database-wide lock** (`sp_getapplock`, 5-second wait), so two users on two PCs cannot both book the same slot. If the lock cannot be obtained you see "Another user is changing the schedule. Please try again." |
| Delete | Removing a broadcast never takes the lock because it cannot create an overlap |

**Data rules**

| Rule | Detail |
| --- | --- |
| Duration | 1 to 1439 minutes |
| Film vs episode | A programme with no series is a film and has no season or episode number |
| Episode uniqueness | (series, season, episode) is unique |
| TMDB identity | A TMDB movie ID, and a TMDB episode ID, can each be stored only once |
| Audience rating | 0 to 10, and only when there is a vote count above zero |
| Artwork source | Exactly one of: none, `tmdb` (path starting with `/`), `default` (bundled genre image name), or `custom` (uploaded image ID) |
| Custom artwork | JPEG or PNG, 1 byte to 5 MB |
| Users | Username unique; role is `Viewer`, `Scheduler` or `Admin` |
| Deleting | Channels with broadcasts, genres used by series, and users who created broadcasts cannot be deleted |

Friendly messages are shown for rule violations. Raw database error text never reaches the user interface.

---

## 15. Database design

Database `TvProgrammeSchedulingSystem` on `(localdb)\MSSQLLocalDB`. Tables (all in the `dbo` schema):

| Table | Purpose | Notes |
| --- | --- | --- |
| `channels` | TV channels | Unique `name` and `channel_num`; `timezone` |
| `genres` | Genres | Unique `name` |
| `channel_genres` | Which genres a channel carries | Composite key (`channel_id`, `genre_id`); both foreign keys cascade on delete |
| `series` | Series and their licence window | `start_date`, `end_date`, `primary_genre_id`, TMDB identity, rating, artwork |
| `programs` | Films and episodes | `genre_id`, optional `series_id`, season and episode, `duration_minutes`, TMDB identity, rating, artwork |
| `schedule` | Broadcasts | `channel_id`, `program_id`, `broadcast_date`, `start_time`, `end_time`, `created_by`; unique (`channel_id`, `broadcast_date`, `start_time`) |
| `users` | Accounts | `username`, hashed `password`, `role`, `active`, `creation_date` |
| `custom_artwork` | Uploaded images | `image_data` (`varbinary(max)`), `content_type`, `created_at_utc` |
| `seed_history` | Which manifest versions are installed | Key `dataset_version`; manifest hash, counts and numbers added |

Relationships in short: a channel has many genres; a series has many episode programmes; a programme belongs to a genre and optionally a series; a broadcast links one channel, one programme and the user who created it.

Design decisions worth knowing:

- Whether a series is *active* is **calculated** from its dates, never stored, so it can never go stale.
- Air dates live **only** in `schedule`. Programmes carry duration, not air times.
- Filtered unique indexes keep films (which have no series or episode numbers) from clashing with each other.
- Check constraints repeat the key rules in SQL so the database stays valid even if data is inserted by hand.

---

## 16. Architecture

The solution is split into four projects. The WinForms application is the part users interact with, while the Setup project provides a separate way to load a catalogue. Both use the Core project for the rules and operations they share. The Tests project checks those rules without needing to launch the desktop interface.

The main connections are shown below. The external services are only needed for catalogue and artwork features; normal scheduling and catalogue management use the local SQL Server database.

```mermaid
flowchart TB
    subgraph Apps[Application entry points]
        UI[WinForms desktop app
Screens, forms and user settings]
        Setup[Setup console app
Manifest preview and catalogue seeding]
    end

    subgraph Core[TvProgrammeSchedule.Core]
        Services[Services
Validation, permissions and workflows]
        Data[Data access
EF Core, repositories and SQL helpers]
        Cache[In-memory data structures
AVL trees, hash tables and snapshot cache]
        Security[Security
Password hashing, validation and .env loading]
        Integrations[Catalogue integrations
TMDB client, manifests and Gemini agent]
    end

    DB[(SQL Server LocalDB
TvProgrammeSchedulingSystem)]
    TMDB[TMDB API]
    Gemini[Google Gemini API]
    Tests[Automated MSTest project]

    UI --> Services
    Setup --> Services
    Services --> Data
    Services <--> Cache
    Services --> Security
    Services --> Integrations
    Data <--> DB
    Integrations --> TMDB
    Integrations --> Gemini
    Tests -. tests Core behaviour .-> Services
```

### How a request moves through the application

When someone uses a screen in the WinForms application, the form passes the requested operation to the relevant Core service. The service checks the input and the user's permissions, applies the business rules, and then uses the data layer to read or update SQL Server. The forms do not issue SQL commands themselves. This keeps the same rules in place whether an operation starts in the desktop app or in the Setup tool.

For reads, services can use their in-memory snapshot instead of querying SQL for every request. When data changes, the database is updated first and the cache is then refreshed. The database remains the persistent source of truth; the cache is there to make common lookups quicker.

### Main responsibilities

- **WinForms (`TvProgrammeSchedule.WinForms`)** – Provides the login window, dashboard, schedule timeline, catalogue pages, administration screens and settings. It handles presentation and user interaction, then calls Core services. It does not access SQL directly.
- **Services (`TvProgrammeSchedule.Core/Services`)** – Coordinate the application operations. Services such as `ScheduleService`, `ProgrammeService`, `SeriesService`, `GenreService`, `ChannelService` and `UserService` validate requests, enforce permissions and apply the scheduling and catalogue rules.
- **Data access (`TvProgrammeSchedule.Core/Data`)** – Uses the `TvScheduleContext` Entity Framework Core context, repositories and database helpers to communicate with SQL Server. The schedule lock is also handled here so concurrent schedule changes are coordinated by the database.
- **Data structures (`TvProgrammeSchedule.Core/DataStructures`)** – Keep in-memory copies of frequently accessed records. The project uses AVL trees for ordered data and hash tables for ID-based lookups, managed through `SnapshotCache<T>` and `WriteLock`.
- **Security (`TvProgrammeSchedule.Core/Security`)** – Contains password hashing, password and username validation, and the `.env` loader. Passwords are stored as hashes rather than plain text.
- **Catalogue integrations (`TvProgrammeSchedule.Core/Api` and `Services`)** – Handles TMDB requests, versioned catalogue manifests, imports and the optional Gemini-powered import agent.
- **Setup (`TvProgrammeSchedule.Setup`)** – A command-line entry point for validating tokens, previewing imports, seeding manifests and refreshing ratings. It reuses the Core services rather than implementing a separate set of catalogue rules.
- **Tests (`TvProgrammeSchedule.Tests`)** – Exercises the Core logic, data structures, validation, authentication, scheduling rules and catalogue workflows using MSTest and test doubles where appropriate.

### In-memory data structures

The services keep a snapshot of frequently used records in memory. This reduces repeated database reads, while SQL Server remains the source of truth for saved data. A successful write is committed to SQL before the in-memory copy is updated.

| Data | Structure | Why it is used |
| --- | --- | --- |
| Broadcasts | `ScheduleAvlTree`, ordered by channel and start date-time, plus an ID hash table | Supports ordered schedule lookups and efficient checks around a proposed broadcast slot. |
| Programmes | `ProgrammeAvlTree`, keyed by ID | Keeps programme lookups balanced as the catalogue grows. |
| Channels, genres, series and users | Hash tables with separate chaining, built on `IntHashTable` | Provides direct lookup by record ID. |

Each structure is managed through `SnapshotCache<T>`, which coordinates reloads and writes. Its `SemaphoreSlim` gate allows only one change or reload at a time, including the database operation. A separate `WriteLock` protects the in-memory table: multiple readers can access it together, while a writer gets exclusive access. That table lock is held only briefly and is not held across an `await`.

The lock order is always the cache gate followed by the table lock. Callers receive copies of records rather than references to objects inside the shared cache. If a refresh fails, the previous snapshot is retained. If SQL has accepted a change but the cache cannot be refreshed, the cache is discarded and rebuilt on the next read.

The in-memory cache belongs to one running application instance. To prevent two users on different computers from booking the same slot at the same time, schedule changes also use a SQL Server application lock, as described in [section 14](#14-scheduling-rules-and-data-rules).
---

## 17. Project structure

```
TvProgrammeSchedule/
├── TvProgrammeSchedule.slnx          Solution file
├── .env.example                      Template for your local .env (copy to .env)
├── CatalogueManifests/               Versioned TMDB title lists
│   ├── channelguru-v1.json             Full catalogue (200 / 30 / 300)
│   └── channelguru-sample-v1.json      Small sample (12 / 3 / 8)
├── References/                       Reference documents
├── project_management/               Team records: minutes, stand-ups, sprint reports, charter
│
├── TvProgrammeSchedule.Core/
│   ├── Api/                          TMDB client, request models, match criteria
│   ├── Data/                         EF context, schedule lock, SQL scripts
│   │   └── TvProgrammeSchedulingSystem.sql     New-install script
│   ├── DataStructures/               AVL trees, hash tables, SnapshotCache, WriteLock
│   ├── Models/                       Channel, Genre, Programme, Series, Schedule, users, ...
│   ├── Security/                     PasswordHasher, validators, EnvFile
│   └── Services/                     Business logic, TMDB import, AI agent
│
├── TvProgrammeSchedule.WinForms/
│   ├── Program.cs                    Start-up sequence
│   ├── appsettings.json              Connection string
│   ├── Assets/                       Icon, 29 default genre images, UI icons
│   ├── Artwork/                      Image loading, caching and editing
│   ├── Forms/                        All windows, pages, dialogs and animations
│   └── Preferences/                  Per-computer settings
│
├── TvProgrammeSchedule.Setup/        Console tool (manifests, seeding, rating refresh)
└── TvProgrammeSchedule.Tests/        MSTest suite (70 test files)
```

---

## 18. Files the app creates on your computer

All under `%LOCALAPPDATA%\ChannelGuru\` (usually `C:\Users\<you>\AppData\Local\ChannelGuru\`):

| Path | What it is | Safe to delete? |
| --- | --- | --- |
| `preferences.json` | Your settings (device options, and per-account options scoped by database and user) | Yes; defaults return |
| `agent-runs.jsonl` | One JSON line per AI agent run | Yes; it is only a log |
| `imageCache\tmdb\w780\` | Downloaded TMDB artwork, capped at 128 MB (least recently used files are pruned) | Yes, or use **Clear local cache**; images are downloaded again as needed |

The log and the cache are per computer, not shared between team members.

---

## 19. Run the tests

```powershell
dotnet test
```

This runs everything that needs **no network and no keys**. It uses MSTest, an in-memory EF Core database, and fake TMDB and Gemini services. Tests that need a live service or a real SQL Server are **skipped** unless you turn them on in the same PowerShell window. The settings below last only for that window.

| To also run | Set this first | Note |
| --- | --- | --- |
| Live Gemini tests | `$env:RUN_LIVE_GEMINI = "1"` | Uses your Gemini key and quota |
| Live TMDB tests | `$env:RUN_LIVE_TMDB = "1"` | Uses your TMDB token; the full load test takes about a minute |
| SQL Server tests, including the end-to-end import tests | `$env:TVSCHEDULE_TEST_SQLSERVER = "Server=(localdb)\MSSQLLocalDB;Database=ChannelGuruTest;Integrated Security=True;TrustServerCertificate=True"` | See below |

For the SQL Server setting, use a test database name such as `ChannelGuruTest`, **never** `TvProgrammeSchedulingSystem` or `master`: some tests create their tables and test rows in that database. The end-to-end import tests use only the server part; they create their own `ChannelGuruAgentE2E_...` database from the SQL script and delete it when they finish.

To run one group only:

```powershell
dotnet test TvProgrammeSchedule.Tests --filter "FullyQualifiedName~AgentImportEndToEndTests"
```

### What the tests cover

Authentication, lockout and password hashing; user, role and permission rules; the AVL tree and every hash table (including brute-force checks and concurrency stress tests); the snapshot cache and write lock; schedule overlap and database-lock behaviour; programme, series, genre and channel rules; artwork storage and upgrade scripts; the TMDB client (retries, token validation, concurrency); manifests, imports and seeding; the AI agent, its tool-call limit and its run log; `.env` loading; and user-facing error messages.

---

## 20. Troubleshooting

| What you see | Cause | Fix |
| --- | --- | --- |
| "Database error", or SSMS "error: 50 - Local Database Runtime error... SQL Server process failed to start" | The LocalDB instance is stuck, or was started from another Windows session (for example a tool or test runner) that your app cannot use | Run `sqllocaldb stop MSSQLLocalDB`, then try again. If it still fails, run `sqllocaldb start MSSQLLocalDB` and check `sqllocaldb info MSSQLLocalDB` says Running |
| "Cannot open database TvProgrammeSchedulingSystem" | The database was never created | Run the SQL script ([section 6](#6-create-the-database)) |
| The script stops with "Run this only on a new, empty TvProgrammeSchedulingSystem database." | The tables already exist | Nothing to do, or drop the database and run the script again |
| "Database upgrade required" at start-up | The database was created with an older script | Drop the database and run the current script ([Starting again from empty](#starting-again-from-empty)) |
| "Catalogue schema is incomplete. Run TvProgrammeSchedulingSystem.sql..." in Catalogue Manager | The database was made with an older script | Drop it and run the current script |
| "Configuration error: Connection string 'TvScheduleDatabase' was not found" | `appsettings.json` is missing from the build folder or has no connection string | Rebuild the WinForms project |
| Run AI Agent is greyed out; "Gemini: no key configured" | No Gemini key found | Add `GEMINI_API_KEY` to `.env` and restart the app. **Run without AI** still works |
| "GEMINI_REASONING_EFFORT must be blank or low in .env." | An unsupported value in `.env` | Set it to blank or `low` |
| "Gemini's free quota is used up for now" / "rate-limited or its quota is exhausted" | The free daily request limit is reached | Try again later, or use **Run without AI** |
| "Gemini is temporarily unavailable (HTTP 503)" | Google's service is busy | Try again in a few minutes |
| "Missing token in .env", "Token rejected" or TMDB HTTP 401 | The token is missing, wrong, or the short API Key was used | Put the **API Read Access Token** (starts with `eyJ`) in `.env` and **restart the app** |
| TMDB HTTP 429 or "TMDB is temporarily limiting requests" | You hit TMDB's rate limit | Wait and retry |
| "Could not contact TMDB" | No internet, or a firewall blocks the request | Check your connection |
| "The request timed out" / "Operation cancelled" during an import | Slow network or cancelled run | Check **Import History** before retrying; a commit that already completed is not undone |
| Setup tool: "Could not find TvProgrammeSchedule.WinForms/appsettings.json. Run from the solution root." | The command ran from another folder | `cd` to the repository root and run it again |
| Setup tool connects to the wrong server | `appsettings.Local.json` holds another server name | Fix it as described in [section 7](#7-connection-string-and-configuration-files) |
| "This channel already has a programme scheduled in that time slot." | Overlap on that channel | Choose another time or channel |
| Cannot schedule an episode; message about the series' dates | The date is outside the series' licence window | Change the date, or an Admin extends the series' start and end dates |
| "Set the programme's duration on the Programmes page before scheduling it." | The programme has no duration | Edit the programme and set its running time |
| "Another user is changing the schedule. Please try again." | Another user's schedule change held the lock for over 5 seconds | Try again |
| Sign-in refused even with the right password | That username is timed out after 3 wrong attempts | Wait 30 seconds, or restart the app |
| `git status` lists `.env` | `.env` is not ignored | Check `.gitignore` and run `git check-ignore -v .env`; never commit the file |

---

## 21. Security notes

- **Passwords** are stored as `PBKDF2-SHA256-v1$600000$<salt>$<hash>` with a 16-byte random salt, a 32-byte hash and 600,000 iterations. Plain passwords are never stored or logged. Legacy plain-text or old-format values are upgraded automatically at start-up.
- **Lockout**: 3 failed attempts lock a username for 30 seconds, case-insensitively. The lockout is in memory and per running app.
- **Role checks** run in the service layer as well as in the UI, so hiding a button is not the only protection.
- **Secrets** (`.env`, API keys) stay on your computer. The AI run log holds no keys or tokens. Treat anything you paste into the AI description box as sent to Google.
- **Database errors** are translated into plain messages; provider text is never shown in dialogs.
- **The Tommy account** (`Tommy` / `12345678`) is a shared demo Admin for coursework testing only. Do not reuse it or its password anywhere real. If the application is ever used beyond testing, replace the demo account and its credentials.
- **LocalDB connection** uses Windows integrated security with `TrustServerCertificate=True`, appropriate for a local development database only.

---

## Team

CST2550 group project, group **Channel Guru**.

| Name | Role |
| --- | --- |
| Jasveer Poorunsing | Scrum Master |
| Bhavish Fowdur | Secretary |
| Adarsh (Hansraj) Choytun | Developer |
| Preetish Pudaruth | Developer |
| Deevyesh Ujoodha | Tester |

Meeting minutes, stand-up records, sprint reports, burndown and Gantt charts, and the team charter are in [`project_management/`](project_management/README.md).

---

## Acknowledgements and data attribution

- Catalogue metadata, audience ratings and artwork come from **[The Movie Database (TMDB)](https://www.themoviedb.org/)**. *This product uses the TMDB API but is not endorsed or certified by TMDB.*
- AI import proposals use **Google Gemini**, orchestrated with **Microsoft Semantic Kernel**.
- Interface icons are from **[Lucide](https://lucide.dev/)**, with portions derived from Feather by Cole Bemis. See Lucide for its open-source license.
- Built with **.NET and Windows Forms**, **Entity Framework Core**, and **SQL Server**.
