# ContentFactory Solution Skeleton Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Dựng khung `ContentFactory.sln` (.NET 11) đúng sơ đồ AGENT.md §3, build và test xanh, chưa có nghiệp vụ.

**Architecture:** Modular Clean Architecture: 4 module × Domain/Application/Infrastructure, Shared BuildingBlocks + Persistence.Abstractions (interface trung lập, không phụ thuộc provider) + Persistence.MariaDb (cài đặt: Dapper + MySqlConnector + DbUp), Shell.Wpf là composition root (Generic Host + CommunityToolkit.Mvvm) và là nơi duy nhất chọn provider database qua DI. Module chỉ phụ thuộc Abstractions, nên thêm provider khác (PostgreSQL, SQL Server…) = thêm project `Persistence.Xxx` + đổi một dòng đăng ký. Chiều phụ thuộc được khóa bằng test đọc `.csproj`.

**Tech Stack:** .NET SDK 11.0.101, WPF, CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.Hosting 11.0.1, Dapper 2.1.100, MySqlConnector 2.6.2, dbup-mysql 6.1.0, xunit.v3 4.0.4.

**Spec:** `docs/superpowers/specs/2026-12-19-solution-skeleton-design.md`

## Global Constraints
- Mọi đường dẫn tính từ `D:\Projects\ContentFactory`.
- Solution file dạng `.sln`: `dotnet new sln -n ContentFactory --format sln`.
- `Directory.Build.props`: `TargetFramework=net11.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`. Shell.Wpf và test của nó override `net11.0-windows` + `UseWPF=true`.
- `Directory.Packages.props` (central package management), đúng các phiên bản ở Tech Stack; thêm `Microsoft.NET.Test.Sdk 18.13.0`, `xunit.runner.visualstudio 4.0.2`, `Microsoft.Extensions.Configuration.UserSecrets 11.0.1`, `Microsoft.Extensions.Configuration 11.0.1` khi cần.
- MySqlConnector ghim **2.6.2** (dbup-mysql build trên 2.x).
- Không có EF Core, không có `Google.GenAI` ở phase này.
- Không ghi connection string/API key vào `appsettings.json`; khóa cấu hình: `ConnectionStrings:ContentFactory`, đọc qua User Secrets / biến môi trường.
- Không commit (repo git là `D:\Projects`, dùng chung với project khác — người dùng chưa yêu cầu commit).

## Review Focus
1. Thiếu connection string → app vẫn khởi động; chỉ khi mở kết nối mới báo `InvalidOperationException` nêu rõ khóa `ConnectionStrings:ContentFactory` (test ở Task 3).
2. Cùng chữ tiếng Việt dạng NFC và NFD → cùng hash (test ở Task 2).
3. Đọc `Result<T>.Value` khi thất bại → ném `InvalidOperationException`, không trả `default` (test ở Task 2).
4. Một module tham chiếu module khác, module tham chiếu thẳng `Persistence.MariaDb` (thay vì Abstractions), hoặc Shell tham chiếu Domain → test kiến trúc đỏ (Task 1).
5. Container DI bị thiếu đăng ký → phát hiện ngay khi build provider (`ValidateOnBuild`) (test ở Task 4).

---

### Task 1: Solution, projects, tham chiếu và test kiến trúc

