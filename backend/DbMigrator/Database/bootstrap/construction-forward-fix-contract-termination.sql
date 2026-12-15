ALTER TABLE business_construction.construction_document DROP CONSTRAINT IF EXISTS construction_document_state_check;
ALTER TABLE business_construction.construction_document ADD CONSTRAINT construction_document_state_check
 CHECK (state IN ('Draft','Issued','Awarded','Active','Recorded','Certified','Disputed','Corrected','Completed','Closed','Cancelled','Validated','Applied','Terminated'));
