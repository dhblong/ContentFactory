# Campaigns Module — Design

## Intent
Chiến dịch là "đơn hàng" sinh nội dung: lưu **cần sinh gì** (loại nội dung, chủ đề đầu vào, giọng văn, số biến thể) và **trạng thái**. Các module khác (PromptEngine, ContentGeneration, PublishingExport) đọc chiến dịch để làm việc của mình. Người dùng duyệt thiết kế này ngày 2026-12-19.

## Đã chốt với người dùng
- Màn hình Chiến dịch: danh sách + "Tạo mới".
- Chiến dịch gồm: tên, mục tiêu, **một** loại nội dung (Social / SEO / Bài dài), danh sách chủ đề/từ khóa (dán hoặc nhập file, mỗi dòng = một bài), giọng văn/thương hiệu, ngôn ngữ (mặc định tiếng Việt), số biến thể mỗi chủ đề.
- Trạng thái: Nháp → Sẵn sàng → Đang chạy ⇄ Tạm dừng → Hoàn tất / Đã hủy. Chỉ **Nháp** mới sửa được đầu vào.
- Ngoài phạm vi: ghép prompt, gọi Gemini, xuất bài.

## Non-goals / anti-goals
- Không chạy batch, không gọi AI ở module này.
- Shell không chạm Domain: UI chỉ dùng DTO/use case của Application (AGENT.md §4).
- Không viết thừa: không phân quyền, không nhiều người dùng, không lịch chạy.

## Approaches (cho tầng lưu trữ)
- **Chọn:** Dapper trên `IDbConnectionFactory`, repository trong `Campaigns.Infrastructure`, script SQL MariaDB nhúng trong cùng assembly — đúng quyết định Dapper/DI ở phase A.
- Bỏ: lưu chủ đề dạng JSON trong một cột — khó truy vấn/đánh dấu tiến độ từng chủ đề sau này.
- Bỏ: event sourcing — quá mức cho nhu cầu hiện tại.

## Builder's calls (mình tự quyết — người dùng xem lại)
- **Giới hạn:** tên bắt buộc ≤ 200 ký tự; mục tiêu ≤ 1000; giọng văn ≤ 1000; chủ đề ≤ 500 ký tự/dòng; biến thể 1–20 (mặc định 1); ngôn ngữ mã ISO ngắn, mặc định `vi`.
- **Nhập chủ đề:** dán văn bản hoặc chọn file `.txt` UTF-8; mỗi dòng một chủ đề; bỏ dòng trống, cắt khoảng trắng hai đầu; **bỏ dòng trùng** trong cùng chiến dịch (so sánh sau chuẩn hóa NFC, không phân biệt hoa thường). Thêm chủ đề nối vào cuối; có xóa từng chủ đề và xóa tất cả.
- **Chuyển trạng thái hợp lệ:** Nháp→Sẵn sàng (cần ≥ 1 chủ đề); Sẵn sàng→Nháp (để sửa tiếp); Sẵn sàng→Đang chạy; Đang chạy→Tạm dừng; Tạm dừng→Đang chạy; Đang chạy→Hoàn tất; Nháp/Sẵn sàng/Đang chạy/Tạm dừng→Đã hủy. Chuyển khác → lỗi `Campaign.InvalidTransition`. UI phase này chỉ có nút: Đánh dấu sẵn sàng, Quay lại nháp, Hủy (Chạy/Tạm dừng/Hoàn tất do ContentGeneration gọi sau).
- **Xóa chiến dịch:** chỉ khi Nháp hoặc Đã hủy.
- **Lưu trữ:** bảng `campaigns`, `campaign_topics` (FK, `ON DELETE CASCADE`), `utf8mb4`; cột `version` để chống ghi đè đồng thời (optimistic concurrency) — sai version → lỗi `Campaign.ConcurrencyConflict`.
- **Migration:** app chạy `IDatabaseMigrator` khi khởi động nếu đã có connection string; lỗi → hộp thoại báo lỗi và vẫn mở app ở chế độ không có dữ liệu. Chưa có connection string → màn hình báo cần cấu hình.
- **Test lưu trữ thật** chạy với MariaDB khi có biến môi trường `CF_TEST_MARIADB` (connection string tới DB test riêng); không có thì bỏ qua (skip có lý do).
