-- Thuộc module Bài viết mẫu nên không có khóa ngoại: xóa văn phong không ảnh hưởng chiến dịch.
ALTER TABLE campaigns ADD COLUMN IF NOT EXISTS writing_style_id CHAR(36) NULL;
