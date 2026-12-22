# Infrastructure Security — Local Hardening Acceptance

Status: local hardening scope accepted only after the final local gates below. This is not production security certification.

## Findings closed

| Finding | Severity | Correction | Local evidence |
|---|---:|---|---|
| Development PostgreSQL, RabbitMQ, and MinIO ports were published on all host interfaces | High | Compose bindings are loopback-only; staging publishes only the explicitly bound web boundary, loopback by default | `docker compose config --format json` reports `host_ip=127.0.0.1` for the internal services |
| Development service passwords were embedded in committed Compose configuration | High | Compose requires process-environment secrets; the launcher fails closed when any local administrator secret is missing or shorter than 16 characters | Compose interpolation with disposable test values passed; missing-secret validation rejected startup; repository search found no development password literals |
| Staging reused the PostgreSQL administrator password for `erp_app` | Critical | Separate `database_admin_password` and `database_runtime_password`; API/Workers receive only `erp_app` | OpenTofu variable validation rejects equal credentials; PostgreSQL role/RLS acceptance remains passing |
| Staging reused RabbitMQ and MinIO credentials | High | Separate RabbitMQ, MinIO root, and MinIO private-files credentials; MinIO app policy is bucket-scoped | Disposable MinIO policy and wrong-credential test passed; RabbitMQ wrong-credential test passed |
| API trusted every container on the staging Docker subnet as a proxy | Critical | The staging web container receives a reserved static private IP and the API trusts only `TODIR_TRUSTED_PROXY_ADDRESSES`; legacy CIDR mode is mutually exclusive and remains fail-closed on malformed input | Invalid address and conflicting-setting startup tests rejected; Terraform contract assigns the reserved proxy address |
| MinIO bootstrap masked policy/user initialization errors | Critical | Bootstrap now fails on unexpected policy or user errors, verifies existing state through the root identity, attaches the policy, and authenticates with the application identity before exiting successfully | Disposable MinIO bootstrap passed; out-of-scope bucket access and wrong application credentials were rejected |
| OpenTofu `sensitive` flags could be mistaken for encrypted state | High | State contract now explicitly requires encrypted remote state, locking, access control, and audit for shared/staging use | Runbook documents state exposure and disposable-local-state rules |
| Staging could accept mutable image tags | High | Application image inputs require the release commit SHA tag plus a trailing sha256 digest; PostgreSQL and RabbitMQ base images are digest-pinned | OpenTofu variable contract and checked-in image references; provider validation remains deployment-toolchain dependent |

## Security evidence

- PostgreSQL wrong credential from a network client: rejected.
- Runtime role: `erp_app` is non-superuser, `NOBYPASSRLS`, and cannot assume `erp_owner`.
- RabbitMQ wrong credential: rejected by the real local broker.
- Disposable MinIO: wrong credential rejected; anonymous access disabled; bucket-scoped policy created for the non-root identity.
- Development Compose credentials: PostgreSQL administrator, RabbitMQ, and MinIO passwords are supplied by `TODIR_DEV_*` environment variables only; the launcher does not print or persist them.
- Production API startup without encrypted Data Protection key configuration: failed closed.
- Invalid trusted-proxy CIDR: API startup failed closed with `TODIR_TRUSTED_PROXY_NETWORKS must contain valid CIDR networks.`
- Invalid trusted-proxy address and simultaneous address/CIDR configuration: API startup failed closed with the expected reason.
- MinIO bootstrap: existing-policy/user checks are explicit; private-files access succeeded, out-of-scope bucket access and wrong credentials failed.
- Prometheus/metrics access controls and PostgreSQL/RLS/security suites remain governed by their existing acceptance gates.

## Final local gates

- Backend Release build: `0 warnings, 0 errors`.
- Architecture suite: `23/23 passed`.
- PostgreSQL security suite: `7/7 passed` against the isolated local acceptance database.
- Development seed/migration regression: `5/5 passed` against disposable databases.
- Real RabbitMQ integration: `2/2 passed`.
- Development Compose validation, Terraform formatting, PowerShell parsing, and `git diff --check`: passed.

## Deployment dependencies and limitations

- OpenTofu CLI and provider validation must run in the deployment toolchain; the local host did not have OpenTofu, and the Docker Terraform validation image could not download the Docker provider because the local certificate chain rejected the registry download. Terraform formatting passed locally.
- `trivy`, `gitleaks`, `syft`, and `grype` were not installed locally; no unavailable scanner is represented as a pass.
- Production secret-manager integration, encrypted remote OpenTofu state, certificate issuance/rotation, managed Redis TLS/ACL, provider-specific object storage endpoint, and ingress policy remain deployment-owned prerequisites.
- Development credentials are intentionally non-production and are ignored by Git. They must never be copied into staging or production.

## REL-2-A staging execution checkpoint

## REL-2-B source-security checkpoint — acceptance pending

Platform protected-value lookup now requires tenant and legal-entity IDs and uses both in its configuration lookup key. Compliance propagates the authenticated/request owner scope through configuration validation, provider-secret resolution, and certificate signing. Resolver behavior was verified (2 passed); focused Compliance contract tests passed (11 passed). This closes the identified cross-scope reference-binding defect only.

