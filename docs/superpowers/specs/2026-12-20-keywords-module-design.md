# Module Từ khóa (Keywords) — Thiết kế

Ngày: 2026-12-20 · Trạng thái: đã duyệt ("ok")

## Mục đích
Một **kho từ khóa chung** để **phân tích dự án**. Người dùng gom từ khóa của một mảng (vd. "đèn trang trí") và xem **lượng tìm kiếm** để quyết định mảng đó có đáng làm không, và giữ hay bỏ từng từ khóa. Mỗi từ khóa chính có danh sách **từ khóa LSI** (các cụm liên quan về nghĩa). Danh sách này được lưu để sau này **đánh giá kết quả**: khi chấm một trang trong Đánh giá SEO, app kiểm tra bài đã phủ được bao nhiêu LSI.

## Đã chốt với người dùng
- Tiêu chí chính để chọn từ khóa: **lượng tìm kiếm**.
- Số liệu lấy cho **toàn Việt Nam, tiếng Việt** (geo `2704`, ngôn ngữ `1040`). Mỗi từ khóa lưu **một** bộ số liệu.
- **Một kho chung**, không chia theo website.
- Ba cách đưa từ khóa vào kho, và **UX của cả ba phải được tối ưu**: (1) nhập tay, (2) Google Ads, (3) Google Search Console.
- LSI tạo bằng **AI**, dùng được **mọi nhà cung cấp AI đã bật trong Cài đặt → AI** (Gemini, OpenAI, Claude, DeepSeek, OpenAI-compatible). Có từ 2 mục trở lên thì người dùng **chọn AI** trước khi tạo. Có tra lượng tìm kiếm cho những LSI có số liệu, và LSI **được lưu lại**.
- Cách lưu LSI: **A — LSI là danh sách con của từ khóa chính** (xem phần Các cách đã cân nhắc).
- **Nhóm** từ khóa (một từ khóa thuộc 0..n nhóm), xem tổng lượng tìm kiếm theo nhóm. Đây là đề xuất của Claude, người dùng không phản đối.

## Mục tiêu / Không làm / Thất bại nếu
- **Mục tiêu:** trang "Từ khóa" ở menu trái; ba luồng nhập có xem trước, bỏ trùng, lọc theo lượng tìm kiếm trước khi lưu; cập nhật lại số liệu; nhóm; LSI theo từng từ khóa; tiêu chí phủ LSI trong Đánh giá SEO.
- **Không làm (lần này):** nối kho từ khóa sang Chiến dịch hay bộ ghép prompt; tạo LSI hàng loạt cho nhiều từ khóa cùng lúc; xu hướng 12 tháng/biểu đồ; theo dõi thứ hạng; cào trang kết quả Google (vi phạm điều khoản); Custom Search API (Google ngừng nhận khách mới, tắt 01/01/2027); số liệu theo tỉnh/thành.
- **Thất bại nếu:** LSI lẫn vào danh sách chính và làm sai tổng lượng tìm kiếm của nhóm; nhập tay bị chặn khi Google Ads lỗi (nhập tay phải luôn lưu được, số liệu để trống); vượt giới hạn 1 yêu cầu/giây của Google Ads làm lỗi cả lô; UI chạm Domain (AGENT.md §4).

## Các cách đã cân nhắc (lưu LSI)
- **A — LSI là danh sách con của từ khóa chính.** **Đã chọn.** Bảng LSI riêng gắn `keyword_id`. LSI không lẫn vào danh sách chính, bộ lọc lượng tìm kiếm và tổng của nhóm không bị ảnh hưởng. Đổi lại: một cụm nằm dưới hai từ khóa chính thì lưu hai lần, số liệu cập nhật riêng từng chỗ.
- B — LSI là từ khóa thường, thêm quan hệ "là LSI của". Không trùng dữ liệu, nhưng danh sách, bộ lọc, tổng nhóm và thao tác xóa đều phải loại LSI ra. Phức tạp hơn nhu cầu hiện tại.

