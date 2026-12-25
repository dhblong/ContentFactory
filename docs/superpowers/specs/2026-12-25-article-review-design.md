# Đợt 3: AI chấm văn phong và người dùng duyệt bài

> Trạng thái: ĐÃ DUYỆT (2026-12-25). Đợt 2 chưa chạy với AI thật, nên ngưỡng điểm và cách chấm cần chỉnh lại sau lần thử đầu.

## Mục đích
Bài viết hàng loạt phải đúng văn phong và người dùng không phải đọc kỹ mọi bài như nhau: AI chấm và sửa tối đa một lần, bài có vấn đề được đưa lên đầu, người dùng quyết định cuối cùng.
Ngoài phạm vi: đăng lên website, ảnh minh họa, kiểm tra số liệu với nguồn ngoài, tự học từ các lần trả lại.

## Hướng đã cân nhắc
- **A (đã chọn): AI xét từng mục quy tắc và trích câu sai, app tính điểm.** Người dùng thấy lý do, và lần sửa có chỉ dẫn cụ thể.
- B: AI cho thẳng một điểm 0-100. Rẻ hơn một chút nhưng điểm khó giải thích và dễ dao động giữa các lần.
- C: so câu chữ với bài mẫu bằng thống kê. Không tốn tiền AI nhưng không nhận ra xưng hô, giọng điệu sai.

## Luồng
1. **Chấm:** nút "Chấm văn phong" cho các bài đã viết mà chưa chấm; có ô "Chấm ngay sau khi viết" (mặc định tắt).
2. **Sửa tối đa một lần:** bài dưới ngưỡng (mặc định 80, chỉnh được) được AI sửa theo đúng các lỗi đã nêu, rồi chấm lại.
3. **Duyệt:** người dùng đọc theo thứ tự ưu tiên và chọn Duyệt, Sửa tay hoặc Trả lại.
4. **Xuất:** mặc định chỉ xuất bài đã duyệt; có lựa chọn xuất tất cả.

## Chấm điểm
- Mục chấm: 8 mục quy tắc của văn phong (xưng hô, giọng điệu, câu và đoạn, mở bài, kết bài, tiêu đề, từ hay dùng, từ nên tránh). Mục trống không chấm. Câu ví dụ được gửi kèm để tham khảo, không chấm.
- Mỗi mục AI trả: đạt, lệch nhẹ hoặc sai, kèm câu trích và cách sửa. App tính điểm: đạt 1, lệch nhẹ 0,5, sai 0; xưng hô, giọng điệu và từ nên tránh nhân đôi; quy về 100.
- Câu trích không có trong bài thì bỏ; mục "sai" mà không còn câu trích nào hợp lệ thì hạ thành lệch nhẹ.
- AI cũng liệt kê giá, số liệu, chính sách trong bài mà prompt không cung cấp. App hiện là "Cần kiểm tra", không trừ điểm văn phong.
- Chọn AI chấm riêng, mặc định khác AI viết nếu có từ hai AI. Bài mạng xã hội không chấm mục Tiêu đề.
- Chiến dịch chưa có văn phong hoặc văn phong trống: không chấm được, app nhắc.
- Lưu kèm điểm dấu vết của bộ quy tắc và phiên bản bài. Quy tắc đổi thì ghi "Chấm theo quy tắc cũ", không tự chấm lại.

**Chấm thử bài mẫu:** nút chấm chính các bài mẫu của người dùng. Bài mẫu mà điểm thấp nghĩa là quy tắc hoặc ngưỡng chưa hợp, cần sửa trước khi chấm hàng loạt.

