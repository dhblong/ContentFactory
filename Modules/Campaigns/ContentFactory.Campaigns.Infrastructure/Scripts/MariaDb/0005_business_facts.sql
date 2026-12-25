-- Thuộc module Hồ sơ thông tin nên không có khóa ngoại: xóa hồ sơ không ảnh hưởng chiến dịch.
ALTER TABLE campaigns ADD COLUMN IF NOT EXISTS business_profile_id CHAR(36) NULL;
-- Mục hồ sơ ghim thêm hoặc bỏ cho riêng bài, dạng JSON; NULL là để app tự chọn.
ALTER TABLE campaign_topics ADD COLUMN IF NOT EXISTS facts_json MEDIUMTEXT CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL;
