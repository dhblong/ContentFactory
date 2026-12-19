# ContentFactory — Solution Skeleton (Phase A) — Short Design

## Intent
Dựng khung solution đúng sơ đồ `AGENT.md` §3 để các phase sau chỉ việc thêm nghiệp vụ. Không viết nghiệp vụ nào (chưa có đặc tả).

## Goals
- `ContentFactory.sln` (.NET 11, SDK 11.0.101) với 4 module × (Domain / Application / Infrastructure), `Shared/ContentFactory.BuildingBlocks`, `Shared/ContentFactory.Persistence.MariaDb`, `Shell.Wpf`.
- Hướng phụ thuộc: Domain → BuildingBlocks; Application → Domain; Infrastructure → Application + Persistence.Abstractions; Persistence.MariaDb → Persistence.Abstractions; Shell.Wpf → Application + Infrastructure + Persistence.MariaDb (chỉ để đăng ký DI). Shell không tham chiếu Domain/thư viện lõi trực tiếp.
- Mỗi Infrastructure có extension `AddXxxModule(IServiceCollection, IConfiguration)`; Shell gọi các extension này trong Generic Host.
- BuildingBlocks: `Result`/`Result<T>`, Clock (`TimeProvider`), `IContentHasher` (SHA-256), hợp đồng `IJob`/`IJobQueue` và `OutboxMessage` (chỉ interface/record).
- Persistence.MariaDb: `IDbConnectionFactory` (MySqlConnector) + Dapper; migration bằng script `.sql` đánh số, nhúng vào assembly, chạy qua DbUp (`IDatabaseMigrator`). **Không dùng EF Core** (quyết định của người dùng 2026-12-19 — xem Data access decision).
- Shell.Wpf: Generic Host, `MainWindow` + `MainViewModel` (CommunityToolkit.Mvvm) trống.
- Bí mật (connection string, Gemini API key) đọc từ User Secrets / biến môi trường, không ghi vào appsettings.
- `dotnet build` thành công.

## Non-goals
Entity, migration, màn hình nghiệp vụ, gọi Gemini, batch orchestrator, test nghiệp vụ.

## Approaches
- **A (chọn):** chỉ dựng khung — không phải đoán nghiệp vụ, đúng nguyên tắc "không tự suy diễn".
- B: khung + một luồng end-to-end — cần chốt trường dữ liệu trước.
- C: toàn bộ — cần đặc tả đầy đủ.

## Data access decision (2026-12-19)
Kiểm tra NuGet: Pomelo.EntityFrameworkCore.MySql dừng ở 9.0.0 (EF Core 9, hết hỗ trợ 11/2026); MySql.EntityFrameworkCore có 10.0.12 ổn định, 11.0.0 mới preview và không chính thức hỗ trợ MariaDB. Các phương án: Dapper+MySqlConnector+DbUp / EF Core 10+Oracle / EF Core 9+Pomelo / Oracle 11 preview. **Người dùng chọn Dapper + MySqlConnector + DbUp.**

## Database qua DI (yêu cầu người dùng 2026-12-19)
Kết nối DB phải theo DI để sau này dễ chuyển sang DB khác. Thêm `Shared/ContentFactory.Persistence.Abstractions` (interface trung lập: `IDbConnectionFactory` trả `DbConnection`, `IDatabaseMigrator`, `MigrationScriptSource` (mỗi module đăng ký một bản)). `Persistence.MariaDb` chỉ là một cài đặt, đăng ký bằng `AddMariaDbPersistence()`. Module Infrastructure chỉ tham chiếu Abstractions; chỉ Shell.Wpf tham chiếu provider cụ thể. Thêm provider mới = project `Persistence.Xxx` + đổi một dòng trong Shell.
Giới hạn cần biết: câu SQL viết bằng Dapper vẫn theo cú pháp từng DB, nên khi đổi DB thì các repository trong module cũng phải có SQL tương ứng. Việc này thuộc phase nghiệp vụ sau.

## Builder's calls
- MySqlConnector ghim **2.6.2** (không lên 3.0.0) vì `dbup-mysql` 6.1.0 được build trên MySqlConnector 2.x; lên 3.x có nguy cơ lỗi binary lúc chạy.
- Migrator được đăng ký vào DI nhưng chưa tự chạy khi khởi động (chưa có script nào, máy dev chưa có MariaDB).
- "Clock" dùng `TimeProvider` có sẵn của .NET thay vì tự viết `IClock` (tránh code thừa).
- `IContentHasher` chuẩn hóa Unicode NFC trước khi băm, để cùng một câu tiếng Việt gõ dựng sẵn/tổ hợp cho cùng hash.
- Thêm 2 project test (`tests/`): kiểm tra chiều phụ thuộc giữa các project và unit test BuildingBlocks.
- `Directory.Build.props` chung (TargetFramework, Nullable, ImplicitUsings, TreatWarningsAsErrors) và `Directory.Packages.props` (central package management).
- `Google.GenAI` chưa thêm ở phase này.
