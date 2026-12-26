# ContentFactory — Master Blueprint (WPF + .NET 11 + MariaDB + Gemini AI)

## 1. Tổng quan & Mục tiêu
- **Sản phẩm:** Ứng dụng desktop Windows (`ContentFactory`) hỗ trợ sinh hàng nghìn nội dung (**Social, SEO, bài viết dài**) theo lô, có Pause/Resume/Cancel, chống trùng lặp, lưu vết chi phí và biên dịch prompt động theo quy tắc.
- **Stack:** WPF + Modular Clean Architecture + .NET 11 (STS, hỗ trợ đến 11/2028) + MVVM (`CommunityToolkit.Mvvm`) + DI (`Microsoft.Extensions.Hosting`) + MariaDB + Gemini AI (`Google.GenAI`).
- **Điểm nghẽn cốt lõi:** Không nằm ở UI mà ở **điều phối batch** (rate limit, `429/5xx`, retry/backoff, idempotency), **độ đa dạng & chống trùng lặp**, và **bảo mật** (API key, connection string DB).

## 2. Lưu ý vận hành theo Stack
- **.NET 11 & Persistence:** Kiểm tra tương thích NuGet của provider MariaDB/EF Core trước khi khóa phiên bản. Với batch hàng nghìn bản ghi, tránh `SaveChanges()` từng dòng; dùng bulk/batch insert hoặc `MySqlConnector` / Dapper cho tác vụ ghi nặng.
- **Gemini AI:** Dùng SDK .NET chính thức (`Google.GenAI`), ưu tiên structured output (JSON Schema) cho pha sinh brief/prompt và metadata SEO. Với lô rất lớn không cần streaming tức thì, cân nhắc cơ chế xử lý theo lô/nền phía provider (nếu bật cho model dùng) để giảm chi phí và áp lực rate limit.

## 3. Cấu trúc Solution (Modular Clean Architecture)

```text
ContentFactory.sln
├── Modules/      # mỗi module: Domain / Application / Infrastructure
│   ├── Campaigns/              # Chiến dịch, kế hoạch bài viết (từ khóa chính, intent, người đọc)
│   ├── ContentGeneration/      # AI viết bài hàng loạt, chi phí, phiên bản bài
│   ├── Crawler/                # Quét website
│   ├── GoogleServices/         # Google Ads, Search Console
│   ├── Keywords/               # Kho từ khóa, lọc và gom nhóm bằng AI, LSI
│   ├── PromptEngine/           # Ghép prompt
│   ├── PublishingExport/       # Chưa làm
│   ├── SeoAudit/               # Chấm SEO
│   ├── Settings/               # config.xml: MariaDB, AI, giá token
│   ├── WritingStyles/          # Bài viết mẫu và quy tắc văn phong
│   └── BusinessFacts/          # Hồ sơ thông tin thật và phần chọn mục cho từng bài
├── Shared/
│   ├── ContentFactory.Ai/                      # Gọi Claude, Gemini, AI kiểu OpenAI
│   ├── ContentFactory.BuildingBlocks/          # Result, Error, kiểu dùng chung
│   ├── ContentFactory.Markup/                  # Markdown <-> HTML
│   ├── ContentFactory.Persistence.Abstractions/
│   └── ContentFactory.Persistence.MariaDb/     # Dapper, DbUp
├── Shell.Wpf/    # Generic Host, DI, MVVM, Views; nơi duy nhất nối các module
├── tests/        # test từng module, test MariaDB thật, test ranh giới module
└── docs/superpowers/   # specs: thiết kế đã duyệt; plans: kế hoạch
```

Các module không tham chiếu lẫn nhau; `tests/ContentFactory.ArchitectureTests` kiểm tra điều này.

### Tiến độ (2026-12-25)

| Phần | Trạng thái | Thiết kế trong `docs/superpowers/specs/` |
|---|---|---|
| Lọc và gom nhóm từ khóa bằng AI | Xong | `2026-12-25-keyword-filter-design.md`, `2026-12-25-keyword-ai-grouping-design.md` |
| Bài viết mẫu, văn phong | Xong | `2026-12-25-writing-styles-design.md` |
| Đợt 1: nhóm từ khóa → danh sách bài → prompt | Xong | `2026-12-25-article-plan-design.md` |
| Đợt 2: AI viết bài hàng loạt | Xong, chưa thử với AI thật | `2026-12-25-mass-writing-design.md` |
| Đợt 3: AI chấm văn phong, người dùng duyệt | Xong, chưa thử với AI thật | `2026-12-25-article-review-design.md` |
| Hồ sơ thông tin thật | Xong, chưa thử với AI thật | `2026-12-25-business-facts-design.md` |
| Mẫu prompt, prompt mặc định mới | Xong, chưa thử với AI thật | `2026-12-26-prompt-templates-design.md` |

Test MariaDB chỉ chạy khi có biến môi trường `CF_TEST_MARIADB`.

## 4.Lưu ý quan trọng
.Code tổ chức theo nguyên tắc solid
.Phần giao diện không quan tâm tới phần lõi thư viên.
.Viết code tối ưu nhất và bám xác yêu cầu không viết thừa.
.Cái gì không rõ cần hỏi lại không tự suy diễn.