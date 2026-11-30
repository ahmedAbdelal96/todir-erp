alter table business_sales.sales_return_request add column if not exists support_external_reference text;
create unique index if not exists ux_sales_return_support_external_reference
    on business_sales.sales_return_request(tenant_id, support_external_reference)
    where support_external_reference is not null;
