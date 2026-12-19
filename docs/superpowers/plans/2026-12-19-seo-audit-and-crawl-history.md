# SEO Audit + Crawl History Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Chấm điểm SEO từng trang khi crawl (module `SeoAudit` độc lập), lưu mỗi lần crawl + điểm vào MariaDB, và so sánh với lần crawl trước để thấy cải thiện.

**Architecture:** Module mới `ContentFactory.SeoAudit.{Domain,Application,Infrastructure}` (luật chấm điểm thuần trong Domain, đọc HTML bằng AngleSharp và lưu bằng Dapper trong Infrastructure). Crawler cho một móc nhận HTML và có kho lịch sử riêng. Shell nối hai module (`CrawlArchive` + `CrawlerViewModel`); không module nào tham chiếu module kia, bảng không có khóa ngoại chéo.

**Tech Stack:** .NET 11, WPF, CommunityToolkit.Mvvm, AngleSharp 1.5.2, Dapper, DbUp (MariaDB), xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-19-seo-audit-and-crawl-history-design.md`

## Global Constraints
- Không thêm gói NuGet mới; AngleSharp trong SeoAudit.Infrastructure là `PrivateAssets="compile"`.
- SeoAudit ↔ Crawler: không ProjectReference qua lại, không khóa ngoại chéo (test kiến trúc).
- Shell không tham chiếu assembly `*.Domain`; chỉ Persistence.MariaDb biết driver.
- Bảng: InnoDB, `utf8mb4_unicode_ci`, `DATETIME(6)` UTC; tiền tố `crawl_` / `seo_`.
- `rules_version = 1`; điểm = Σ(trọng số × hệ số)/Σ(trọng số áp dụng)×100, Pass 1 / Warn 0,5 / Fail 0; màu ≥80 xanh, 50–79 cam, <50 đỏ.
- Chữ giao diện tiếng Việt; build 0 cảnh báo; không commit khi người dùng chưa bảo.

## Review Focus
1. Lưu 10 000 trang + vài trăm nghìn link: không chặn giao diện, chia lô ≤ 1 000 dòng/câu lệnh, trong một giao dịch.
2. Trang có ký tự đặc biệt/emoji/tiếng Việt tổ hợp (NFD) trong title, từ khóa: so khớp và lưu đúng (chuẩn hóa NFC).
3. Mất kết nối CSDL giữa lúc lưu: kết quả vẫn trên màn hình, báo lỗi rõ, không lưu nửa vời (rollback).
4. Mở lần crawl cũ trong lúc đang crawl: bị chặn (nút Mở tắt khi đang chạy).
5. URL rất dài (> 2 048 ký tự) hoặc title > 1 000 ký tự: cắt trước khi lưu, không làm hỏng cả lần lưu.

---

### Task 1: SEO rules (Domain)
**Files:** `Modules/SeoAudit/ContentFactory.SeoAudit.Domain/{KeywordText.cs,PageFacts.cs,SeoRules.cs}`; test `tests/ContentFactory.SeoAudit.Tests/{KeywordTextTests.cs,SeoRulesTests.cs}`; projects added to sln.
**Produces:** `KeywordText.Normalize/Contains/CountOccurrences/Slug`; `PageFacts(Uri Url, string? Title, string? MetaDescription, IReadOnlyList<string> H1s, IReadOnlyList<string> SubHeadings, string Content, IReadOnlyList<int> ParagraphWords, IReadOnlyList<string?> ImageAlts, int InternalLinks, int ExternalLinks, string? Canonical, bool Noindex)`; `enum RuleResult {Pass, Warn, Fail, NotApplicable}`; `enum RuleGroup {Keyword, Basic, Readability}`; `SeoRule(Code, Group, Weight, Name)`; `RuleCheck(Code, Result, Detail)`; `SeoRules.Version = 1`, `SeoRules.All`, `SeoRules.Evaluate(PageFacts, string? keyword, bool keywordFromTitle) → IReadOnlyList<RuleCheck>`, `SeoRules.Score(IReadOnlyList<RuleCheck>) → int`.
- [ ] Tests (one per threshold edge in the spec table, NFC/NFD, `đèn ngủ`→`den-ngu`, N/A without keyword, title-guess N/A for title rules, score formula) → RED → implement → GREEN.

### Task 2: SEO auditor (Application + facts reader)
**Files:** Application `Contracts/SeoContracts.cs`, `IHtmlFactsReader.cs`, `ISeoAuditor.cs`, `SeoAuditor.cs`; Infrastructure `AngleSharpFactsReader.cs`, `DependencyInjection.cs` (`AddSeoAuditModule()`); tests `SeoAuditorTests.cs`, `AngleSharpFactsReaderTests.cs`; arch rules (module "SeoAudit", AngleSharp compile-private, no Crawler↔SeoAudit refs).
**Produces:** `enum SeoCheckResult {Pass, Warn, Fail, NotApplicable}`; `SeoCheck(string Code, string Group, string Name, SeoCheckResult Result, string Detail)`; `SeoAudit(string? Keyword, bool KeywordIsGuess, int Score, int RulesVersion, IReadOnlyList<SeoCheck> Checks)` with `ScoreBand`; `ISeoAuditor.Audit(Uri url, string html, string? keyword) → SeoAudit`.
- Keyword guess: no keyword → first H1, else title (`keywordFromTitle`), flagged `KeywordIsGuess`.
- Content root: `main` → `article` → `body`, dropping script/style/noscript/template/nav/header/footer/aside.

### Task 3: Crawler hook, stats, CSV columns, history store
**Files:** `ICrawler`/`CrawlEngine` (+ `Action<CrawledPage, string>? onHtml = null`), `CrawlRunStats.cs`, `CrawlCsv` (+ extra columns), `Contracts/CrawlHistoryContracts.cs`, `ICrawlHistory.cs`; Infrastructure `DapperCrawlHistory.cs`, `Scripts/MariaDb/0001_create_crawl_history.sql`, DI gets `MigrationScriptSource`; arch rule: Crawler.Infrastructure → Application + Persistence.Abstractions; tests in Crawler.Tests + new `tests/ContentFactory.History.IntegrationTests`.
**Produces:** `CrawlRunStatus {Completed, Stopped, Failed}`; `CrawlRunInfo(Guid Id, string Host, Uri StartUrl, CrawlOptions Options, CrawlRunStatus Status, string? Error, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, CrawlRunStats Stats)`; `CrawlRunStats(int Pages, int AvgResponseMs, int Errors, int Redirects, int MissingTitle, int DuplicateTitle, int MissingMeta, int MissingH1, int Noindex)` with `From(CrawlResults)`; `ICrawlHistory.SaveAsync(CrawlRunInfo, CrawlResults, ct)`, `ListAsync(string host, ct)`, `LoadPagesAsync(Guid runId, ct) → IReadOnlyList<CrawledPage>`, `DeleteAsync(Guid runId, ct)`; static `CrawlHistoryKeys.Host(Uri)` (lowercase, no `www.`), `UrlHash(IContentHasher, Uri)`.
- Ruling vs spec: `crawl_links` stores `source_url_hash` + `target_url` (no page-id FK) so pages need no id read-back; whole run is loaded in memory, so no target index.

### Task 4: SEO history store
**Files:** Application `ISeoHistory.cs` + contracts; Infrastructure `DapperSeoHistory.cs`, `Scripts/MariaDb/0001_create_seo_audits.sql`; integration tests.
**Produces:** `ISeoHistory.LoadKeywordsAsync(host)`, `SetKeywordAsync(host, urlHash, keyword?)`, `SaveAsync(Guid sourceId, IReadOnlyList<PageAudit>)`, `ReplaceAsync(Guid sourceId, PageAudit)`, `LoadAsync(Guid sourceId) → IReadOnlyList<PageAudit>`, `LoadSummariesAsync(IReadOnlyCollection<Guid>) → IReadOnlyDictionary<Guid, SeoSummary>`, `DeleteAsync(Guid sourceId)`; `PageAudit(string Url, string UrlHash, SeoAudit Audit)`; `SeoSummary(int AvgScore, int Good, int Ok, int Bad, int RulesVersion)`.

### Task 5: Shell logic (archive, scoring, save, history, comparison, rescore)
**Files:** `Services/CrawlArchive.cs`, `ViewModels/CrawlerViewModel.cs` (+ `.History.cs`), `CrawledRowViewModel.cs`, `CrawlHistoryItem.cs`, `ComparisonMetric.cs`, `SeoCheckLine.cs`, `CompositionRoot.cs`; tests `CrawlerViewModelTests`, `CrawlerHistoryTests`, fakes `FakeCrawlHistory`, `FakeSeoHistory`.
- Save after a run with ≥ 1 page when DB ready; status "Đang lưu…" → "Đã lưu" / "Không lưu được: …" / "Chưa kết nối cơ sở dữ liệu — kết quả sẽ không được lưu."
- Previous = newest saved Completed run of the same host started before; auto-compare after save and after opening; warnings for settings/status mismatch and rules version mismatch.
- Comparison filters: "Trang mới", "Trang biến mất", "Đã cải thiện", "Kém đi" (score delta, else issue count delta).
- Rescore only on the newest run; updates row, audit store (if saved) and keyword store.

### Task 6: Shell view
**Files:** `Views/CrawlerView.xaml(.cs)`, `XamlSmokeTests.cs`.
- Score + ± columns, history panel, comparison strip, detail TabControl with "Đánh giá SEO"; run the app, crawl, screenshot.
