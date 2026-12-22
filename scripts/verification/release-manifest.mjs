import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { execFileSync } from "node:child_process";
import { pathToFileURL } from "node:url";

const appArtifacts = ["api", "web", "worker", "migrator"];
const fixedDependencyInputs = [
  "package.json",
  "pnpm-lock.yaml",
  "frontend/package.json",
  "backend/Directory.Packages.props",
  "backend/Directory.Build.props",
  "backend/Backend.sln"
];

export function sha256(bytes) {
  return crypto.createHash("sha256").update(bytes).digest("hex");
}

export function collectMigrationInventory(root) {
  const directory = path.join(root, "backend", "DbMigrator", "Database");
  const files = collectFiles(directory, ".sql").sort((left, right) => left.localeCompare(right, "en"));
  return files.map(file => ({
    path: path.relative(root, file).replaceAll(path.sep, "/"),
    sha256: sha256(fs.readFileSync(file))
  }));
}

export function parsePinnedServiceImages(terraformText) {
  const images = [...terraformText.matchAll(/\bimage\s*=\s*"([^"]+)"/g)]
    .map(match => match[1])
    .filter(image => !image.startsWith("var."));
  const unique = [...new Set(images)].sort();
  const invalid = unique.filter(image => !/@sha256:[a-f0-9]{64}$/.test(image));
  if (invalid.length) throw new Error(`Service images are not immutable digest references: ${invalid.join(", ")}`);
  return unique;
}

export function validateReleaseVersion(value) {
  if (!/^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/.test(value ?? "")) {
    throw new Error("Release version must be an explicitly selected semantic version.");
  }
  return value;
}

export function verifyGitIdentity(manifest, currentCommit, dirty) {
  const errors = [];
  if (manifest.gitCommit !== currentCommit) errors.push("Manifest commit does not match the checked-out Git commit.");
  if (dirty) errors.push("Release verification requires a clean Git worktree.");
  return errors;
}

export function buildSourceManifest({ root, releaseVersion, commitSha, dirty = false }) {
  validateReleaseVersion(releaseVersion);
  if (!/^[a-f0-9]{40}$/.test(commitSha ?? "")) throw new Error("A full 40-character Git commit SHA is required.");
  if (dirty) throw new Error("Release source must be a clean Git worktree.");

  const dependencyInputs = collectDependencyInputPaths(root);
  const dependencyHashes = Object.fromEntries(dependencyInputs.map(relative => {
    const file = path.join(root, relative);
    if (!fs.existsSync(file)) throw new Error(`Required dependency input is missing: ${relative}`);
    return [relative, sha256(fs.readFileSync(file))];
  }));
  const terraform = fs.readFileSync(path.join(root, "ops", "terraform", "main.tf"), "utf8");
  const serviceImages = parsePinnedServiceImages(terraform);
  const migrationInventory = collectMigrationInventory(root);
  if (!migrationInventory.length) throw new Error("Canonical migration inventory is empty.");

  return {
    manifestVersion: 1,
    releaseVersion,
    gitCommit: commitSha,
    sourceState: "clean",
    preparedAtUtc: new Date().toISOString(),
    dependencyInputs: dependencyHashes,
    migrationInventory: {
      root: "backend/DbMigrator/Database",
      count: migrationInventory.length,
      sha256: sha256(Buffer.from(JSON.stringify(migrationInventory))),
      files: migrationInventory
    },
    applicationArtifacts: appArtifacts.map(name => ({
      name,
      tag: null,
      registryDigest: null,
      status: "not-built"
    })),
    requiredServiceImages: serviceImages,
    environmentPrerequisites: [
      "approved-trusted-opentofu-and-provider-chain",
      "approved-encrypted-remote-state-and-lock-policy",
      "approved-registry-and-push-identity",
      "non-development-certificates-and-secret-provider",
      "isolated-staging-capacity-and-target-approval"
    ],
    securityEvidence: {
      localDependencyAudit: "recorded-in-commercial-release-master-plan",
      sourceHistoryScan: "pending-tool-availability",
      sast: "pending-tool-availability",
      imageScan: "pending-image-build-and-scanner",
      sbom: "pending-image-build-and-tool"
    },
    releaseCandidate: false
  };
}

