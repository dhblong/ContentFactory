# Module Crawler (SEO spider đơn giản) — Thiết kế

Ngày: 2026-12-19 · Trạng thái: đã duyệt (2026-12-19)

## Mục đích
Người dùng nhập một URL, app đi theo link trong cùng website và liệt kê từng trang với các chỉ số SEO cơ bản để:
1. **Kiểm tra SEO website của mình** (lỗi 4xx/5xx, chuyển hướng, thiếu/trùng title, thiếu meta, thiếu H1, noindex) — mục đích chính.
2. **Lấy ý tưởng** — chọn trang (vd. của đối thủ) và tạo chiến dịch mới với title của các trang đó làm chủ đề, nối vào luồng sinh nội dung hàng loạt.

Chức năng tương tự các công cụ SEO spider phổ biến (vd. Screaming Frog), nhưng không sao chép giao diện/thương hiệu của sản phẩm nào.

## Mục tiêu / Không làm / Thất bại nếu
- **Mục tiêu:** crawl ổn định tới vài nghìn trang, có Bắt đầu/Tạm dừng/Tiếp tục/Dừng, bảng kết quả lọc theo vấn đề, xem chi tiết trang, xuất CSV, tạo chiến dịch từ trang đã chọn.
- **Không làm (bản này):** chạy JavaScript (SPA), crawl khác tên miền, lưu lịch sử crawl vào MariaDB, sitemap.xml, kiểm tra ảnh/CSS/JS, so sánh giữa các lần crawl, đăng nhập/cookie, proxy.
- **Thất bại nếu:** làm treo giao diện khi crawl nhiều trang; bỏ qua robots.txt khi đã bật; dội request vào website (vượt số luồng/độ trễ đã đặt); đi ra ngoài tên miền; chạy vô hạn (vượt giới hạn trang/độ sâu, vòng lặp chuyển hướng).

## Các cách đã cân nhắc
1. **Module riêng `Crawler` (Domain/Application/Infrastructure) theo kiến trúc hiện có; HttpClient tải trang, AngleSharp đọc HTML; kết quả giữ trong bộ nhớ + xuất CSV.** — **Chọn.** Tách lõi crawl (test được bằng fetcher giả) khỏi mạng và giao diện; AngleSharp đã có trong solution.
2. Lưu kết quả vào MariaDB ngay — mở lại được lần crawl cũ, nhưng thêm bảng/migration cho tính năng người dùng chưa yêu cầu; để bước sau.
3. Dùng trình duyệt headless (Playwright) để chạy JS — nặng (tải Chromium), chậm; không cần cho bản đơn giản.

## Thiết kế (như người dùng thấy)
**Thanh điều hướng:** thêm mục "Crawler" (sau "Chiến dịch"), luôn bật — không cần cơ sở dữ liệu.

**Thanh thiết lập (đầu trang):** URL bắt đầu · Số trang tối đa (mặc định 500, 1–10 000) · Độ sâu tối đa (mặc định 5, 0–20; 0 = chỉ trang đầu) · Số luồng (mặc định 2, 1–20; tăng lên để crawl nhanh hơn, quá cao dễ bị website chặn IP) · Độ trễ giữa request mỗi luồng (mặc định 500 ms, 0–10 000) · ô "Tuân thủ robots.txt" (bật sẵn). Nút **Bắt đầu** (accent) / **Tạm dừng** ↔ **Tiếp tục** / **Dừng**. Khi đang chạy, thiết lập bị khóa. Thanh tiến độ: "Đã crawl X / đã tìm thấy Y · Z trang/giây" và trạng thái (Đang chạy, Tạm dừng, Hoàn tất, Đã dừng, Lỗi: …).

Bắt đầu lần mới khi đã có kết quả → hỏi xác nhận xóa kết quả cũ.

**Rời trang (người dùng chọn A):** crawl vẫn chạy tiếp khi chuyển sang trang khác (Chiến dịch, Cài đặt…), và kết quả còn nguyên khi quay lại. Trang Crawler là một phiên bản duy nhất sống suốt thời gian app mở. Kết quả chỉ mất khi bắt đầu lần crawl mới (có xác nhận) hoặc đóng app; đóng app khi đang crawl thì crawl bị hủy. Mục "Crawler" trên thanh điều hướng hiện chấm báo "đang chạy" khi crawl đang chạy.

**Tab lọc (kèm số lượng):** Tất cả · Lỗi 4xx/5xx (gồm lỗi kết nối/timeout) · Chuyển hướng (3xx) · Thiếu title · Title trùng · Thiếu meta description · Thiếu H1 · Noindex. Các tab "Thiếu…/trùng/noindex" chỉ xét trang HTML trả 200.

**Bảng kết quả (sắp xếp theo cột, chọn nhiều dòng):** URL · Mã trạng thái (lỗi kết nối hiển thị "Lỗi" + lý do) · Thời gian phản hồi (ms) · Loại nội dung · Độ sâu · Title · Độ dài title · Meta description · Độ dài meta · H1 (đầu tiên) · Số H1 · Số từ · Canonical · Noindex (có/không) · Số link vào (inlinks nội bộ) · Chuyển hướng tới (với 3xx). Tô màu mã trạng thái (2xx xanh, 3xx cam, 4xx/5xx/Lỗi đỏ).

**Chi tiết (khung dưới bảng, theo dòng đang chọn):** heading H1–H3 theo thứ tự; danh sách link ra (nội bộ, kèm mã trạng thái nếu đã crawl); danh sách trang trỏ đến trang này.