## Điều kiện bên ngoài (chặn số liệu, không chặn module)
- Google Ads phải gọi được: tài khoản hiện đang bị **401** khi gọi API, cần xử lý theo mã lỗi app hiển thị (vd. `NOT_ADS_USER`). Project Google Cloud phải có quyền vượt mức **Test**, nếu không sẽ gặp `CLOUD_PROJECT_NOT_APPROVED_FOR_PRODUCTION`. Khi Ads lỗi: nhập tay và Search Console vẫn lưu được, cột số liệu để "—", và có dải thông báo nêu đúng lỗi kèm nút "Mở Cài đặt".
- Developer token đã bị Google bỏ từ 09/09/2026, không cần header này.

## Thiết kế

### Trang "Từ khóa" — kiểu Split Pane
Mục **Từ khóa** trên menu trái, đặt giữa Chiến dịch và Prompt.

```
┌ Từ khóa ─────────────────────────────────────────┬ Chi tiết ─────────────────────────┐
│ [+ Thêm từ khóa]   [🔍 Tìm…]  Nhóm:[Tất cả ▾]  ≥[____] │ đèn ngủ gỗ                         │
│ 312 từ khóa · tổng 486.200 lượt/tháng            │ 2.900/tháng · Trung bình · 1.200–4.500đ │
│ ☐ Từ khóa           Tìm/tháng  Cạnh tranh  LSI  Nhóm │ Nhóm: [đèn ngủ ×] [+]              │
│ ☐ đèn trang trí…      12.100   Cao          14   2  │ Nguồn: Google Ads · cập nhật 20/12  │
│ ☐ đèn ngủ gỗ           2.900   Trung bình   12   1  │ ── LSI (12) ── [✨ Tạo LSI bằng AI] │
│ …                                                │ đèn ngủ để bàn      880   [×]       │
│ Đã chọn 3 · [Gán nhóm] [Cập nhật số liệu] [Xóa]  │ gỗ óc chó            —    [×]       │
└──────────────────────────────────────────────────┴ [+ thêm LSI tay]  ────────────────┘
```

- **Trái (danh sách):** nút "Thêm từ khóa" (accent), ô tìm, bộ lọc Nhóm, ô "Tìm kiếm/tháng ≥". Mặc định sắp xếp theo lượng tìm kiếm giảm dần; bấm tiêu đề cột để đổi. Dòng tóm tắt "N từ khóa · tổng X lượt/tháng" luôn tính theo bộ lọc hiện tại (lọc theo nhóm = tổng của nhóm; từ khóa chưa có số liệu không cộng vào và có ghi chú "M từ chưa có số liệu"). Có chọn nhiều bằng checkbox, Ctrl/Shift. Khi có dòng được chọn thì hiện thanh thao tác: Gán nhóm / Bỏ khỏi nhóm / Cập nhật số liệu / Xóa (xác nhận, ghi rõ số LSI bị xóa kèm). Bảng trống thì vẫn giữ khung bảng, bên trong có hướng dẫn và nút "Thêm từ khóa đầu tiên"; lọc không ra kết quả thì ghi "Không có từ khóa khớp".
- **Phải (chi tiết):** số liệu, các chip nhóm (thêm/bỏ tại chỗ), nguồn, ngày cập nhật, danh sách LSI kèm lượng tìm kiếm. Nút **Tạo LSI bằng AI**, ô thêm LSI tay (Enter để thêm), nút × để xóa từng LSI.
- **Quản lý nhóm:** trong ô lọc Nhóm có "Quản lý nhóm…" (đổi tên, xóa; xóa nhóm không xóa từ khóa). Tạo nhóm ngay trong ô chọn nhóm bằng cách gõ tên mới rồi Enter.

### Panel "Thêm từ khóa" (trượt từ phải, trong trang) — chung cho cả 3 nguồn
Một panel có ba tab **Nhập tay · Google Ads · Search Console**. Cả ba tab dùng **chung một quy trình 3 bước**, nên học một lần là dùng được cả ba:

