# PromptEngine — phân tích kiến trúc: Modular Prompt Composition + Combination Prompt Generation

> Bản phân tích đã được người dùng duyệt ngày 2026-12-19 ("ok theo ý bạn"). Là đầu vào cho thiết kế chi tiết module PromptEngine.

## Quyết định đã chốt
1. **Khối prompt và trục biến thể được soạn trong app**, lưu MariaDB, có phiên bản (phiên bản đã dùng thì bất biến).
2. **Thư viện trục biến thể dùng chung**; mỗi chiến dịch được chọn/tắt bớt giá trị.
3. **Làm một pha trước** (prompt → bài viết). Pha brief (hai pha) bổ sung sau.
4. Chiến lược lấy mẫu mặc định: **Balanced round-robin, seed cố định**. Bộ thay biến **tự viết** (`{{biến}}` + điều kiện đơn giản), chủ đề người dùng nhập là dữ liệu, không biên dịch lại.

## 1. Hai khái niệm
| | Modular Prompt Composition | Combination Prompt Generation |
|---|---|---|
| Trả lời | Prompt **ghép từ những phần nào** | **Hàng nghìn prompt khác nhau, không trùng** |
| Đơn vị | **Khối (block)**: Vai trò, Bối cảnh thương hiệu, Nhiệm vụ, Ràng buộc, Giọng văn, Định dạng đầu ra, Ví dụ | **Trục biến thể (axis)**: Góc tiếp cận, Kiểu mở bài, Đối tượng, Cấu trúc… |
| Lợi ích | Tái sử dụng, sửa một chỗ đổi cả loạt, có phiên bản, đúng SOLID | Đa dạng, chống trùng từ gốc, kiểm soát phân bố |
| Dùng riêng thì | Đúng cấu trúc nhưng 1.000 bài na ná nhau | Đa dạng nhưng prompt là khối viết tay, khó bảo trì |

**Kết hợp:** Composition lo **khung**, Combination lo **không gian biến thể** bên trong khung. Mỗi slot có thể có nhiều khối thay thế; mỗi khối chứa biến lấy từ trục. Bộ tổ hợp chọn 1 khối mỗi slot + 1 giá trị mỗi trục → compiler ghép thành prompt.

## 2. Luồng xử lý
```text
Chiến dịch (Campaigns)                    Thư viện prompt (PromptEngine)
 ├ Loại nội dung, ngôn ngữ, giọng văn      ├ Khối prompt (phiên bản, áp dụng cho loại nào)
 ├ N chủ đề                                ├ Công thức (recipe): slot theo thứ tự cho từng loại nội dung
 └ K biến thể / chủ đề                     └ Trục biến thể + giá trị + trọng số + luật loại trừ
            └───────────────┬──────────────────────────┘
                            ▼
              1. Combination Planner: mỗi chủ đề → K tổ hợp theo chiến lược (seed cố định)
              2. Khóa tổ hợp = chủ đề + id khối + giá trị trục → hash (Sha256ContentHasher, NFC) → bỏ trùng
              3. Compiler: thay biến, xét điều kiện, ghép slot
              4. Kiểm tra: thiếu biến, ngân sách token, ước tính chi phí
                            ▼
              CompiledPrompt { System, User, ResponseSchema, CombinationKey, Fingerprint, EstimatedTokens }
                            ▼
              ContentGeneration (Gemini / Claude / OpenAI… → lưu bài, chống trùng đầu ra)
```
"Số biến thể mỗi chủ đề" (K) của Campaigns = số tổ hợp lấy cho mỗi chủ đề. Giọng văn, Ngôn ngữ, Mục tiêu của chiến dịch là **biến** trong khối.

## 3. Mô hình miền (PromptEngine.Domain)
- **PromptBlock**: Id, Slot, nội dung có biến `{{topic}}`, `{{tone}}`, `{{angle}}`…, áp dụng cho loại nội dung nào, Phiên bản (bất biến khi đã dùng).
- **PromptRecipe** (mỗi loại Social / SEO / Bài dài): danh sách slot có thứ tự; mỗi slot: bắt buộc?, các khối được phép + trọng số.
- **VariationAxis**: tên + các giá trị có trọng số; **luật loại trừ** giữa giá trị các trục.
- **CombinationKey / CompiledPrompt**: kết quả trung lập với nhà cung cấp AI — tách `System`, `User`, `ResponseSchema` (JSON Schema cho structured output); ContentGeneration chuyển sang định dạng từng hãng.
- Interface (Strategy, OCP): `ICombinationStrategy` (Cartesian, Random có seed, Balanced round-robin), `IPromptRenderer`, `IPromptCompiler`.

## 4. Vấn đề kỹ thuật
1. **Bùng nổ tổ hợp**: 5 trục × 5 giá trị = 3.125 tổ hợp / chủ đề → phải lấy mẫu. Random có seed (đơn giản, có thể lệch); **Balanced round-robin** (mặc định — mỗi giá trị xuất hiện đều trên cả lô); Pairwise/covering array (mọi cặp giá trị xuất hiện ≥1 lần, hợp A/B test).
2. **Tất định** cho Pause/Resume/idempotency: cùng seed + cùng phiên bản công thức → cùng kế hoạch. Chỉ lưu khóa tổ hợp + hash, biên dịch lại khi chạy.
3. **Chống trùng hai tầng**: tầng prompt (khóa tổ hợp duy nhất trong chiến dịch — PromptEngine); tầng đầu ra (SimHash/MinHash — ContentGeneration).
4. **Bộ thay biến** tự viết; chủ đề người dùng có `{{…}}` được coi là dữ liệu.
5. **Ngân sách token & chi phí** ước tính trước khi chạy (độ dài prompt × số bài × giá model) — nối với lưu vết chi phí.
6. **Hai pha (brief → bài)**: để sau; khi làm, tổ hợp áp dụng ở pha brief.

## 5. Ví dụ
SEO "đèn trang trí": 100 chủ đề × 3 biến thể. Trục Góc tiếp cận (5) × Mở bài (4) × Cấu trúc (3) = 60 tổ hợp/chủ đề; balanced chọn 3/chủ đề → 300 prompt, mỗi góc ≈ 60 lần. Công thức SEO: Vai trò (chuyên gia nội thất) → Nhiệm vụ SEO (từ khóa, H2/H3, meta) → Ràng buộc (độ dài, mật độ từ khóa) → Định dạng (JSON Schema: title, meta_description, body_html).
