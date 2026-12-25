# Keywords Module Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kho từ khóa chung để phân tích dự án theo lượng tìm kiếm: 3 luồng nhập (tay / Google Ads / Search Console) có xem trước, nhóm, LSI tạo bằng AI (chọn trong các AI đã cấu hình), và tiêu chí phủ LSI trong Đánh giá SEO.

**Architecture:** Module mới `ContentFactory.Keywords.{Domain,Application,Infrastructure}`. Application định nghĩa các cổng (`IKeywordRepository`, `IKeywordMetricsSource`, `ISearchQuerySource`, `ILsiGenerator`, `ILsiModelCatalog`). GoogleServices có thêm interface riêng cho Ads Keyword Planner, Search Console và tài khoản Ads. Shell giữ adapter nối các module, vì test kiến trúc cấm module này tham chiếu module kia. SeoAudit nhận danh sách LSI qua tham số, không biết gì về module Từ khóa.

**Tech Stack:** .NET 11, WPF (Fluent Light), CommunityToolkit.Mvvm, Dapper + DbUp (MariaDB), Google.Apis.Auth 1.80.0, **Google.GenAI 2.7.0, Anthropic 13.23.0 (mới)**, xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-20-keywords-module-design.md`

## Global Constraints
- Geo `geoTargetConstants/2704`, ngôn ngữ `languageConstants/1040`, mạng `GOOGLE_SEARCH`. Ads API `v26`, không gửi developer token.
- Từ khóa/LSI hợp lệ: sau làm sạch (trim, gộp khoảng trắng, NFC) dài 1–80 ký tự, ≤ 10 từ. Trùng xét theo khóa = làm sạch + `ToLowerInvariant()`.
- Ads: các lệnh Keyword Planner cách nhau ≥ 1,1 s (dùng chung toàn app); `RESOURCE_EXHAUSTED`/HTTP 429 thì thử lại tối đa 3 lần, chờ 2/4/8 s; tra số liệu theo lô 1.000 từ; gợi ý tối đa 1.000 mỗi lần xem trước (có "Tải thêm"); 1–20 từ gốc.
- Bảng `keywords`, `keyword_groups`, `keyword_group_members`, `keyword_lsi`: InnoDB, `utf8mb4_unicode_ci`, `DATETIME(6)` UTC, đúng cột như spec.
- SEO: `KW_LSI_COVERAGE`, nhóm Từ khóa, trọng số 4, Đạt ≥ 50%, Cảnh báo 25–<50%, Lỗi < 25%; `SeoRules.Version = 2`; chỉ áp dụng khi từ khóa không phải từ tạm và có ≥ 1 LSI.
- LSI từ AI: mọi nhà cung cấp đang bật trong Cài đặt → AI, người dùng chọn khi có ≥ 2; 15–30 cụm, bỏ cụm trùng khóa chính hoặc chứa khóa chính, tối đa 30.
- Test kiến trúc: thêm "Keywords" vào `Modules`. Shell không tham chiếu `*.Domain`. `Google.GenAI` và `Anthropic` trong Keywords.Infrastructure đặt `PrivateAssets="compile"`.
- Chữ giao diện tiếng Việt; build 0 cảnh báo (TreatWarningsAsErrors); không commit khi người dùng chưa bảo.

## Review Focus
1. Nhập tay lúc Google Ads lỗi hoặc chưa đăng nhập: vẫn xem trước và lưu được, số liệu null, có cảnh báo. Test ở Task 4.
2. Dán từ Word/Excel (NFD, khoảng trắng kép, khác hoa thường, dòng trống) chỉ ra một ứng viên cho mỗi từ. Test ở Task 1 và Task 2.
3. Dán/cập nhật 5.000 từ: Ads nhận các lô ≤ 1.000, đúng nhịp throttle, có tiến độ, Hủy được. Test ở Task 4 và Task 5.
4. Hủy hoặc đóng panel giữa lúc đang gọi: không lưu gì, các nút bật lại. Test ở Task 10.
5. AI trả JSON hỏng/rỗng, Claude từ chối (`refusal`) hoặc không có AI nào được bật: báo lỗi tiếng Việt rõ, không lưu LSI nào. Test ở Task 6.

---

### Task 1: Domain — văn bản từ khóa và kiểu dữ liệu
**Files:** Create `Modules/Keywords/ContentFactory.Keywords.Domain/{ContentFactory.Keywords.Domain.csproj, KeywordText.cs, KeywordTypes.cs}`; create test project `tests/ContentFactory.Keywords.Tests/` (refs Keywords.Application) with `Domain/KeywordTextTests.cs`; add the three Keywords projects + test project(s) to `ContentFactory.sln` (folder "Keywords"); add `"Keywords"` to `Modules` in `tests/ContentFactory.ArchitectureTests/DependencyRulesTests.cs`.
**Produces:**
- `public static class KeywordText { const int MaxLength = 80; const int MaxWords = 10; static string Clean(string raw); static string Key(string raw); static bool IsValid(string cleaned); }`
- `public enum KeywordSource { Manual, GoogleAds, SearchConsole }`, `public enum LsiSource { Ai, Manual }`, `public enum Competition { Low, Medium, High }`
- `public sealed record KeywordMetrics(long? AvgMonthlySearches, Competition? Competition, int? CompetitionIndex, long? LowBidMicros, long? HighBidMicros) { public static KeywordMetrics Empty; }`

- [ ] **Step 1: Failing tests:** `Clean("  đèn   ngủ\tgỗ ")=="đèn ngủ gỗ"`; NFD `"đe\u0300n"` gives the same `Key` as NFC `"đèn"`; `Key("Đèn Ngủ")==Key("đèn ngủ")`; `IsValid("")==false`; 80 chars valid, 81 invalid; 10 words valid, 11 invalid.
- [ ] **Step 2:** `dotnet test tests/ContentFactory.Keywords.Tests` → FAIL (types missing).
- [ ] **Step 3:** Implement (Domain csproj refs BuildingBlocks only, no packages).
- [ ] **Step 4:** Tests PASS; `dotnet test tests/ContentFactory.ArchitectureTests` PASS once Task 3 projects exist. Create the empty Application/Infrastructure csproj now with the allowed refs so the rule test passes.

### Task 2: Application — xem trước nhập (logic thuần)
**Files:** Create `Modules/Keywords/ContentFactory.Keywords.Application/{Contracts/KeywordContracts.cs, Ports.cs, KeywordImportPreview.cs}`; test `tests/ContentFactory.Keywords.Tests/Application/KeywordImportPreviewTests.cs`.
**Produces (Contracts):**
- `KeywordDto(long Id, string Text, KeywordMetrics Metrics, KeywordSource Source, DateTime? MetricsUpdatedAt, int LsiCount, IReadOnlyList<int> GroupIds)`
- `KeywordGroupDto(int Id, string Name)`; `LsiDto(long Id, string Text, long? AvgMonthlySearches, LsiSource Source)`
- `enum CandidateStatus { New, Existing, Merged, Invalid }`
- `SearchStats(long Impressions, long Clicks, double Position)`
- `KeywordCandidate(string Text, KeywordMetrics Metrics, CandidateStatus Status, string? MergedInto, SearchStats? Search)` with `bool Selectable => Status is New or Merged`
- `ImportPreview(IReadOnlyList<KeywordCandidate> Candidates, string? MetricsWarning, string? NextPageToken)`
- `ImportResult(int Added, int Skipped, IReadOnlyList<long> AddedIds)`
- `LsiCandidate(string Text, long? AvgMonthlySearches, bool AlreadySaved)`
**Produces (Ports.cs):**
- `KeywordMetricsLookup(IReadOnlyDictionary<string, KeywordMetrics> ByKey, IReadOnlyDictionary<string, string> MergedInto)` (keys = `KeywordText.Key`; MergedInto value = representative text)
- `enum KeywordSeedKind { Keywords, Url, Site }`; `KeywordIdeaSeed(KeywordSeedKind Kind, IReadOnlyList<string> Keywords, string? Url, string? Site)`
- `KeywordIdea(string Text, KeywordMetrics Metrics)`; `KeywordIdeaPage(IReadOnlyList<KeywordIdea> Ideas, string? NextPageToken)`
- `enum SearchPeriod { Days28, Months3, Months12 }`; `SearchQueryRow(string Query, long Impressions, long Clicks, double Position)`
- `public sealed class KeywordSourceException(string message, Exception? inner = null) : Exception` (message already Vietnamese)
- `interface IKeywordMetricsSource { Task<KeywordMetricsLookup> GetMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct); Task<KeywordIdeaPage> GetIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct); }` (both throw `KeywordSourceException`)
- `interface ISearchQuerySource { Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct); Task<IReadOnlyList<SearchQueryRow>> GetQueriesAsync(string site, SearchPeriod period, CancellationToken ct); }`
- `enum AiKind { Gemini, OpenAI, Claude, DeepSeek, OpenAICompatible }`; `AiModelChoice(string Name, AiKind Kind, string ApiKey, string Model, string BaseUrl, bool IsDefault) { string Label => $"{Name} · {Model}"; }`
- `interface ILsiModelCatalog { IReadOnlyList<AiModelChoice> ListEnabled(); }`
- `interface ILsiGenerator { Task<IReadOnlyList<string>> GenerateAsync(string keyword, AiModelChoice model, CancellationToken ct); }`
**Produces (logic):** `public static class KeywordImportPreview { static IReadOnlyList<KeywordCandidate> Build(IEnumerable<(string Text, KeywordMetrics? Metrics, SearchStats? Search)> items, IReadOnlySet<string> existingKeys, KeywordMetricsLookup? lookup); }` Rules: invalid items → `Invalid` (text kept as typed); dedupe by key, keep first; key in `existingKeys` → `Existing`; key in `lookup.MergedInto` → `Merged` with `MergedInto` set and `Metrics = Empty`; else metrics = item metrics ?? lookup.ByKey[key] ?? Empty. Order: input order.

- [ ] **Step 1: Failing tests:** `Build_dedupes_by_key_keeping_first`; `Build_marks_existing_invalid_and_merged` (MergedInto=="đèn ngủ", Metrics==Empty); `Build_prefers_item_metrics_over_lookup`; `Build_without_lookup_leaves_metrics_empty`.
- [ ] **Step 2:** Run → FAIL. **Step 3:** Implement. **Step 4:** Run → PASS.

### Task 3: Infrastructure — lưu trữ MariaDB
**Files:** Create `Modules/Keywords/ContentFactory.Keywords.Infrastructure/{ContentFactory.Keywords.Infrastructure.csproj, Scripts/MariaDb/0001_create_keywords.sql, DapperKeywordRepository.cs, DependencyInjection.cs}`; Application `IKeywordRepository.cs`; tests `tests/ContentFactory.Keywords.IntegrationTests/{csproj, MariaDbFixture.cs, DapperKeywordRepositoryTests.cs}` (copy the Campaigns fixture pattern: skip without `CF_TEST_MARIADB`).
**Produces:** `NewKeyword(string Text, KeywordMetrics Metrics, KeywordSource Source)`; `NewLsi(string Text, long? AvgMonthlySearches, LsiSource Source)`;
`interface IKeywordRepository {`
`  Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct);`
`  Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct);`
`  Task<IReadOnlyList<long>> AddAsync(IReadOnlyList<NewKeyword> keywords, int? groupId, DateTime now, CancellationToken ct);` (INSERT IGNORE on `text_key`; returns ids actually inserted)
`  Task UpdateMetricsAsync(IReadOnlyList<(long Id, KeywordMetrics Metrics)> rows, DateTime now, CancellationToken ct);`
`  Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct);` (returns LSI rows removed with them)
`  Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct); Task<int> GetOrCreateGroupAsync(string name, CancellationToken ct); Task RenameGroupAsync(int id, string name, CancellationToken ct); Task DeleteGroupAsync(int id, CancellationToken ct);`
`  Task AssignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct); Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct);`
`  Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct); Task AddLsiAsync(long keywordId, IReadOnlyList<NewLsi> items, DateTime now, CancellationToken ct); Task DeleteLsiAsync(long lsiId, CancellationToken ct);`
`  Task UpdateLsiMetricsAsync(IReadOnlyList<(long LsiId, long? AvgMonthlySearches)> rows, CancellationToken ct);`
`  Task<IReadOnlyList<(long LsiId, long KeywordId, string Text)>> ListLsiForAsync(IReadOnlyList<long> keywordIds, CancellationToken ct);`
`  Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LsiByKeywordKeyAsync(CancellationToken ct); }`
`AddKeywordsModule(this IServiceCollection)` registers `MigrationScriptSource`, repository, and (Task 4) service. Batches of ≤ 1.000 rows per statement, one transaction per call. `low/high_bid_micros` BIGINT; competition stored as enum name upper (`LOW`…).

- [ ] **Step 1: Failing integration tests:** `Add_ignores_duplicate_keys_and_returns_inserted_ids`; `Delete_cascades_lsi_and_memberships`; `DeleteGroup_keeps_keywords`; `List_returns_lsi_count_and_group_ids`; `LsiByKeywordKey_groups_by_text_key`.
- [ ] **Step 2:** Run with `CF_TEST_MARIADB` set → FAIL (or skipped without it, and say so in the report).
- [ ] **Step 3:** Implement script + repository + DI; wire `.AddKeywordsModule()` in `Shell.Wpf/CompositionRoot.cs`; Shell.csproj refs Keywords.Application + Infrastructure.
- [ ] **Step 4:** Run → PASS; `dotnet build ContentFactory.sln` 0 warnings; ArchitectureTests PASS.

### Task 4: Application — KeywordService
**Files:** Create Application `IKeywordService.cs`, `KeywordService.cs`, `LsiLookup.cs`; test `tests/ContentFactory.Keywords.Tests/Application/KeywordServiceTests.cs` (in-memory fake repo + fake ports).
**Consumes:** Tasks 1–3.
**Produces:** `interface IKeywordService {`
`  Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct); Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct);`
`  Task<ImportPreview> PreviewManualAsync(string text, CancellationToken ct);`
`  Task<ImportPreview> PreviewIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct);`
`  Task<ImportPreview> PreviewSearchConsoleAsync(string site, SearchPeriod period, long minImpressions, CancellationToken ct);`
`  Task<ImportResult> ImportAsync(IReadOnlyList<KeywordCandidate> chosen, KeywordSource source, string? groupName, CancellationToken ct);`
`  Task RefreshMetricsAsync(IReadOnlyList<long> ids, IProgress<int>? progress, CancellationToken ct);`
`  Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct);` + group passthroughs (`AssignAsync(ids, groupName)`, `UnassignAsync`, `RenameGroupAsync`, `DeleteGroupAsync`)
`  Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct);`
`  IReadOnlyList<AiModelChoice> ListAiModels();`
`  Task<IReadOnlyList<LsiCandidate>> GenerateLsiAsync(long keywordId, AiModelChoice model, CancellationToken ct);`
`  Task SaveLsiAsync(long keywordId, IReadOnlyList<LsiCandidate> chosen, LsiSource source, CancellationToken ct);`
`  Task DeleteLsiAsync(long lsiId, CancellationToken ct);`
`  Task<LsiLookup> LoadLsiLookupAsync(CancellationToken ct); }`
`public sealed class LsiLookup(IReadOnlyDictionary<string, IReadOnlyList<string>> byKey) { public static LsiLookup Empty; public IReadOnlyList<string> For(string? keyword); }` (normalizes with `KeywordText.Key`, so Shell never touches Domain).
Rules: manual preview splits on `\r`/`\n`, looks up metrics for valid New keys in lots of 1.000; `KeywordSourceException` → preview still built, `MetricsWarning = "Không tra được lượng tìm kiếm: {msg}. Có thể bấm Cập nhật số liệu sau."`. Ideas preview: page of ≤ 1.000 from the port. Search Console preview: keeps rows with `Impressions ≥ minImpressions`, attaches `SearchStats`, then looks up metrics like manual. `ImportAsync` saves only `Selectable` candidates; `Merged` ones are saved with `KeywordMetrics.Empty`; `Skipped = chosen.Count - Added`. Refresh: lots of 1.000 keyword texts **plus** their LSI texts, reports processed keyword count, honours cancellation between lots. `GenerateLsiAsync`: generator → dedupe against saved LSI keys (`AlreadySaved`) → metrics lookup (failure → volumes null, no throw).

- [ ] **Step 1: Failing tests:** `PreviewManual_when_metrics_source_fails_still_returns_candidates_with_warning`; `PreviewManual_sends_lots_of_at_most_1000` (5.000 lines → 5 calls); `PreviewSearchConsole_filters_by_min_impressions_and_keeps_stats`; `Import_saves_merged_with_empty_metrics_and_skips_existing`; `Refresh_includes_lsi_texts_and_reports_progress`; `Refresh_stops_after_cancellation_between_lots`; `GenerateLsi_marks_already_saved_and_survives_metrics_failure`; `LsiLookup_For_matches_nfd_and_case_variants`.
- [ ] **Step 2:** FAIL. **Step 3:** Implement; register in `AddKeywordsModule`. **Step 4:** PASS.

### Task 5: GoogleServices — Keyword Planner, Search Console, tài khoản Ads
**Files:** Application `GoogleKeywordContracts.cs` (new); Infrastructure: extract the token/HTTP/error helpers of `GoogleAuthorizationService.cs` into `GoogleApiClient.cs` (internal; `GetAccessTokenAsync`, `SendAsync`, `ExtractApiError` incl. the Ads error-code table), add `GoogleAdsThrottle.cs`, `GoogleKeywordPlanner.cs`, `GoogleSearchConsole.cs`, `GoogleAdsAccountSettings.cs`; DI in `DependencyInjection.cs`; tests `tests/ContentFactory.Shell.Wpf.Tests/GoogleKeywordPlannerTests.cs`, `GoogleSearchConsoleTests.cs`, `GoogleAdsThrottleTests.cs` (reuse the fakes in `GoogleAuthorizationServiceTests.cs`, move them to `GoogleFakes.cs`).
**Produces:**
- `GoogleKeywordMetrics(long? AvgMonthlySearches, string? Competition, int? CompetitionIndex, long? LowBidMicros, long? HighBidMicros)`
- `GoogleHistoricalResult(string Text, IReadOnlyList<string> CloseVariants, GoogleKeywordMetrics Metrics)`
- `GoogleIdeaSeed(string Kind /*"keywords"|"url"|"site"*/, IReadOnlyList<string> Keywords, string? Url, string? Site)`; `GoogleIdeasPage(IReadOnlyList<(string Text, GoogleKeywordMetrics Metrics)> Ideas, string? NextPageToken)`
- `GoogleSearchQuery(string Query, long Impressions, long Clicks, double Position)`
- `GoogleAdsAccount(string CustomerId, string? LoginCustomerId)`
- `public sealed class GoogleApiException(string message) : Exception` (Vietnamese message, incl. Ads error code text)
- `interface IGoogleKeywordPlanner { Task<IReadOnlyList<GoogleHistoricalResult>> GetHistoricalMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct); Task<GoogleIdeasPage> GetIdeasAsync(GoogleIdeaSeed seed, string? pageToken, int pageSize, CancellationToken ct); }` (POST `customers/{id}:generateKeywordHistoricalMetrics` / `:generateKeywordIdeas`, constants from Global Constraints, `login-customer-id` header when set, no account → `GoogleApiException("Chưa chọn tài khoản Google Ads. Vào Cài đặt → Google để chọn.")`)
- `interface IGoogleSearchConsole { Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct); Task<IReadOnlyList<GoogleSearchQuery>> QueryAsync(string siteUrl, DateOnly start, DateOnly end, CancellationToken ct); }` (`searchAnalytics/query`, dimension `query`, `rowLimit` 25000, site URL path-escaped)
- `interface IGoogleAdsAccountSettings { Task<GoogleAdsAccount?> GetAsync(CancellationToken ct); Task SaveAsync(GoogleAdsAccount account, CancellationToken ct); Task<IReadOnlyList<string>> ListAccessibleCustomersAsync(CancellationToken ct); }` (stored in the DPAPI `IDataStore` under key `ads-account`; ids normalized to 10 digits, else `ArgumentException`)
- `GoogleAdsThrottle(TimeProvider time, Func<TimeSpan, CancellationToken, Task>? delay = null)` with `Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)`: singleton, serial, ≥ 1,1 s between starts, retry on 429 or body containing `RESOURCE_EXHAUSTED` after 2/4/8 s, then returns the last response.

- [ ] **Step 1: Failing tests:** `Historical_metrics_posts_vietnam_geo_and_language_and_maps_close_variants`; `Ideas_request_uses_url_seed_and_page_token`; `Planner_without_account_throws_with_settings_hint`; `Planner_401_not_ads_user_message_is_vietnamese` (keep the existing three-code theory, now against the planner); `SearchConsole_query_escapes_site_and_maps_rows`; `Throttle_spaces_calls_by_1_1_seconds`; `Throttle_retries_resource_exhausted_three_times`; `Account_ids_are_normalized_to_10_digits`. Existing `GoogleAuthorizationServiceTests` must still pass.
- [ ] **Step 2:** FAIL. **Step 3:** Implement. **Step 4:** PASS, whole solution builds.

### Task 6: Infrastructure — sinh LSI bằng nhiều AI
**Files:** Create `Modules/Keywords/ContentFactory.Keywords.Infrastructure/Lsi/{ILsiJsonClient.cs, LsiPrompt.cs, LsiGenerator.cs, GeminiLsiClient.cs, ClaudeLsiClient.cs, OpenAiCompatibleLsiClient.cs}`; add `<PackageVersion Include="Google.GenAI" Version="2.7.0" />` and `<PackageVersion Include="Anthropic" Version="13.23.0" />`, both referenced compile-private; arch test `Keywords_ai_packages_are_not_exposed_to_referencing_projects`; tests `tests/ContentFactory.Keywords.Tests/Infrastructure/{LsiGeneratorTests.cs, OpenAiCompatibleLsiClientTests.cs}` (test project gains ref to Keywords.Infrastructure).
**Produces:**
- `public interface ILsiJsonClient { bool Supports(AiKind kind); Task<string> GenerateJsonAsync(AiModelChoice model, string prompt, CancellationToken ct); }` returns raw JSON `{"lsi":[...]}`.
- `GeminiLsiClient` (Gemini): `new Client(apiKey: model.ApiKey)`, `Models.GenerateContentAsync(model.Model, prompt, new GenerateContentConfig { ResponseMimeType = "application/json", ResponseJsonSchema = JsonNode.Parse(LsiPrompt.Schema) })`, returns `Candidates[0].Content.Parts[0].Text`.
- `ClaudeLsiClient` (Claude, official `Anthropic` SDK): `new AnthropicClient { ApiKey = model.ApiKey }`, `client.Messages.Create<LsiReply>(new MessageCreateParams { Model = model.Model, MaxTokens = 16000, Messages = [new UserMessageParam { Content = prompt }] })`; `StopReason == "refusal"` → `KeywordSourceException("Claude từ chối yêu cầu này. Hãy thử AI khác.")`; other non-`end_turn` or missing parse → invalid-reply error; returns the parsed list as `{"lsi":[...]}`. `class LsiReply { public List<string> Lsi { get; set; } = []; }`.
- `OpenAiCompatibleLsiClient(IHttpClientFactory)` (OpenAI, DeepSeek, OpenAICompatible): POST `https://api.openai.com/v1/chat/completions` / `https://api.deepseek.com/chat/completions` / `{BaseUrl.TrimEnd('/')}/chat/completions`, `Authorization: Bearer` when the key is not empty, body `{"model":..,"messages":[{"role":"user","content":prompt}],"response_format":{"type":"json_object"}}`, returns `choices[0].message.content`; non-2xx → `KeywordSourceException($"{model.Name} từ chối yêu cầu (HTTP {code}): {error.message}")`, API key redacted.
- `LsiPrompt`: `const string Schema` = `{"type":"object","properties":{"lsi":{"type":"array","items":{"type":"string"},"minItems":15,"maxItems":30}},"required":["lsi"]}`; `static string Build(string keyword, AiKind kind)`: Vietnamese instruction (cụm liên quan về nghĩa và thực thể: chất liệu, công dụng, đối tượng, ngữ cảnh; tiếng Việt có dấu; 15–30 cụm; không lặp từ khóa chính; không biến thể mua/giá rẻ). OpenAI-family kinds only: append `Trả lời bằng JSON có khóa "lsi" là mảng chuỗi.` (json_object requires the word JSON); Gemini/Claude get no JSON wording (schema enforced).
- `LsiGenerator(IEnumerable<ILsiJsonClient> clients) : ILsiGenerator`: picks the client that `Supports(model.Kind)`, parses `lsi`, post-filters (`KeywordText.Clean`, `IsValid`, drop key == main key or containing main key, dedupe, cap 30). Unparsable/empty → `KeywordSourceException("{model.Name} không trả về danh sách LSI hợp lệ. Hãy thử lại hoặc chọn AI khác.")`; SDK/HTTP exceptions wrapped with their message (key redacted).

