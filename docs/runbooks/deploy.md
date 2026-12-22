# Deploy

Deployment is promotion of one immutable release, not a rebuild on the target host. Run from a clean checkout of `dev` at the selected full commit SHA; do not use the shared development containers as a staging target.

```powershell
$release = (git rev-parse HEAD).Trim()
docker build --tag "kernel-api:$release" --file ops/containers/api.Dockerfile .
docker build --tag "kernel-worker:$release" --file ops/containers/worker.Dockerfile .
docker build --tag "kernel-migrator:$release" --file ops/containers/database-migrator.Dockerfile .
docker build --tag "kernel-web:$release" --file ops/containers/web.Dockerfile .
docker image inspect "kernel-api:$release" "kernel-worker:$release" "kernel-migrator:$release" "kernel-web:$release" --format '{{.Id}} {{.RepoTags}}'
```

1. Run the Release build, architecture/security/integration gates, secret scan, and image vulnerability scan. A missing scanner is a failed prerequisite, not a pass.
2. Push each image to the approved registry and record the returned `RepoDigests`. Pass `repo:commit-sha@sha256:digest` references to OpenTofu; tag-only or `latest` references are rejected.
3. Run `tofu init`, `tofu validate`, and `tofu plan` using the approved encrypted remote state backend. Keep the plan and state out of Git and evidence attachments. Review the plan for the unique staging project, reserved reverse-proxy IP, private service network, digest-pinned images, and credential separation before applying it.
4. Apply the plan. The dedicated Migrator is the only component allowed to change the database schema; API and Worker must receive only runtime credentials.
5. Verify `/health`, `/health/ready`, the web shell, database connectivity, worker readiness, authenticated authorization boundaries, TLS/security headers, MinIO private-bucket bootstrap, RabbitMQ recovery, Outbox/Inbox idempotency, and the API contract before promotion.
6. Record commit, image digests, migration result, smoke results, failure details, and operator decision in sanitized release evidence. Never record passwords, keys, tokens, private certificates, or raw plan/state files.

## Release source manifest

Before producing release images, select the release SemVer explicitly and start from a clean checkout. Generate a source-preparation manifest into ignored local evidence:

```powershell
$sha = (git rev-parse HEAD).Trim()
node scripts/verification/release-manifest.mjs prepare --version <approved-semver> --output "artifacts/release-manifests/$sha.json"
```

The manifest records the exact commit, dependency input hashes, sorted canonical migration paths and SHA-256 checksums, immutable infrastructure service image references, required environment prerequisites, and explicit `not-built` state for API/Web/Worker/Migrator. It is not a Release Candidate. After building and pushing each app image, use the registry-returned reference with the same commit tag. `record` inspects that reference through Docker Buildx before adding it to the manifest:

```powershell
node scripts/verification/release-manifest.mjs record "artifacts/release-manifests/$sha.json" api "registry.example/todir/kernel-api:$sha@sha256:<registry-returned-digest>"
node scripts/verification/release-manifest.mjs record "artifacts/release-manifests/$sha.json" web "registry.example/todir/kernel-web:$sha@sha256:<registry-returned-digest>"
node scripts/verification/release-manifest.mjs record "artifacts/release-manifests/$sha.json" worker "registry.example/todir/kernel-worker:$sha@sha256:<registry-returned-digest>"
node scripts/verification/release-manifest.mjs record "artifacts/release-manifests/$sha.json" migrator "registry.example/todir/kernel-migrator:$sha@sha256:<registry-returned-digest>"
node scripts/verification/release-manifest.mjs verify "artifacts/release-manifests/$sha.json"
```

Replace registry and digest placeholders only with references actually returned by the approved registry. Verification fails until all four artifact entries are marked built with `repo:commit-sha@sha256:digest` identities and all source/migration/dependency hashes still match. Never hand-assign a digest or use a mutable tag. Keep the manifest with sanitized release evidence; it contains no environment values or secrets.

## Migration and rollback compatibility

DbMigrator is the only schema writer. It orders modules by declared hard dependencies, orders scripts deterministically within each module, serializes concurrent migrators with a database advisory lock, checks applied-script SHA-256 identity, and writes migration history transactionally. An applied script mismatch is a hard failure that requires a new forward-fix migration. The only historical normalization exceptions are exact old/new checksum pairs in `MigrationChecksumTransitions`; do not edit those pairs or historical SQL to accommodate a release.

Before an application rollback, compare the target release's recorded migration inventory with the current database history and obtain an explicit compatibility decision. If compatibility is unproven or incompatible, block application rollback and deploy a compatible forward-fix release. Database rollback is never an application rollback step. Backup/PITR recovery is a separate disaster-recovery operation with an independently approved target and recovery evidence.
