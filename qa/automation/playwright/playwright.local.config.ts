import { defineConfig, devices } from '@playwright/test';
import * as path from 'path';
import base from './playwright.config';

// Used by scripts/Test-Playwright.ps1. The web app keeps its normal addresses; the browser sends them to the
// throw-away API and web server of this run, so a developer's own servers can stay open.
const { ETMS_API_PORT: api, ETMS_WEB_PORT: web, ETMS_PW_ARTIFACTS: artifacts } = process.env;
if (!api || !web || !artifacts || !process.env.ETMS_API_BASE) throw new Error('Run scripts/Test-Playwright.ps1 instead of using this configuration directly.');

export default defineConfig({
  ...base,
  outputDir: path.join(artifacts, 'results'),
  reporter: [['list'], ['html', { open: 'never', outputFolder: path.join(artifacts, 'report') }]],
  use: { ...base.use, screenshot: 'only-on-failure', trace: 'retain-on-failure', video: 'off' },
  projects: [{
    name: 'msedge',
    use: {
      ...devices['Desktop Edge'], channel: 'msedge', viewport: { width: 1600, height: 900 },
      launchOptions: { args: [`--host-resolver-rules=MAP localhost:7154 127.0.0.1:${api}, MAP localhost:4200 127.0.0.1:${web}`] }
    }
  }]
});