- [ ] **Step 1: Failing tests:** `Generate_filters_main_keyword_variants_dedupes_and_caps_30`; `Generate_routes_to_client_supporting_kind`; `Generate_with_malformed_json_throws_and_returns_nothing`; `Prompt_mentions_json_only_for_openai_family`; `OpenAi_client_uses_base_url_and_json_object_and_redacts_key_in_errors`; `Deepseek_client_posts_to_deepseek_endpoint`.
- [ ] **Step 2:** FAIL. **Step 3:** Implement; register the three clients + `ILsiGenerator` in `AddKeywordsModule` (`services.AddHttpClient()`). **Step 4:** PASS.

### Task 7: SeoAudit — tiêu chí phủ LSI
**Files:** Modify `Modules/SeoAudit/ContentFactory.SeoAudit.Domain/SeoRules.cs`, `Application/ISeoAuditor.cs`, `Application/SeoAuditor.cs`; tests `tests/ContentFactory.SeoAudit.Tests/{SeoRulesTests.cs, SeoAuditorTests.cs}`.
**Produces:** `SeoRules.Version = 2`; rule `new("KW_LSI_COVERAGE", RuleGroup.Keyword, 4, "Phủ từ khóa LSI")` after `KW_IN_IMAGE_ALT`; `SeoRules.Evaluate(PageFacts facts, string? keyword, bool keywordFromTitle, IReadOnlyList<string>? lsi = null)`; `ISeoAuditor.Audit(Uri url, string html, string? keyword, IReadOnlyList<string>? lsi = null)`; the auditor passes `lsi` only when the keyword is not a guess. Coverage = LSI found in `facts.Content` with `KeywordText.Contains`. Detail: `"{found}/{total} LSI"` plus `": thiếu a, b, c, d, e…"` (up to 5 missing, then `…`) when something is missing. N/A detail: `"Từ khóa chưa có LSI trong kho."`.

