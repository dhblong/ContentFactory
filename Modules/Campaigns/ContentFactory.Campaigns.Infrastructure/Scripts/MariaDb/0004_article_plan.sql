-- Kế hoạch bài viết (từ khóa, intent, người đọc…) dạng JSON; NULL là chủ đề nhập tay.
ALTER TABLE campaign_topics ADD COLUMN IF NOT EXISTS plan_json MEDIUMTEXT CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL;