1. **Nguồn:** nhập đầu vào của tab rồi bấm **Xem trước** (Ctrl+Enter).
2. **Xem trước:** bảng kết quả gồm checkbox, Từ khóa, Tìm kiếm/tháng, Cạnh tranh, **Trạng thái** (`Mới` / `Đã có trong kho` / `Đã gộp vào "x"` / `Không hợp lệ`). Trên bảng có ô "Chỉ chọn từ ≥ [ ] lượt/tháng" để tick nhanh. Từ "Đã có" và "Không hợp lệ" không được tick và không tick được. Bảng sắp xếp được.
3. **Lưu:** ô "Thêm vào nhóm" (không bắt buộc, gõ tên mới để tạo nhóm) và nút **Thêm N từ khóa** (N cập nhật ngay khi tick). Sau khi lưu thì panel đóng, danh sách nhảy tới và tô sáng các từ vừa thêm, hiện dải báo "Đã thêm N từ khóa · bỏ qua M từ đã có".

Hành vi chung:
- Panel **nhớ tab và đầu vào lần trước** trong phiên làm việc. Đóng panel khi đang có kết quả xem trước thì phải xác nhận.
- Lúc chờ Google: nút đổi thành "Đang lấy…" kèm nút **Hủy**. Kết quả không có gì thì giữ khung bảng và ghi lý do.
- **Lỗi hiện ngay trong panel**, đúng chỗ, bằng tiếng Việt: dùng lại bảng mã lỗi Google Ads đã có. Chưa đăng nhập Google thì hiện thẻ "Chưa kết nối Google" kèm nút **Mở Cài đặt**.
- Có hơn 0 từ được tick thì nút Lưu mới bật.

**Tab Nhập tay**
- Ô dán nhiều dòng, mỗi dòng một từ khóa. Kéo-thả hoặc chọn file `.txt`/`.csv` (UTF-8; CSV thì lấy cột đầu tiên). Bộ đếm sống "N dòng · M trùng · K không hợp lệ".
- Xem trước sẽ **tự tra lượng tìm kiếm** qua Google Ads. Nếu Ads lỗi thì vẫn xem trước và lưu được, số liệu để "—", có dòng cảnh báo "Không tra được lượng tìm kiếm: <lý do>. Có thể bấm Cập nhật số liệu sau".

**Tab Google Ads**
- Chọn kiểu nguồn bằng nút chuyển: **Từ khóa gốc** (1–20 dòng) · **URL trang** · **Cả website (tên miền)**.
- Kết quả: gợi ý kèm lượng tìm kiếm, mặc định chỉ tick những từ ≥ ngưỡng (ngưỡng nhớ lần trước, mặc định 100).
- Tối đa 1.000 gợi ý mỗi lần xem trước. Nếu còn nữa thì có nút "Tải thêm".

**Tab Search Console**
- Chọn **website** (danh sách lấy từ Search Console), **khoảng thời gian** (28 ngày / 3 tháng / 12 tháng), lọc "≥ [ ] lượt hiển thị" (mặc định 10).
- Bảng xem trước có thêm cột Lượt hiển thị, Lượt bấm, Vị trí TB (chỉ để tham khảo, **không lưu**). Sau đó app tra lượng tìm kiếm qua Ads như tab Nhập tay.

### LSI bằng AI
- Ở khung chi tiết, nút **Tạo LSI bằng AI**. AI trả về 15–30 cụm liên quan về nghĩa và thực thể (chất liệu, công dụng, đối tượng, ngữ cảnh), bằng tiếng Việt có dấu, **không** lặp lại từ khóa chính và không chỉ là biến thể của nó ("mua …", "… giá rẻ").
- Kết quả hiện thành **danh sách xem trước có checkbox** (mặc định tick hết, từ đã có thì bỏ tick), kèm lượng tìm kiếm từ Ads nếu tra được (không có thì "—"). Bấm **Lưu N LSI** để lưu. Bấm tạo lần nữa thì chỉ thêm cụm mới, không xóa LSI cũ.
- **Chọn AI:** cạnh nút "Tạo LSI bằng AI" có ô chọn AI, ghi "Tên · model", liệt kê các mục **đang bật** trong Cài đặt → AI. Mặc định là mục được đặt mặc định, nếu không có thì lấy mục đầu tiên. Lựa chọn được nhớ trong phiên làm việc. Chỉ có 1 mục thì ẩn ô chọn. Không có mục nào thì nút bị tắt, kèm dòng "Chưa có AI nào được bật" và nút Mở Cài đặt.
- **Gọi AI:** kết quả trả về dạng JSON có cấu trúc `{"lsi": [..]}`. Gemini dùng SDK `Google.GenAI` (response JSON schema). Claude dùng SDK chính thức `Anthropic` (structured output). OpenAI, DeepSeek và OpenAI-compatible gọi `chat/completions` với `response_format: json_object`, đúng địa chỉ như phần lấy danh sách model đang dùng.

