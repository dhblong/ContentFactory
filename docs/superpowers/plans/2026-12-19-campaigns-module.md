# Campaigns Module Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Người dùng tạo/sửa/xóa chiến dịch, nhập chủ đề (dán hoặc file .txt), chuyển trạng thái, dữ liệu lưu ở MariaDB.

**Architecture:** Domain (`Campaign` aggregate, luật trạng thái/nhập chủ đề) → Application (`ICampaignService` + DTO riêng, `ICampaignRepository`) → Infrastructure (Dapper repo + script SQL MariaDB nhúng, đăng ký `MigrationScriptSource`) → Shell (ViewModel chỉ dùng `ICampaignService` + DTO). App chạy migration lúc khởi động.

**Tech Stack:** như phase A; thêm `Dapper` cho `Campaigns.Infrastructure`.

**Spec:** `docs/superpowers/specs/2026-12-19-campaigns-module-design.md`

## Global Constraints
- Mọi giới hạn/luật lấy đúng từ spec mục "Builder's calls": tên ≤200 (bắt buộc), mục tiêu ≤1000, giọng văn ≤1000, chủ đề ≤500/dòng, biến thể 1–20 (mặc định 1), ngôn ngữ mặc định `vi` (chuỗi 2–10 ký tự chữ/gạch ngang).
- Shell không dùng type nào của `*.Domain` (test kiến trúc mức DLL đã có phải vẫn xanh).
- Mã lỗi dạng `Campaign.<Tên>`; thông điệp lỗi tiếng Việt (hiển thị thẳng lên UI).
- Nhãn UI tiếng Việt.
- Không commit (như phase A).
- `TreatWarningsAsErrors` giữ nguyên.

## Review Focus
1. Chủ đề tiếng Việt + emoji lưu và đọc lại nguyên vẹn (utf8mb4) — test tích hợp Task 3.
2. Sửa trên dữ liệu cũ (version lệch) → báo xung đột, không ghi đè im lặng — test Task 2 + Task 3.
3. Dán 5.000 dòng chủ đề → một lần lưu, một transaction — test tích hợp Task 3 (đếm đủ 5.000).
4. File .txt có BOM, CRLF, dòng trống, khoảng trắng → nhập đúng — test Task 1 (chuỗi có `\uFEFF`, `\r\n`).
5. Khởi động khi DB không tới được → app vẫn mở, báo lỗi rõ — test Task 4.

---

### Task 1: Domain — `Campaign` aggregate

**Files:**
- Create: `Modules/Campaigns/ContentFactory.Campaigns.Domain/{ContentType.cs,CampaignStatus.cs,CampaignDetails.cs,CampaignTopic.cs,Campaign.cs,CampaignErrors.cs}`
- Test: `tests/ContentFactory.Campaigns.Tests/Domain/{CampaignCreationTests.cs,CampaignTopicImportTests.cs,CampaignStatusTests.cs}`

**Interfaces:**
- Produces:
  - `public enum ContentType { Social, Seo, LongForm }`
  - `public enum CampaignStatus { Draft, Ready, Running, Paused, Completed, Cancelled }`
  - `public sealed record CampaignDetails(string Name, string? Goal, ContentType ContentType, string Language, string? Tone, int VariantsPerTopic)`
  - `public sealed record CampaignTopic(Guid Id, string Text, int Position)`
  - `public sealed class Campaign` — props `Guid Id, string Name, string? Goal, ContentType ContentType, string Language, string? Tone, int VariantsPerTopic, CampaignStatus Status, IReadOnlyList<CampaignTopic> Topics, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version`
    - `static Result<Campaign> Create(CampaignDetails details, TimeProvider clock)` — Version = 0, Status Draft; tên/mục tiêu/giọng văn được Trim, chuỗi rỗng → null (mục tiêu, giọng văn).
    - `static Campaign Rehydrate(Guid id, CampaignDetails details, CampaignStatus status, IEnumerable<CampaignTopic> topics, DateTimeOffset createdAt, DateTimeOffset updatedAt, int version)` — cho repository, không validate.
    - `Result UpdateDetails(CampaignDetails details, TimeProvider clock)`
    - `Result<TopicImport> AddTopics(string text, TimeProvider clock)` với `public sealed record TopicImport(int Added, int SkippedDuplicates, int SkippedBlank)`
    - `Result RemoveTopic(Guid topicId, TimeProvider clock)`; `Result ClearTopics(TimeProvider clock)` — vị trí đánh lại 0..n-1 liên tục.
    - `Result MarkReady / BackToDraft / Start / Pause / Resume / Complete / Cancel (TimeProvider clock)`
    - `bool CanDelete` (Draft hoặc Cancelled)
  - `public static class CampaignErrors` — `NameRequired, NameTooLong, GoalTooLong, ToneTooLong, LanguageInvalid, VariantsOutOfRange, TopicTooLong, NoTopics, NotEditable, InvalidTransition, TopicNotFound, NotFound, CannotDelete, ConcurrencyConflict` (kiểu `Error`, mã `Campaign.<Tên>`).
  - Tách dòng: split theo `\n`, bỏ `\r`, bỏ `\uFEFF`, Trim; trùng = so sánh `Normalize(FormC)` + `OrdinalIgnoreCase` với chủ đề đã có và trong chính lô dán. Một dòng > 500 ký tự → toàn bộ lô bị từ chối `TopicTooLong` (không thêm gì).

