SET search_path = business_analysis, public;
SET row_security = off;

CREATE SCHEMA IF NOT EXISTS business_analysis AUTHORIZATION erp_owner;
REVOKE ALL ON SCHEMA business_analysis FROM PUBLIC;
GRANT USAGE ON SCHEMA business_analysis TO erp_app;

CREATE TABLE business_analysis.analysis_definition (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    code text NOT NULL,
    version integer NOT NULL,
    display_name_ar text NOT NULL,
    display_name_en text NOT NULL,
    definition_json jsonb NOT NULL,
    status text NOT NULL DEFAULT 'Active',
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, code, version),
    FOREIGN KEY (tenant_id) REFERENCES platform.tenant(id),
    CHECK (code ~ '^[a-z0-9-]{3,80}$'),
    CHECK (status IN ('Active','Inactive'))
);

CREATE TABLE business_analysis.analysis_run (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    definition_id uuid NOT NULL,
    requested_by uuid NOT NULL,
    requested_by_membership uuid NOT NULL,
    idempotency_key text NOT NULL,
    request_hash char(64) NOT NULL,
    filter_snapshot jsonb NOT NULL,
    status text NOT NULL DEFAULT 'Queued',
    requested_at timestamptz NOT NULL,
    started_at timestamptz,
    completed_at timestamptz,
    cancelled_at timestamptz,
    failure_code text,
    failure_detail text,
    source_watermark text,
    result_id uuid,
    row_version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, legal_entity_id, id),
    UNIQUE (tenant_id, legal_entity_id, idempotency_key),
    FOREIGN KEY (tenant_id, definition_id) REFERENCES business_analysis.analysis_definition(tenant_id, id),
    FOREIGN KEY (tenant_id) REFERENCES platform.tenant(id),
    FOREIGN KEY (tenant_id, legal_entity_id) REFERENCES platform.legal_entity(tenant_id, id),
    CHECK (status IN ('Queued','Running','Completed','Failed','Cancelled')),
    CHECK (row_version > 0)
);

CREATE TABLE business_analysis.analysis_job (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    run_id uuid NOT NULL,
    status text NOT NULL DEFAULT 'Queued',
    lease_id uuid,
    worker_id text,
    lease_until timestamptz,
    retry_count integer NOT NULL DEFAULT 0,
    next_attempt_at timestamptz NOT NULL,
    cancel_requested boolean NOT NULL DEFAULT false,
    last_error text,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, run_id),
    FOREIGN KEY (tenant_id, legal_entity_id, run_id) REFERENCES business_analysis.analysis_run(tenant_id, legal_entity_id, id),
    CHECK (status IN ('Queued','Running','Completed','Failed','Cancelled')),
    CHECK (retry_count >= 0)
);

CREATE TABLE business_analysis.analysis_job_attempt (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    job_id uuid NOT NULL,
    lease_id uuid NOT NULL,
    worker_id text NOT NULL,
    attempt_no integer NOT NULL,
    started_at timestamptz NOT NULL,
    finished_at timestamptz,
    outcome text,
    detail text,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, job_id, attempt_no),
    FOREIGN KEY (tenant_id, job_id) REFERENCES business_analysis.analysis_job(tenant_id, id)
);

CREATE TABLE business_analysis.analysis_result (
    tenant_id uuid NOT NULL,
    legal_entity_id uuid NOT NULL,
    id uuid NOT NULL,
    run_id uuid NOT NULL,
    definition_code text NOT NULL,
    definition_version integer NOT NULL,
    result_json jsonb NOT NULL,
    source_watermark text NOT NULL,
    filter_snapshot jsonb NOT NULL,
    warnings jsonb NOT NULL DEFAULT '[]'::jsonb,
    published_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, run_id),
    FOREIGN KEY (tenant_id, legal_entity_id, run_id) REFERENCES business_analysis.analysis_run(tenant_id, legal_entity_id, id)
);

CREATE TABLE business_analysis.analysis_evidence (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    result_id uuid NOT NULL,
    evidence_type text NOT NULL,
    party_id uuid,
    source_item_id uuid,
    source_reference text NOT NULL,
    evidence_json jsonb NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, result_id) REFERENCES business_analysis.analysis_result(tenant_id, id)
);

CREATE TABLE business_analysis.analysis_recommendation (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    result_id uuid NOT NULL,
    rule_code text NOT NULL,
    status text NOT NULL DEFAULT 'Open',
    priority text NOT NULL,
    party_id uuid,
    explanation_json jsonb NOT NULL,
    evidence_ids jsonb NOT NULL DEFAULT '[]'::jsonb,
    row_version bigint NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, result_id) REFERENCES business_analysis.analysis_result(tenant_id, id),
    CHECK (status IN ('Open','Accepted','Rejected','Deferred')),
    CHECK (priority IN ('High','Medium','Low'))
);

