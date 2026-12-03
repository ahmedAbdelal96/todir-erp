import { defineConfig, devices } from "@playwright/test";

const acceptanceDb = process.env["TODIR_ACCEPTANCE_DB"] || "todir_support_acceptance";
const dbHost = process.env["TODIR_DB_HOST"] || "127.0.0.1";
const dbPort = process.env["TODIR_DB_PORT"] || "15432";
const dbUser = process.env["TODIR_DB_USER"] || "erp_app";
const dbPassword = process.env["TODIR_DB_PASSWORD"] || process.env["ERP_DEV_PASSWORD"];

if (!dbPassword || dbPassword.trim().length === 0) {
  throw new Error("FATAL: Database password not provided in environment (TODIR_DB_PASSWORD or ERP_DEV_PASSWORD).");
}

const diagnosticToken = process.env["TODIR_ACCEPTANCE_DIAGNOSTIC_TOKEN"] || "support-acceptance-diag-2026";
const productionFrontend = process.env["SUPPORT_FRONTEND_MODE"] === "production";
const frontendPort = productionFrontend ? "5182" : "5181";
const externalFrontend = process.env["SUPPORT_FRONTEND_EXTERNAL"] === "true";
const connectionString =
  process.env["TODIR_ACCEPTANCE_DB_CONNECTION"] ||
  `Host=${dbHost};Port=${dbPort};Database=${acceptanceDb};Username=${dbUser};Password=${dbPassword}`;

if (
  !acceptanceDb ||
  acceptanceDb === "todir" ||
  acceptanceDb === "todir_dev" ||
  acceptanceDb === "postgres" ||
  (!acceptanceDb.includes("acceptance") && !acceptanceDb.includes("test")) ||
  connectionString.includes("Database=todir;") ||
  connectionString.endsWith("Database=todir")
) {
  throw new Error(
    'FATAL: Support acceptance test configuration refused to target protected database "todir".'
  );
}

export default defineConfig({
  testDir: "./tests/e2e",
  testMatch: /support-real-stack\.spec\.ts/,
  fullyParallel: false,
  forbidOnly: !!process.env["CI"],
  retries: 0,
  workers: 1,
  reporter: "list",
  expect: { timeout: 15_000 },
  use: {
    baseURL: `http://127.0.0.1:${frontendPort}`,
    trace: "retain-on-failure",
    screenshot: "only-on-failure"
  },
  projects: [
    {
      name: "chromium",
      use: {
        ...devices["Desktop Chrome"],
        launchOptions: {
          args: [
            "--no-sandbox",
            "--disable-gpu",
            "--disable-dev-shm-usage",
            "--disable-extensions",
            "--disable-background-networking",
            "--disable-breakpad"
          ]
        }
      }
    }
  ],
  webServer: [
    {
      command: "dotnet bin/Release/net10.0/Api.dll --urls http://127.0.0.1:5091",
      cwd: "../backend/Api",
      url: "http://127.0.0.1:5091/api/v1/auth/csrf",
      reuseExistingServer: false,
      stdout: "pipe",
      stderr: "pipe",
      timeout: 120 * 1000,
      env: {
        TODIR_DATABASE_CONNECTION: connectionString,
        ConnectionStrings__Todir: connectionString,
        ConnectionStrings__DefaultConnection: connectionString,
        TODIR_CORS_ORIGINS: "http://127.0.0.1:5181,http://localhost:5181,http://127.0.0.1:5182,http://localhost:5182",
        ASPNETCORE_ENVIRONMENT: "Development",
        TODIR_ENABLE_ACCEPTANCE_DIAGNOSTICS: "true",
        TODIR_ACCEPTANCE_DIAGNOSTIC_TOKEN: diagnosticToken,
        TODIR_RATE_LIMIT_API_PERMITS: process.env["TODIR_RATE_LIMIT_API_PERMITS"] || "120",
        TODIR_FILES_BUCKET: process.env["TODIR_FILES_BUCKET"] || "support-acceptance-files",
        TODIR_FILES_PUBLIC_ENDPOINT: process.env["TODIR_FILES_PUBLIC_ENDPOINT"] || "http://127.0.0.1:19000",
        TODIR_FILES_ACCESS_KEY: process.env["TODIR_FILES_ACCESS_KEY"] || "todir",
        TODIR_FILES_SECRET_KEY: process.env["TODIR_FILES_SECRET_KEY"] || "LocalObject-2026-Module28!",
        TODIR_FILES_SCANNER_HOST: process.env["TODIR_FILES_SCANNER_HOST"] || "127.0.0.1",
        TODIR_FILES_SCANNER_PORT: process.env["TODIR_FILES_SCANNER_PORT"] || "3310"
      }
    },
    ...(!externalFrontend ? [{
      command: productionFrontend
        ? "pnpm exec vite preview --host 127.0.0.1 --port 5182"
        : "pnpm exec vite --host 127.0.0.1 --port 5181",
      url: `http://127.0.0.1:${frontendPort}/`,
      reuseExistingServer: false,
      stdout: "pipe",
      stderr: "pipe",
      timeout: 120 * 1000,
      env: {
        NODE_OPTIONS: "--max-old-space-size=4096",
        VITE_API_PROXY_TARGET: "http://127.0.0.1:5091",
        VITE_API_URL: "http://127.0.0.1:5091"
      }
    }] : [])
  ]
});
