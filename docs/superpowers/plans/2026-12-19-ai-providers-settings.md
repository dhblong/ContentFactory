# AI Providers Settings Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Configure multiple AI providers (Gemini, OpenAI, Claude, DeepSeek, OpenAI-compatible) in config.xml with an in-app window that can test each one.

**Architecture:** Extends the Settings module. `XmlSettingsFile` learns list sections (`Section:{i}:Key`); a separate `IAiSettingsService` validates with Domain rules and tests via `IAiModelCatalog`, implemented by small HTTP clients per auth style.

**Tech Stack:** .NET 11, System.Net.Http + System.Text.Json, Microsoft.Extensions.Http 11.0.1, CommunityToolkit.Mvvm, xunit.v3.

**Spec:** `docs/superpowers/specs/2026-12-19-ai-providers-settings-design.md`

## Global Constraints
- Endpoints, headers, parsing and error texts exactly as the spec tables. 15 s timeout per test.
- API key never in error messages, logs or exceptions shown to the user.
- No encryption; CDATA via existing `XmlSettingsFile`. Database section behaviour unchanged.
- Shell references only Application contracts. TreatWarningsAsErrors. No commits.

## Review Focus
1. Hand-edited list with an unknown Type, missing fields or "TRUE"/"1" booleans → loads without crashing.
2. Base URL with/without trailing slash, with path (`/api/v1`) → `{base}/models` correct.
3. Error body containing the API key echoed back → key must not reach the message.
4. Disabling the default entry, deleting the default, deleting the last entry → default rule still holds or a clear error.
5. Saving AI list then Database section (and vice versa) → neither overwrites the other.

---

### Task 1: List sections in XmlSettingsFile
**Produces:** `Result SaveList(string section, string itemElement, IReadOnlyList<IReadOnlyDictionary<string,string>> items)`; `Values` includes `Section:{i}:Key`.
- [ ] RED: list round-trip with CDATA (incl. `]]>`); keys `AiProviders:0:Name`, `AiProviders:1:Name`; saving fewer items removes the rest; Database section untouched and vice versa; empty list writes empty section; invalid chars rejected, file untouched; configuration source exposes `AiProviders:0:Name` after save.
- [ ] GREEN.

### Task 2: Domain + application service
**Produces:** `AiProviderType { Gemini, OpenAI, Claude, DeepSeek, OpenAICompatible }`; `AiProvider.Create(...) → Result<AiProvider>`; `AiProviderList.Create(IEnumerable<AiProvider>) → Result<AiProviderList>`; contracts `AiProviderKind`, `AiProviderDto(Name, Kind, ApiKey, Model, BaseUrl, Enabled, IsDefault)`; `IAiSettingsService { GetProviders(); Task<Result<IReadOnlyList<string>>> TestAsync(AiProviderDto, ct); Result Save(IReadOnlyList<AiProviderDto>) }`; ports `IAiSettingsStore`, `IAiModelCatalog`.
- [ ] RED: each field rule from the spec table (error codes `AiSettings.*`, messages name the entry); unique names case/space-insensitive; default rules (none enabled → no default needed; enabled without default → error; two defaults → error; disabled default → error); BaseUrl cleared for non-compatible types; store round-trip; unknown Type skipped; booleans parsed case-insensitively (`true`/`1`); test validates the single entry first and does not save.
- [ ] GREEN.

### Task 3: HTTP model catalog
**Produces:** `AiModelCatalog : IAiModelCatalog`, `GeminiModelsClient`, `OpenAiStyleModelsClient`, `ClaudeModelsClient`; `AddSettingsModule` registers `AddHttpClient`.
- [ ] RED with a fake `HttpMessageHandler`: exact URL + auth headers per type (no auth header for compatible without key; Gemini key not in URL); parsing incl. `models/` prefix strip; base URL joining (trailing slash, path); 401/403/429/500 messages; network error and timeout messages; a response body echoing the key is redacted.
- [ ] GREEN.

### Task 4: Shell window
**Files:** `ViewModels/AiSettingsViewModel.cs`, `ViewModels/AiProviderItemViewModel.cs`, `Views/AiSettingsWindow.xaml(.cs)`, `IDialogService.ShowAiSettings()`, menu item, `DisplayNames` for kinds, composition.
- [ ] RED: loads providers; Add creates "AI mới n" (first becomes default); Remove default moves default to first enabled; SetDefault; Base URL visible only for compatible; Test fills model suggestions / shows error; Save success closes, failure shows message; composition resolves `IAiSettingsService` and the VM.
- [ ] GREEN; full build 0/0, full suite; UI smoke: add OpenAI-compatible with `http://127.0.0.1:1` → Kiểm tra shows connection error → Lưu → config.xml contains `<AiProviders>` in CDATA (smoke file deleted afterwards).
