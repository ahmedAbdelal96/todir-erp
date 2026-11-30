alter table business_support.support_case add column if not exists category_code_snapshot text;
alter table business_support.support_case add column if not exists category_name_ar_snapshot text;
alter table business_support.support_case add column if not exists category_name_en_snapshot text;
alter table business_support.support_case add column if not exists triaged_at timestamptz;
alter table business_support.support_case add column if not exists triaged_by uuid;