- [ ] **Step 1: Failing tests:** `Lsi_coverage_thresholds` (theory: 6/12 Pass, 3/12 Warn, 2/12 Fail); `Lsi_coverage_not_applicable_without_lsi_or_for_guessed_keyword`; `Lsi_detail_lists_at_most_five_missing`; `Version_is_2`. Existing SEO tests still pass (update any that pin version 1 or rule count).
- [ ] **Step 2:** FAIL. **Step 3:** Implement. **Step 4:** PASS.

### Task 8: Shell — adapter nối và cài đặt tài khoản Ads
**Files:** Create `Shell.Wpf/Services/Keywords/{GoogleKeywordMetricsSource.cs, GoogleSearchQuerySource.cs, AiSettingsLsiModelCatalog.cs}`; modify `CompositionRoot.cs`, `ViewModels/CrawlerViewModel.cs` (load `LsiLookup` with the keywords at crawl start and on Rescore; `LsiLookup.Empty` when DB unavailable or load fails), `ViewModels/GoogleServicesSettingsViewModel.cs` + `Views/GoogleServicesSettingsView.xaml` (card "Tài khoản Google Ads dùng tra số liệu": editable ComboBox from `ListAccessibleCustomersAsync`, button "Tải danh sách", textbox "Tài khoản quản lý (nếu có)", button "Lưu"); tests `tests/ContentFactory.Shell.Wpf.Tests/KeywordAdaptersTests.cs`, extend `CrawlerViewModelTests.cs`.
**Consumes:** Tasks 4–7.
**Produces:** `GoogleKeywordMetricsSource(IGoogleKeywordPlanner) : IKeywordMetricsSource` (competition `LOW/MEDIUM/HIGH` → enum, other → null; close variants → `MergedInto[Key(variant)] = result.Text` unless the variant is itself a result; ideas page size 1.000; `GoogleApiException` → `KeywordSourceException`); `GoogleSearchQuerySource(IGoogleSearchConsole, TimeProvider) : ISearchQuerySource` (end = today − 2 days, start = end − 27 / 89 / 364 days); `AiSettingsLsiModelCatalog(IAiSettingsService) : ILsiModelCatalog` (enabled providers with a model and an API key — OpenAICompatible may have an empty key — mapped to `AiModelChoice`, default first).

