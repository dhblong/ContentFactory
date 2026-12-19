# Module Đánh giá SEO + Lưu lịch sử Crawl — Thiết kế

Ngày: 2026-12-19 · Trạng thái: đã duyệt ("em triển khai luôn nhé anh thấy hợp lý", 2026-12-19)

## Mục đích
1. **Đánh giá SEO từng trang** theo bộ tiêu chí kiểu Rank Math / Yoast (điểm 0–100 + danh sách tiêu chí Đạt/Cảnh báo/Lỗi), hiện ngay trong Crawler.
2. **Lưu kết quả mỗi lần crawl và điểm SEO** vào MariaDB, để khi **crawl lại** cùng website thì thấy được cải thiện: vấn đề nào đã hết, vấn đề nào mới, điểm tăng/giảm, trang mới/trang biến mất.

Người dùng (chủ website/làm SEO) sửa website rồi crawl lại để kiểm tra hiệu quả. Hiện tại module SEO chỉ chấm các trang đã crawl; đầu vào của nó (HTML + URL + từ khóa) cố ý chung chung để sau này chấm được bài AI sinh ra.

## Mục tiêu / Không làm / Thất bại nếu
- **Mục tiêu:** ~20 tiêu chí SEO; điểm có màu; từ khóa chính nhớ theo URL; lịch sử crawl theo website; mở lại lần crawl cũ (đủ bảng, chi tiết heading/link vào/ra, điểm SEO); so sánh 2 lần crawl ở mức website và từng trang.
- **Không làm:** chấm bài AI (để sau), gợi ý viết lại bằng AI, độ dễ đọc kiểu Flesch (không hợp tiếng Việt), biểu đồ phức tạp (chỉ bảng số + mũi tên), lưu HTML trang, crawl theo lịch.
- **Thất bại nếu:** module SEO và module Crawler tham chiếu nhau (project hoặc khóa ngoại); so sánh điểm giữa hai bộ tiêu chí khác nhau mà không cảnh báo; chấm SEO làm crawl chậm rõ rệt hoặc làm đứng giao diện; lưu kết quả 10 000 trang làm treo app.

## Các cách đã cân nhắc
1. **Hai module độc lập, khung app (Shell) nối chúng; Crawler cho một "móc" nhận HTML trong lúc crawl, Shell dùng móc đó gọi module SEO; mỗi module lưu bảng riêng, không khóa ngoại chéo.** — **Chọn.** Đúng yêu cầu tách rời; không phải giữ HTML trong bộ nhớ.
2. Crawler giữ HTML, chấm SEO sau khi crawl xong — tốn ~1 GB RAM với 10 000 trang.
3. Module SEO tự tải lại trang — tải mỗi trang hai lần, chậm gấp đôi và nặng cho website.

## Lược đồ bảng (đã duyệt)
Bảng tạo bằng script migration (DbUp) trong Infrastructure của từng module, cùng kiểu với `campaigns` (InnoDB, utf8mb4_unicode_ci, `DATETIME(6)`).

### Module Crawler (`crawl_`)
- **`crawl_sites`**: `id CHAR(36) PK`, `host VARCHAR(255) NOT NULL UNIQUE` (chữ thường, bỏ `www.`), `created_at`.
- **`crawl_runs`**: `id CHAR(36) PK`, `site_id` FK→`crawl_sites` ON DELETE CASCADE, `start_url VARCHAR(2048)`, `max_pages INT`, `max_depth INT`, `threads INT`, `delay_ms INT`, `respect_robots BOOL`, `status VARCHAR(20)` (`Completed`/`Stopped`/`Failed`), `error VARCHAR(1000) NULL`, `started_at`, `finished_at`, `pages_crawled INT`, `avg_response_ms INT`, `error_count`, `redirect_count`, `missing_title_count`, `duplicate_title_count`, `missing_meta_count`, `missing_h1_count`, `noindex_count` (INT). Index `(site_id, started_at)`.
- **`crawl_pages`**: `id BIGINT AUTO_INCREMENT PK`, `run_id CHAR(36)` FK→`crawl_runs` ON DELETE CASCADE, `url VARCHAR(2048)`, `url_hash CHAR(64)` (SHA-256 hex của URL đã chuẩn hóa, dùng `IContentHasher` sẵn có), `depth INT`, `status_code INT NULL`, `error VARCHAR(1000) NULL`, `response_ms INT`, `content_type VARCHAR(200) NULL`, `title VARCHAR(1000) NULL`, `meta_description VARCHAR(2000) NULL`, `first_h1 VARCHAR(1000) NULL`, `h1_count INT`, `word_count INT`, `canonical VARCHAR(2048) NULL`, `noindex BOOL`, `redirect_to VARCHAR(2048) NULL`, `inlinks INT`, `issues INT` (cờ `PageIssue`), `headings_json MEDIUMTEXT` (JSON `[{"l":1,"t":"…"}]`). `UNIQUE (run_id, url_hash)`.
- **`crawl_links`**: `run_id CHAR(36)` FK→`crawl_runs` ON DELETE CASCADE, `source_page_id BIGINT` FK→`crawl_pages` ON DELETE CASCADE, `target_url VARCHAR(2048)`, `target_url_hash CHAR(64)`. `PK (source_page_id, target_url_hash)`, index `(run_id, target_url_hash)`.