**Files:**
- Create: `ContentFactory.sln`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore` (template `dotnet new gitignore`)
- Create (classlib, xóa `Class1.cs`): `Modules/{Campaigns,PromptEngine,ContentGeneration,PublishingExport}/ContentFactory.{Module}.{Domain,Application,Infrastructure}/…csproj`, `Shared/ContentFactory.BuildingBlocks/`, `Shared/ContentFactory.Persistence.Abstractions/`, `Shared/ContentFactory.Persistence.MariaDb/`
- Create: `Shell.Wpf/Shell.Wpf.csproj` (`dotnet new wpf`, AssemblyName `ContentFactory.Shell.Wpf`)
- Test: `tests/ContentFactory.ArchitectureTests/DependencyRulesTests.cs`

**Interfaces:**
- Produces: quy tắc tham chiếu (ProjectReference) sau, các task sau phải giữ đúng:
  - BuildingBlocks → (không)
  - Persistence.Abstractions → BuildingBlocks
  - Persistence.MariaDb → Persistence.Abstractions
  - {M}.Domain → BuildingBlocks
  - {M}.Application → {M}.Domain
  - {M}.Infrastructure → {M}.Application, Persistence.Abstractions
  - Shell.Wpf → mọi {M}.Application, mọi {M}.Infrastructure, Persistence.MariaDb
  - Không module nào tham chiếu module khác; không project nào ngoài Shell.Wpf tham chiếu Persistence.MariaDb.

- [ ] **Step 1: Tạo sln, props, các project rỗng và ProjectReference theo bảng trên; thêm tất cả vào sln.**
- [ ] **Step 2: Viết test `DependencyRulesTests`** — đọc mọi `*.csproj` dưới thư mục solution (tìm ngược lên từ `AppContext.BaseDirectory` tới file `ContentFactory.sln`), lấy tên project từ `ProjectReference`. Một `[Theory]` với dữ liệu là bảng ở trên: `Assert.Equal(expectedRefs.Order(), actualRefs.Order())` cho từng project (khớp chính xác, không thừa, không thiếu). Thêm `[Fact] Every_project_is_covered` khẳng định số `.csproj` ngoài `tests/` = 16.
- [ ] **Step 3: Chạy** `dotnet test tests/ContentFactory.ArchitectureTests` — Expected: PASS. Thử tạm thêm `Campaigns.Infrastructure → PromptEngine.Domain` → FAIL, rồi bỏ.
- [ ] **Step 4: Chạy** `dotnet build ContentFactory.sln` — Expected: `0 Warning(s) 0 Error(s)`.

### Task 2: BuildingBlocks

**Files:**
- Create: `Shared/ContentFactory.BuildingBlocks/Results/{Error.cs,Result.cs}`, `Hashing/{IContentHasher.cs,Sha256ContentHasher.cs}`, `Jobs/{JobEnvelope.cs,IJobQueue.cs}`, `Outbox/OutboxMessage.cs`
- Test: `tests/ContentFactory.BuildingBlocks.Tests/{ResultTests.cs,Sha256ContentHasherTests.cs}`

**Interfaces:**
- Produces:
  - `public sealed record Error(string Code, string Message) { public static readonly Error None; }`
  - `public class Result { bool IsSuccess; bool IsFailure; Error Error; static Result Success(); static Result Failure(Error error); static Result<T> Success<T>(T value); static Result<T> Failure<T>(Error error); }`
  - `public sealed class Result<T> : Result { T Value { get; } }` — ném `InvalidOperationException` khi `IsFailure`.
  - `public interface IContentHasher { string Hash(string content); }` — `Sha256ContentHasher`: `content.Normalize(NormalizationForm.FormC)` → UTF-8 → SHA-256 → hex chữ thường (64 ký tự). `ArgumentNullException` khi null.
  - `public sealed record JobEnvelope(Guid Id, string Type, string Payload, string IdempotencyKey, DateTimeOffset CreatedAt);`
  - `public interface IJobQueue { ValueTask EnqueueAsync(JobEnvelope job, CancellationToken cancellationToken); }`
  - `public sealed record OutboxMessage(Guid Id, string Type, string Payload, DateTimeOffset OccurredAt, DateTimeOffset? ProcessedAt);`
  - Clock: dùng `TimeProvider` của .NET (không định nghĩa type mới).

- [ ] **Step 1: Viết test**
  - `Success_has_no_error`: `Result.Success().Error == Error.None`, `IsSuccess`.
  - `Failure_requires_real_error`: `Result.Failure(Error.None)` ném `ArgumentException`.
  - `Value_on_failure_throws`: `Assert.Throws<InvalidOperationException>(() => Result.Failure<int>(new Error("x","y")).Value)`.
  - `Value_on_success_returns_value`: `Result.Success(42).Value == 42`.
  - `Hash_known_vector`: `Hash("abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"`.
  - `Hash_nfc_and_nfd_equal`: `Hash("Việt".Normalize(FormC)) == Hash("Việt".Normalize(FormD))`.
  - `Hash_null_throws`: `ArgumentNullException`.
- [ ] **Step 2: Chạy** `dotnet test tests/ContentFactory.BuildingBlocks.Tests` — Expected: FAIL (biên dịch lỗi, type chưa có).
- [ ] **Step 3: Cài đặt các type ở Interfaces.**
- [ ] **Step 4: Chạy lại** — Expected: PASS 7/7.

### Task 3: Persistence.Abstractions + Persistence.MariaDb

**Files:**
- Create: `Shared/ContentFactory.Persistence.Abstractions/{IDbConnectionFactory.cs,IDatabaseMigrator.cs,MigrationScriptSource.cs,PersistenceConfiguration.cs}` — không package nào ngoài BCL (`System.Data.Common`).
- Create: `Shared/ContentFactory.Persistence.MariaDb/{MySqlConnectionFactory.cs,DbUpDatabaseMigrator.cs,DependencyInjection.cs}`
- Test: `tests/ContentFactory.Persistence.MariaDb.Tests/MySqlConnectionFactoryTests.cs`

**Interfaces:**
- Consumes: `Result`, `Error` (Task 2).
- Produces (Abstractions — provider-neutral, module chỉ dùng phần này):
  - `public static class PersistenceConfiguration { public const string ConnectionStringName = "ContentFactory"; }`
  - `public interface IDbConnectionFactory { Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken); }`
  - `public interface IDatabaseMigrator { Result Migrate(); }`
  - `public sealed record MigrationScriptSource(Assembly Assembly)` — mỗi module tự `AddSingleton(new MigrationScriptSource(asm))`; migrator nhận `IEnumerable<MigrationScriptSource>`.
- Produces (MariaDb — cài đặt):
  - `MySqlConnectionFactory` (internal sealed) đọc `IConfiguration.GetConnectionString("ContentFactory")` **lúc gọi**, rỗng/khoảng trắng → `InvalidOperationException("Missing connection string 'ConnectionStrings:ContentFactory'. Set it with dotnet user-secrets or an environment variable.")`.
  - `DbUpDatabaseMigrator` (internal sealed): `DeployChanges.To.MySqlDatabase(cs).WithScriptsEmbeddedInAssemblies(assemblies).LogToNowhere().Build().PerformUpgrade()`; thất bại → `Result.Failure(new Error("Database.MigrationFailed", ex.Message))`.
  - `public static IServiceCollection AddMariaDbPersistence(this IServiceCollection services)` — đăng ký `IDbConnectionFactory`, `IDatabaseMigrator` dạng singleton; Không chạy migrate lúc khởi động.

- [ ] **Step 1: Viết test**
  - `Missing_connection_string_throws_clear_message`: cấu hình rỗng → `OpenConnectionAsync` ném `InvalidOperationException`, message chứa `ConnectionStrings:ContentFactory`.
  - `Whitespace_connection_string_throws`: giá trị `"  "` → như trên.
  - `Registers_abstractions`: `new ServiceCollection().AddSingleton<IConfiguration>(emptyConfig).AddMariaDbPersistence().BuildServiceProvider(validateOnBuild)` resolve được `IDbConnectionFactory` và `IDatabaseMigrator` (test dùng interface, không dùng type cài đặt).
- [ ] **Step 2: Chạy** `dotnet test tests/ContentFactory.Persistence.MariaDb.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt theo Interfaces** (package: Dapper, MySqlConnector, dbup-mysql, Microsoft.Extensions.Configuration.Abstractions, Microsoft.Extensions.DependencyInjection.Abstractions).
- [ ] **Step 4: Chạy lại** — Expected: PASS 3/3.

