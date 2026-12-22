import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import path from "node:path";
import {
  buildSourceManifest,
  parsePinnedServiceImages,
  validateReleaseVersion,
  verifyGitIdentity,
  verifySourceManifest
} from "./release-manifest.mjs";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const commitSha = "0123456789abcdef0123456789abcdef01234567";

describe("release manifest source and artifact identity", () => {
  it("requires an explicit semantic release version", () => {
    assert.equal(validateReleaseVersion("2.4.0-rc.1"), "2.4.0-rc.1");
    assert.throws(() => validateReleaseVersion("latest"), /explicitly selected semantic version/);
    assert.throws(() => validateReleaseVersion(""), /explicitly selected semantic version/);
  });

  it("rejects a moved commit or dirty worktree", () => {
    const manifest = { gitCommit: commitSha };
    assert.deepEqual(verifyGitIdentity(manifest, commitSha, false), []);
    assert.ok(verifyGitIdentity(manifest, "f".repeat(40), false).length > 0);
    assert.ok(verifyGitIdentity(manifest, commitSha, true).length > 0);
  });

  it("rejects service image tags without immutable digests", () => {
    assert.throws(() => parsePinnedServiceImages('image = "postgres:18"'), /not immutable digest references/);
    assert.deepEqual(parsePinnedServiceImages('image = "postgres:18@sha256:' + "a".repeat(64) + '"'),
      ["postgres:18@sha256:" + "a".repeat(64)]);
  });

  it("records source, dependency and migration evidence without inventing built artifacts", () => {
    const manifest = buildSourceManifest({ root, releaseVersion: "2.4.0-rc.1", commitSha, dirty: false });
    assert.equal(manifest.gitCommit, commitSha);
    assert.equal(manifest.releaseCandidate, false);
    assert.ok(manifest.migrationInventory.count > 0);
    assert.ok(manifest.dependencyInputs["pnpm-lock.yaml"]);
    assert.ok(manifest.dependencyInputs["backend/Tests/Integration/IntegrationTests.csproj"]);
    assert.ok(manifest.requiredServiceImages.every(image => /@sha256:[a-f0-9]{64}$/.test(image)));
    assert.ok(manifest.applicationArtifacts.every(artifact => artifact.status === "not-built" && artifact.registryDigest === null));

    const result = verifySourceManifest(root, manifest);
    assert.equal(result.valid, false);
    assert.equal(result.errors.length, 5);
    assert.equal(result.errors.filter(error => error.includes("Artifact identity is missing")).length, 4);
    assert.ok(result.errors.includes("Manifest is not marked as a release candidate."));
  });

  it("accepts only complete immutable app digests tied to the manifest commit", () => {
    const manifest = buildSourceManifest({ root, releaseVersion: "2.4.0-rc.1", commitSha, dirty: false });
    for (const artifact of manifest.applicationArtifacts) {
      artifact.tag = `registry.example/todir/${artifact.name}:${commitSha}`;
      artifact.registryDigest = `${artifact.tag}@sha256:${"b".repeat(64)}`;
      artifact.status = "built";
    }
    manifest.releaseCandidate = true;
    assert.deepEqual(verifySourceManifest(root, manifest), { valid: true, errors: [] });

    manifest.applicationArtifacts[0].tag = `registry.example/todir/api:latest`;
    assert.ok(verifySourceManifest(root, manifest).errors.some(error => error.includes("Artifact identity")));
  });

  it("refuses dirty source as a release identity", () => {
    assert.throws(() => buildSourceManifest({ root, releaseVersion: "2.4.0", commitSha, dirty: true }), /clean Git worktree/);
  });
});
