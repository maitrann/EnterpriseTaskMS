import { test, expect } from '@playwright/test';
import { loginAs, shot } from '../fixtures/auth';

/**
 * TC-UI-DASHBOARD — Dashboard + Header + Sidebar.
 * Nguon: ../../test-cases/ui/TC-UI-DASHBOARD.md | Selector/bay: ../SELECTORS.md
 */
test.describe('TC-UI-DASHBOARD', () => {
  test('TC-UI-DASH-01 hien thi tong quan', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await expect(page.getByText('Dashboard điều hành', { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Cảnh báo deadline' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Tải theo phòng ban' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Công việc cần chú ý' })).toBeVisible();
    await expect(page.locator('.ds-muted-text').first()).toContainText('máy chủ tính trên toàn bộ công việc');
    await expect(page.locator('.kpi-grid strong')).toHaveCount(4);
    await shot(page, 'TC-UI-DASH-01');
  });

  test('TC-UI-DASH-02 nut dieu huong nhanh', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await page.getByRole('link', { name: 'Mở task board' }).click();
    await expect(page).toHaveURL(/\/tasks/);
    await page.goto('/dashboard');
    await page.getByRole('link', { name: 'Xem phòng ban' }).click();
    await expect(page).toHaveURL(/\/departments/);
    await page.goto('/dashboard');
    await page.getByRole('link', { name: 'Xem tất cả' }).click();
    await expect(page).toHaveURL(/\/tasks/);
    await shot(page, 'TC-UI-DASH-02');
  });

  test('TC-UI-DASH-03 the cong viec noi bat', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    const firstCard = page.locator('.spotlight-card').first();
    await expect(firstCard).toBeVisible();
    await expect(firstCard.locator('.task-badge')).toBeVisible();
    await expect(firstCard.locator('.task-id')).toBeVisible();
    await expect(firstCard.getByText('Tiến độ')).toBeVisible();
    await expect(firstCard.getByText('Deadline')).toBeVisible();
    await shot(page, 'TC-UI-DASH-03');
  });

  test('TC-UI-DASH-04 thong tin user header (director)', async ({ page }) => {
    await loginAs(page, 'director');
    await page.goto('/dashboard');
    await expect(page.locator('.user-card')).toContainText('director');
    await expect(page.getByRole('heading', { name: 'Điều phối công việc văn phòng' })).toBeVisible();
    await shot(page, 'TC-UI-DASH-04');
  });

  test('TC-UI-DASH-05 chuyen sang/toi', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    const initialTheme = await page.evaluate(() => document.documentElement.getAttribute('data-theme') || 'light');
    const nextExpectedTheme = initialTheme === 'dark' ? 'light' : 'dark';
    await page.locator('.theme-btn').click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', nextExpectedTheme);
    await page.reload();
    await expect(page.locator('html')).toHaveAttribute('data-theme', nextExpectedTheme);
    await shot(page, 'TC-UI-DASH-05');
  });

  test('TC-UI-DASH-06 chuong thong bao badge tinh (gioi han)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    const badge = page.locator('.action-badge');
    await expect(badge).toBeVisible();
    await expect(badge).toHaveText('3');
    await shot(page, 'TC-UI-DASH-06');
  });

  test('TC-UI-DASH-07 menu day du voi admin', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/dashboard');
    await expect(page.getByText('Quản trị', { exact: true })).toBeVisible();
    await expect(page.getByRole('link', { name: /Người dùng & phân quyền/i })).toBeVisible();
    await expect(page.getByRole('link', { name: /Quản trị phòng ban/i })).toBeVisible();
    await shot(page, 'TC-UI-DASH-07');
  });

  test('TC-UI-DASH-08 an menu quan tri voi non-admin', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await expect(page.getByRole('link', { name: /Người dùng & phân quyền/i })).toHaveCount(0);
    await expect(page.getByRole('link', { name: /Quản trị phòng ban/i })).toHaveCount(0);
    await shot(page, 'TC-UI-DASH-08');
  });

  test('TC-UI-DASH-09 non-admin vao /admin/users -> redirect /dashboard', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/admin/users');
    await expect(page).toHaveURL(/\/dashboard/);
    await shot(page, 'TC-UI-DASH-09');
  });
});
