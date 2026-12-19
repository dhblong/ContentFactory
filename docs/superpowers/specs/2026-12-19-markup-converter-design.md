# Thư viện chuyển Markdown ↔ HTML — Thiết kế ngắn

Ngày: 2026-12-19 · Trạng thái: đã duyệt ("ok theo ý em")

**Mục đích:** AI sinh bài dạng Markdown; bước xuất bản cần HTML (đăng web/WordPress, xuất file), và đôi khi cần đổi HTML về Markdown để sửa/sinh lại. Người dùng để Claude quyết nơi dùng → coi HTML là nội dung đăng web, nên phải an toàn.

**Không làm:** nối vào module/giao diện nào (PublishingExport chưa có), xem trước trong app.

**Các cách đã cân nhắc:**
1. **Markdig (MD→HTML) + ReverseMarkdown (HTML→MD) sau một interface** — chuẩn phổ biến, ít code. **Chọn.**
2. Tự viết parser — rất dễ sai trường hợp biên, trái "không viết thừa".
3. Chỉ một chiều bằng một thư viện — không đáp ứng "chuyển qua lại".

**Thiết kế:**
- Project mới `Shared/ContentFactory.Markup` (không tham chiếu project nào), test ở `tests/ContentFactory.Markup.Tests`.
- `public interface IMarkupConverter { string ToHtml(string markdown); string ToMarkdown(string html); }`, hiện thực `MarkupConverter` (sealed, pipeline dựng một lần, an toàn đa luồng), DI: `services.AddMarkup()` đăng ký singleton.
- MD→HTML: bảng (pipe tables), gạch ngang `~~`, link tự động, task list; **tắt HTML thô** (`DisableHtml`), link/ảnh có scheme ngoài `http`, `https`, `mailto` hoặc đường dẫn tương đối (vd `javascript:`) bị thay bằng `#`.
- HTML→MD: kiểu GitHub (fenced code, bảng), bỏ comment; `script/style/iframe/object/embed/noscript` bị bỏ cả nội dung; thẻ lạ (span, font…) bỏ thẻ giữ chữ.
- Gói Markdig/ReverseMarkdown để `PrivateAssets="compile"`: project dùng thư viện chỉ thấy interface (giống quy tắc driver DB). Cập nhật ArchitectureTests.

**Lựa chọn của Claude:** tên project/namespace `ContentFactory.Markup`; đặt ở Shared vì nhiều module (ContentGeneration, PublishingExport) sẽ dùng; chuỗi null → ném `ArgumentNullException`, chuỗi rỗng → trả rỗng.