- [ ] **Step 1: Viết test**
  - Creation: tên trống/khoảng trắng → `NameRequired`; 201 ký tự → `NameTooLong`; 200 → OK; mục tiêu 1001 → `GoalTooLong`; giọng 1001 → `ToneTooLong`; biến thể 0 và 21 → `VariantsOutOfRange`, 1 và 20 OK; ngôn ngữ `""`/`"v n"` → `LanguageInvalid`, `"vi"`/`"en-US"` OK; tạo xong Status = Draft, Version = 0, CreatedAt = UpdatedAt = giờ của `FakeTimeProvider` tự viết trong test (subclass `TimeProvider` override `GetUtcNow`).
  - Topic import: `"a\r\n\r\n  b  \n\uFEFFc"` → Added 3, SkippedBlank 1, chủ đề `["a","b","c"]` vị trí 0,1,2; `"Việt\nVIỆT\nviệt"` (dạng NFC/NFD lẫn) → Added 1, SkippedDuplicates 2; thêm lô thứ hai trùng lô đầu → Added 0; dòng 501 ký tự → `TopicTooLong` và Topics không đổi; RemoveTopic đánh lại vị trí; RemoveTopic id lạ → `TopicNotFound`; mọi sửa đổi khi Status ≠ Draft → `NotEditable`; AddTopics cập nhật UpdatedAt.
  - Status: `[Theory]` bảng đủ 6×7 (trạng thái × hành động) với kỳ vọng thành công/`InvalidTransition` đúng bảng spec; MarkReady khi 0 chủ đề → `NoTopics`; CanDelete đúng cho từng trạng thái.
