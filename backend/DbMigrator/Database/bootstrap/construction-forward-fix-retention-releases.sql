ALTER TABLE business_construction.certificate_adjustment DROP CONSTRAINT IF EXISTS certificate_adjustment_kind_check;
ALTER TABLE business_construction.certificate_adjustment ADD CONSTRAINT certificate_adjustment_kind_check
 CHECK (kind IN ('Retention','RetentionRelease','AdvanceRecovery','Deduction','Addition'));