The source review noted that protected plaintext values remain within server-side Platform/Compliance boundaries; Compliance persistence and API contracts retain opaque references, and resolver failures are converted to safe compliance error codes. Release-wide error/log disclosure and technical privacy review remain pending. pnpm audit returned zero findings and `pnpm install --frozen-lockfile --offline` passed. The Integration project built with 0 warnings/errors. The complete .NET solution audit did not return a result; `--no-restore` also stalled without output. Frontend typecheck failed twice with Windows `VirtualAlloc` errno 1455, including a retry starting at about 1.93 GiB commit headroom. Post-failure measurements: 2.13 GiB free physical, 19.84/21.73 GiB committed, 1.89 GiB headroom, C: 5.11 GiB and D: 5.69 GiB free. Use 4 GiB commit headroom as the minimum planning floor before retry; no typecheck result is claimed. Exact follow-up commands and resource evidence are recorded in section 21 of the commercial release master plan. Gitleaks/history scan, SAST, container scan, SBOM, and staging acceptance remain deferred. This checkpoint is not REL-2-B completion.

**Product Owner execution policy:** local engineering proceeds without purchasing or provisioning staging/production infrastructure. The latest REL-2-A disposition is `REL-2-A LOCAL ENGINEERING VERIFIED — DEPLOYMENT ACCEPTANCE PENDING`. Toolchain, remote state, capacity, topology, Files/scanner, HTTPS/session, and migration/repeatability acceptance remain separate pending rows in section 21 of the commercial release master plan. This is not deployment evidence.

At baseline `a11ba3e5c5a7264ee4775ace8326872c5eb6d9bc`, the Development PostgreSQL and RabbitMQ containers remained the only running TODIR services. The isolated OpenTofu topology was reviewed but not applied. This mission corrected staging configuration gaps by wiring mandatory OAuth signing/encryption certificates, restricting the stack environment to Staging, requiring a 32-byte hex entitlement HMAC key and explicit Development failure-injection opt-in, adding persistent MinIO data volume, and explicitly disabling optional Redis in API/Worker. A Core regression guard now rejects absent/weak/non-hex entitlement keys outside Development.

Post-change evidence from the preceding checkpoint: Terraform 1.8.5 `fmt -check -diff` and synthetic `docker compose config --quiet` passed; the focused Core filter passed 14/14 after the final HMAC change, including verification of a signature against the decoded 32-byte staging key. No OpenTofu provider validation or staging resources were run at that checkpoint.

Targeted REL-2-A follow-up adds the Platform Files staging boundary to the existing owner: `TODIR_FILES_*` configuration, bucket-scoped credentials, a private ClamAV service with health probe, named MinIO and ClamAV data volumes, and a shared `https://files.localhost:18443` signed authority. The Web reverse proxy is loopback-published, Docker-aliased for the API, preserves the full signed `Host`, restricts bucket CORS to the Web origin, and does not log signed object URLs. A stable staging project name keeps the same resource identity when commit-pinned app images advance. The API receives the mounted staging CA for that endpoint. The existing Platform quarantine and unavailable-scanner fail-closed contract remains authoritative. MinIO CORS XML parsed with the exact configured origin; no staging upload/scanner/browser flow was executed.

The current host has 13.73 GiB visible RAM with 1.02 GiB free; Docker Desktop has a 3.83 GiB memory ceiling. Docker reports 2 images (1.074 GB), 77 volumes (11.97 GB total; 4.286 GB reclaimable), and no build cache. The Docker data VHDX is 17.91 GB allocated on C:. `docker system df` does not expose free bytes in the managed filesystem. PostgreSQL/RabbitMQ pinned digests in the module differ from cached images. Several named volumes belong to other projects, and one unlinked volume is 7.679 GB; no volume was deleted. Windows C:/D: have 4.32/5.95 GB free. ClamAV recommends 3 GiB RAM and 5 GiB disk by itself, so this host cannot safely run the full stack now. Use a staging host or expand Docker allocation to a planning floor of 8 GiB RAM and at least 15 GiB free managed disk; the latter is a conservative estimate pending actual image builds.

OpenTofu installation was attempted from Winget package `OpenTofu.Tofu` 1.13.12 (publisher The Linux Foundation; official GitHub release URL and package SHA reported by Winget). The download failed with `0x80072f0d`. A reject-only TLS chain inspection showed `github.com` presented a Fortinet-issued certificate with `PartialChain`; `registry.opentofu.org` had a valid chain. The actual Fortinet root is not trusted on this host. No TLS verification was disabled and no binary/provider was accepted. The module now declares a partial S3 backend with `encrypt = true` and `use_lockfile = true`; the exact target, access policy, versioning, audit, and retention remain owner approvals. No OpenTofu validate/lockfile, HCL formatting, staging container, database migration, network, HTTPS, or file/scanner acceptance is claimed after these topology changes. See commercial release master plan section 21 for the complete register and next actions.