- [ ] **Step 2: Chạy** `dotnet test --project tests/ContentFactory.Campaigns.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt theo Interfaces.**
- [ ] **Step 4: Chạy lại** — Expected: PASS toàn bộ.

### Task 2: Application — `ICampaignService`

**Files:**
- Create: `Modules/Campaigns/ContentFactory.Campaigns.Application/{Contracts/CampaignContracts.cs,ICampaignRepository.cs,ICampaignService.cs,CampaignService.cs,CampaignMapping.cs}`
- Test: `tests/ContentFactory.Campaigns.Tests/Application/{CampaignServiceTests.cs,InMemoryCampaignRepository.cs}`

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - Contracts (Shell chỉ thấy các type này): `enum CampaignContentType { Social, Seo, LongForm }`, `enum CampaignState { Draft, Ready, Running, Paused, Completed, Cancelled }`, `enum CampaignAction { MarkReady, BackToDraft, Start, Pause, Resume, Complete, Cancel }`, `record CampaignDetailsInput(string Name, string? Goal, CampaignContentType ContentType, string Language, string? Tone, int VariantsPerTopic)`, `record TopicDto(Guid Id, string Text, int Position)`, `record CampaignDto(Guid Id, string Name, string? Goal, CampaignContentType ContentType, string Language, string? Tone, int VariantsPerTopic, CampaignState State, IReadOnlyList<TopicDto> Topics, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version, bool CanDelete)`, `record CampaignSummaryDto(Guid Id, string Name, CampaignContentType ContentType, CampaignState State, int TopicCount, int VariantsPerTopic, DateTimeOffset UpdatedAt)`, `record TopicImportResult(CampaignDto Campaign, int Added, int SkippedDuplicates, int SkippedBlank)`.
  - `public interface ICampaignRepository { Task<Campaign?> GetAsync(Guid id, CancellationToken ct); Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct); Task AddAsync(Campaign campaign, CancellationToken ct); Task<Result<int>> UpdateAsync(Campaign campaign, CancellationToken ct); Task DeleteAsync(Guid id, CancellationToken ct); }` — `UpdateAsync` ghi khi version trong DB = `campaign.Version`, trả version mới (= cũ + 1), lệch → `ConcurrencyConflict`.
  - `public interface ICampaignService` — `ListAsync(ct)`, `GetAsync(Guid id, ct) → Result<CampaignDto>`, `CreateAsync(CampaignDetailsInput, ct) → Result<CampaignDto>`, `UpdateDetailsAsync(Guid id, int expectedVersion, CampaignDetailsInput, ct) → Result<CampaignDto>`, `AddTopicsAsync(Guid id, int expectedVersion, string text, ct) → Result<TopicImportResult>`, `RemoveTopicAsync(Guid id, int expectedVersion, Guid topicId, ct) → Result<CampaignDto>`, `ClearTopicsAsync(Guid id, int expectedVersion, ct) → Result<CampaignDto>`, `ChangeStateAsync(Guid id, int expectedVersion, CampaignAction action, ct) → Result<CampaignDto>`, `DeleteAsync(Guid id, ct) → Result`.
  - `public sealed class CampaignService(ICampaignRepository repository, TimeProvider clock) : ICampaignService` — mọi lệnh ghi: tải → `expectedVersion` ≠ `Version` thì `ConcurrencyConflict` → gọi domain → `UpdateAsync` → DTO mang version mới. Không tìm thấy → `NotFound`.
  - Ánh xạ enum Domain↔Contracts theo tên (`CampaignMapping`).

- [ ] **Step 1: Viết test** (`InMemoryCampaignRepository` trong project test, lưu bản sao qua `Rehydrate`, giả lập version):
  - Create hợp lệ → Get trả cùng dữ liệu, Version 0; Create tên trống → `NameRequired`, repo rỗng.
  - UpdateDetails với `expectedVersion` cũ → `ConcurrencyConflict`, dữ liệu không đổi; đúng version → Version tăng 1.
  - AddTopics trả số Added/Skipped đúng và DTO có chủ đề.
  - ChangeState MarkReady → State Ready; Cancel từ Completed → `InvalidTransition`.
  - Delete khi Ready → `CannotDelete`; khi Draft → biến mất khỏi List; id lạ → `NotFound` (Get, Update, Delete).
  - Mỗi giá trị của `CampaignContentType`/`CampaignState` ánh xạ hai chiều được (test vòng lặp qua `Enum.GetValues`).
- [ ] **Step 2: Chạy** `dotnet test --project tests/ContentFactory.Campaigns.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt theo Interfaces.**
- [ ] **Step 4: Chạy lại** — Expected: PASS.

### Task 3: Infrastructure — Dapper repository + migration MariaDB

**Files:**
- Create: `Modules/Campaigns/ContentFactory.Campaigns.Infrastructure/{DapperCampaignRepository.cs,Scripts/MariaDb/0001_create_campaigns.sql}`; Modify: `DependencyInjection.cs`, `.csproj` (PackageReference `Dapper`, `EmbeddedResource Include="Scripts\**\*.sql"`)
- Test: `tests/ContentFactory.Campaigns.IntegrationTests/{MariaDbFixture.cs,DapperCampaignRepositoryTests.cs}`

**Interfaces:**
- Consumes: `ICampaignRepository` (Task 2), `IDbConnectionFactory`, `IDatabaseMigrator`, `MigrationScriptSource` (phase A).
- Produces:
  - Bảng: `campaigns(id CHAR(36) PK, name VARCHAR(200) NOT NULL, goal VARCHAR(1000) NULL, content_type VARCHAR(20) NOT NULL, language VARCHAR(10) NOT NULL, tone VARCHAR(1000) NULL, variants_per_topic INT NOT NULL, status VARCHAR(20) NOT NULL, created_at DATETIME(6) NOT NULL, updated_at DATETIME(6) NOT NULL, version INT NOT NULL)`; `campaign_topics(id CHAR(36) PK, campaign_id CHAR(36) NOT NULL FK→campaigns ON DELETE CASCADE, text VARCHAR(500) NOT NULL, position INT NOT NULL, UNIQUE(campaign_id, position))`; `ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci`. Thời gian lưu UTC.
  - `internal sealed class DapperCampaignRepository(IDbConnectionFactory connections) : ICampaignRepository` — `UpdateAsync` trong một transaction: `UPDATE campaigns … SET version = version + 1 WHERE id = @Id AND version = @Version` (0 dòng → `ConcurrencyConflict`, rollback), xóa toàn bộ topic rồi chèn lại bằng câu `INSERT` nhiều dòng theo lô 1.000 dòng. `ListAsync` một câu SQL có `COUNT` chủ đề, sắp xếp `updated_at DESC`.
  - `AddCampaignsModule`: `AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly))`, `AddScoped`→ dùng `AddSingleton` cho `ICampaignRepository` và `ICampaignService` (không giữ trạng thái).
