ALTER TABLE business_construction.work_package ADD COLUMN IF NOT EXISTS subcontract_line_id uuid;
ALTER TABLE business_construction.work_package NO FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document NO FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.contract_line NO FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document_revision NO FORCE ROW LEVEL SECURITY;
-- Existing pilot assignments can be linked only when one matching source line is unambiguous.
WITH candidates AS (
 SELECT w.tenant_id,w.legal_entity_id,w.document_id,w.revision,(array_agg(s.line_id))[1] line_id
 FROM business_construction.work_package w
 JOIN business_construction.construction_document sub ON sub.tenant_id=w.tenant_id
   AND sub.legal_entity_id=w.legal_entity_id AND sub.id=w.subcontract_id
 JOIN business_construction.contract_line s ON s.tenant_id=sub.tenant_id AND s.legal_entity_id=sub.legal_entity_id
   AND s.document_id=sub.id AND s.revision=sub.revision
 JOIN business_construction.construction_document d ON d.tenant_id=w.tenant_id AND d.legal_entity_id=w.legal_entity_id
   AND d.id=w.document_id
 JOIN business_construction.contract_line l ON l.tenant_id=d.tenant_id AND l.legal_entity_id=d.legal_entity_id
   AND l.document_id=d.contract_id AND l.revision=w.contract_revision AND l.line_id=w.contract_line_id
 WHERE w.assignment='Subcontract' AND w.subcontract_line_id IS NULL AND (l.unit_id IS NULL OR l.unit_id=s.unit_id)
 GROUP BY w.tenant_id,w.legal_entity_id,w.document_id,w.revision HAVING count(*)=1
)
UPDATE business_construction.work_package w SET subcontract_line_id=c.line_id FROM candidates c
 WHERE w.tenant_id=c.tenant_id AND w.legal_entity_id=c.legal_entity_id AND w.document_id=c.document_id AND w.revision=c.revision;
UPDATE business_construction.construction_document_revision r
 SET details=jsonb_set(r.details,'{subcontractLineId}',to_jsonb(w.subcontract_line_id::text),true)
 FROM business_construction.work_package w
 WHERE r.tenant_id=w.tenant_id AND r.legal_entity_id=w.legal_entity_id AND r.document_id=w.document_id
   AND r.revision=w.revision AND w.subcontract_line_id IS NOT NULL
   AND (r.details->>'subcontractLineId') IS NULL;
ALTER TABLE business_construction.work_package DROP CONSTRAINT IF EXISTS work_package_subcontract_line_check;
ALTER TABLE business_construction.work_package ADD CONSTRAINT work_package_subcontract_line_check
 CHECK ((assignment='Self' AND subcontract_id IS NULL AND subcontract_line_id IS NULL)
     OR (assignment='Subcontract' AND subcontract_id IS NOT NULL AND subcontract_line_id IS NOT NULL)) NOT VALID;
ALTER TABLE business_construction.work_package VALIDATE CONSTRAINT work_package_subcontract_line_check;
CREATE INDEX IF NOT EXISTS ix_construction_subcontract_line
 ON business_construction.work_package(tenant_id,legal_entity_id,subcontract_id,subcontract_line_id);
ALTER TABLE business_construction.work_package FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.contract_line FORCE ROW LEVEL SECURITY;
ALTER TABLE business_construction.construction_document_revision FORCE ROW LEVEL SECURITY;
