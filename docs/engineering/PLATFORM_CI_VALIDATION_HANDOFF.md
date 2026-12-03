# Platform / CI Validation Handoff

## Scope

This handoff separates repository-wide validation failures from the accepted Module 29 Support release evidence. It is not a Module 29 blocker and does not change product behavior.

## Observed failure

Repository validation run `#763` reported 199 integration-test failures, including PostgreSQL authentication failures, Service database configuration failures, default API rate-limit acceptance failures, and Support-related integration failures. Those results must not be generalized to the independent Module 29 acceptance.

## Module 29 boundary

The current independent Linux run [#27](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47220776401) tested immutable product SHA `9db7ff125f75e26d74132e25a1d3b65e62eb0f3b` with disposable PostgreSQL, RabbitMQ, MinIO, and ClamAV services and passed the complete Support real-stack suite `8/8`. Historical run #23 remains preserved as prior evidence. Focused Support evidence also includes cross-owner recovery `5/5`, refund concurrency and mutation invariants, portal attachment security, authorization boundaries, and the default production rate-limit regression. The acceptance-only elevated API permit is scoped to the disposable workflow and does not alter production defaults.

## Required Platform / CI intervention

1. Provision the integration-test PostgreSQL roles, passwords, databases, and Service database connection settings expected by the repository validation workflow.
2. Isolate default-rate-limit tests from acceptance-only environment overrides and verify their expected production policy explicitly.
3. Re-run the affected Support-specific integration tests on the corrected disposable infrastructure, then rerun the complete repository validation workflow.
4. Preserve authentication, authorization, tenant isolation, rate limiting, and analyzer/test enforcement; do not suppress failures or broaden test credentials.

## Status

`OPEN — Platform/CI maintenance follow-up; not a Module 29 Support release blocker.`

Historical evidence remains historical. Current `origin/dev` is `1bef37afeb353d1f6d373a5127d82ccb9f87afa9`; subsequent Analysis changes remain unrelated to this handoff.