### Module SEO (`seo_`) — không khóa ngoại sang `crawl_`
- **`seo_audits`**: `id BIGINT AUTO_INCREMENT PK`, `source_type VARCHAR(20)` (`crawl`), `source_id CHAR(36)` (id lần crawl), `url VARCHAR(2048)`, `url_hash CHAR(64)`, `focus_keyword VARCHAR(200) NULL`, `keyword_is_guess BOOL`, `score TINYINT`, `rules_version INT`, `audited_at`. `UNIQUE (source_id, url_hash)`.
- **`seo_audit_checks`**: `audit_id BIGINT` FK→`seo_audits` ON DELETE CASCADE, `rule_code VARCHAR(50)`, `result VARCHAR(10)` (`Pass`/`Warn`/`Fail`/`NotApplicable`), `detail VARCHAR(500) NULL`. `PK (audit_id, rule_code)`.
- **`seo_source_summaries`**: `source_id CHAR(36) PK`, `source_type VARCHAR(20)`, `avg_score INT`, `good_count INT`, `ok_count INT`, `bad_count INT`, `rules_version INT`.
- **`seo_focus_keywords`**: `host VARCHAR(255)`, `url_hash CHAR(64)`, `keyword VARCHAR(200)`, `updated_at`. `PK (host, url_hash)`.

## Bộ tiêu chí SEO (rules_version = 1)
Mỗi tiêu chí trả `Pass` / `Warn` / `Fail` / `NotApplicable` + chi tiết tiếng Việt. Điểm = Σ(trọng số × hệ số) / Σ(trọng số của tiêu chí áp dụng) × 100, làm tròn; hệ số Pass 1, Warn 0,5, Fail 0. Màu: ≥ 80 xanh, 50–79 cam, < 50 đỏ. Trang không phải HTML 200 thì không chấm (không có điểm).

So khớp từ khóa: không phân biệt hoa thường, **có** phân biệt dấu ("đèn" ≠ "den"), chuẩn hóa Unicode NFC, khớp cả cụm. Với URL: so với từ khóa đã bỏ dấu và nối gạch ngang ("đèn ngủ" → `den-ngu`), không phân biệt hoa thường.