### Task 4: Module DI + Shell.Wpf composition root

**Files:**
- Create: `Modules/{M}/ContentFactory.{M}.Infrastructure/DependencyInjection.cs` (×4)
- Create: `Shell.Wpf/CompositionRoot.cs`, `Shell.Wpf/ViewModels/MainViewModel.cs`, `Shell.Wpf/appsettings.json`
- Modify: `Shell.Wpf/App.xaml` (bỏ `StartupUri`), `Shell.Wpf/App.xaml.cs`, `Shell.Wpf/MainWindow.xaml(.cs)`, `Shell.Wpf/Shell.Wpf.csproj` (UserSecretsId, copy appsettings.json)
- Test: `tests/ContentFactory.Shell.Wpf.Tests/CompositionRootTests.cs` (`net11.0-windows`)

**Interfaces:**
- Consumes: `AddMariaDbPersistence()` (Task 3).
- Produces:
  - `public static IServiceCollection Add{M}Module(this IServiceCollection services, IConfiguration configuration)` cho M ∈ {Campaigns, PromptEngine, ContentGeneration, PublishingExport} — thân rỗng, trả `services`.
  - `public static IServiceCollection AddContentFactory(this IServiceCollection services, IConfiguration configuration)` trong `CompositionRoot`: `AddMariaDbPersistence()` (dòng duy nhất chọn provider database), 4 `Add{M}Module`, `TimeProvider.System` singleton, `MainViewModel` + `MainWindow` transient.
  - `public partial class MainViewModel : ObservableObject` với `[ObservableProperty] string title = "ContentFactory";`.
  - `App`: `OnStartup` → `Host.CreateApplicationBuilder()`, `Configuration.AddUserSecrets<App>(optional: true)`, `Services.AddContentFactory(...)`, `StartAsync`, resolve `MainWindow` (DataContext = `MainViewModel` qua constructor) và `Show()`; `OnExit` → `StopAsync` + `Dispose`.
  - `appsettings.json` chỉ có `{ "Logging": … }`, không có `ConnectionStrings`.

- [ ] **Step 1: Viết test**
  - `Container_is_valid`: `new ServiceCollection().AddContentFactory(new ConfigurationBuilder().Build()).BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true })` không ném; resolve `MainViewModel` khác null, `Title == "ContentFactory"`.
  - `Appsettings_has_no_secrets`: đọc `appsettings.json` của Shell, `Assert.DoesNotContain("ConnectionStrings", text)`.
- [ ] **Step 2: Chạy** `dotnet test tests/ContentFactory.Shell.Wpf.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt theo Interfaces.**
- [ ] **Step 4: Chạy lại** — Expected: PASS 2/2. Cập nhật test kiến trúc (Task 1) để bỏ qua project trong `tests/` nếu chưa.
- [ ] **Step 5: Kiểm tra toàn bộ**: `dotnet build ContentFactory.sln` → `0 Warning(s) 0 Error(s)`; `dotnet test ContentFactory.sln` → tất cả PASS; chạy `dotnet run --project Shell.Wpf` → cửa sổ "ContentFactory" mở được khi **không** có connection string, đóng app thoát sạch.
