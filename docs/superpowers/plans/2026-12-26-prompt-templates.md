# Mẫu prompt Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans. Người dùng đã đồng ý làm thẳng trong phiên này.

**Goal:** Trang "Mẫu prompt" để sửa khối và hướng biến thể, cùng nội dung prompt mặc định tốt hơn.

**Architecture:** Bản sửa nằm ở cột riêng cạnh bản mặc định. `IPromptTemplateService` gộp khối và trục thành một kiểu `PromptPart` cho giao diện. Xem trước đi qua đúng đường ghép prompt thật, kèm `PromptDraft` chưa lưu.

**Tech Stack:** .NET 11, WPF, CommunityToolkit.Mvvm, Dapper, DbUp, xUnit v3.

**Spec:** `docs/superpowers/specs/2026-12-26-prompt-templates-design.md`

## Global Constraints
- PromptEngine không tham chiếu Keywords, Campaigns, ContentGeneration.
- 15 LSI; tối đa 10.000 ký tự; 1.200 / 2.000 / 150 từ.
- Khối Định dạng chỉ xem. `facts` chỉ ở Nhiệm vụ và Yêu cầu.
- Không commit khi người dùng chưa yêu cầu.

## Review Focus
1. Xuống dòng CRLF từ ô soạn hoặc từ tệp SQL: không được làm prompt đổi. (Task 1)
2. `{{ topic }}` có khoảng trắng, `{{topic` thiếu ngoặc: báo lỗi, không lọt vào prompt. (Task 1)
3. Lưu thất bại: giữ nguyên phần đang gõ. (Task 3)
4. Chọn phần khác khi đang sửa dở rồi bấm ở lại: danh sách phải quay về phần cũ. (Task 3)
5. Đang sửa dở mà đóng app: hỏi lại. (Task 3)

### Task 1: PromptEngine
**Files:** Domain/PromptModels.cs, PromptEngineErrors.cs; Application/* (thêm PromptTemplateService.cs, PromptVariables.cs); Infrastructure/DapperPromptLibrary.cs, DependencyInjection.cs, Scripts/MariaDb/0004_prompt_templates.sql; tests/ContentFactory.PromptEngine.Tests, IntegrationTests.

**Produces:**
- `record PromptPart(Guid Id, string Name, bool IsVariation, bool IsLocked, IReadOnlyList<ArticlePromptKind> Kinds, string DefaultText, string Text)`
- `record PromptDraft(Guid PartId, string Text)`; `IArticlePromptBuilder.BuildAsync(settings, articles, ct, PromptDraft? draft = null)`; `ArticlePromptInput.Lsi`
- `IPromptTemplateService`: `ListAsync(ct)`, `Variables(part)`, `Check(part, text) : string?`, `Losses(part, text)`, `SaveAsync(part, text, ct) : Result`

- [x] Test: K tổ hợp khác nhau với 4-4-4, 2-2, 6-4-3, 5-4-3; chia đều; từng quy tắc lưu; lưu bằng mặc định thì xóa bản sửa; draft không ghi kho
- [x] Chạy test, thấy lỗi → viết code → test đạt
- [x] Script 0004: cột `custom_content`, `custom_values_json`; tách khối Nhiệm vụ, Yêu cầu; giá trị trục mới

### Task 2: Ghép prompt ở Shell
**Files:** ArticlePromptComposer.cs, WrittenArticlesViewModel.cs, EditorVm.cs, PromptComposerTests.cs
**Produces:** `ComposeAsync(PromptSource, PromptDraft? = null)`, `ComposedPrompt.WordCount`

- [x] Test: LSI bỏ trùng, tối đa 15, không có ở mạng xã hội; độ dài mặc định; cảnh báo thiếu tổ hợp
- [x] Viết code, test đạt

### Task 3: Trang Mẫu prompt
**Files:** PromptTemplatesViewModel.cs, Views/PromptTemplatesView.xaml(.cs), MainViewModel.cs, NavItem.cs, MainWindow.xaml, CompositionRoot.cs, CampaignEditorViewModel.cs, PromptTemplatesViewModelTests.cs, XamlSmokeTests.cs

- [x] Test: lưu, từ chối lỗi, hỏi khi mất biến hoặc có bài đã viết, về mặc định, xem trước bản chưa lưu, rời phần đang sửa
- [x] Viết code, chạy toàn bộ test, chụp màn hình trang
