alter table platform.control_plane_plan
    add column if not exists name_ar text,
    add column if not exists description_en text,
    add column if not exists description_ar text,
    add column if not exists display_order integer not null default 0;

alter table platform.control_plane_plan_version
    add column if not exists name_ar text,
    add column if not exists description_en text,
    add column if not exists description_ar text,
    add column if not exists display_order integer not null default 0;

alter table platform.control_plane_plan
    drop constraint if exists control_plane_plan_localized_text_length_check;
alter table platform.control_plane_plan
    add constraint control_plane_plan_localized_text_length_check
    check ((name_ar is null or length(trim(name_ar)) between 2 and 160)
       and (description_en is null or length(description_en) <= 2000)
       and (description_ar is null or length(description_ar) <= 2000));

alter table platform.control_plane_plan_version
    drop constraint if exists control_plane_plan_version_localized_text_length_check;
alter table platform.control_plane_plan_version
    add constraint control_plane_plan_version_localized_text_length_check
    check ((name_ar is null or length(trim(name_ar)) between 2 and 160)
       and (description_en is null or length(description_en) <= 2000)
       and (description_ar is null or length(description_ar) <= 2000));

create index if not exists ix_control_plane_plan_catalog_order
    on platform.control_plane_plan(active, visibility, display_order, name, id);