- [ ] **Step 1: Failing tests:** `Metrics_adapter_maps_competition_and_close_variants`; `Metrics_adapter_wraps_google_errors`; `Search_adapter_uses_period_ending_two_days_ago`; `Ai_catalog_lists_enabled_providers_default_first`; `Crawl_scores_with_lsi_from_lookup`; `Google_settings_saves_ads_account`.
- [ ] **Step 2:** FAIL. **Step 3:** Implement + DI. **Step 4:** PASS; XAML smoke test for the settings view passes.

### Task 9: Shell — trang Từ khóa (danh sách + chi tiết + LSI)
**Files:** Create `Shell.Wpf/ViewModels/{KeywordsViewModel.cs, KeywordRowViewModel.cs, LsiCandidateViewModel.cs}`, `Shell.Wpf/Views/KeywordsView.xaml(.cs)`; modify `ViewModels/NavItem.cs` (`AppPage.Keywords`), `ViewModels/MainViewModel.cs` (`Keywords` property, `ShowKeywordsCommand`, load when DB ready, like Campaigns), `MainWindow.xaml` (nav button "Từ khóa", glyph `\uE8EC`, between Chiến dịch and Crawler), `CompositionRoot.cs`, `IDialogService` (`bool Confirm(string message)` if not already present); tests `tests/ContentFactory.Shell.Wpf.Tests/{KeywordsViewModelTests.cs, FakeKeywordService.cs}`, `XamlSmokeTests.cs`.
**Produces:** `KeywordsViewModel` with `Rows` (all), `VisibleRows` (search text contains, group filter, `MinVolume`), default sort volume desc with nulls last, `SummaryText` = `"{n} từ khóa · tổng {sum:N0} lượt/tháng"` + `" · {m} từ chưa có số liệu"` when m>0 (vi-VN formatting), `SelectedRows`, commands `Assign/Unassign/RefreshMetrics(progress + cancel)/Delete` (confirm text includes LSI count), detail: `Selected`, `Lsi`, `AiModels` + `SelectedAiModel` (default = IsDefault else first; kept for the session; selector visible only when `AiModels.Count > 1`; none → button disabled + "Chưa có AI nào được bật" + Mở Cài đặt), `GenerateLsiCommand` → `LsiCandidates` preview (unsaved ticked, saved unticked & disabled) → `SaveLsiCommand`, `AddManualLsiCommand`, `DeleteLsiCommand`, `HighlightIds` after import, group chips in detail (add by typing a name + Enter → `AssignAsync`, × → `UnassignAsync`), "Quản lý nhóm…" entry in the group filter (rename/delete; delete confirms "Từ khóa không bị xóa"), `OpenImportCommand` (opens Task 10 panel). Empty state inside the table frame with "Thêm từ khóa đầu tiên"; no-match text "Không có từ khóa khớp". Errors from `KeywordSourceException` appear in an inline message bar with "Mở Cài đặt" (Google tab = `SettingsViewModel.GoogleServicesTab`, AI = 1).

