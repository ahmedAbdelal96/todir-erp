alter table business_quality.quality_issue add column if not exists external_reference text;
alter table business_quality.quality_issue add column if not exists customer_party_id uuid;
create unique index if not exists ux_quality_issue_external_reference on business_quality.quality_issue(tenant_id,external_reference) where external_reference is not null;
