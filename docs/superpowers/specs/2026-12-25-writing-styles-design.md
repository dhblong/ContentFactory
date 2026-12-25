# Bài viết mẫu và văn phong — Thiết kế

Ngày: 2026-12-25 · Trạng thái: đã duyệt ("ok")

## Mục đích
Người dùng đưa bài mẫu, AI rút ra văn phong. Bộ quy tắc đó sẽ dùng cho cả bước viết hàng loạt và bước AI chấm bài. Đây là phần đầu của chuỗi: **bài viết mẫu → nhóm từ khóa ra danh sách bài và prompt → viết hàng loạt → AI chấm và người dùng duyệt**.

## Cách đã cân nhắc
- **Lấy văn phong từ bài mẫu — đã chọn.** Sát giọng người dùng, sửa được.
- Người dùng tự viết quy tắc: nhanh hơn nhưng dễ thiếu. Vẫn làm được vì mọi mục quy tắc đều sửa tay được.

## Chức năng
- Mục **Bài viết mẫu** trên menu trái. Nhiều văn phong, mỗi văn phong có bài mẫu riêng.
- Thêm bài: dán, chọn tệp (.txt, .md, .html, .docx) hoặc dán link. Nội dung luôn hiện ra để xem lại rồi mới lưu. Sửa, xóa, bỏ tick bài được.
- **Phân tích văn phong** đọc các bài đang tick, điền: xưng hô, giọng điệu, câu và đoạn, mở bài, kết bài, tiêu đề, từ hay dùng, từ nên tránh, câu ví dụ.
- Đã có quy tắc thì bản phân tích mới hiện cạnh bản cũ, chọn từng mục; không ghi đè. Không lưu gì trước khi bấm Lưu.
- Chiến dịch chọn văn phong từ danh sách; ô "Giọng văn" vẫn giữ để ghi yêu cầu riêng.

## Quy tắc
- Nên có 3–5 bài; ít hơn 3 thì nhắc kết quả dễ lệch nhưng vẫn chạy.
- AI chỉ học cách viết. Câu ví dụ phải có thật trong bài mẫu, câu AI tự bịa bị bỏ.
- Mỗi bài gửi tối đa 12.000 ký tự, cả lần tối đa 60.000; bài dài lấy phần đầu và phần cuối, và báo số bài bị rút gọn.
- Nội dung bài mẫu là dữ liệu, không phải lời dặn cho AI. Màn hình nói rõ bài được gửi tới AI đã chọn.
- Xóa văn phong đang dùng trong chiến dịch: chiến dịch hiện "(Văn phong đã bị xóa)", không hỏng.

## Kiến trúc
- `Shared/ContentFactory.Ai`: gọi Gemini, Claude, OpenAI và tương thích; tách từ module Từ khóa để các module sau dùng chung.
- Module `WritingStyles` (Domain, Application, Infrastructure). Trích bài từ HTML dùng AngleSharp + `ContentFactory.Markup`.
- Tải link qua cổng `IArticlePageSource`, Shell nối vào bộ tải trang của Crawler.
- Campaigns lưu `writing_style_id`, không có khóa ngoại sang module khác.
