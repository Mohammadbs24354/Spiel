# Spiel – Offline Geografie-Quiz

Spiel is a Windows Forms quiz built for .NET Framework 4.7.2.

## Local and offline data

- The game uses SQLite; MySQL and MariaDB are not required.
- On first launch, the database and its initial question set are created automatically.
- The database is stored per Windows user at `%LOCALAPPDATA%\Spiel\spiel.db`.
- Player profiles, results, achievements, and recent game history remain on that computer.
- Players can export a SQLite backup and restore a backup after integrity and question-bank validation; the current database is preserved as a safety copy before restore.
- Three difficulty levels change the answer timer (30 / 20 / 12 seconds); hard mode doubles earned points.
- The selected difficulty is saved with each result and shown in recent game history.
- The database is kept outside the application folder so normal application updates do not overwrite player progress.
- No internet connection is required to play.

## Build

The project targets Windows x64 and .NET Framework 4.7.2.

1. Restore the NuGet packages listed in `spiel/packages.config`.
2. Build `spiel/spiel.csproj` in Release configuration.
3. Keep `e_sqlite3.dll` beside `spiel.exe` when running the application.

The GitHub Actions workflow builds an offline portable ZIP and runs a database startup/restart smoke test. Test marker files are removed before the ZIP is packaged.

## Database self-test

Run the executable with:

```powershell
spiel.exe --self-test
```

The self-test initializes the local database, checks that the question bank is complete, and exits without opening the game window. Running it again checks that initialization does not duplicate the seed data.

## Current content

The bundled question bank contains 80 questions across North America, South America, Europe, Africa, Asia, and Oceania, with four answer choices per question. The game applies additive question-bank updates on startup, so existing local databases receive the new continents without losing player profiles or results. The menu's “Alle Fragen” option includes all bundled questions.

## Packaging status

The current CI output is a portable offline ZIP. A user-friendly Windows installer (Setup EXE), shortcuts, and uninstall behavior will be added after gameplay and database testing are complete.
