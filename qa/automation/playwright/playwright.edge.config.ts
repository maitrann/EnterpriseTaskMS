import base from './playwright.config';
import { defineConfig, devices } from '@playwright/test';

// Same suite, using the installed Microsoft Edge instead of a downloaded Chromium.
export default defineConfig({
  ...base,
  use: { ...base.use, video: 'off' }, // video needs a separately downloaded ffmpeg
  projects: [{ name: 'msedge', use: { ...devices['Desktop Edge'], channel: 'msedge', viewport: { width: 1600, height: 900 } } }]
});