| Mã | Nhóm | Trọng số | Pass | Warn | Fail |
|---|---|---|---|---|---|
| `KW_IN_TITLE` | Từ khóa | 8 | có trong title | — | không có |
| `KW_TITLE_START` | Từ khóa | 3 | bắt đầu trong nửa đầu title | — | không |
| `KW_IN_META` | Từ khóa | 5 | có trong meta description | — | không |
| `KW_IN_URL` | Từ khóa | 5 | có trong path URL | — | không |
| `KW_IN_INTRO` | Từ khóa | 5 | có trong 10% đầu nội dung | — | không |
| `KW_IN_SUBHEADINGS` | Từ khóa | 4 | có trong ≥ 1 H2/H3 | — | không |
| `KW_DENSITY` | Từ khóa | 5 | 0,5–2,5 % | 0,3–0,5 % hoặc 2,5–3,5 % | khác |
| `KW_IN_IMAGE_ALT` | Từ khóa | 2 | có trong alt của ≥ 1 ảnh | — | không (N/A nếu không có ảnh) |
| `TITLE_LENGTH` | Cơ bản | 5 | 30–60 ký tự | 1–29 hoặc 61–70 | thiếu hoặc > 70 |
| `META_LENGTH` | Cơ bản | 5 | 120–160 | 50–119 hoặc 161–180 | thiếu hoặc khác |
| `SINGLE_H1` | Cơ bản | 5 | đúng 1 H1 | > 1 H1 | không có H1 |
| `CONTENT_LENGTH` | Cơ bản | 6 | ≥ 600 từ | 300–599 | < 300 |
| `IMAGES_ALT` | Cơ bản | 4 | mọi ảnh có alt | ≤ 20 % ảnh thiếu | > 20 % thiếu (N/A nếu không có ảnh) |
| `INTERNAL_LINKS` | Cơ bản | 4 | ≥ 3 link nội bộ | 1–2 | 0 |
| `EXTERNAL_LINKS` | Cơ bản | 2 | ≥ 1 link ra ngoài | — | 0 → Warn (không Fail) |
| `URL_LENGTH` | Cơ bản | 2 | ≤ 75 ký tự | 76–115 | > 115 |
| `CANONICAL` | Cơ bản | 3 | có canonical | — | không có → Warn |
| `INDEXABLE` | Cơ bản | 8 | không noindex | — | noindex |
| `SHORT_PARAGRAPHS` | Dễ đọc | 3 | không đoạn nào > 150 từ | 1–2 đoạn > 150 | ≥ 3 đoạn |
| `SENTENCE_LENGTH` | Dễ đọc | 3 | ≤ 25 % câu > 30 từ | 25–40 % | > 40 % |

"Từ" = token tách theo khoảng trắng (với tiếng Việt là âm tiết; ngưỡng đã tính theo đó). Nội dung = chữ trong `<main>` nếu có, không thì `<article>`, không thì `<body>`; bỏ `script, style, noscript, template, nav, header, footer, aside`. Đoạn = `<p>`. Câu tách theo `.`, `!`, `?`, `…` kèm khoảng trắng.

Khi không có từ khóa: 8 tiêu chí `KW_*` là `NotApplicable`. **Từ khóa tạm**: nếu chưa có từ khóa lưu cho URL, dùng H1 đầu tiên, không có H1 thì dùng title; đánh dấu `keyword_is_guess` và giao diện ghi "(tạm)". Khi dùng title làm từ khóa tạm, `KW_IN_TITLE` và `KW_TITLE_START` là `NotApplicable` (tránh tự đạt).

## Luồng hoạt động
- **Trong lúc crawl:** Crawler gọi một móc "đã tải HTML của trang" (URL + HTML) trên luồng nền, trước khi bỏ HTML. Shell nối móc đó với module SEO: lấy từ khóa (đã nạp trước cho website), chấm, đưa kết quả vào hàng đợi; giao diện nhận theo lô cùng nhịp 250 ms như các trang.
- **Lưu:** khi lần crawl kết thúc (Hoàn tất / Đã dừng / Lỗi có ít nhất 1 trang), Shell gọi Crawler lưu lần crawl (trang, link, số liệu tổng) rồi gọi SEO lưu điểm của các trang + tổng kết. Lưu chạy nền, có trạng thái "Đang lưu…/Đã lưu"; lỗi lưu → thông báo, kết quả vẫn ở trên màn hình. Lưu theo lô nhiều dòng một câu lệnh, trong giao dịch. App tắt giữa chừng khi đang crawl → lần đó không được lưu (chấp nhận ở bản này).
- **Chưa kết nối cơ sở dữ liệu:** crawl vẫn chạy và chấm điểm bình thường; dòng trạng thái ghi "Chưa kết nối cơ sở dữ liệu — kết quả sẽ không được lưu."
- **Từ khóa:** sửa ở tab "Đánh giá SEO" → lưu vào `seo_focus_keywords` (theo host + url_hash) → bấm "Chấm lại" thì Shell tải lại đúng trang đó (dùng bộ tải của Crawler) và chấm lại; điểm mới cập nhật dòng hiện tại và bản ghi của lần crawl đang xem. Lần crawl sau tự dùng từ khóa đã lưu.
- **Xóa lần crawl:** Shell xóa ở Crawler (CASCADE trang/link) rồi xóa ở SEO theo `source_id`.

