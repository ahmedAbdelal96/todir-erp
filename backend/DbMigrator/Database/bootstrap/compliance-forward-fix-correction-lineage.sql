alter table business_compliance.document_submission
 add column if not exists correction_source_invoice_id uuid,
 add column if not exists correction_source_external_document_id text;

create index if not exists ix_compliance_submission_correction_source
 on business_compliance.document_submission(tenant_id,legal_entity_id,correction_source_invoice_id)
 where correction_source_invoice_id is not null;

revoke all on business_compliance.document_submission from public;
grant select,insert,update on business_compliance.document_submission to erp_app;