### Đánh giá SEO — tiêu chí phủ LSI
- Tiêu chí mới `KW_LSI_COVERAGE` (nhóm Từ khóa) tính **% số LSI có trong nội dung trang**. So khớp giống các tiêu chí từ khóa hiện có: không phân biệt hoa thường, có phân biệt dấu, NFC, khớp cả cụm. Chi tiết hiển thị dạng "7/12 LSI: thiếu gỗ óc chó, ánh sáng vàng, …".
- Chỉ áp dụng khi từ khóa của trang **không phải từ khóa tạm** và **có trong kho với ≥ 1 LSI**. Ngược lại là `NotApplicable`.
- Module SEO **không phụ thuộc** module Từ khóa: Shell tra danh sách LSI theo từ khóa rồi đưa cho bộ chấm, giống cách đang nối Crawler với SEO.

### Lưu trữ (MariaDB, Dapper, DbUp, `utf8mb4`)
- `keywords`: `id BIGINT AI PK`, `text VARCHAR(80)`, `text_key VARCHAR(80) UNIQUE` (NFC + chữ thường + gộp khoảng trắng), `avg_monthly_searches INT NULL`, `competition VARCHAR(10) NULL` (`LOW`/`MEDIUM`/`HIGH`), `competition_index TINYINT NULL`, `low_bid_micros BIGINT NULL`, `high_bid_micros BIGINT NULL`, `source VARCHAR(20)` (`Manual`/`GoogleAds`/`SearchConsole`), `metrics_updated_at DATETIME NULL`, `created_at DATETIME`.
- `keyword_groups`: `id INT AI PK`, `name VARCHAR(100) UNIQUE`.
- `keyword_group_members`: `keyword_id` FK cascade, `group_id` FK cascade, PK cả hai.
- `keyword_lsi`: `id BIGINT AI PK`, `keyword_id` FK→`keywords` ON DELETE CASCADE, `text VARCHAR(80)`, `text_key VARCHAR(80)`, `avg_monthly_searches INT NULL`, `source VARCHAR(10)` (`Ai`/`Manual`), `created_at`. `UNIQUE (keyword_id, text_key)`.

### Cấu trúc code
- `Modules/Keywords/{Domain,Application,Infrastructure}` theo mẫu Campaigns. Application định nghĩa các cổng: `IKeywordRepository`, `IKeywordMetricsSource` (tra lượng tìm kiếm + gợi ý), `ISearchQuerySource` (danh sách site + truy vấn), `ILsiGenerator`, `ILsiModelCatalog`.
- Phần gọi Google (Ads `generateKeywordIdeas` / `generateKeywordHistoricalMetrics` / `listAccessibleCustomers`, Search Console `sites` / `searchAnalytics.query`) nằm trong **GoogleServices** với interface riêng của module đó, dùng lại token và bảng mã lỗi đã có.
- Quy tắc kiến trúc (có test) không cho module này tham chiếu module khác, nên **Shell giữ các adapter nối**: Google → `IKeywordMetricsSource`/`ISearchQuerySource`, Cài đặt AI → `ILsiModelCatalog`. Cách này giống Crawler ↔ SEO.
- `ILsiGenerator` triển khai trong Keywords.Infrastructure: một bộ dựng prompt và lọc kết quả dùng chung, cộng ba client theo loại nhà cung cấp (Gemini SDK, Anthropic SDK, HTTP OpenAI-compatible). Danh sách AI lấy qua cổng `ILsiModelCatalog`, do Shell nối với Cài đặt AI.
- Bỏ phần đọc gợi ý từ khóa trong `GoogleAuthorizationService` (đã xóa trước đó). Kiểm tra dịch vụ Google vẫn giữ nguyên.

