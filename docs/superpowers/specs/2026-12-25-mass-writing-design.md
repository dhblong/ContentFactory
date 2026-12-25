# Đợt 2: AI viết bài hàng loạt

> Trạng thái: ĐÃ LÀM XONG (duyệt và làm 2026-12-25). Chưa chạy với AI thật.

## Mục đích
Từ danh sách bài và prompt của đợt 1, AI viết hàng loạt mà người dùng kiểm soát được chất lượng (viết thử trước), chi phí (mức trần) và sự cố (tạm dừng, chạy tiếp, viết lại bài lỗi).
Ngoài phạm vi: AI chấm văn phong, sửa bài trong app, trạng thái duyệt (đợt 3); đăng lên website; ảnh minh họa.

## Hướng đã cân nhắc
- **A (đã chọn): app gọi AI trực tiếp, vài bài cùng lúc, lưu từng bài ngay khi xong.** Dùng được với mọi AI đã bật, tắt app không mất bài đã viết. App phải mở trong lúc chạy.
- B: gửi cả lô qua Batch API. Thường rẻ hơn nhưng chờ lâu, mỗi hãng một kiểu. Có thể thêm sau.
- C: dịch vụ Windows chạy nền. Khó cài và khó theo dõi hơn lợi ích hiện tại.

## Luồng
1. **Viết thử** (chiến dịch còn Nháp): app chọn sẵn 5 bài, ưu tiên khác intent; người dùng đổi được. Chưa ưng thì sửa văn phong hoặc bài rồi thử lại.
2. **Đánh dấu sẵn sàng**, rồi **Viết tất cả**: hộp xác nhận ghi số bài, AI, chi phí ước tính, mức trần. Bài thử có prompt không đổi được giữ lại.
3. Theo dõi, tạm dừng, chạy tiếp. Hết bài chờ thì chiến dịch thành Hoàn tất, kể cả khi còn bài lỗi; có nút viết lại bài lỗi.
4. Đọc bài, chép, xuất tất cả (.md hoặc .html). Chưa viết thử mà bấm "Viết tất cả" thì app nhắc, không cấm.

## Tab "Bài đã viết"
AI, số bài cùng lúc (1–10, mặc định 3), mức trần; Viết thử / Viết tất cả / Tạm dừng / Dừng ngay / Chạy tiếp; tiến độ, token, tiền; danh sách bài có lọc và khung đọc.

## Trạng thái một bài
Chờ → Đang viết → Xong | Lỗi. Mỗi bài × biến thể là một dòng.
- Lưu kèm bài: prompt đã dùng, AI và model, token vào/ra, đơn giá lúc viết, số lần thử.
- Viết lại tạo phiên bản mới; phiên bản cũ còn đó và chỉ bị thay khi bản mới viết xong.
- Prompt hiện tại khác prompt đã dùng: ghi "Prompt đã đổi", không tự viết lại.

## Tạm dừng, tắt app, sự cố
- Tạm dừng: không nhận bài mới, viết nốt bài đang dở. "Dừng ngay": hủy cả bài đang viết, bài đó về Chờ.
- Tắt app khi đang chạy: hỏi lại. Mở lại app: bài Đang viết về Chờ, chiến dịch ở Tạm dừng, không tự chạy tiếp. Bài dở có thể bị tính tiền hai lần.
- Trong lúc chạy, app giữ cho máy không tự ngủ. Chỉ một chiến dịch chạy tại một thời điểm.

| Loại lỗi | App làm gì |
|---|---|
| 429, 5xx, mất mạng, hết thời gian chờ | Chờ tăng dần (theo Retry-After nếu có), tối đa 3 lần; gặp 429 thì mọi luồng cùng chờ |
| Sai API key, hết tiền, sai tên model (401, 402, 403, 404) | Tạm dừng cả chiến dịch, bài về Chờ |
| AI từ chối, bài rỗng | Bài Lỗi, bài khác vẫn chạy |
| Bài bị cắt | Thử lại một lần với giới hạn đầu ra lớn hơn, vẫn cắt thì Lỗi |
| 5 bài liên tiếp Lỗi | Tạm dừng và báo |

Việc tự thử lại của SDK phải tắt để không nhân số lần gọi.

## Chi phí
- Người dùng nhập giá USD mỗi 1 triệu token vào và ra cho từng AI trong Cài đặt → AI; app không ghi sẵn bảng giá.
- Mức trần tính cho cả chiến dịch, gồm viết thử, viết lại và lần gọi lỗi có báo token.
- Trước mỗi bài: đã dùng + ước tính bài đang viết + ước tính bài này > trần thì tạm dừng.
- Chưa nhập giá: đặt trần theo token. Nhà cung cấp không báo token thì app ước tính và ghi rõ.

## Kiểm tra tự động (không tốn tiền AI)
Bài vẫn là Xong nhưng có dấu cần xem: thiếu hoặc quá dài tiêu đề (60), meta (155); lệch quá 30% số từ; thiếu từ khóa chính trong tiêu đề hoặc mở đầu; còn `[CẦN KIỂM TRA: …]`; trùng tiêu đề hoặc trùng nhiều nội dung với bài khác. Bài mạng xã hội không kiểm tra tiêu đề và meta.

## Dữ liệu và ranh giới module
- Module `ContentGeneration` giữ lần chạy, bài và phiên bản bài; không tham chiếu Campaigns hay PromptEngine. Shell đưa prompt đã ghép và đổi trạng thái chiến dịch.
- Nhận bài bằng UPDATE có điều kiện để hai cửa sổ không viết trùng.
- `Shared/ContentFactory.Ai` thêm `IAiTextClient`: system + user + giới hạn đầu ra → nội dung, lý do dừng, token; lỗi có loại. API key không vào dữ liệu lưu hay thông báo lỗi.
- Cho phép Tạm dừng → Nháp và Hoàn tất → Nháp để thêm hoặc sửa bài; bài đã viết giữ nguyên.
- Xóa bài hoặc chiến dịch đã có nội dung: hỏi lại, rồi xóa cả nội dung.

## Kiểm thử
AI giả lập có kịch bản (429, sai key, bị cắt, từ chối), đồng hồ giả; không vượt trần khi chạy song song; không viết trùng; tắt giữa chừng rồi chạy tiếp (MariaDB thật); client AI với máy chủ HTTP giả.

## Quyết định khi làm
- "Viết tất cả" gặp bài đã viết có prompt đã đổi thì hỏi riêng; không đồng ý thì giữ bài cũ.
- Viết thử, viết lại một bài và viết lại bài lỗi không đổi trạng thái chiến dịch.
- Nhà cung cấp yêu cầu chờ quá 5 phút thì tạm dừng chiến dịch thay vì chờ.
- Mỗi bài đang viết có thời hạn giữ 90 giây, được gia hạn khi app còn chạy. App tắt đột ngột thì phải chờ hết hạn mới viết tiếp được.
- Chưa có bài nào để học thì ước tính 6 token đầu ra mỗi từ; sau đó theo số thật của các bài đã viết bằng cùng model.
- Hết tiền hoặc sai key báo bằng HTTP 400/429 vẫn được nhận ra qua nội dung lỗi.
- Xóa một bài vẫn giữ chi phí của bài đó trong mức trần; xóa chiến dịch thì xóa hết.
