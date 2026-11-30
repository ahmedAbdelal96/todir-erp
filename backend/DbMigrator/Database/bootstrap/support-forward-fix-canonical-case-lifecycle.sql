alter table business_support.support_case no force row level security;
update business_support.support_case set status='Open' where status in ('InProgress','Waiting');
alter table business_support.support_case force row level security;
