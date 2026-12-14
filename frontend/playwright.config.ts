import { defineConfig, devices } from '@playwright/test';

export default defineConfig({
  testDir: './tests/e2e',
  fullyParallel: true,
  forbidOnly: !!process.env['CI'],
  retries: process.env['CI'] ? 2 : 0,
  workers: process.env['CI'] ? 1 : 1,
  reporter: 'html',
  // The first navigation compiles the routed module graph in local Vite; keep
  // assertions deterministic when four workers cold-start different routes.
  expect: { timeout: 10_000 },
  use: {
    baseURL: process.env['PLAYWRIGHT_BASE_URL'] || 'http://127.0.0.1:5173',
    trace: 'on-first-retry',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        launchOptions: {
          args: ['--no-sandbox', '--disable-gpu'],
        },
      },
    },
  ],
  webServer: process.env['PLAYWRIGHT_BASE_URL']
    ? undefined
    : [
        {
          command: 'dotnet ../backend/Api/bin/Debug/net10.0/Api.dll --urls http://127.0.0.1:5080 --environment Development',
          url: 'http://127.0.0.1:5080/api/v1/auth/csrf',
          reuseExistingServer: true,
          timeout: 120 * 1000,
          env: {
            TODIR_DATABASE_CONNECTION: process.env['TODIR_DATABASE_CONNECTION'] || `Host=${process.env['TODIR_DB_HOST'] || 'localhost'};Port=${process.env['TODIR_DB_PORT'] || '15432'};Database=${process.env['TODIR_DB_NAME'] || 'todir'};Username=${process.env['TODIR_DB_USER'] || 'erp_app'};Password=${process.env['TODIR_DB_PASSWORD'] || process.env['ERP_DEV_PASSWORD'] || 'todir-app-dev'}`,
            TODIR_ENTITLEMENT_HMAC_KEY: process.env['TODIR_ENTITLEMENT_HMAC_KEY'] || '',
            TODIR_CORS_ORIGINS: 'http://127.0.0.1:5173,http://localhost:5173',
            ASPNETCORE_ENVIRONMENT: 'Development'
          }
        },
        {
          command: 'pnpm exec vite --host 127.0.0.1 --port 5173',
          url: 'http://127.0.0.1:5173/',
          reuseExistingServer: true,
          timeout: 120 * 1000,
          env: {
            NODE_OPTIONS: '--max-old-space-size=2048',
          },
        },
        {
          command: 'dotnet ../backend/AnalysisWorker/bin/Debug/net10.0/AnalysisWorker.dll',
          url: 'http://127.0.0.1:5092/health/live',
          reuseExistingServer: true,
          timeout: 120 * 1000,
          env: {
            TODIR_DATABASE_CONNECTION: process.env['TODIR_DATABASE_CONNECTION'] || `Host=${process.env['TODIR_DB_HOST'] || 'localhost'};Port=${process.env['TODIR_DB_PORT'] || '15432'};Database=${process.env['TODIR_DB_NAME'] || 'todir'};Username=${process.env['TODIR_DB_USER'] || 'erp_app'};Password=${process.env['TODIR_DB_PASSWORD'] || process.env['ERP_DEV_PASSWORD'] || 'todir-app-dev'}`,
            TODIR_ANALYSIS_WORKER_HEALTH_URL: 'http://127.0.0.1:5092',
            TODIR_ANALYSIS_WORKER_ENABLED: 'true',
            TODIR_ANALYSIS_MAX_CONCURRENCY: '4',
            TODIR_ANALYSIS_LEASE_SECONDS: '30',
            TODIR_ANALYSIS_POLL_SECONDS: '1',
            TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS: '300',
            TODIR_RABBITMQ_HOST: '',
            ASPNETCORE_ENVIRONMENT: 'Development',
          },
        }
      ],
});