## Quy tắc so sánh và chấm lại (chốt sau kiểm tra thiết kế)
- **Lần trước** của một lần crawl = lần đã lưu gần nhất của cùng website, bắt đầu trước nó, trạng thái `Completed`. Nếu lần đang xem không `Completed`, hoặc `start_url`/`max_pages`/`max_depth`/`respect_robots` khác lần trước → hiện cảnh báo "Thiết lập hoặc trạng thái hai lần crawl khác nhau, so sánh có thể không chính xác" (vẫn so sánh).
- **Tự so sánh:** crawl xong và lưu xong thì tự so với lần trước (nếu có); mở một lần cũ từ Lịch sử cũng tự so với lần trước của nó.
- **Chấm lại** chỉ bật cho lần crawl mới nhất của website (kể cả lần vừa chạy); lần cũ chỉ xem. Chấm lại cập nhật bản ghi `seo_audits`/`seo_audit_checks` của trang đó và tính lại `seo_source_summaries` của lần đó.
- **Lịch sử không giới hạn**, xóa tay từng lần (có xác nhận).
- `url_hash` cả hai module dùng: Shell truyền URL đã chuẩn hóa của Crawler cho module SEO, hai bên băm cùng một chuỗi.

## Giao diện
- **Trang Crawler:** thêm nút **Lịch sử** cạnh thanh thiết lập → khung bên phải liệt kê các lần crawl của website đang nhập (ngày giờ, số trang, điểm SEO trung bình, trạng thái), có **Mở**, **So sánh với lần trước**, **Xóa** (xác nhận).
- **Bảng kết quả:** thêm cột **Điểm SEO** (số có màu) và, khi đang so sánh, cột **± so với lần trước** (▲ xanh / ▼ đỏ / "Mới").
- **Tab lọc mới khi so sánh:** "Trang mới", "Trang biến mất", "Đã cải thiện", "Kém đi".
- **Tóm tắt so sánh** (trên bảng): mỗi chỉ số website "cũ → mới (±)": số trang, lỗi 4xx/5xx, chuyển hướng, thiếu title, title trùng, thiếu meta, thiếu H1, noindex, điểm SEO trung bình, thời gian phản hồi trung bình. Khác `rules_version` → dòng cảnh báo "Bộ tiêu chí đã thay đổi, điểm SEO không so sánh trực tiếp được" và ẩn cột ± điểm.
- **Khung chi tiết:** thêm tab **Đánh giá SEO**: điểm lớn có màu, ô từ khóa + "Chấm lại", danh sách tiêu chí nhóm theo Từ khóa / Cơ bản / Dễ đọc với biểu tượng ✓ / ! / ✗ và chi tiết; khi so sánh, tiêu chí đổi trạng thái được đánh dấu "mới đạt" / "mới lỗi".
- Xuất CSV thêm cột "Điểm SEO".

## Ràng buộc
- Kiến trúc hiện có: module `ContentFactory.SeoAudit.{Domain,Application,Infrastructure}`; Crawler.Infrastructure giờ cần `Persistence.Abstractions` (bỏ luật ngoại lệ cũ). Không project nào của SeoAudit tham chiếu Crawler và ngược lại (thêm test kiến trúc).
- Không thêm gói mới (AngleSharp, Dapper, DbUp đã có).
- Shell không tham chiếu assembly `*.Domain`.
- Chữ giao diện tiếng Việt; 0 cảnh báo build.
- Lưu 10 000 trang + ~500 000 link không chặn giao diện; mục tiêu < 15 giây trên máy thường.

## Phần do người làm tự quyết (lựa chọn của Claude)
- Móc HTML: tham số tùy chọn của `ICrawler.RunAsync` kiểu `Action<Uri, string>?`, gọi trên luồng worker; lỗi trong móc không làm hỏng trang (Crawler bắt và bỏ qua).
- Module SEO tự phân tích HTML bằng AngleSharp riêng (không dùng chung analyzer của Crawler) để hai module không phụ thuộc nhau.
- So sánh tính bằng truy vấn/ghép trong bộ nhớ theo `url_hash`, không lưu bảng so sánh.
- Chọn hai lần bất kỳ để so sánh: để bước sau; bản này so với lần ngay trước lần đang xem.
- Lưu JSON headings bằng `System.Text.Json`.
