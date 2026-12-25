# Gom nhóm từ khóa tự động bằng AI — Thiết kế

Ngày: 2026-12-25 · Trạng thái: đã duyệt ("ok", phương án A)

## Mục đích
Từ kho từ khóa đã có, tự chia nhóm theo **chủ đề/sản phẩm** để so mảng nào có nhiều lượt tìm. Dùng lại nhóm từ khóa hiện có, không tạo khái niệm mới.

## Các cách đã cân nhắc
- **A — theo chủ đề/sản phẩm. Đã chọn.** Ít nhóm, dễ so sánh, đúng mục đích phân tích dự án.
- B — theo bài viết (cùng ý định tìm kiếm). Hợp để lập kế hoạch nội dung nhưng ra rất nhiều nhóm nhỏ.
- Một bước, mỗi lô tự đặt tên nhóm: bị loại vì các lô sinh ra nhóm trùng ý.

## Thiết kế
Nút **Gom nhóm bằng AI** ở trang Từ khóa mở một khung ba bước:
1. **Đề xuất:** gửi các từ đang hiện, mặc định bỏ qua từ đã có nhóm. AI nhận kèm danh sách nhóm đã có và nhóm vừa đề xuất ở lô trước, chỉ đề xuất nhóm còn thiếu. Lô 500 từ (câu trả lời rất ngắn).
2. **Chốt nhóm:** sửa tên, bỏ, thêm nhóm. Nhóm đã có trong kho không đổi tên được ở đây. AI xếp từng từ vào đúng một nhóm đã chốt, lô 250 từ.
3. **Xem trước và lưu:** mỗi nhóm có số từ, tổng lượt tìm/tháng và danh sách từ; bỏ tick nhóm không muốn lưu. Từ không hợp nhóm nào, AI bỏ sót hoặc lô lỗi là "chưa xếp được".

Không lưu gì trước khi bấm Lưu. Lưu chỉ thêm từ vào nhóm, không gỡ nhóm cũ. Hủy giữa chừng giữ kết quả các lô đã xong. Lô lỗi: báo ngay, các lô sau vẫn chạy.
Tên nhóm trùng nhau khi bỏ qua hoa thường và khoảng trắng thì tính là một; ưu tiên cách viết đã có trong kho.
