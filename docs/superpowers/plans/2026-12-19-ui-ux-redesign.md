# Làm lại giao diện ContentFactory — Kế hoạch thực hiện

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Giao diện Fluent sáng, điều hướng trái, trang Chiến dịch dễ quét, trang Cài đặt có tab — giữ nguyên toàn bộ hành vi lõi.

**Architecture:** Chỉ sửa `Shell.Wpf` và `tests/ContentFactory.Shell.Wpf.Tests`. `MainViewModel.CurrentPage` chọn trang, view chọn bằng DataTemplate theo kiểu view model. Hai cửa sổ cài đặt thành UserControl trong `SettingsView`.

**Tech Stack:** WPF .NET 11 (Fluent `ThemeMode="Light"`), CommunityToolkit.Mvvm 8.4.2, xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-19-ui-ux-redesign-design.md`

## Global Constraints
- Không thêm gói NuGet. Không sửa Modules/Shared.
- Chỉ giao diện sáng: `ThemeMode="Light"` trên `Application`; không theo chế độ tối của Windows.
- Toàn bộ chữ trên giao diện bằng tiếng Việt.
- `TreatWarningsAsErrors` đang bật → thêm `<NoWarn>$(NoWarn);WPF0001</NoWarn>` vào `Shell.Wpf.csproj`.
- Màu nhãn trạng thái: Nháp `#6B7280`, Sẵn sàng `#2563EB`, Đang chạy `#16A34A`, Tạm dừng `#D97706`, Hoàn tất `#0D9488`, Đã hủy `#DC2626` (chữ màu đó trên nền cùng màu độ mờ 15%).

## Review Focus
- Lưu cấu hình DB khi đang có lần kết nối chậm cũ → lần mới thắng (giữ test `A_slower_earlier_connection_attempt...`).
- Tìm kiếm có dấu/không phân biệt hoa thường ("đèn" khớp "Đèn ngủ") → test ở Task 3.
- Đang lọc mà lưu/xóa chiến dịch → danh sách hiển thị cập nhật theo bộ lọc → test ở Task 3.
- Kéo thả file không phải .txt hoặc nhiều file → bỏ qua file không phải .txt, chỉ nhập file .txt đầu tiên (code-behind lọc; VM test UTF-8 ở Task 4).
- Thiếu StaticResource trong XAML → test khói Task 1/5 nạp mọi view.

---

### Task 1: Theme, style chung, test khói XAML

**Files:**
- Modify: `Shell.Wpf/App.xaml`, `Shell.Wpf/Shell.Wpf.csproj`, `Shell.Wpf/ViewModels/VisibilityConverters.cs`
- Create: `Shell.Wpf/Themes/Styles.xaml`, `Shell.Wpf/ViewModels/StateBrushConverter.cs`
- Test: `tests/ContentFactory.Shell.Wpf.Tests/XamlSmokeTests.cs`

**Interfaces — Produces:** resource keys `PageTitle`, `SectionTitle`, `FieldLabel`, `HintText`, `Card` (Border style), `StatusBadge` (Border style, dùng `StateBrushConverter` với `ConverterParameter=Fore|Back`), `PrimaryButton` (dựa trên `AccentButtonStyle` của Fluent nếu có, không thì tự đặt nền accent), `NavButton` (RadioButton style); converters `BoolToVisibility`, `InverseBoolToVisibility`, `NullToCollapsed`, `NullToVisible`, `ZeroToVisible` (int 0 → Visible), `DisplayName`, `StateBrush`.

- [ ] Step 1: Viết `XamlSmokeTests.Every_view_loads_with_app_resources` — chạy trên luồng STA: `new App().InitializeComponent()` (App chỉ dựng host trong OnStartup nên an toàn), rồi khởi tạo từng view (`CampaignListView`, `CampaignEditorView`, và ở Task 5 thêm `SettingsView`, `DatabaseSettingsView`, `AiSettingsView`, `MainWindow` qua ctor dùng fake VM) + `Measure/Arrange`; assert không ném lỗi. Thêm tạm `AiSettingsWindow` để test đỏ vì thiếu `NullToVisible`.
- [ ] Step 2: Chạy `dotnet test tests/ContentFactory.Shell.Wpf.Tests --filter XamlSmokeTests` → FAIL (thiếu `NullToVisible`).
- [ ] Step 3: Thêm `NullToVisibleConverter`, `ZeroToVisibleConverter`, `StateBrushConverter : IValueConverter` (CampaignState → SolidColorBrush đã Freeze theo bảng màu), tạo `Themes/Styles.xaml`, `App.xaml` đặt `ThemeMode="Light"` và merge `Styles.xaml`, NoWarn WPF0001.
- [ ] Step 4: Chạy lại → PASS; chạy toàn bộ test Shell → PASS.

