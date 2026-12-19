# Settings module — design

**Intent.** All app configuration lives in one readable file, `config.xml`, next to the exe (build output folder). The user enters the MariaDB connection inside the app instead of running `dotnet user-secrets`. Values are plain text (no encryption — user's explicit decision, overriding AGENT.md §1 "bảo mật"), each wrapped in `<![CDATA[...]]>`.

**Goals**
- `config.xml` in `AppContext.BaseDirectory`; one element per section, one child per key, value in CDATA.
- In-app "Cấu hình MariaDB" window: Máy chủ, Cổng (default 3306), Tên database, Tài khoản, Mật khẩu (show/hide), buttons *Kiểm tra kết nối* and *Lưu*.
- Saving reconnects and migrates immediately — no restart.
- Sections extensible (Gemini key etc. later) without changing the file format.

**Non-goals.** Encryption; editing other settings in the UI; auto-creating the database; watching the file for manual edits while the app runs.

**Anti-goals.** A value that corrupts the XML; a crash on a broken/hand-edited file; losing other sections when one section is saved; a password containing `;` or `"` breaking the connection string.

## Value handling (CDATA)
- Every value written as CDATA. A value containing `]]>` is split into consecutive CDATA nodes (`ab]]>cd` → `<![CDATA[ab]]]]><![CDATA[>cd]]>`); reading concatenates them.
- Characters XML cannot hold (e.g. `\0`, other C0 controls except tab/CR/LF, lone surrogates) → save rejected with a clear error; file untouched.
- Empty value = empty CDATA; missing element = not set.
- XML normalises line endings inside CDATA, so `\r\n` reads back as `\n` (documented; settings are single-line today).
- Leading/trailing spaces, `<`, `&`, quotes, Vietnamese, emoji round-trip exactly.
- Write is atomic: temp file then replace. A broken `config.xml` does not crash the app: it loads as empty, the problem is shown, and the first save copies the broken file to `config.xml.bak` before overwriting.

## Configuration precedence
config.xml < environment variables < command line. **User Secrets removed** (the user asked for everything in config.xml). Persistence reads `ConnectionStrings:ContentFactory` if set (env override, tests), else builds the connection string from section `Database` (`Server`, `Port`, `Database`, `UserName`, `Password`) with the provider's own builder, so special characters are escaped.

## Approaches considered
1. **Configuration provider over config.xml (chosen).** A custom `IConfigurationSource` exposes `Section:Key`; persistence keeps reading `IConfiguration`, so no module changes. Saving reloads the provider.
2. Settings service queried directly by persistence — couples Persistence to the Settings module, breaks the dependency direction.
3. Built-in `AddXmlFile` — reads CDATA fine but cannot write, and gives no control over the broken-file case.

## Structure
- `Modules/Settings/{Domain,Application,Infrastructure}` — same layering rules as other modules.
- Domain: `DatabaseSettings` validation (server, database, user required; port 1–65535).
- Application: `ISettingsService` (get / test / save database settings), ports `ISettingsStore`, `IDatabaseConnectionChecker`.
- Infrastructure: `XmlSettingsFile` (CDATA read/write), configuration source, store, checker adapter.
- Persistence.Abstractions: `DatabaseEndpoint`, `IDatabaseConnectionTester`, `DatabaseSettingsKeys`, `PersistenceErrors.NotConfigured`. Persistence.MariaDb implements the tester (5 s connect timeout) and the section→connection-string mapping.
- Shell: menu *Cài đặt → Cấu hình MariaDB…*, button beside the "not configured/failed" message; after save, main view re-initialises.

`config.xml` and `config.xml.bak` added to `.gitignore`.
