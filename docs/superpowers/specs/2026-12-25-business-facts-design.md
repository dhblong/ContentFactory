# Hồ sơ thông tin thật

> Trạng thái: ĐÃ DUYỆT (2026-12-25).

## Mục đích
Bài viết hiện chỉ có từ khóa và giọng văn, nên hoặc chung chung, hoặc đầy dấu `[CẦN KIỂM TRA]`. Hồ sơ là nơi người dùng nhập một lần các thông tin đúng về việc kinh doanh; app đưa phần liên quan vào prompt của từng bài.

Thành công khi: bài nêu được sản phẩm, giá, chính sách và kinh nghiệm thật; số dấu `[CẦN KIỂM TRA]` giảm; không bài nào dùng giá đã hết hạn.

**Ngoài phạm vi:** đồng bộ sản phẩm từ website hoặc phần mềm bán hàng, AI chấm chất lượng nội dung, so trùng với bài trên website, gợi ý thêm chủ đề.

## Hướng đã cân nhắc
Cách chọn thông tin cho mỗi bài:
- **A (đề xuất): khớp cụm từ.** Mỗi mục ghi "Dùng cho" (ví dụ `đèn ngủ, đèn đầu giường`). Bài có cụm đó trong tiêu đề hoặc từ khóa thì được đưa vào. Miễn phí, đoán trước được, người dùng sửa được. Nhược điểm: phải điền cụm từ; AI điền sẵn khi nhập từ tài liệu.
- B: AI chọn cho từng bài. Hiểu nghĩa tốt hơn, nhưng tốn thêm một lần gọi mỗi bài, và kết quả đổi giữa các lần nên prompt bị báo "đã đổi" vô cớ.
- C: gửi cả hồ sơ cho mọi bài. Đơn giản nhất nhưng tốn token, và AI dễ nhét thông tin lạc đề.

Hướng A mà chọn sót thì người dùng ghim thêm cho từng bài.

## Hồ sơ gồm gì
Có thể có nhiều hồ sơ, mỗi thương hiệu hoặc website một hồ sơ. Mỗi chiến dịch chọn một.

**Thông tin chung** (đưa vào mọi bài): tên thương hiệu, bán gì và cho ai, khu vực phục vụ, điểm khác biệt, cách liên hệ, điều không được viết. Mục trống thì bỏ qua.

**Các mục thông tin**, mỗi mục có:

| Trường | Ghi chú |
|---|---|
| Loại | Sản phẩm, Chính sách, Kinh nghiệm thực tế, Câu khách hay hỏi |
| Tên | Ví dụ "Đèn ngủ gỗ sồi" |
| Nội dung | Tối đa 2.000 ký tự: giá, kích thước, chất liệu, câu trả lời... |
| Dùng cho | Các cụm từ, cách nhau bằng dấu phẩy. Để trống = dùng cho mọi bài |
| Link | Không bắt buộc; có thì bài được phép dẫn link này |
| Kiểm tra lại trước ngày | Không bắt buộc, nên có với giá và khuyến mãi |
| Đang dùng | Bỏ tick để tạm ngưng mà không xóa |

## Luồng
1. Trang mới **Hồ sơ thông tin** trên menu trái, dưới Bài viết mẫu.
2. Nhập bằng tay, hoặc **Lấy từ tài liệu**: dán chữ, dán link, hoặc chọn tệp. AI tách thành từng mục, người dùng sửa và tick rồi mới lưu.
3. Chiến dịch có thêm ô **Hồ sơ thông tin**, cạnh ô Văn phong.
4. Tab Prompt hiện mỗi bài dùng mục nào. Người dùng ghim thêm hoặc bỏ mục cho riêng bài đó.
5. Viết, chấm và duyệt như cũ.

## Lấy từ tài liệu
- AI trả loại, tên, nội dung, cụm "Dùng cho" và câu gốc làm căn cứ. Mục nào có câu gốc không nằm trong tài liệu thì bị loại.
- Con số trong nội dung mà tài liệu không có thì mục đó được đánh dấu và không tick sẵn.
- Mục trùng tên với mục đang có: hiện hai bản cạnh nhau để chọn, không ghi đè.
- Tài liệu chỉ là dữ liệu, AI không làm theo yêu cầu viết trong đó. Tài liệu dài được chia phần và có nút Hủy.