export function verifySourceManifest(root, manifest, { requireArtifacts = true } = {}) {
  const errors = [];
  if (manifest.manifestVersion !== 1) errors.push("Unsupported manifest version.");
  try { validateReleaseVersion(manifest.releaseVersion); } catch (error) { errors.push(error.message); }
  if (!/^[a-f0-9]{40}$/.test(manifest.gitCommit ?? "")) errors.push("Manifest commit must be a full Git SHA.");

  const currentDependencyInputs = collectDependencyInputPaths(root);
  if (JSON.stringify(Object.keys(manifest.dependencyInputs ?? {}).sort()) !== JSON.stringify(currentDependencyInputs.slice().sort())) {
    errors.push("Dependency input inventory changed after manifest preparation.");
  }
  for (const relative of currentDependencyInputs) {
    const expected = manifest.dependencyInputs?.[relative];
    const file = path.join(root, relative);
    if (!expected || !fs.existsSync(file) || sha256(fs.readFileSync(file)) !== expected) {
      errors.push(`Dependency input is missing or changed: ${relative}`);
    }
  }

  const currentMigrations = collectMigrationInventory(root);
  const recordedMigrations = manifest.migrationInventory?.files;
  if (!Array.isArray(recordedMigrations) || JSON.stringify(recordedMigrations) !== JSON.stringify(currentMigrations) ||
      manifest.migrationInventory?.count !== currentMigrations.length ||
      manifest.migrationInventory?.sha256 !== sha256(Buffer.from(JSON.stringify(currentMigrations)))) {
    errors.push("Canonical migration inventory or checksum changed after manifest preparation.");
  }
  try {
    const serviceImages = parsePinnedServiceImages(fs.readFileSync(path.join(root, "ops", "terraform", "main.tf"), "utf8"));
    if (JSON.stringify(manifest.requiredServiceImages) !== JSON.stringify(serviceImages)) errors.push("Pinned service-image inventory changed.");
  } catch (error) { errors.push(error.message); }

  const artifacts = manifest.applicationArtifacts;
  if (!Array.isArray(artifacts) || JSON.stringify(artifacts.map(item => item.name).sort()) !== JSON.stringify([...appArtifacts].sort())) {
    errors.push("Manifest must list API, Web, Worker, and Migrator artifacts exactly once.");
  } else if (requireArtifacts) {
    if (manifest.releaseCandidate !== true) errors.push("Manifest is not marked as a release candidate.");
    for (const artifact of artifacts) {
      if (!hasExactArtifactIdentity(artifact, manifest.gitCommit)) {
        errors.push(`Artifact identity is missing, mutable, or not tied to the exact commit: ${artifact.name}`);
      }
    }
  }
  if (errors.length) return { valid: false, errors };
  return { valid: true, errors: [] };
}

function collectDependencyInputPaths(root) {
  const projectFiles = collectFiles(path.join(root, "backend"), ".csproj")
    .map(file => path.relative(root, file).replaceAll(path.sep, "/"));
  return [...new Set([...fixedDependencyInputs, ...projectFiles])].sort();
}

function hasExactArtifactIdentity(artifact, commitSha) {
  return artifact.status === "built" && typeof artifact.tag === "string" &&
    artifact.tag.endsWith(`:${commitSha}`) &&
    typeof artifact.registryDigest === "string" &&
    /^.+:[a-f0-9]{40}@sha256:[a-f0-9]{64}$/.test(artifact.registryDigest) &&
    artifact.registryDigest.split("@")[0] === artifact.tag;
}

function collectFiles(directory, extension) {
  if (!fs.existsSync(directory)) return [];
  return fs.readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
    const file = path.join(directory, entry.name);
    return entry.isDirectory() ? collectFiles(file, extension) : entry.name.endsWith(extension) ? [file] : [];
  });
}

function commandOutput(args, root) {
  return execFileSync("git", args, { cwd: root, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] }).trim();
}

