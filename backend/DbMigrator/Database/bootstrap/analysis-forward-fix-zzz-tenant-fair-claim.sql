-- Keep a noisy tenant from consuming every worker slot while preserving
-- throughput when only one tenant has runnable work. This is a technical
-- scheduler guardrail, not a commercial tenant quota.
CREATE INDEX IF NOT EXISTS ix_analysis_jobs_running_tenant_lease
    ON business_analysis.analysis_job (tenant_id, lease_until)
    WHERE status = 'Running';

DROP FUNCTION IF EXISTS business_analysis.claim_next_job(text, interval);

CREATE OR REPLACE FUNCTION business_analysis.claim_next_job(p_worker_id text, p_lease interval)
RETURNS TABLE(tenant_id uuid, legal_entity_id uuid, job_id uuid, run_id uuid, lease_id uuid)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = business_analysis, pg_catalog AS $$
DECLARE
    claimed record;
    token uuid := gen_random_uuid();
    now_utc timestamptz := clock_timestamp();
BEGIN
    -- Serialize only the short claim/admission decision. Job execution remains
    -- concurrent; this closes the multi-replica race where two claimers could
    -- observe the same tenant as idle before either lease was committed.
    PERFORM pg_advisory_xact_lock(hashtextextended('todir.analysis.claim', 0));

    WITH exhausted AS (
        UPDATE business_analysis.analysis_job j
        SET status = 'Failed', last_error = 'analysis.max_attempts_exceeded', lease_id = NULL, lease_until = NULL, updated_at = now_utc
        WHERE j.status = 'Running' AND j.lease_until < now_utc AND j.retry_count >= j.max_attempts
        RETURNING j.tenant_id, j.run_id
    )
    UPDATE business_analysis.analysis_run r
    SET status = 'Failed', failure_code = 'analysis.max_attempts_exceeded', failure_detail = 'The analysis job exceeded its retry budget.', completed_at = now_utc, row_version = r.row_version + 1
    FROM exhausted e
    WHERE r.tenant_id = e.tenant_id AND r.id = e.run_id AND r.status IN ('Queued', 'Running');

    UPDATE business_analysis.analysis_job j
    SET status = 'Cancelled', lease_id = NULL, lease_until = NULL, updated_at = now_utc
    WHERE j.cancel_requested AND j.status IN ('Queued', 'Running') AND (j.status = 'Queued' OR j.lease_until < now_utc);

    UPDATE business_analysis.analysis_run r
    SET status = 'Cancelled', cancelled_at = now_utc, completed_at = now_utc, row_version = r.row_version + 1
    WHERE r.status IN ('Queued', 'Running') AND EXISTS (
        SELECT 1 FROM business_analysis.analysis_job j
        WHERE j.tenant_id = r.tenant_id AND j.run_id = r.id AND j.status = 'Cancelled'
    );

    -- Prefer the oldest runnable job among tenants with the fewest currently
    -- leased jobs. Expired leases do not count, so crash recovery is never
    -- blocked by a stale worker claim.
    SELECT j.* INTO claimed
    FROM business_analysis.analysis_job j
    WHERE ((j.status = 'Queued' AND j.next_attempt_at <= now_utc) OR (j.status = 'Running' AND j.lease_until < now_utc))
      AND j.retry_count < j.max_attempts AND NOT j.cancel_requested
    ORDER BY (
        SELECT count(*)
        FROM business_analysis.analysis_job active
        WHERE active.tenant_id = j.tenant_id
          AND active.status = 'Running'
          AND active.lease_until >= now_utc
    ), j.next_attempt_at, j.created_at, j.id
    FOR UPDATE SKIP LOCKED
    LIMIT 1;
    IF NOT FOUND THEN RETURN; END IF;

    UPDATE business_analysis.analysis_job_attempt a
    SET finished_at = now_utc, outcome = 'LeaseExpired', detail = 'The previous worker lease expired before publication.'
    WHERE a.tenant_id = claimed.tenant_id AND a.job_id = claimed.id AND a.finished_at IS NULL;

    UPDATE business_analysis.analysis_job j
    SET status = 'Running', lease_id = token, worker_id = p_worker_id, lease_until = now_utc + p_lease, updated_at = now_utc,
        retry_count = CASE WHEN claimed.status = 'Running' THEN j.retry_count + 1 ELSE j.retry_count END
    WHERE j.tenant_id = claimed.tenant_id AND j.id = claimed.id;

    UPDATE business_analysis.analysis_run r
    SET status = 'Running', started_at = coalesce(r.started_at, now_utc), row_version = r.row_version + 1
    WHERE r.tenant_id = claimed.tenant_id AND r.id = claimed.run_id AND r.status = 'Queued';

    INSERT INTO business_analysis.analysis_job_attempt(tenant_id, id, job_id, lease_id, worker_id, attempt_no, started_at)
    VALUES (claimed.tenant_id, gen_random_uuid(), claimed.id, token, p_worker_id,
            CASE WHEN claimed.status = 'Running' THEN claimed.retry_count + 2 ELSE claimed.retry_count + 1 END, now_utc);
    RETURN QUERY SELECT claimed.tenant_id, claimed.legal_entity_id, claimed.id, claimed.run_id, token;
END $$;

GRANT EXECUTE ON FUNCTION business_analysis.claim_next_job(text, interval) TO erp_app;
