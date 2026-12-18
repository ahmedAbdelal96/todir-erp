alter table platform.notification_occurrence
    alter column policy_version_id drop not null;

create unique index if not exists uq_platform_notification_occurrence_informational_semantic
    on platform.notification_occurrence(tenant_id, owner_module, owner_entity_type, owner_entity_id, semantic_key)
    where policy_version_id is null;