## Sửa tự động
- Gửi bài, bộ quy tắc và danh sách lỗi; yêu cầu chỉ sửa chỗ nêu ra, giữ ý, tiêu đề mục, từ khóa và mọi dấu `[CẦN KIỂM TRA]`.
- Bản sửa là phiên bản mới, được chấm lại. Chỉ thành bản đang dùng khi điểm cao hơn, không mất từ khóa chính và không mất dấu `[CẦN KIỂM TRA]`; nếu không, giữ bản trước.
- Mỗi bài chỉ tự sửa một lần. Vẫn dưới ngưỡng thì ghi "Dưới ngưỡng" và để người dùng quyết định.

## Duyệt
Trạng thái duyệt tách khỏi trạng thái viết: Chưa duyệt → Đã duyệt | Trả lại.
- **Thứ tự:** cần kiểm tra số liệu, dưới ngưỡng, trùng bài khác, còn lại theo điểm tăng dần.
- **Duyệt:** ghi nhận đúng phiên bản đang đọc rồi sang bài kế. Còn `[CẦN KIỂM TRA]` thì hỏi lại.
- **Sửa tay:** sửa tiêu đề, meta, nội dung Markdown ngay trong app. Lưu thành phiên bản mới ghi "Bạn sửa", không tự chấm lại.
- **Trả lại:** bắt buộc có ghi chú. Bài vào hàng "Trả lại"; nút "Viết lại bài bị trả" gửi bản hiện tại và ghi chú cho AI. Bản mới về Chưa duyệt.
- **Duyệt nhiều bài:** chỉ cho bài từ 90 điểm trở lên và không có cảnh báo, sau hộp xác nhận ghi số bài.
- Bài đã duyệt có phiên bản mới thì về Chưa duyệt. Sửa, trả lại, duyệt dùng được cả khi chiến dịch Hoàn tất.

## Chi phí
Chấm và sửa tính vào cùng mức trần của chiến dịch, giữ chỗ trước mỗi lần gọi như khi viết. Một bài cần thêm 1 lần gọi khi đạt ngay, 3 lần khi phải sửa (chấm, sửa, chấm lại). Hộp xác nhận ghi ước tính trước khi chạy.

## Dữ liệu và ranh giới module
- Module `ContentGeneration` thêm bảng kết quả chấm theo phiên bản, trạng thái duyệt, ghi chú và nguồn của phiên bản (AI viết, AI sửa, người dùng sửa). Không tham chiếu WritingStyles; Shell đưa bộ quy tắc vào.
- Dùng lại phần chạy của đợt 2 (song song, thử lại, tạm dừng, mức trần, giữ chỗ bài) bằng cách tách khỏi việc viết, không chép thành bản thứ hai.
- Lỗi khi chấm không đổi trạng thái bài: ghi "Chưa chấm được" và chấm lại được.

## Kiểm thử
Tính điểm, bỏ câu trích bịa, chỉ nhận bản sửa tốt hơn, tối đa một lần sửa; mức trần gồm cả chấm và sửa; duyệt đúng phiên bản khi có bản mới xuất hiện; sửa tay và trả lại trên MariaDB thật; hiển thị màn hình duyệt.

## Quyết định khi làm
- Chấm và sửa không giữ chỗ bài: khi lưu, app so số phiên bản. Hai cửa sổ cùng chấm có thể tốn tiền hai lần, nhưng không ghi đè lên nhau.
- Chỉ bản AI viết mới được tự sửa. Bản người dùng sửa và bản viết lại theo ghi chú chỉ được chấm.
- Bản sửa bị loại khi điểm không cao hơn, mất từ khóa chính, mất dấu `[CẦN KIỂM TRA]`, mất tiêu đề hoặc meta, hoặc ngắn dưới 70% bản trước. Bản bị loại vẫn được lưu để xem.
- AI chấm trả lời không đúng dạng thì hỏi lại một lần. Vẫn hỏng thì ghi "Chưa chấm được", không lưu điểm.
- Mục bị chấm "sai" mà không có câu trích thật thì hạ xuống "lệch nhẹ".
- Điểm chấm thử bài mẫu chỉ hiện trên màn hình, không lưu và không tính vào chi phí chiến dịch nào.
