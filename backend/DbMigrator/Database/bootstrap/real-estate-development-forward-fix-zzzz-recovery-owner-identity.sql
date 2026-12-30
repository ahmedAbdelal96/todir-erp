CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_recovery_owner_receipt
    ON business_real_estate.commission_event(tenant_id,legal_entity_id,owner_module,owner_reference)
    WHERE event_kind='Recovered' AND owner_module='payments' AND owner_reference IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_real_estate_commission_owner_payment
    ON business_real_estate.commission_event(tenant_id,legal_entity_id,owner_module,owner_reference)
    WHERE event_kind='Settled' AND owner_module='payments' AND owner_reference IS NOT NULL;

ALTER TABLE business_real_estate.commission_agreement_version
    DROP CONSTRAINT IF EXISTS commission_agreement_version_earning_trigger_check;
ALTER TABLE business_real_estate.commission_agreement_version
    ADD CONSTRAINT commission_agreement_version_earning_trigger_check
    CHECK (earning_trigger IN ('Signing','CollectionThreshold','SigningAndCollectionThreshold','Milestone'));