- Test tích hợp: `MariaDbFixture` đọc env `CF_TEST_MARIADB`; trống → mọi test gọi `Assert.Skip("Set CF_TEST_MARIADB to a test database connection string.")`. Có giá trị → chạy migrator một lần, `TRUNCATE` hai bảng giữa các test.

- [ ] **Step 1: Viết test tích hợp**: thêm rồi đọc lại đủ trường (tên `"Chiến dịch 🎯 Đèn trang trí"`, chủ đề `"Đèn ngủ 🌙"`); Update đúng version → version +1 và dữ liệu mới; Update version cũ → `ConcurrencyConflict`, dữ liệu không đổi; 5.000 chủ đề lưu đủ và đúng thứ tự; Delete xóa cả chủ đề (đếm `campaign_topics` = 0); List trả `TopicCount` đúng; migrator chạy lần hai vẫn `IsSuccess`.
- [ ] **Step 2: Chạy** `dotnet test --project tests/ContentFactory.Campaigns.IntegrationTests` — Expected: FAIL (biên dịch). Không có `CF_TEST_MARIADB` sau khi cài đặt → các test báo **skipped**, không fail.
- [ ] **Step 3: Cài đặt theo Interfaces.** Cập nhật `CompositionRootTests` (Shell) thêm resolve `ICampaignService`.
- [ ] **Step 4: Chạy lại** — Expected: PASS (hoặc skipped nếu chưa có DB test); test kiến trúc vẫn xanh.

### Task 4: Shell — chạy migration khi khởi động

**Files:**
- Create: `Shell.Wpf/Startup/DatabaseStartup.cs`
- Modify: `Shell.Wpf/App.xaml.cs`, `Shell.Wpf/CompositionRoot.cs`
- Test: `tests/ContentFactory.Shell.Wpf.Tests/DatabaseStartupTests.cs`

**Interfaces:**
- Consumes: `IDatabaseMigrator`, `PersistenceConfiguration.ConnectionStringName`.
- Produces:
  - `public enum DatabaseState { NotConfigured, Ready, Failed }`
  - `public sealed record DatabaseStatus(DatabaseState State, string Message)`
  - `public sealed class DatabaseStartup(IConfiguration configuration, IDatabaseMigrator migrator)` với `DatabaseStatus Initialize()` — chưa có connection string → `NotConfigured` + hướng dẫn lệnh `dotnet user-secrets set "ConnectionStrings:ContentFactory" "…" --project Shell.Wpf` (không gọi migrator); migrate lỗi → `Failed` + "Không kết nối/cập nhật được cơ sở dữ liệu: {error.Message}"; thành công → `Ready`.
  - Đăng ký singleton `DatabaseStartup`; `App.OnStartup` gọi `Initialize()` trước khi mở cửa sổ, truyền `DatabaseStatus` vào `MainViewModel` (Task 5).

