# Kế hoạch đợt 1: nhóm từ khóa → chiến dịch → danh sách bài → prompt

Thiết kế: `docs/superpowers/specs/2026-12-25-article-plan-design.md`

- [x] **PromptEngine:** giá trị trục vào prompt qua `{{variation}}`, dấu vân tay tính từ nội dung prompt, tên loại nội dung bằng tiếng Việt, sửa lỗi chỉ số âm khi băm chủ đề; nhúng script SQL; `IArticlePromptBuilder`.
- [x] **Campaigns:** `ArticlePlan` lưu dạng JSON trong `campaign_topics.plan_json` (migration 0004), `SaveArticlesAsync` lưu tất cả hoặc không lưu gì, `ListUsedKeywordsAsync`.
- [x] **AI chia bài:** `IArticlePlanningService` + `ArticlePlanner`, lô 250 từ, lô sau biết bài của lô trước, từ bị xếp vào hai bài thì để người dùng quyết.
- [x] **Giao diện:** nút "Tạo chiến dịch" ở trang Từ khóa; tab Thiết lập / Bài viết / Prompt; xem trước, gộp, chuyển từ; sửa bài; chép và xuất prompt.
- [x] **Kiểm tra:** chạy mọi test với MariaDB, xem ảnh chụp màn hình.

Quyết định khi làm:
- Phần chia bài nằm trong module Campaigns; Shell chuyển từ khóa kèm lượt tìm sang.
- Script seed của PromptEngine được sửa thẳng, không thêm migration: trước đây script chưa được nhúng nên chưa từng chạy ở đâu.
- Một biến thể thì không ép "góc tiếp cận", để kiểu bài theo intent quyết định.