- [ ] **Step 1: Failing tests:** `Summary_sums_visible_rows_and_counts_missing_metrics`; `Filter_by_group_and_min_volume`; `Sort_puts_missing_volume_last`; `Delete_confirmation_mentions_lsi_count`; `Generate_lsi_preview_unticks_saved_and_saves_ticked_only`; `Ai_selector_defaults_to_default_model_and_hides_with_one`; `Generate_uses_selected_ai_model`; `Refresh_can_be_cancelled_and_reenables_commands`; `Lsi_error_shows_inline_message_with_settings_link`.
- [ ] **Step 2:** FAIL. **Step 3:** Implement VM + XAML (Split Pane; DataGrid with `EnableRowVirtualization`, checkbox column, sortable headers; selection action bar visible when `SelectedRows.Count > 0`). **Step 4:** PASS incl. XAML smoke.

### Task 10: Shell — panel "Thêm từ khóa" (3 tab, 3 bước)
**Files:** Create `Shell.Wpf/ViewModels/{KeywordImportViewModel.cs, KeywordCandidateViewModel.cs}`, `Shell.Wpf/Views/KeywordImportPanel.xaml(.cs)` (hosted in `KeywordsView` as a right-side overlay, `Visibility` bound to `IsImportOpen`); `IDialogService` gains `string? PickKeywordFile()` (`.txt;.csv`); tests `tests/ContentFactory.Shell.Wpf.Tests/KeywordImportViewModelTests.cs`, XAML smoke.
**Produces:** `KeywordImportViewModel` with `SelectedTab` (0 Nhập tay, 1 Google Ads, 2 Search Console; kept for the session), per-tab inputs kept for the session (`ManualText`, `SeedKind`, `SeedKeywords`, `SeedUrl`, `SeedSite`, `Sites`, `SelectedSite`, `Period`, `MinImpressions = 10`), `ManualCounterText` = `"{n} dòng · {d} trùng · {k} không hợp lệ"` (live), `PreviewCommand` (Ctrl+Enter; cancellable; button text "Đang lấy…" + Hủy while running), `Candidates` (`KeywordCandidateViewModel`: `IsChecked`, `IsEnabled = Selectable`, `StatusText` = Mới / Đã có trong kho / Đã gộp vào "x" / Không hợp lệ), `Threshold` ("Chỉ chọn từ ≥" — remembered, default 100; applying it ticks selectable rows with volume ≥ threshold and unticks the rest; Google Ads tab applies it automatically on preview; Merged default unticked), `GroupName` (editable, suggestions from groups), `SaveCommand` text `"Thêm {n} từ khóa"`, enabled when n>0, `LoadMoreCommand` when `NextPageToken` set, `WarningText` (MetricsWarning), `ErrorText` + `NeedsGoogleSettings`, `ImportFileAsync(path)` (UTF-8; CSV → first column, quoted values unquoted) for button and drag-drop, `RequestClose()` → confirm when candidates exist. On save: calls `ImportAsync` with the tab's source, raises `Imported(ImportResult)`; `KeywordsViewModel` reloads, sets `HighlightIds`, shows notice `"Đã thêm {added} từ khóa · bỏ qua {skipped} từ đã có"`.

