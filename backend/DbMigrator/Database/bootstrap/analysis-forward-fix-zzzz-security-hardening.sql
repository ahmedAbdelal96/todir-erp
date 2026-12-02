-- Analysis job functions are callable only by the runtime role.  PostgreSQL
-- grants EXECUTE on newly-created functions to PUBLIC by default; retaining
-- that default would let an unrelated database principal claim or renew jobs.
REVOKE ALL ON FUNCTION business_analysis.claim_next_job(text, interval) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION business_analysis.claim_next_job(text, interval) TO erp_app;

REVOKE ALL ON FUNCTION business_analysis.renew_job_lease(uuid, uuid, uuid, interval) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION business_analysis.renew_job_lease(uuid, uuid, uuid, interval) TO erp_app;

REVOKE ALL ON FUNCTION business_analysis.reject_immutable_change() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION business_analysis.reject_immutable_change() TO erp_app;

ALTER DEFAULT PRIVILEGES FOR ROLE erp_owner IN SCHEMA business_analysis
    REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
