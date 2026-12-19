# AI providers settings — design

**Intent.** Configure several AI providers (not only Gemini) in the app, stored in `config.xml` (plain text, CDATA) next to the Database section. The later ContentGeneration module reads them from configuration (`AiProviders:{i}:…`). This feature only stores and tests them; it does not generate content.

**Provider types (user: "cần toàn bộ"):** Gemini, OpenAI, Claude (Anthropic), DeepSeek, OpenAI-compatible (user-entered Base URL: OpenRouter, Groq, local Ollama…). Each type may be added several times.

## Fields and rules
| Field | Rule |
|---|---|
| Name | required, ≤ 100 chars, unique (trimmed, case-insensitive) |
| Type | one of the five |
| ApiKey | required except OpenAI-compatible (local servers need none); kept verbatim |
| Model | required, ≤ 200 chars |
| BaseUrl | OpenAI-compatible only: required, absolute `http`/`https`; empty for other types |
| Enabled | bool |
| IsDefault | exactly one enabled entry is default when any is enabled; a disabled entry is never default |

## Test ("Kiểm tra")
Lists the provider's models — no tokens spent — and fills the Model suggestions.
| Type | Request | Auth | Models from |
|---|---|---|---|
| Gemini | `GET https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000` | `x-goog-api-key` | `models[].name` minus `models/` |
| OpenAI | `GET https://api.openai.com/v1/models` | `Authorization: Bearer` | `data[].id` |
| Claude | `GET https://api.anthropic.com/v1/models?limit=1000` | `Authorization: Bearer` + `anthropic-version: 2026-10-21` | `data[].id` |
| DeepSeek | `GET https://api.deepseek.com/models` | `Authorization: Bearer` | `data[].id` |
| OpenAI-compatible | `GET {BaseUrl without trailing /}/models` | Bearer only when a key is set | `data[].id` |
Sources: ai.google.dev/api (models.list, auth), developers.openai.com (models.list), platform.claude.com/docs/en/api/models/list and api-keys, api-docs.deepseek.com/api/list-models.

Errors → Vietnamese message: 401/403 "API key không hợp lệ hoặc không có quyền", 429 "Bị giới hạn tốc độ hoặc hết quota", other status "Lỗi HTTP {code}: {first 200 chars of body}", network / 15 s timeout "Không kết nối được: {reason}". The key never appears in messages.

## config.xml
```xml
<AiProviders>
  <Provider>
    <Name><![CDATA[Gemini chính]]></Name><Type><![CDATA[Gemini]]></Type>
    <ApiKey><![CDATA[…]]></ApiKey><Model><![CDATA[…]]></Model><BaseUrl><![CDATA[]]></BaseUrl>
    <Enabled><![CDATA[true]]></Enabled><IsDefault><![CDATA[true]]></IsDefault>
  </Provider>
</AiProviders>
```
`XmlSettingsFile` gains list sections: an element whose children have child elements is a list, flattened to `Section:{index}:Key` (standard .NET configuration arrays). Saving a list replaces the whole list section; other sections untouched. Items with an unknown `Type` (hand edits) are skipped when loading and dropped on the next save.

## UI
Menu *Cài đặt → Cấu hình AI…*: list (Name, Type, ★ default, greyed when disabled) with *Thêm / Xóa / Đặt làm mặc định*; form for the selected entry (Tên, Loại, API key with show/hide, Model — editable combo with tested suggestions, Base URL only for OpenAI-compatible, Bật); *Kiểm tra*, *Lưu*, *Đóng*. First added entry becomes default. Save validates the whole list; errors name the entry.

## Structure
- Settings.Domain: `AiProviderType`, `AiProvider`, `AiProviderList` (list rules).
- Settings.Application: separate `IAiSettingsService` (get / test / save) — not added to `ISettingsService` (interface segregation); ports `IAiSettingsStore`, `IAiModelCatalog`.
- Settings.Infrastructure: list support in `XmlSettingsFile`, store, `Ai/` HTTP clients (one per auth style; OpenAI, DeepSeek and compatible share the OpenAI-style client with different base URLs) via `IHttpClientFactory` (Microsoft.Extensions.Http 11.0.1).
- Shell: `AiSettingsWindow`, `AiSettingsViewModel`, menu item.

**Non-goals.** Calling models to generate; key rotation/round-robin policy; encryption; per-provider rate-limit settings.
