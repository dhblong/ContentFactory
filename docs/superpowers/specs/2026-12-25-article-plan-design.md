# Đợt 1: nhóm từ khóa → chiến dịch → danh sách bài → prompt

> Trạng thái: ĐÃ DUYỆT (2026-12-25).

## Mục đích
Từ các nhóm từ khóa đã gom, có được danh sách bài cần viết (không bài nào tranh hạng với bài nào) và một prompt hoàn chỉnh cho mỗi bài.
Ngoài phạm vi: gọi AI viết bài (đợt 2), chấm văn phong và duyệt bài (đợt 3), màn hình sửa khối prompt.

## Hướng đã cân nhắc
- **A (đề xuất): mở rộng chủ đề của chiến dịch thành "bài cần viết".** Mỗi chủ đề có thêm từ khóa chính, từ phụ, intent, người đọc, độ dài, yêu cầu thêm. Chủ đề nhập tay cũ vẫn dùng được, các trường mới để trống.
- B: module "Kế hoạch bài" riêng. Tách bạch hơn nhưng có hai danh sách (chủ đề và bài) phải giữ khớp nhau.
- C: AI viết luôn từng prompt. Tốn tiền, mỗi prompt một kiểu, khó sửa đồng loạt.

## Luồng
1. Màn hình Từ khóa: chọn một nhóm → "Tạo chiến dịch". Chiến dịch nháp mang tên nhóm, loại SEO, 1 biến thể mỗi bài.
2. "Chia thành bài viết" bằng AI: gửi từ khóa chính của nhóm, 250 từ một lần. Lô sau thấy tên các bài lô trước để xếp thêm vào thay vì tạo bài trùng.
   AI trả: tiêu đề gợi ý, số thứ tự các từ thuộc bài, intent, người đọc.
   App tự chọn từ khóa chính = từ có lượt tìm cao nhất trong bài. Mỗi từ chỉ thuộc một bài. Từ AI bỏ sót vào "Chưa xếp được".
3. Bản xem trước: sửa tiêu đề, intent, người đọc; đổi từ khóa chính; gộp hai bài; chuyển từ sang bài khác; bỏ tick bài. Chỉ lưu khi bấm Lưu.
   Bài có từ khóa chính đã nằm trong chiến dịch khác: cảnh báo kèm tên chiến dịch và bỏ tick sẵn.
4. Tab Prompt: app ghép prompt từ bài + văn phong + mục tiêu chiến dịch. Không gọi AI, không lưu prompt; sửa bài hoặc văn phong là prompt đổi theo.
   Chép từng prompt, hoặc xuất tất cả ra một tệp .txt mỗi bài.

## Intent
| Intent | Kiểu bài | Độ dài mặc định |
|---|---|---|
| Tìm hiểu | Hướng dẫn, giải thích | 1.500 từ |
| Tìm ý tưởng | Danh sách mẫu, gợi ý | 1.200 từ |
| So sánh, chọn mua | Tiêu chí, so sánh, gợi ý theo nhu cầu | 1.500 từ |
| Mua ngay | Giới thiệu, lý do mua, kêu gọi | 800 từ |

## Prompt gồm
Vai trò; người đọc và intent; nhiệm vụ theo kiểu bài; từ khóa chính, từ phụ (dùng tự nhiên, không nhồi); 9 mục văn phong (mục trống thì bỏ); yêu cầu riêng; độ dài; định dạng Markdown (tiêu đề, meta description, nội dung).
Không bịa giá, số liệu, chính sách, đánh giá: chỗ cần thông tin thật ghi `[CẦN KIỂM TRA: …]`, để đợt 3 đẩy các bài này lên đầu khi duyệt.

## Lỗi có sẵn phải sửa trong PromptEngine
- Khối mặc định không dùng giá trị trục biến thể, và tên trục có dấu không khớp mẫu `{{biến}}`: chọn 3 biến thể thì ra 3 prompt giống hệt nhau.
- `Fingerprint` không tính giá trị trục nên không phân biệt được biến thể.
- Tên loại nội dung chèn vào prompt là mã tiếng Anh ("Seo", "LongForm").

## Lỗi và hủy
Lô lỗi: các lô khác vẫn chạy, từ của lô lỗi vào "Chưa xếp được" và chia lại được. Hủy giữ các lô đã xong. Chỉ sửa kế hoạch khi chiến dịch là Nháp.