function runCli(args) {
  const root = process.cwd();
  const [command, ...rest] = args;
  if (command === "prepare") {
    const versionIndex = rest.indexOf("--version");
    const outputIndex = rest.indexOf("--output");
    const releaseVersion = validateReleaseVersion(versionIndex >= 0 ? rest[versionIndex + 1] : "");
    const outputPath = outputIndex >= 0 ? path.resolve(root, rest[outputIndex + 1]) : null;
    if (!outputPath || !outputPath.startsWith(path.join(root, "artifacts", "release-manifests") + path.sep)) {
      throw new Error("Manifest output must be under artifacts/release-manifests/.");
    }
    const commitSha = commandOutput(["rev-parse", "HEAD"], root);
    const dirty = commandOutput(["status", "--porcelain"], root).length > 0;
    const manifest = buildSourceManifest({ root, releaseVersion, commitSha, dirty });
    fs.mkdirSync(path.dirname(outputPath), { recursive: true });
    fs.writeFileSync(outputPath, `${JSON.stringify(manifest, null, 2)}\n`, { flag: "wx" });
    console.log(`Prepared source manifest ${path.relative(root, outputPath)}; artifacts remain not-built and releaseCandidate=false.`);
    return 0;
  }
  if (command === "verify" && rest.length === 1) {
    const manifest = JSON.parse(fs.readFileSync(path.resolve(root, rest[0]), "utf8"));
    const result = verifySourceManifest(root, manifest);
    result.errors.push(...verifyGitIdentity(manifest, commandOutput(["rev-parse", "HEAD"], root),
      commandOutput(["status", "--porcelain"], root).length > 0));
    result.valid = result.errors.length === 0;
    if (!result.valid) {
      console.error(result.errors.join("\n"));
      return 2;
    }
    console.log("Release manifest source, migration, lockfile, and immutable artifact identities verified.");
    return 0;
  }
  if (command === "record" && rest.length === 3) {
    const manifestPath = path.resolve(root, rest[0]);
    const manifest = JSON.parse(fs.readFileSync(manifestPath, "utf8"));
    const [artifactName, registryDigest] = rest.slice(1);
    const sourceCheck = verifySourceManifest(root, manifest, { requireArtifacts: false });
    sourceCheck.errors.push(...verifyGitIdentity(manifest, commandOutput(["rev-parse", "HEAD"], root),
      commandOutput(["status", "--porcelain"], root).length > 0));
    sourceCheck.valid = sourceCheck.errors.length === 0;
    if (!sourceCheck.valid) throw new Error(sourceCheck.errors.join("\n"));
    const artifact = manifest.applicationArtifacts.find(item => item.name === artifactName);
    if (!artifact) throw new Error(`Unknown application artifact: ${artifactName}`);
    if (!/^.+:[a-f0-9]{40}@sha256:[a-f0-9]{64}$/.test(registryDigest) ||
        !registryDigest.split("@")[0].endsWith(`:${manifest.gitCommit}`)) {
      throw new Error("Artifact reference must be an immutable registry digest tagged with the exact manifest commit.");
    }
    const inspected = execFileSync("docker", ["buildx", "imagetools", "inspect", registryDigest], {
      cwd: root, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"]
    });
    if (!inspected.includes(registryDigest.split("@")[1])) throw new Error("Registry inspection did not confirm the exact supplied digest.");
    artifact.tag = registryDigest.split("@")[0];
    artifact.registryDigest = registryDigest;
    artifact.status = "built";
    manifest.releaseCandidate = manifest.applicationArtifacts.every(item => hasExactArtifactIdentity(item, manifest.gitCommit));
    fs.writeFileSync(manifestPath, `${JSON.stringify(manifest, null, 2)}\n`);
    console.log(`Recorded inspected immutable ${artifactName} digest for ${manifest.gitCommit}.`);
    return 0;
  }
  console.error("Usage: release-manifest.mjs prepare --version <semver> --output <path> | record <manifest> <api|web|worker|migrator> <repo:commit@sha256:digest> | verify <manifest>");
  return 2;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  try { process.exitCode = runCli(process.argv.slice(2)); }
  catch (error) { console.error(error.message); process.exitCode = 2; }
}
