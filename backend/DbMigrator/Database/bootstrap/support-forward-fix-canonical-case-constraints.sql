alter table business_support.support_case no force row level security;
alter table business_support.support_case drop constraint if exists support_case_status_check;
alter table business_support.support_case add constraint support_case_status_check check (status in ('New','Open','Resolved','Closed','Cancelled','Merged'));
alter table business_support.support_case force row level security;
