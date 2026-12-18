reset role;
grant usage on schema business_support to erp_dispatcher;
grant select (tenant_id, legal_entity_id, id, status)
    on business_support.support_case to erp_dispatcher;
grant select (tenant_id, case_id)
    on business_support.support_case_sla to erp_dispatcher;
set role erp_owner;