- [ ] **Step 1: Failing tests:** `Manual_counter_counts_lines_duplicates_and_invalid`; `Csv_import_takes_first_column_and_unquotes`; `Threshold_ticks_only_selectable_rows_at_or_above`; `Existing_and_invalid_rows_cannot_be_ticked`; `Save_text_and_enabled_follow_ticked_count`; `Cancel_preview_keeps_no_candidates_and_reenables_buttons`; `Close_with_candidates_asks_confirmation`; `Google_not_connected_sets_settings_hint`; `Search_console_tab_loads_sites_once`; `Save_raises_imported_with_source_of_tab`.
- [ ] **Step 2:** FAIL. **Step 3:** Implement VM + XAML (segmented RadioButtons for seed kind; DataGrid with checkbox, Từ khóa, Tìm kiếm/tháng, Cạnh tranh, Trạng thái, plus Lượt hiển thị/Lượt bấm/Vị trí TB on Search Console tab; footer with group ComboBox + accent Save; `KeyBinding Ctrl+Enter` → Preview; `AllowDrop` on the manual box calls `ImportFileAsync`). **Step 4:** PASS incl. XAML smoke.

### Task 11: Kiểm tra toàn bộ
- [ ] `dotnet build ContentFactory.sln` → 0 Error(s), 0 Warning(s).
- [ ] `dotnet test ContentFactory.sln` → failed: 0 (report the MariaDB integration tests as skipped if `CF_TEST_MARIADB` is unset).
- [ ] Run the app (skill `run`): open Từ khóa, paste 3 keywords, preview, save; check the empty/error states with Google not connected. Report what could not be checked live (Ads 401 on the user's account).
- [ ] Update memory `contentfactory-project.md` with the approved decisions (kho chung, geo VN, LSI cách A + chọn AI, KW_LSI_COVERAGE tính điểm, rules_version 2).
