alter table business_compliance.document_submission
 add column if not exists operation_lease_id uuid,
 add column if not exists operation_lease_until timestamptz,
 add column if not exists active_operation text;

do $$ begin
 if not exists (select 1 from pg_constraint where conrelid='business_compliance.document_submission'::regclass and conname='ck_compliance_operation_lease') then
  alter table business_compliance.document_submission add constraint ck_compliance_operation_lease
   check ((operation_lease_id is null and operation_lease_until is null and active_operation is null)
       or (operation_lease_id is not null and operation_lease_until is not null and active_operation in ('Reconcile','Cancel')));
 end if;
end $$;

create index if not exists ix_compliance_submission_operation_lease
 on business_compliance.document_submission(operation_lease_until) where operation_lease_id is not null;
