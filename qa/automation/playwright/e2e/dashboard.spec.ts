import { test, expect } from '@playwright/test';
import { ACCOUNTS, API_BASE, loginAs, loginViaApi, shot } from '../fixtures/auth';

/**
 * TC-UI-DASHBOARD — Dashboard + Header + Sidebar.
 * Nguon: ../../test-cases/ui/TC-UI-DASHBOARD.md | Selector/bay: ../SELECTORS.md
 */
test.describe('TC-UI-DASHBOARD', () => {
  test('TC-UI-DASH-01 hien thi tong quan', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await expect(page.getByText('Dashboard điều hành', { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Cảnh báo thời hạn' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Tải theo phòng ban' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Công việc cần chú ý' })).toBeVisible();
    await expect(page.locator('.ds-muted-text').first()).toContainText('máy chủ tính trên toàn bộ công việc');
    await expect(page.locator('.kpi-grid strong')).toHaveCount(4, { timeout: 20_000 });
    await shot(page, 'TC-UI-DASH-01');
  });

  test('TC-UI-DASH-02 nut dieu huong nhanh', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await page.getByRole('link', { name: 'Mở bảng công việc' }).click();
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
    await expect(firstCard).toBeVisible({ timeout: 20_000 }); // the hosted database can take over 7 s to connect
    await expect(firstCard.locator('.task-badge')).toBeVisible();
    await expect(firstCard.locator('.task-id')).toBeVisible();
    await expect(firstCard.getByText('Tiến độ')).toBeVisible();
    await expect(firstCard.getByText('Hạn xử lý')).toBeVisible();
    await shot(page, 'TC-UI-DASH-03');
  });

  test('TC-UI-DASH-04 thong tin user header (director)', async ({ page }) => {
    await loginAs(page, 'director');
    await page.goto('/dashboard');
    await expect(page.locator('.user-card')).toContainText('Giám đốc');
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

  test('TC-UI-DASH-06 chuong thong bao khop so chua doc tren may chu', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    const { accessToken } = await loginViaApi(page.request, ACCOUNTS['mgrIt'].email, ACCOUNTS['mgrIt'].pwd);
    const response = await page.request.get(`${API_BASE}/notifications/unread-count`, { headers: { Authorization: `Bearer ${accessToken}` } });
    const { count } = await response.json();
    await page.goto('/dashboard');
    const badge = page.locator('app-notification-bell .action-badge');
    if (count > 0) await expect(badge).toHaveText(count > 99 ? '99+' : String(count));
    else await expect(badge).toHaveCount(0);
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

  for (const role of ['admin', 'director', 'mgrIt', 'empIt'] as const) {
    test(`TC-UI-DASH-10 so lieu khop danh sach cong viec (${role})`, async ({ page }) => {
      await loginAs(page, role);
      const { accessToken } = await loginViaApi(page.request, ACCOUNTS[role].email, ACCOUNTS[role].pwd);
      const headers = { Authorization: `Bearer ${accessToken}` };
      const total = async (query: string) =>
        (await (await page.request.get(`${API_BASE}/tasks?pageSize=1&${query}`, { headers })).json()).total as number;
      const summary = page.waitForResponse((r) => r.url().endsWith('/dashboard/summary') && r.request().method() === 'GET');
      await page.goto('/dashboard');
      const { tasks } = await (await summary).json();
      expect(tasks.total).toBe(await total(''));
      expect(tasks.completed).toBe(await total('statusIds=5&statusIds=6'));
      expect(tasks.cancelled).toBe(await total('statusIds=8'));
      expect(tasks.open).toBe(tasks.total - tasks.completed - tasks.cancelled);
      expect(tasks.overdue + tasks.dueSoon + tasks.onTrack).toBe(tasks.open);
      await expect(page.locator('.kpi-grid strong')).toHaveText([tasks.total, tasks.open, tasks.completed, tasks.overdue].map(String));
      await shot(page, `TC-UI-DASH-10-${role}`);
    });
  }

  test('TC-UI-DASH-11 tim kiem o thanh dau trang', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/dashboard');
    await page.getByRole('searchbox', { name: 'Tìm kiếm công việc' }).fill('chứng chỉ SSL');
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/tasks\?search=.*view=all/);
    await expect(page.locator('app-task-card')).toHaveCount(1, { timeout: 20_000 });
    await expect(page.locator('app-task-card')).toContainText('SSL');
    await shot(page, 'TC-UI-DASH-11');
  });});
