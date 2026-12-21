# Files

File bytes live behind an S3-compatible private object-store adapter; the platform owns metadata and lifecycle. Object keys are generated from trusted IDs, never filenames. Uploads are quarantined until signature, MIME, size, and malware checks pass. Signed URLs are issued only after tenant and owner authorization.

## Private downloads

The Core capability issues a short-lived `GET` URL only for a `Ready` file record whose tenant, owner module, owner entity type, and owner entity ID all match the caller's request. The stored object key must also match the trusted owner-key prefix. The bucket remains private; the API never proxies file bytes. Callers must authorize the business user and any sensitivity-specific permission before asking this capability to sign a URL. Signed URLs are credentials: do not place them in audit payloads, application logs, analytics, or persistent UI state.

Configure the adapter with `TODIR_FILES_BUCKET`. `TODIR_FILES_PUBLIC_ENDPOINT` is the endpoint reachable by the user's browser (for local MinIO, for example, `http://localhost:19000`); the service and the browser must resolve the same endpoint. Optional `TODIR_FILES_ACCESS_KEY` and `TODIR_FILES_SECRET_KEY` must be configured together. Without them, the AWS SDK default credential chain is used. `TODIR_FILES_REGION` defaults to `us-east-1`. `TODIR_FILES_SCANNER_HOST` and `TODIR_FILES_SCANNER_PORT` configure the ClamAV daemon (local compose defaults to `127.0.0.1:3310`); uploads fail closed while it is unavailable. The capability clamps URL validity to 30 seconds through 15 minutes; sensitive HR document access currently requests five minutes. Local and production buckets must disable anonymous/public access.

The staging topology uses the same TLS authority for API-generated signatures and browser requests: `https://files.localhost:18443`. The host resolves `*.localhost` to loopback, while the private Docker network resolves the `files.localhost` alias to the Web reverse proxy. That proxy must preserve the incoming `Host` including the port when forwarding to MinIO. The staging certificate must cover `files.localhost` and the Web origin host, and its CA must be trusted by both the browser and API. Configure bucket CORS only for the exact Web origin and the signed methods the adapter needs; never make the bucket public or return a different internal URL to the browser.

Platform Files uploads use a five-minute signed POST policy for an unguessable incoming object key. The policy binds the key, private ACL, MIME type, and exact declared byte length; the maximum is 25 MiB. Completion validates the bytes, extension/MIME agreement, file signature, and malware scan before copying the exact scanned bytes to the immutable final key and marking metadata Ready. Only Ready objects can be referenced by business modules. Successful and rejected uploads remove incoming objects. Operators must configure an `incoming/` lifecycle rule to expire abandoned uploads after one day; the adapter does not overwrite bucket lifecycle policy.

If storage is not configured or unavailable, metadata stays intact and download requests fail with a stable service error. They must never fall back to an untrusted or public object URL.

## Recovery boundary

Private file metadata and database backup are separate recovery units. A database restore does not claim that object bytes were restored. Production operations must use the object-storage provider's encrypted versioning/replication or snapshot mechanism, retain the matching key reference, and verify object checksums before marking a recovered document Ready. During a storage outage, keep metadata and authorization intact, fail downloads closed, and do not expose a public bucket or unsigned URL as a fallback.

## Abandoned-upload lifecycle rule

Before changing a bucket, inspect its current rules and confirm that no existing broad or overlapping `incoming/` rule has different retention requirements:

```powershell
mc ilm rule ls <alias>/<bucket>
```

If no matching rule exists, add the narrow one-day rule. This adds a rule without replacing the bucket's other lifecycle rules:

```powershell
mc ilm rule add --prefix "incoming/" --expire-days 1 <alias>/<bucket>
```

For a versioned bucket, also expire noncurrent versions under the same prefix:

```powershell
mc ilm rule add --prefix "incoming/" --expire-days 1 --noncurrent-expire-days 1 <alias>/<bucket>
```

Run `mc ilm rule ls <alias>/<bucket>` again and verify the prefix and expiration period. Do not import or replace the complete bucket lifecycle configuration to add this rule; doing so can remove unrelated retention rules. See the [MinIO `mc ilm rule add` reference](https://docs.min.io/aistor/reference/cli/mc-ilm-rule/mc-ilm-rule-add/) for command syntax and prefix behavior.