**Hành động:** **Xuất CSV** (theo tab đang xem, UTF-8 có BOM để Excel đọc đúng tiếng Việt, đủ các cột bảng) · **Tạo chiến dịch từ trang đã chọn**: lấy title (không rỗng, bỏ trùng) của các dòng đang chọn → tạo chiến dịch mới tên "Crawl {tên miền} {dd/MM/yyyy}", loại SEO, ngôn ngữ vi, các title làm chủ đề → chuyển sang trang Chiến dịch và mở chiến dịch đó. Nút bị tắt khi chưa có cơ sở dữ liệu hoặc không có dòng nào có title.

**Trống:** chưa crawl → hướng dẫn ngắn ("Nhập URL website và bấm Bắt đầu…"); tab không có trang → "Không có trang nào trong mục này".

## Quy tắc crawl
- **Phạm vi:** chỉ URL `http/https` cùng host với URL bắt đầu; coi `www.` và không `www.` là cùng một host. Link khác host không crawl nhưng vẫn không tính lỗi.
- **Chuẩn hóa URL:** bỏ `#fragment`, host chữ thường, bỏ cổng mặc định, giữ query. URL đã gặp không xếp hàng lần hai.
- **Thứ tự:** theo chiều rộng (BFS); độ sâu = số lần bấm link từ trang đầu; không xếp hàng link vượt độ sâu tối đa; dừng khi đủ số trang tối đa (tính cả trang lỗi/chuyển hướng).
- **Lịch sự:** tối đa N request đồng thời (số luồng); mỗi luồng chờ độ trễ sau mỗi request. User-Agent `ContentFactoryBot/1.0`. Timeout mỗi request 20 s. Đọc tối đa 5 MB nội dung mỗi trang.
- **robots.txt** (khi bật): tải một lần ở đầu; áp dụng nhóm `User-agent` khớp `ContentFactoryBot` nếu có, không thì `*`; `Allow`/`Disallow` theo quy tắc khớp dài nhất, hỗ trợ `*` và `$`. URL bị chặn không crawl (không hiện trong bảng). robots.txt lỗi/không có → cho phép tất cả. URL bắt đầu bị chặn → báo lỗi, không crawl.
- **Chuyển hướng:** không tự đi theo; ghi trang 3xx với đích `Location`, rồi xếp hàng đích (cùng quy tắc phạm vi, cùng độ sâu của trang chuyển hướng). Nhờ "URL đã gặp" nên không lặp vô hạn.
- **Phân tích:** chỉ phân tích nội dung `text/html`. Lấy: `<title>`, `meta[name=description]`, các `h1..h3`, `link[rel=canonical]`, noindex (`meta[name=robots]` hoặc header `X-Robots-Tag` có `noindex`), số từ (chữ trong `body`, bỏ script/style), link `<a href>` (link `rel=nofollow` vẫn được theo và vẫn tính vào số link vào). Link `mailto:`, `tel:`, `javascript:` bỏ qua.
- **Title trùng:** cùng title (so sánh bỏ khoảng trắng đầu/cuối, không phân biệt hoa thường) xuất hiện ở ≥ 2 trang HTML 200.
- **Tạm dừng:** không lấy URL mới; request đang chạy được làm xong. **Dừng:** hủy request đang chạy, giữ kết quả đã có.

## Ràng buộc
- Theo kiến trúc hiện tại (Modular Clean Architecture, quy tắc tham chiếu trong ArchitectureTests); giao diện không gọi thẳng HttpClient/AngleSharp.
- Không thêm gói mới ngoài những gói đã có (AngleSharp, Microsoft.Extensions.Http).
- Giao diện không bị đứng: kết quả được đẩy lên giao diện theo lô (không cập nhật từng dòng một trên luồng giao diện).
- Toàn bộ chữ giao diện/thông báo bằng tiếng Việt.

## Phần do người làm tự quyết (lựa chọn của Claude)
- Module `ContentFactory.Crawler.{Domain,Application,Infrastructure}`; Infrastructure không cần `Persistence.Abstractions` (không dùng DB) → luật kiến trúc cho Crawler.Infrastructure chỉ là `[Crawler.Application]`.
- Tạo chiến dịch do Shell điều phối qua `ICampaignService` (module không gọi nhau).
- Lưu file CSV qua hộp thoại Lưu của Windows (thêm `PickSaveCsvFile` vào `IDialogService`).
- **URL khác giao thức hoặc khác `www`** (`http://a.com/x`, `https://www.a.com/x`) là các URL **riêng**, đúng như cách các công cụ SEO spider thường làm: trang chuyển hướng giữa chúng hiện ở tab Chuyển hướng, nên lỗi chuyển hướng/canonical không bị che. Khóa "URL đã gặp" là URL đã chuẩn hóa như ở trên.
- Trang không phải HTML (PDF, ảnh được link bằng `<a>`) vẫn tải bằng GET để lấy mã trạng thái và loại nội dung, chỉ đọc tối đa giới hạn 5 MB, không phân tích.
- Chiến dịch tạo từ crawl: giọng văn để trống, 1 biến thể mỗi chủ đề (giống chiến dịch mới bình thường).
- Lõi crawl (hàng đợi, độ sâu, phạm vi, giới hạn, tạm dừng/dừng, robots) nằm ở Application/Domain và được test bằng fetcher giả; HTTP và AngleSharp ở Infrastructure.