## Chọn mục cho mỗi bài
- So cụm "Dùng cho" với tiêu đề, từ khóa chính và từ phụ. Không phân biệt hoa thường, so trọn từ, giữ dấu tiếng Việt.
- Thứ tự ưu tiên: mục ghim, mục khớp từ khóa chính, mục khớp tiêu đề, mục khớp từ phụ, mục dùng cho mọi bài. Bằng nhau thì theo thứ tự trong hồ sơ, để cùng dữ liệu luôn ra cùng prompt.
- Tối đa 6.000 ký tự mỗi bài, không cắt ngang một mục. Mục không vừa được nêu tên ở tab Prompt.
- Mục đã quá ngày kiểm tra lại thì **không gửi**, kể cả khi đã ghim. App nhắc ở trang Hồ sơ và tab Prompt.

## Trong prompt
Thêm khối "Thông tin thật", đặt ở phần yêu cầu của bài, với các quy định:
- Chỉ nêu giá, thông số, chính sách, cam kết có trong khối này, và không đổi con số.
- Chỉ dùng thông tin hợp với ý bài; không liệt kê hết, không biến bài hướng dẫn thành quảng cáo.
- Kinh nghiệm thực tế được viết lại tự nhiên, không thêm chi tiết.
- Thiếu thông tin thì vẫn ghi `[CẦN KIỂM TRA: ...]`.
- Bài không có hồ sơ thì prompt giữ nguyên như hiện nay.

AI chấm đã liệt kê giá và số liệu mà prompt không cung cấp. Khối này phải nằm trong phần prompt gửi cho AI chấm, để thông tin lấy từ hồ sơ không bị báo nhầm, còn con số sai khác hồ sơ vẫn bị nêu.

## Sửa hồ sơ sau khi đã viết
Bài dùng mục vừa sửa sẽ hiện "Prompt đã đổi" theo cơ chế có sẵn; bài khác không bị ảnh hưởng. App không tự viết lại. Xóa hồ sơ đang có chiến dịch dùng thì hỏi trước, và chiến dịch hiện "Hồ sơ đã bị xóa".

## Làm cùng đợt này
- **Tạo chiến dịch từ nhóm từ khóa:** hỏi văn phong và hồ sơ ngay lúc tạo. Mỗi loại chỉ có một thì chọn sẵn.
- **Chia thành bài viết:** gửi kèm quy tắc xưng hô, giọng điệu, tiêu đề và từ nên tránh để tiêu đề gợi ý đúng giọng.

## Dữ liệu và ranh giới module
- Module mới `BusinessFacts` (Domain, Application, Infrastructure), hai bảng: hồ sơ và mục thông tin. Phần chọn mục là hàm thuần trong module này.
- `Campaigns` thêm mã hồ sơ cho chiến dịch, và danh sách mục ghim, mục bỏ cho từng bài. Không có khóa ngoại sang module khác, giống văn phong.
- `PromptEngine` nhận khối chữ đã ghép. Shell nối các module và dùng lại phần đọc link, đọc tệp của Bài viết mẫu.
- Phần đọc link được viết cho trang bài viết, nên trang sản phẩm có thể lấy thiếu. Khi đó người dùng dán chữ.

## Riêng tư và chi phí
- Mục được chọn sẽ gửi tới AI viết và AI chấm. Trang Hồ sơ nhắc không nhập giá vốn, thông tin khách hàng hoặc thông tin nội bộ.
- Mỗi bài thêm tối đa khoảng 6.000 ký tự đầu vào ở các lần gọi có gửi prompt. Ước tính chi phí và mức trần hiện có tính cả phần này.

## Kiểm thử
Khớp trọn từ có dấu (cụm "đèn ngủ" không khớp bài chỉ có "đèn"; "bàn" không khớp "bán"), thứ tự và giới hạn ký tự, mục hết hạn không bao giờ được gửi, ghim và bỏ; loại mục AI bịa; prompt không đổi khi chiến dịch không có hồ sơ; chỉ bài dùng mục vừa sửa mới báo đổi; lưu trên MariaDB thật; hiển thị các màn hình.
