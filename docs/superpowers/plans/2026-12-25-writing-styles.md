# Bài viết mẫu và văn phong — Kế hoạch

**Spec:** docs/superpowers/specs/2026-12-25-writing-styles-design.md
**Cách làm:** lần lượt trong phiên, viết test trước. Không commit khi chưa được yêu cầu.

- [x] **1. Tách `Shared/ContentFactory.Ai`.** `IAiJsonClient.GenerateJsonAsync<TReply>(model, prompt, schema, ct)`, `AiJson.CallAsync<TReply>`, `AiException`, `AiModelChoice`, `AiKind`, `IAiModelCatalog`. Hành vi module Từ khóa giữ nguyên; test cũ là bằng chứng.
- [x] **2. Module `WritingStyles`.** `IWritingStyleService` (văn phong, bài mẫu, quy tắc, phân tích, nhập tệp/link), `DapperWritingStyleRepository`, `StyleAnalyzer`, `ArticleReader`. Test: giới hạn, trùng tên, rút gọn, câu ví dụ bịa, .docx, HTML, link lỗi.
- [x] **3. Chiến dịch lưu `WritingStyleId`.** Cột mới, đi qua domain, contract, repository.
- [x] **4. Màn hình.** `WritingStylesViewModel`, `WritingStylesView`, menu, ô chọn văn phong trong chiến dịch.
- [x] **5. Chạy toàn bộ test, xem ảnh màn hình.**

**Cần để ý:** link chuyển hướng hoặc trang dựng bằng JavaScript; tệp không phải UTF-8; .docx hỏng; đổi văn phong khi đang sửa dở; hủy khi AI đang chạy.
