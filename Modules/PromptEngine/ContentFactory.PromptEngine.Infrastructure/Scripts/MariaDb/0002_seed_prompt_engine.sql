INSERT IGNORE INTO prompt_blocks
(id, slot, content, content_types_json, version, created_at, updated_at)
VALUES
('10000000-0000-0000-0000-000000000001','Role','Bạn là cây bút giàu kinh nghiệm, chuyên viết {{content_type}} bằng {{language}}.','["Social","Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000002','Context','Bài cần viết: {{topic}}{{#if:goal}}
Mục tiêu của chiến dịch: {{goal}}{{/if:goal}}{{#if:reader}}
Người đọc: {{reader}}{{/if:reader}}{{#if:intent}}
Người đọc đang: {{intent}}{{/if:intent}}','["Social","Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000003','Task','Viết hoàn chỉnh một {{content_type}} về "{{topic}}".{{#if:approach}}
{{approach}}{{/if:approach}}{{#if:main_keyword}}

Từ khóa chính: {{main_keyword}}
Dùng từ khóa chính trong tiêu đề, đoạn mở đầu và ít nhất một tiêu đề phụ, miễn là câu văn vẫn tự nhiên.{{/if:main_keyword}}{{#if:secondary_keywords}}

Từ khóa phụ, dùng khi hợp ý, không cần dùng hết và không nhồi nhét:
{{secondary_keywords}}{{/if:secondary_keywords}}','["Social","Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000004','Constraints','Yêu cầu:{{#if:word_count}}
- Độ dài khoảng {{word_count}} từ.{{/if:word_count}}
- Đúng nhu cầu của người đọc, không lan man, không lặp ý.
- Không bịa giá, số liệu, chính sách, chứng nhận, đánh giá của khách hay thông số sản phẩm. Chỗ nào cần thông tin thật thì ghi [CẦN KIỂM TRA: nội dung cần điền].{{#if:variation}}

Hướng triển khai của bản này (nếu trái với văn phong thì theo văn phong):
{{variation}}{{/if:variation}}{{#if:notes}}

Yêu cầu riêng cho bài này:
{{notes}}{{/if:notes}}','["Social","Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000005','Tone','{{#if:style}}Viết đúng văn phong sau. Đây là quy tắc về cách viết; câu ví dụ chỉ để học giọng, không chép lại và không lấy thông tin trong đó.
{{style}}{{/if:style}}{{#if:tone}}
Yêu cầu riêng về giọng văn, ưu tiên hơn các mục trên: {{tone}}{{/if:tone}}','["Social","Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000006','OutputFormat','Trả về Markdown theo đúng thứ tự, không thêm lời dẫn hay giải thích:
# Tiêu đề bài (tối đa 60 ký tự)
Meta description: một câu tối đa 155 ký tự
Nội dung bài, chia mục bằng ## và ###','["Seo","LongForm"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('10000000-0000-0000-0000-000000000007','OutputFormat','Trả về đúng nội dung bài đăng, không thêm lời dẫn hay giải thích, không dùng ký hiệu Markdown.','["Social"]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));

INSERT IGNORE INTO variation_axes
(id, name, applies_to_json, values_json, version, created_at, updated_at)
VALUES
('20000000-0000-0000-0000-000000000001','Góc tiếp cận','["Social","Seo","LongForm"]','[{"Text":"Hướng dẫn thực tế","Weight":1},{"Text":"Phân tích chuyên sâu","Weight":1},{"Text":"So sánh lựa chọn","Weight":1},{"Text":"Giải quyết vấn đề","Weight":1},{"Text":"Kinh nghiệm người dùng","Weight":1}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('20000000-0000-0000-0000-000000000002','Kiểu mở bài','["Social","Seo","LongForm"]','[{"Text":"Đi thẳng vào nhu cầu","Weight":1},{"Text":"Dẫn dắt bằng tình huống","Weight":1},{"Text":"Đặt câu hỏi ngắn","Weight":1},{"Text":"Dùng dữ kiện bật mí","Weight":1}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('20000000-0000-0000-0000-000000000003','Cấu trúc','["Social","Seo","LongForm"]','[{"Text":"Ngắn - H2 - Kết luận","Weight":1},{"Text":"Vấn đề - Nguyên nhân - Giải pháp","Weight":1},{"Text":"Tổng quan - Chi tiết - Lưu ý","Weight":1}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));

INSERT IGNORE INTO prompt_recipes
(id, content_type, slots_json, version, created_at, updated_at)
VALUES
('30000000-0000-0000-0000-000000000001','Social','[{"Slot":"Role","Required":true,"BlockIds":[]},{"Slot":"Context","Required":true,"BlockIds":[]},{"Slot":"Task","Required":true,"BlockIds":[]},{"Slot":"Constraints","Required":true,"BlockIds":[]},{"Slot":"Tone","Required":false,"BlockIds":[]},{"Slot":"OutputFormat","Required":true,"BlockIds":[]}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('30000000-0000-0000-0000-000000000002','Seo','[{"Slot":"Role","Required":true,"BlockIds":[]},{"Slot":"Context","Required":true,"BlockIds":[]},{"Slot":"Task","Required":true,"BlockIds":[]},{"Slot":"Constraints","Required":true,"BlockIds":[]},{"Slot":"Tone","Required":false,"BlockIds":[]},{"Slot":"OutputFormat","Required":true,"BlockIds":[]}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)),
('30000000-0000-0000-0000-000000000003','LongForm','[{"Slot":"Role","Required":true,"BlockIds":[]},{"Slot":"Context","Required":true,"BlockIds":[]},{"Slot":"Task","Required":true,"BlockIds":[]},{"Slot":"Constraints","Required":true,"BlockIds":[]},{"Slot":"Tone","Required":false,"BlockIds":[]},{"Slot":"OutputFormat","Required":true,"BlockIds":[]}]',1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
