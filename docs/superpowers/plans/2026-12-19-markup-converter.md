# Thư viện Markdown ↔ HTML — Kế hoạch thực hiện

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** `IMarkupConverter` chuyển Markdown ↔ HTML an toàn. **Spec:** `docs/superpowers/specs/2026-12-19-markup-converter-design.md`
**Tech:** .NET 11, Markdig 1.6.0, ReverseMarkdown 6.4.1, xunit.v3.

## Global Constraints
- Gói chỉ trong `Shared/ContentFactory.Markup`, `PrivateAssets="compile"`; phiên bản khai báo ở `Directory.Packages.props`.
- Scheme an toàn: `http`, `https`, `mailto`, đường dẫn tương đối; còn lại → `#`.

## Review Focus
- Markdown chứa `<script>` hoặc HTML thô → bị escape, không ra thẻ (test Task 1).
- `[x](javascript:alert(1))`, `![a](data:...)`, chữ hoa `JaVaScRiPt:` → `href="#"` (test Task 1).
- HTML có `<script>`/`<style>`/`<iframe>` → mất cả nội dung (test Task 2).
- Tiếng Việt có dấu, ký tự `<`, `&` trong văn bản → giữ đúng sau chuyển đi chuyển về (test Task 2).
- Chuỗi rỗng / null (test Task 1).

---

### Task 1: Project + Markdown → HTML
**Files:** Create `Shared/ContentFactory.Markup/{ContentFactory.Markup.csproj, IMarkupConverter.cs, MarkupConverter.cs, DependencyInjection.cs}`, `tests/ContentFactory.Markup.Tests/{csproj, MarkdownToHtmlTests.cs}`; Modify `Directory.Packages.props`, `ContentFactory.sln`, `tests/ContentFactory.ArchitectureTests/DependencyRulesTests.cs`.
**Produces:** `IMarkupConverter.ToHtml(string) : string`, `IMarkupConverter.ToMarkdown(string) : string`, `IServiceCollection AddMarkup(this IServiceCollection)`.
- [ ] Tests: heading/paragraph/bold/italic; nested list; pipe table → `<table>`; `~~x~~` → `<del>`; fenced code giữ `<` escape; task list; autolink; raw `<script>` escaped; unsafe link/image scheme → `#` (cả chữ hoa); safe http/mailto/relative giữ nguyên; empty → empty; null → ArgumentNullException. Arch test: `[Markup] = []` + "Markup packages are not exposed". DI resolves singleton.
- [ ] Run → FAIL; implement; run → PASS.

### Task 2: HTML → Markdown + chuyển vòng
**Files:** `MarkupConverter.cs`, `tests/ContentFactory.Markup.Tests/HtmlToMarkdownTests.cs`.
- [ ] Tests: h1..h3, strong/em, ul/ol, a, img, table → pipe table, pre/code → fenced, `<span>chữ</span>` → `chữ`; script/style/iframe/noscript dropped with content; comments removed; tiếng Việt; round-trip MD→HTML→MD→HTML giống HTML lần đầu cho một bài mẫu (tiêu đề, đoạn, list, bảng, link, code).
- [ ] Run → FAIL; implement; run whole solution → PASS.
