import { defineConfig, devices } from '@playwright/test';

/**
 * Playwright config cho ETMS UI E2E.
 * Tien dieu kien: FE chay http://localhost:4200, BE chay https://localhost:7154 (Development),
 * 8 tai khoan QA da ton tai (xem ../../01-test-accounts.md).
 */
export default defineConfig({
  testDir: './e2e',
  timeout: 30_000,
  expect: { timeout: 7_000 },
  fullyParallel: false,       // tranh dung do du lieu tren Supabase that; bat len neu dung DB test rieng
  workers: 1,                 // chay tuan tu tung file de bao toan state DB
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://localhost:4200',   // dung localhost, KHONG 127.0.0.1 (CORS)
    ignoreHTTPSErrors: true,            // API https localhost tu ky
    screenshot: 'on',
    trace: 'on-first-retry',
    video: 'retain-on-failure',
    viewport: { width: 1440, height: 900 }
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1600, height: 900 } } }
  ]
});
