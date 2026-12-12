-- Count reconciliation uses movement ordering, not wall-clock ordering, for new sessions.
ALTER TABLE business_inventory.physical_count
    ADD COLUMN IF NOT EXISTS snapshot_movement_sequence bigint;

ALTER TABLE business_inventory.count_line
    ADD COLUMN IF NOT EXISTS entered_movement_sequence bigint;
