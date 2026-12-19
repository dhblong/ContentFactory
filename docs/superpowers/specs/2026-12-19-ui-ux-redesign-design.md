# Làm lại giao diện ContentFactory (UI/UX) — Thiết kế

Ngày: 2026-12-19 · Trạng thái: đã duyệt ("ok")

## Mục đích
App sinh nội dung hàng loạt bằng AI, dùng hằng ngày với lô hàng trăm–nghìn bài: cần nhìn nhanh trạng thái, ít bước thao tác, và có chỗ sẵn cho các module sắp làm (Prompt, Sinh nội dung, Xuất bản).

## Mục tiêu / Không làm / Thất bại nếu
- **Mục tiêu:** giao diện hiện đại (Fluent, chỉ giao diện sáng — không theo chế độ tối của Windows, theo yêu cầu), điều hướng bên trái, danh sách chiến dịch dễ quét, form gọn có trạng thái "chưa lưu", nhập chủ đề nhanh, cài đặt thành một trang.
- **Không làm:** đổi logic lõi (Application/Domain/Infrastructure), làm module mới.
- **Thất bại nếu:** mất hành vi đang có (lưu trước khi đổi trạng thái, xử lý xung đột, kết nối lại DB sau khi lưu cấu hình), hoặc thêm thư viện UI bên ngoài.

## Các cách đã cân nhắc
1. **Theme Fluent có sẵn trong WPF .NET 11 (`ThemeMode="Light"`, cố định sáng) + một file style riêng** — không thêm gói. **Đã chọn.**
2. Thư viện WPF-UI (lepoco) — nhiều control hơn (NavigationView, Snackbar) nhưng thêm phụ thuộc, trái nguyên tắc "không viết thừa".
3. Tự vẽ toàn bộ style — tốn công, tốn công giữ đồng bộ.

## Thiết kế
**Khung (MainWindow):** cột trái điều hướng: Chiến dịch · Prompt · Sinh nội dung · Xuất bản (3 mục sau mờ, nhãn "Sắp có") · Cài đặt ở đáy. Vùng phải là trang hiện tại. Bỏ menu "Cài đặt".
- Khi DB chưa sẵn sàng, trang Chiến dịch hiện thẻ trạng thái: thông điệp + nút "Mở Cài đặt" + "Thử lại" (khi lỗi) + vòng chờ khi đang kết nối.

**Trang Chiến dịch** (2 cột):
- Trái: tiêu đề + nút "Tạo mới" (accent); ô tìm kiếm theo tên; bộ lọc trạng thái (Tất cả + 6 trạng thái). Mỗi dòng là thẻ: tên, nhãn trạng thái màu (Nháp xám, Sẵn sàng xanh dương, Đang chạy xanh lá, Tạm dừng cam, Hoàn tất xanh ngọc, Đã hủy đỏ), "Loại · N chủ đề × M biến thể = T bài". Nút Tải lại / Xóa ở thanh dưới. Trống → hướng dẫn + nút "Tạo chiến dịch đầu tiên"; lọc không ra → "Không có chiến dịch khớp".
- Phải: form. Chưa mở → màn trống + nút "Tạo mới". Đầu form có thanh cố định: tên/“Chiến dịch mới”, nhãn trạng thái, "● Chưa lưu" khi `IsDirty`, nút Lưu (accent) và các nút trạng thái. Thông báo thành công hiện thành dải thông tin tự mờ dần.
- Form chia thẻ: **Thông tin** (Tên, Mục tiêu, Giọng văn) · **Thiết lập nội dung** (Loại, Ngôn ngữ = ô chọn có gợi ý vi/en/en-US…, cho gõ tự do; Số biến thể = thanh trượt 1–20 kèm số) · **Chủ đề** (ô dán nhiều dòng + bộ đếm "N dòng sẽ thêm", Thêm / Nhập .txt / Xóa tất cả, kéo-thả file .txt vào vùng chủ đề; danh sách có số thứ tự và nút xóa từng dòng; trống → gợi ý).

**Trang Cài đặt:** hai tab "Cơ sở dữ liệu" và "AI", nội dung là hai cửa sổ cũ chuyển thành UserControl (bỏ nút Đóng). Mỗi lần mở trang thì nạp lại từ config.xml. Lưu DB thành công → kết nối lại ngay (giữ hành vi cũ), ở lại trang và báo kết quả. Sửa lỗi thiếu converter `NullToVisible` của màn AI.

## Phần do người làm tự quyết (đã chốt là lựa chọn của Claude)
- Điều hướng bằng `MainViewModel.CurrentPage` + DataTemplate theo kiểu view model; view model cài đặt tạo qua factory DI mỗi lần vào trang.
- Lọc/tìm làm trong `CampaignListViewModel` (`VisibleItems`), có test.
- Kéo-thả: code-behind chỉ lấy đường dẫn rồi gọi lệnh view model `ImportPathCommand` (phần đọc UTF-8 cũ tách ra dùng chung).
- `IDialogService` bỏ `ShowDatabaseSettings`/`ShowAiSettings`.
- Thêm test khói nạp App resources + từng view trên luồng STA để bắt lỗi thiếu resource như `NullToVisible`.
- `NoWarn WPF0001` cho Shell vì `ThemeMode` còn là API thử nghiệm và dự án bật TreatWarningsAsErrors.