## Phần Claude tự quyết (người dùng xem lại)
1. **Tài khoản Google Ads để tra số liệu:** thêm ô "Tài khoản Google Ads" ở Cài đặt → Google, dạng ô chọn lấy danh sách từ `listAccessibleCustomers`, cho phép gõ tay, kèm ô "Tài khoản quản lý (nếu có)". Đây là cấu hình nên đặt ở Cài đặt, không đặt trong panel.
2. **Tiêu chí LSI tính vào điểm SEO:** trọng số 4; Đạt ≥ 50%, Cảnh báo 25–50%, Lỗi < 25%. Tăng `rules_version` lên 2, nên so sánh với lần crawl cũ sẽ hiện cảnh báo "Bộ tiêu chí đã thay đổi" (cơ chế đã có sẵn).
3. **Biến thể bị Google gộp** (vd. "đèn ngủ" và "đèn ngủ đẹp"): từ không có kết quả riêng thì dùng `close_variants` để gắn số liệu của từ đại diện, trạng thái ghi `Đã gộp vào "x"`, mặc định không tick. Người dùng tick thì vẫn lưu được, nhưng số liệu để trống để tránh cộng trùng vào tổng.
4. **Giới hạn 1 yêu cầu/giây:** mọi lệnh gọi Ads đi qua một hàng đợi dùng chung, cách nhau ≥ 1,1 giây. Gặp `RESOURCE_EXHAUSTED` thì thử lại tối đa 3 lần (chờ 2/4/8 giây). Cập nhật số liệu chia lô 10.000 từ/yêu cầu (giới hạn tối đa của `generateKeywordHistoricalMetrics`; đổi từ 1.000 ngày 2026-12-20 để ít lệnh nhất), có thanh tiến độ và nút Hủy. LSI trùng nhau giữa các từ khóa chỉ gửi một lần.
5. **Từ khóa hợp lệ:** sau chuẩn hóa dài 1–80 ký tự và ≤ 10 từ (giới hạn của Google Ads). Bỏ dòng trống. Trùng được xét theo `text_key`.
6. **Hiển thị:** cạnh tranh ghi Thấp/Trung bình/Cao; giá thầu đổi từ micros sang đơn vị tiền của tài khoản Ads, ghi khoảng "1.200–4.500". Từ chưa có số liệu ghi "—", luôn nằm cuối khi sắp theo lượng tìm kiếm.
7. **Nguồn** của từ khóa là nguồn lần đầu nó vào kho. Nhập lại từ đã có thì không đổi nguồn và không tạo bản sao.
8. **Cập nhật số liệu** cho các từ khóa đã chọn cũng cập nhật luôn số liệu LSI của chúng (cùng hàng đợi, cùng lô).
   - Thanh công cụ có nút **Cập nhật số liệu** (luôn hiện, không cần chọn dòng): cập nhật mọi từ đang hiện theo bộ lọc, nhưng chỉ gửi Google các từ chưa có số liệu hoặc cập nhật quá 30 ngày (số liệu Keyword Planner là trung bình tháng). Thông báo ghi số từ đã cập nhật và số từ bỏ qua.
   - Nút trên thanh thao tác đổi tên thành **Cập nhật lại số liệu**: tra lại các dòng đã chọn, bất kể lần cập nhật trước.
9. **Gói mới:** thêm `Google.GenAI` 2.7.0 và `Anthropic` 13.23.0 vào `Directory.Packages.props` (đều chưa có). Bảng xem trước và danh sách dùng DataGrid có ảo hóa để chạy mượt với hàng nghìn dòng.
10. **Test:** test đơn vị cho chuẩn hóa/bỏ trùng, gộp biến thể, ánh xạ phản hồi Ads/Search Console/Gemini (giả lập `HttpMessageHandler`), tiêu chí `KW_LSI_COVERAGE`, các view model của panel (3 bước, trạng thái nút, lỗi). Test lưu trữ thật chạy khi có `CF_TEST_MARIADB` như các module khác. Có test khói XAML cho trang và panel.
