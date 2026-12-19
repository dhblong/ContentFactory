# Settings Module Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** config.xml (CDATA, plain text) next to the exe as the app's settings store, with an in-app MariaDB configuration window.

**Architecture:** New module `Modules/Settings` (Domain/Application/Infrastructure). A custom configuration source exposes config.xml as `Section:Key`; Persistence.MariaDb builds its connection string from section `Database` unless `ConnectionStrings:ContentFactory` overrides it. Saving reloads the source and re-initialises the main view.

**Tech Stack:** .NET 11, System.Xml.Linq, Microsoft.Extensions.Configuration 11.0.1, MySqlConnector 2.6.2 (`MySqlConnectionStringBuilder`), CommunityToolkit.Mvvm, xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-19-settings-module-design.md`

## Global Constraints
- Root element `ContentFactory`; file name `config.xml`; path `AppContext.BaseDirectory` (injectable for tests).
- Section `Database`, keys `Server`, `Port`, `Database`, `UserName`, `Password`; port default 3306, valid 1–65535.
- No encryption. No User Secrets. Env vars and command line override config.xml.
- UI text Vietnamese. Shell never references `*.Domain`, MySqlConnector, Dapper, DbUp.
- TreatWarningsAsErrors stays on; no commits (shared git root `D:\Projects`).

## Review Focus
1. Value containing `]]>` (once, repeated, at start/end) → round-trips exactly, file stays valid XML.
2. Hand-edited/broken config.xml → app opens, problem shown, save keeps `config.xml.bak`.
3. Password with `;`, `"`, `'`, spaces → connection string still parses to the same password.
4. Saving the Database section → other sections and unknown keys kept.
5. Save while DB unreachable → settings still saved, main view shows failure + Thử lại, no freeze.

---

### Task 1: Settings Domain + XmlSettingsFile (CDATA)
**Files:** create `Modules/Settings/ContentFactory.Settings.{Domain,Application,Infrastructure}` (+ sln, refs per architecture rules), `Domain/DatabaseSettings.cs`, `Domain/SettingsErrors.cs`, `Infrastructure/XmlSettingsFile.cs`; test project `tests/ContentFactory.Settings.Tests`; `ArchitectureTests` Modules list += `Settings`.

**Interfaces – Produces:**
- `DatabaseSettings.Create(string server, int port, string database, string userName, string? password) → Result<DatabaseSettings>`
- `sealed class XmlSettingsFile(string path)`: `IReadOnlyDictionary<string,string> Values` (keys `Section:Key`), `string? LoadError`, `void Load()`, `Result SaveSection(string section, IReadOnlyDictionary<string,string> values)`, `event Action? Changed`.

- [ ] Tests (RED): `DatabaseSettingsTests` (required fields, port bounds, trims server/db/user, password kept verbatim); `XmlSettingsFileTests`: round-trip of `ab]]>cd`, `]]>]]>`, `]]>` at both ends, `<&"'`, `"  spaces  "`, Vietnamese+emoji; raw file contains `<![CDATA[`; empty vs missing; `\0` rejected and file unchanged; other sections preserved; missing file → empty, no error; broken file → `LoadError` set, values empty, save writes `.bak`; no `.tmp` left; `\r\n` reads as `\n`; `Changed` raised after save.
- [ ] Implement; architecture tests updated and green.

### Task 2: Application service + configuration source
**Files:** `Application/ISettingsService.cs`, `Application/SettingsService.cs`, `Application/Contracts/DatabaseSettingsDto.cs`, `Application/ISettingsStore.cs`, `Application/IDatabaseConnectionChecker.cs`; `Infrastructure/XmlSettingsConfigurationSource.cs` (+ `AddXmlSettings(this IConfigurationBuilder, XmlSettingsFile)`), `Infrastructure/XmlSettingsStore.cs`, `Infrastructure/DatabaseConnectionChecker.cs`, `Infrastructure/DependencyInjection.cs` (`AddSettingsModule(services, XmlSettingsFile)`).
Persistence.Abstractions: `DatabaseEndpoint(string Server, int Port, string Database, string UserName, string Password)`, `IDatabaseConnectionTester.TestAsync(DatabaseEndpoint, CancellationToken) → Task<Result>`, `DatabaseSettingsKeys` (section + key constants), `PersistenceErrors.NotConfiguredCode`.

**Produces:** `ISettingsService`: `DatabaseSettingsDto GetDatabase()`, `string? FileProblem`, `Task<Result> TestDatabaseAsync(DatabaseSettingsDto, CancellationToken)`, `Result SaveDatabase(DatabaseSettingsDto)`; `DatabaseSettingsDto(string Server, int Port, string Database, string UserName, string Password)`.

- [ ] Tests (RED): service validates before test/save (invalid → no checker call, nothing written); save writes section `Database`; GetDatabase defaults (port 3306) when unset; configuration source exposes `Database:Server` and reflects a save without rebuilding (reload token fires).
- [ ] Implement.

### Task 3: Persistence reads the Database section; connection tester
**Files:** `Persistence.MariaDb/ConnectionStringReader.cs`, `MySqlConnectionTester.cs`, `DependencyInjection.cs`, migrator NotConfigured code.

- [ ] Tests (RED) in `Persistence.MariaDb.Tests`: builds from section; `ConnectionStrings:ContentFactory` wins; password `a;b"c' d` survives (parse back with builder); neither → migrator error code `PersistenceErrors.NotConfiguredCode`; tester on `127.0.0.1:1` fails fast with message; tester success against `CF_TEST_MARIADB` (skipped when unset).
- [ ] Implement (`MySqlConnectionStringBuilder`, `ConnectionTimeout = 5` for the tester).

### Task 4: Shell — remove User Secrets, wire config.xml, settings window
**Files:** `ShellHost.cs` (`CreateBuilder(string[] args, string? settingsPath = null)`, drop user secrets, add XML source before env vars), `Shell.Wpf.csproj` (drop UserSecretsId, refs to Settings.Application/Infrastructure), `CompositionRoot.cs`, `Startup/DatabaseStartup.cs` (no IConfiguration; NotConfigured from error code), `ViewModels/DatabaseSettingsViewModel.cs`, `Views/DatabaseSettingsWindow.xaml(.cs)`, `Services/IDialogService.ShowDatabaseSettings()`, `MainWindow.xaml` (menu + button), `MainViewModel` (`OpenDatabaseSettingsCommand` → re-init on save), `.gitignore`.

- [ ] Tests (RED): ShellHost reads config.xml from given path, env var overrides it, no user-secrets source; DatabaseStartup NotConfigured message mentions "Cấu hình MariaDB"; VM loads values, Test shows success/failure text, Save with invalid input shows error and stays open, Save success closes and main re-initialises to Ready; CompositionRoot resolves new services.
- [ ] Implement; full build 0/0, full suite green; UI smoke against temp MariaDB: empty config → open window → enter → Kiểm tra → Lưu → campaign list shown; config.xml on disk uses CDATA.
