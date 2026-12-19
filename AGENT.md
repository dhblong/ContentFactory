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
├── Modules/
│   ├── Campaigns/
│   │   ├── ContentFactory.Campaigns.Domain/
│   │   ├── ContentFactory.Campaigns.Application/
│   │   └── ContentFactory.Campaigns.Infrastructure/
│   ├── PromptEngine/
│   │   ├── ContentFactory.PromptEngine.Domain/
│   │   ├── ContentFactory.PromptEngine.Application/
│   │   └── ContentFactory.PromptEngine.Infrastructure/
│   ├── ContentGeneration/
│   │   ├── ContentFactory.ContentGeneration.Domain/
│   │   ├── ContentFactory.ContentGeneration.Application/
│   │   └── ContentFactory.ContentGeneration.Infrastructure/
│   └── PublishingExport/
│       ├── ContentFactory.PublishingExport.Domain/
│       ├── ContentFactory.PublishingExport.Application/
│       └── ContentFactory.PublishingExport.Infrastructure/
├── Shared/
│   ├── ContentFactory.BuildingBlocks/      # Result<T>, Clock, Hashing, Outbox/Job contracts
│   └── ContentFactory.Persistence.MariaDb/ # DbContext, Migrations, Dapper/Bulk helpers
└── Shell.Wpf/                              # Generic Host, DI, CommunityToolkit.Mvvm, Views

## 4.Lưu ý quan trọng
.Code tổ chức theo nguyên tắc solid
.Phần giao diện không quan tâm tới phần lõi thư viên.
.Viết code tối ưu nhất và bám xác yêu cầu không viết thừa.
.Cái gì không rõ cần hỏi lại không tự suy diễn.