### Task 2: Điều hướng + trang Cài đặt (view model)

**Files:**
- Modify: `ViewModels/MainViewModel.cs`, `Services/IDialogService.cs`, `Services/WpfDialogService.cs`, `CompositionRoot.cs`, tests `CampaignListViewModelTests.cs` (nhóm Main_*), `FakeDialogService.cs`
- Create: `ViewModels/SettingsViewModel.cs`, `ViewModels/NavItem.cs`

**Interfaces — Produces:**
- `enum AppPage { Campaigns, Settings }`
- `sealed class SettingsViewModel(DatabaseSettingsViewModel database, AiSettingsViewModel ai)` với `Database`, `Ai`, `[ObservableProperty] int SelectedTab`.
- `MainViewModel(CampaignListViewModel campaigns, DatabaseStartup startup, Func<SettingsViewModel> settingsFactory)`:
  `AppPage Page`, `SettingsViewModel? Settings` (tạo mới mỗi lần mở trang), `Task Connection` (lần kết nối mới nhất), commands `ShowCampaignsCommand`, `ShowSettingsCommand(int? tab)` (tab 0 = DB, 1 = AI), `RetryCommand`; bỏ `OpenDatabaseSettingsCommand`, `OpenAiSettingsCommand`.
  `IReadOnlyList<NavItem> ComingSoon` = Prompt, Sinh nội dung, Xuất bản (`record NavItem(string Title, string Glyph)`).
- `IDialogService` bỏ `ShowDatabaseSettings`, `ShowAiSettings`.
- DI: `services.AddTransient<SettingsViewModel>(); services.AddSingleton<Func<SettingsViewModel>>(sp => sp.GetRequiredService<SettingsViewModel>);`

- [ ] Step 1: Sửa các test Main_*: `Saving_database_settings_reconnects` → `main.ShowSettingsCommand.Execute(0)`; nhập giá trị hợp lệ; `main.Settings!.Database.SaveCommand.Execute(null)`; `await main.Connection`; assert ready, `migrator.Calls == 2`, `main.Page == AppPage.Settings`. `Ai_settings_open_...` → `Opening_settings_creates_fresh_settings_without_reconnecting` (hai lần mở cho hai instance khác nhau, `Calls == 1`). `Closing_database_settings_without_saving...` → `Leaving_settings_without_saving_does_not_reconnect` (ShowCampaigns → Calls 1, `Page == Campaigns`). Hai test cuộc đua dùng save qua Settings + `await main.Connection`. Thêm `Opening_settings_selects_the_requested_tab` (tab 1 → `SelectedTab == 1`). Fake settings service phải cho save thành công.
- [ ] Step 2: Chạy → FAIL (biên dịch).
- [ ] Step 3: Hiện thực. Khi `Settings.Database.Saved` → `Campaigns.Editor.Close()` rồi `Connection = InitializeAsync()`. Bỏ đăng ký sự kiện của trang cũ khi tạo trang mới. `DatabaseSettingsViewModel` / `AiSettingsViewModel` không đổi.
- [ ] Step 4: Chạy toàn bộ test Shell → PASS.

### Task 3: Tìm kiếm & lọc danh sách chiến dịch

**Files:** Modify `ViewModels/CampaignListViewModel.cs`; Test `CampaignListViewModelTests.cs`.

**Interfaces — Produces:** `ObservableCollection<CampaignSummaryDto> VisibleItems`, `[ObservableProperty] string SearchText = ""`, `[ObservableProperty] CampaignState? StateFilter`, `IReadOnlyList<KeyValuePair<CampaignState?, string>> StateFilterOptions` (đầu tiên `null → "Tất cả trạng thái"`, sau đó 6 trạng thái theo `DisplayNames`), `bool HasAnyCampaign`, `bool HasNoMatch` (có chiến dịch nhưng lọc ra rỗng).

- [ ] Step 1: Tests: `Search_matches_name_case_insensitively` ("đèn" khớp "Đèn ngủ", không khớp "Bàn"; dùng `CompareInfo.IndexOf(..., CompareOptions.IgnoreCase)` culture vi-VN); `State_filter_keeps_only_that_state`; `Filter_is_reapplied_after_reload` (đặt filter rồi save trong editor → VisibleItems vẫn theo filter); `No_match_is_reported_only_when_campaigns_exist`.
- [ ] Step 2: Chạy → FAIL.
- [ ] Step 3: Hiện thực `ApplyFilter()` gọi sau `LoadAsync` và khi SearchText/StateFilter đổi. ListView bind `VisibleItems`; `SelectedItem` giữ nguyên logic.
- [ ] Step 4: Chạy → PASS.

### Task 4: Editor — bộ đếm dòng & nhập theo đường dẫn

