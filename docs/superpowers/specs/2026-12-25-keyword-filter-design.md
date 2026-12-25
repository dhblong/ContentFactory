# Lọc từ khóa hai lớp (regex → AI) — Thiết kế

Ngày: 2026-12-25 · Trạng thái: đã duyệt ("ok") · Bổ sung cho `2026-12-20-keywords-module-design.md`

## Mục đích
Kho chỉ còn từ khóa đáng phân tích mà người dùng không phải dò tay hàng nghìn dòng. Chu trình người dùng yêu cầu: **từ khóa → regex loại từ kỳ lạ/đặc biệt → gửi AI, mỗi lần 250 từ**.

## Mục tiêu / Không làm / Thất bại nếu
- **Mục tiêu:** hai lớp lọc trong panel "Thêm từ khóa", dùng chung cho cả 3 nguồn.
- **Không làm:** lọc lại từ đã có trong kho; người dùng tự sửa regex; tự động gọi AI khi bấm Xem trước.
- **Thất bại nếu:** từ bị loại biến mất mà người dùng không biết; regex loại nhầm từ có số/đơn vị ("đèn led 12v", "kệ 1.5m", "bóng e27", "tranh 40x60"); một lô AI lỗi làm mất kết quả các lô khác.

## Các cách đã cân nhắc (tiêu chí của AI)
- **A — chỉ loại từ rác** (vô nghĩa, gõ sai, không phải tiếng Việt). Không cần nhập thêm, nhưng từ lạc đề còn lại.
- **B — từ rác và từ lạc chủ đề. Đã chọn.** Người dùng gõ một dòng chủ đề; để trống thì chạy như A.

## Thiết kế
1. **Regex** chạy tự động khi Xem trước, trước khi tra lượng tìm kiếm. Bắt: URL/tên miền, email, toán tử tìm kiếm (`site:`, `inurl:`…), emoji, ký tự lạ, chữ không phải Latin, chuỗi không có chữ cái nào. Từ bị bắt không gửi đi tra lượng tìm kiếm; mặc định không tick, trạng thái "Ký tự lạ", vẫn tick lại được.
2. **Nút "Lọc bằng AI"** trên bảng xem trước, kèm ô **Chủ đề** và ô chọn AI (các AI đang bật trong Cài đặt; mặc định như phần LSI). Chỉ gửi các từ đang tick.
3. **Lô 250 từ**, gửi lần lượt, hiện "lô 2/8", có nút Hủy. Hủy giữ kết quả các lô đã xong.
4. **Không xóa từ nào:** từ AI loại thì bỏ tick, ghi lý do "AI: từ rác" / "AI: lạc chủ đề". Tick lại được.
5. **Lô lỗi hoặc từ AI bỏ sót:** giữ tick, ghi "AI chưa kiểm tra"; các lô khác vẫn chạy; hiện lỗi của AI.

## Để người làm quyết
AI trả lời theo số thứ tự từng từ thay vì chép lại chữ, để không lệch chính tả và để phát hiện từ bị bỏ sót.

## Bổ sung sau review (2026-12-25)
- Regex giữ thêm `* ~ — “ ” ‘ ″ ′ º ½ ¼ ¾`; ký tự vô hình dính theo khi dán từ web được bỏ lúc làm sạch từ khóa.
- Lỗi AI hiện ngay khi lô đầu tiên lỗi, và vẫn còn sau khi bấm Hủy.
- Từ lạ được tick lại và AI cho giữ thì thành từ bình thường, trạng thái "AI: giữ lại".

## Lọc kho từ khóa đã lưu (người dùng yêu cầu 2026-12-25)
Bỏ giới hạn "không lọc lại từ đã có trong kho". Trang Từ khóa có nút **Lọc từ khóa**, mở khung gồm Chủ đề, chọn AI và **Bắt đầu lọc**. Lọc các từ đang hiện theo bộ lọc: regex trước, rồi AI 250 từ một lần (chưa có AI thì chỉ chạy regex). Từ bị loại không bị xóa: được tick sẵn, danh sách chỉ hiện chúng kèm cột "Kết quả lọc"; người dùng bỏ tick từ muốn giữ rồi bấm "Xóa đã chọn". "Bỏ kết quả lọc" quay lại như cũ.
