alter table platform.control_plane_subscription_renewal
    add column if not exists status text not null default 'Applied';

alter table platform.control_plane_subscription_renewal
    drop constraint if exists control_plane_subscription_renewal_status_check;
alter table platform.control_plane_subscription_renewal
    add constraint control_plane_subscription_renewal_status_check
    check (status in ('Scheduled', 'Applied', 'Cancelled'));

create unique index if not exists uq_control_plane_pending_subscription_renewal
    on platform.control_plane_subscription_renewal(subscription_id)
    where status = 'Scheduled';

revoke all privileges on table platform.control_plane_subscription_renewal from public, erp_app;
grant select, insert, update on table platform.control_plane_subscription_renewal to erp_app;
