alter table platform.control_plane_subscription_renewal
    add column if not exists previous_starts_at timestamptz,
    add column if not exists previous_valid_until timestamptz,
    add column if not exists previous_agreed_amount numeric(28,10),
    add column if not exists previous_currency_code char(3),
    add column if not exists previous_period_unit text,
    add column if not exists previous_period_count integer,
    add column if not exists result_snapshot jsonb not null default '{}'::jsonb;

alter table platform.control_plane_subscription_renewal
    drop constraint if exists control_plane_subscription_renewal_previous_period_check;
alter table platform.control_plane_subscription_renewal
    add constraint control_plane_subscription_renewal_previous_period_check
    check (previous_valid_until is null or previous_starts_at is null or previous_valid_until > previous_starts_at);

revoke all privileges on table platform.control_plane_subscription_renewal from public, erp_app;
grant select, insert on table platform.control_plane_subscription_renewal to erp_app;
