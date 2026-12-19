-- Topic positions are rewritten in batches when topics are removed, so a unique
-- (campaign_id, position) key would collide mid-update. Keep the lookup index only.
ALTER TABLE campaign_topics ADD KEY ix_campaign_topics_position (campaign_id, position);
ALTER TABLE campaign_topics DROP INDEX ux_campaign_topics_position;
