-- Durable commercial customer to provisioning operation relationship
alter table if exists platform.control_plane_provisioning
    add column if not exists customer_id uuid null references platform.control_plane_customer(id);

create unique index if not exists ux_control_plane_provisioning_customer
    on platform.control_plane_provisioning(customer_id)
    where customer_id is not null;
