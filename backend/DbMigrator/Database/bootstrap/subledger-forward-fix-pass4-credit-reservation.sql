CREATE TABLE finance_subledger.credit_reservation (
    tenant_id uuid NOT NULL, legal_entity_id uuid NOT NULL, id uuid NOT NULL,
    credit_item_id uuid NOT NULL, contract_id uuid NOT NULL, revision integer NOT NULL CHECK(revision>0),
    sequence_no integer NOT NULL CHECK(sequence_no>0), amount numeric(24,6) NOT NULL CHECK(amount>0),
    operation_key text NOT NULL, actor_id uuid NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
    release_key text, released_by uuid, batch_id uuid, closed_at timestamptz,
    PRIMARY KEY(tenant_id,legal_entity_id,id),
    UNIQUE(tenant_id,legal_entity_id,operation_key),
    UNIQUE(tenant_id,legal_entity_id,release_key),
    FOREIGN KEY(tenant_id,legal_entity_id,credit_item_id)
        REFERENCES finance_subledger.party_open_item(tenant_id,legal_entity_id,id),
    FOREIGN KEY(tenant_id,batch_id) REFERENCES finance_subledger.application_batch(tenant_id,id),
    CHECK ((release_key IS NULL)=(released_by IS NULL)),
    CHECK (num_nonnulls(batch_id,release_key)=CASE WHEN closed_at IS NULL THEN 0 ELSE 1 END)
);
CREATE INDEX ix_reserved_credit ON finance_subledger.credit_reservation(tenant_id,legal_entity_id,credit_item_id) WHERE closed_at IS NULL;
CREATE INDEX ix_reserved_target ON finance_subledger.credit_reservation(tenant_id,legal_entity_id,contract_id,revision,sequence_no) WHERE closed_at IS NULL;
ALTER TABLE finance_subledger.credit_reservation ENABLE ROW LEVEL SECURITY;
ALTER TABLE finance_subledger.credit_reservation FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON finance_subledger.credit_reservation
 USING(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid)
 WITH CHECK(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
GRANT SELECT,INSERT,UPDATE(release_key,released_by,batch_id,closed_at) ON finance_subledger.credit_reservation TO erp_app;