- [ ] **Step 1: Viết test** (migrator giả trong test): không connection string → `NotConfigured`, migrator không được gọi; migrator trả lỗi → `Failed`, Message chứa thông điệp lỗi; thành công → `Ready`.
- [ ] **Step 2: Chạy** `dotnet test --project tests/ContentFactory.Shell.Wpf.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt.**
- [ ] **Step 4: Chạy lại** — Expected: PASS.

### Task 5: Shell — màn hình Chiến dịch

**Files:**
- Create: `Shell.Wpf/Services/{IDialogService.cs,WpfDialogService.cs}`, `Shell.Wpf/ViewModels/{CampaignListViewModel.cs,CampaignEditorViewModel.cs,TopicItemViewModel.cs,DisplayNames.cs}`, `Shell.Wpf/Views/{CampaignListView.xaml(.cs),CampaignEditorView.xaml(.cs)}`
- Modify: `MainViewModel.cs`, `MainWindow.xaml`, `CompositionRoot.cs`
- Test: `tests/ContentFactory.Shell.Wpf.Tests/{FakeCampaignService.cs,FakeDialogService.cs,CampaignListViewModelTests.cs,CampaignEditorViewModelTests.cs}`

**Interfaces:**
- Consumes: `ICampaignService` + contracts (Task 2), `DatabaseStatus` (Task 4).
- Produces:
  - `public interface IDialogService { bool Confirm(string message); void ShowError(string message); string? PickTextFile(); }` — WPF: `MessageBox`, `OpenFileDialog` lọc `*.txt`.
  - `MainViewModel(CampaignListViewModel campaigns)`: `Title`, `DatabaseMessage` (rỗng khi Ready), `bool IsDatabaseReady`, `Task InitializeAsync(DatabaseStatus status)` (Ready → `campaigns.LoadAsync()`).
  - `CampaignListViewModel(ICampaignService service, CampaignEditorViewModel editor, IDialogService dialogs)`: `ObservableCollection<CampaignSummaryDto> Items`, `SelectedItem` (đổi → `editor.LoadAsync(id)`), lệnh `LoadCommand`, `NewCommand` (editor.StartNew()), `DeleteCommand` (hỏi `Confirm("Xóa chiến dịch \"{name}\"?")` → `DeleteAsync` → lỗi thì `ShowError`); nghe `editor.Saved` để tải lại danh sách và giữ chọn.
  - `CampaignEditorViewModel(ICampaignService service, IDialogService dialogs)`: thuộc tính form `Name, Goal, ContentType, Language, Tone, VariantsPerTopic`, `TopicsInput` (ô dán), `ObservableCollection<TopicItemViewModel> Topics`, `State`, `bool IsEditable` (mới hoặc Draft), `string? StatusMessage`, lệnh `SaveCommand, AddTopicsCommand, ImportFileCommand (đọc file UTF-8), RemoveTopicCommand, ClearTopicsCommand (Confirm), MarkReadyCommand, BackToDraftCommand, CancelCommand (Confirm)`; mỗi lệnh có `CanExecute` theo `IsEditable`/trạng thái; lỗi `Result` → `ShowError(error.Message)`; `event EventHandler<Guid>? Saved`. Sau AddTopics: `StatusMessage = "Đã thêm {Added}, bỏ {SkippedDuplicates} trùng, {SkippedBlank} dòng trống."`, xóa ô dán.
  - `DisplayNames`: Social→"Social", Seo→"SEO", LongForm→"Bài dài"; Draft→"Nháp", Ready→"Sẵn sàng", Running→"Đang chạy", Paused→"Tạm dừng", Completed→"Hoàn tất", Cancelled→"Đã hủy" (dùng cho converter/ComboBox).
  - Giao diện: cửa sổ hai cột — trái danh sách (tên, loại, trạng thái, số chủ đề), phải form + danh sách chủ đề + nút; khi DB chưa sẵn sàng hiện `DatabaseMessage` thay cho nội dung.
- [ ] **Step 1: Viết test** (fake service/dialog): Load điền Items; New → editor rỗng, IsEditable; Save mới gọi `CreateAsync`, bắn `Saved`, list tải lại và chọn đúng id; Save lỗi → `ShowError` với message, không bắn `Saved`; Delete khi người dùng bấm "Không" → không gọi service; editor State Ready → IsEditable false, `SaveCommand.CanExecute` false, `BackToDraftCommand.CanExecute` true; AddTopics hiện StatusMessage đúng số và xóa ô dán; ImportFile khi `PickTextFile` trả null → không gọi service; MainViewModel với `NotConfigured` → không gọi `ListAsync`, `DatabaseMessage` có hướng dẫn; mọi giá trị enum có DisplayName.
- [ ] **Step 2: Chạy** `dotnet test --project tests/ContentFactory.Shell.Wpf.Tests` — Expected: FAIL (biên dịch).
- [ ] **Step 3: Cài đặt ViewModel, rồi View XAML + `WpfDialogService` + đăng ký DI.**
- [ ] **Step 4: Chạy lại** — Expected: PASS.
- [ ] **Step 5: Kiểm tra toàn bộ**: `dotnet build ContentFactory.sln` → 0 warning/0 error; `dotnet test --solution ContentFactory.sln` → không fail; mở app: không có connection string → thấy hướng dẫn cấu hình; có DB → tạo chiến dịch, dán chủ đề, đánh dấu sẵn sàng, đóng mở lại app vẫn còn.