**Files:** Modify `ViewModels/CampaignEditorViewModel.cs`; Test `CampaignEditorViewModelTests.cs`.

**Interfaces — Produces:** `int PendingTopicLines` (số dòng không trắng trong `TopicsInput`, notify khi TopicsInput đổi); `IAsyncRelayCommand<string?> ImportPathCommand` (CanExecute = `CanEditTopics`), `ImportFileCommand` gọi lại cùng hàm `ImportPathAsync(string path)`; `string Title` ("Chiến dịch mới" khi mới, ngược lại `Name`, notify theo Name/CampaignId).

- [ ] Step 1: Tests: `Pending_topic_lines_counts_non_blank_lines` ("a\n\n b \r\nc" → 3); `ImportPath_reads_utf8_and_adds_topics`; `ImportPath_is_disabled_for_non_draft_campaign`; `Title_shows_new_campaign_until_saved`.
- [ ] Step 2: Chạy → FAIL.
- [ ] Step 3: Hiện thực, tách phần đọc UTF-8 strict ra `ImportPathAsync`.
- [ ] Step 4: Chạy toàn bộ test Shell → PASS.

### Task 5: Dựng lại các view

**Files:**
- Modify: `MainWindow.xaml(.cs)`, `Views/CampaignListView.xaml`, `Views/CampaignEditorView.xaml(.cs)`
- Create: `Views/SettingsView.xaml(.cs)`, `Views/DatabaseSettingsView.xaml(.cs)`, `Views/AiSettingsView.xaml(.cs)`
- Delete: `Views/DatabaseSettingsWindow.xaml(.cs)`, `Views/AiSettingsWindow.xaml(.cs)`
- Test: `XamlSmokeTests.cs` (thêm view mới, bỏ window cũ)

Bố cục theo spec. Chi tiết cần chốt:
- MainWindow: `MinWidth=1040 MinHeight=640`, cột nav 220px; nav là `RadioButton` style `NavButton` (Chiến dịch → `ShowCampaignsCommand`, Cài đặt ở đáy → `ShowSettingsCommand` tham số 0); mục `ComingSoon` `IsEnabled=False` kèm nhãn "Sắp có". Vùng nội dung: trang Chiến dịch khi `Page==Campaigns` (nếu chưa `IsDatabaseReady` thì thẻ trạng thái: `DatabaseMessage`, `ProgressBar IsIndeterminate` khi đang kết nối, nút "Mở Cài đặt" (accent) và "Thử lại"); `SettingsView` khi `Page==Settings`.
- CampaignListView: ô tìm có placeholder "Tìm chiến dịch…", ComboBox lọc, ListBox thẻ (tên đậm; dòng phụ `Loại · N chủ đề × M biến thể = T bài` bằng MultiBinding + converter `TotalPostsConverter` (int×int)); empty states theo spec.
- CampaignEditorView: thanh đầu cố định (Title 20px, StatusBadge, "● Chưa lưu" màu `#D97706` khi `IsDirty`, Lưu `PrimaryButton`, Đánh dấu sẵn sàng / Quay lại nháp / Hủy chiến dịch — Hủy chữ đỏ); dải thông báo `StatusMessage` hiện rồi mờ sau 4 s (`NotifyOnTargetUpdated` + Storyboard). Thân cuộn được, 3 thẻ `Card`. Variants: `Slider 1–20, IsSnapToTickEnabled` + số bên cạnh. Ngôn ngữ: ComboBox `IsEditable` gợi ý `vi, en, en-US, ja, ko, zh-CN, th`. Vùng chủ đề `AllowDrop`; code-behind `Drop` lấy file `.txt` đầu tiên rồi gọi `ImportPathCommand`; `DragOver` chỉ hiện Copy khi có .txt và `CanExecute`.
- Settings: TabControl "Cơ sở dữ liệu" / "AI" bind `SelectedTab`; giữ logic PasswordBox cũ trong code-behind UserControl (đăng ký theo `DataContextChanged`); bỏ nút Đóng.

- [ ] Step 1: Cập nhật `XamlSmokeTests` cho bộ view mới → FAIL.
- [ ] Step 2: Dựng view, xóa window cũ, `WpfDialogService` bỏ hai hàm cũ.
- [ ] Step 3: `dotnet build` (không cảnh báo) và `dotnet test` toàn solution → PASS (trừ test tích hợp cần MariaDB nếu không có DB — ghi rõ).
- [ ] Step 4: Chạy app, chụp màn hình các trang (chưa cấu hình DB, Cài đặt/2 tab, Chiến dịch nếu DB có) và tự kiểm tra bằng mắt.

Không commit (git root dùng chung `D:\Projects`; chỉ commit khi người dùng yêu cầu).