CREATE TABLE business_analysis.analysis_recommendation_review (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    recommendation_id uuid NOT NULL,
    reviewer_id uuid NOT NULL,
    reviewer_membership uuid NOT NULL,
    decision text NOT NULL,
    note text,
    previous_version bigint NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, recommendation_id) REFERENCES business_analysis.analysis_recommendation(tenant_id, id),
    CHECK (decision IN ('Accepted','Rejected','Deferred'))
);

CREATE INDEX ix_analysis_jobs_claim ON business_analysis.analysis_job (status, next_attempt_at, lease_until, created_at);
CREATE INDEX ix_analysis_runs_history ON business_analysis.analysis_run (tenant_id, legal_entity_id, requested_at DESC, id DESC);
CREATE INDEX ix_analysis_evidence_result ON business_analysis.analysis_evidence (tenant_id, result_id, created_at, id);
CREATE INDEX ix_analysis_recommendation_result ON business_analysis.analysis_recommendation (tenant_id, result_id, status, id);

CREATE FUNCTION business_analysis.reject_immutable_change() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'analysis.immutable_result' USING ERRCODE = '55000'; END $$;
CREATE TRIGGER tr_analysis_result_immutable BEFORE UPDATE OR DELETE ON business_analysis.analysis_result FOR EACH ROW EXECUTE FUNCTION business_analysis.reject_immutable_change();
CREATE TRIGGER tr_analysis_evidence_immutable BEFORE UPDATE OR DELETE ON business_analysis.analysis_evidence FOR EACH ROW EXECUTE FUNCTION business_analysis.reject_immutable_change();
CREATE TRIGGER tr_analysis_review_immutable BEFORE UPDATE OR DELETE ON business_analysis.analysis_recommendation_review FOR EACH ROW EXECUTE FUNCTION business_analysis.reject_immutable_change();

ALTER TABLE business_analysis.analysis_definition ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_run ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_job ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_job_attempt ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_result ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_evidence ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_recommendation ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_recommendation_review ENABLE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_definition FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_run FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_job FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_job_attempt FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_result FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_evidence FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_recommendation FORCE ROW LEVEL SECURITY;
ALTER TABLE business_analysis.analysis_recommendation_review FORCE ROW LEVEL SECURITY;

DO $$ DECLARE table_name text; BEGIN
  FOREACH table_name IN ARRAY ARRAY['analysis_definition','analysis_run','analysis_job','analysis_job_attempt','analysis_result','analysis_evidence','analysis_recommendation','analysis_recommendation_review'] LOOP
    EXECUTE format('CREATE POLICY tenant_isolation ON business_analysis.%I USING (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid) WITH CHECK (tenant_id = nullif(current_setting(''app.tenant_id'', true), '''')::uuid)', table_name);
  END LOOP;
END $$;

GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA business_analysis TO erp_app;
GRANT USAGE ON SCHEMA business_analysis TO erp_dispatcher;
GRANT SELECT, INSERT, UPDATE ON business_analysis.analysis_job, business_analysis.analysis_job_attempt, business_analysis.analysis_run TO erp_dispatcher;
GRANT EXECUTE ON FUNCTION business_analysis.reject_immutable_change() TO erp_app;

CREATE OR REPLACE FUNCTION business_analysis.claim_next_job(p_worker_id text, p_lease interval)
RETURNS TABLE(tenant_id uuid, legal_entity_id uuid, job_id uuid, run_id uuid, lease_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = business_analysis, pg_catalog AS $$
DECLARE claimed record; token uuid := gen_random_uuid(); now_utc timestamptz := clock_timestamp();
BEGIN
  SELECT j.* INTO claimed FROM business_analysis.analysis_job j
  WHERE (j.status = 'Queued' AND j.next_attempt_at <= now_utc)
     OR (j.status = 'Running' AND j.lease_until < now_utc)
  ORDER BY j.next_attempt_at, j.created_at, j.id FOR UPDATE SKIP LOCKED LIMIT 1;
  IF NOT FOUND THEN RETURN; END IF;
  UPDATE business_analysis.analysis_job j SET status='Running', lease_id=token, worker_id=p_worker_id, lease_until=now_utc+p_lease, updated_at=now_utc, retry_count=CASE WHEN claimed.status='Running' THEN j.retry_count+1 ELSE j.retry_count END WHERE j.tenant_id=claimed.tenant_id AND j.id=claimed.id;
  UPDATE business_analysis.analysis_run r SET status='Running', started_at=coalesce(r.started_at, now_utc), row_version=r.row_version+1 WHERE r.tenant_id=claimed.tenant_id AND r.id=claimed.run_id AND r.status='Queued';
  INSERT INTO business_analysis.analysis_job_attempt(tenant_id,id,job_id,lease_id,worker_id,attempt_no,started_at) VALUES(claimed.tenant_id,gen_random_uuid(),claimed.id,token,p_worker_id,claimed.retry_count+1,now_utc);
  RETURN QUERY SELECT claimed.tenant_id, claimed.legal_entity_id, claimed.id, claimed.run_id, token;
END $$;
GRANT EXECUTE ON FUNCTION business_analysis.claim_next_job(text, interval) TO erp_app;

RESET row_security;
RESET search_path;
