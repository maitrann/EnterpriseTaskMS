import { test, expect, type APIRequestContext } from '@playwright/test';
import { loginAs, shot, loginViaApi, seedFreshSubtaskTask, ACCOUNTS, API_BASE } from '../fixtures/auth';

/**
 * PW-NOTIF — P2-04 notifications on the hosted DB (TranSystem).
 * Data written: one PW-TASK-P106-* task assigned to qa.employee.it, one comment on it; the task is archived at the end.
 * Notification rows themselves stay (history of the test user).
 */
const auth = (token: string) => ({ Authorization: `Bearer ${token}` });

async function unread(request: APIRequestContext, token: string): Promise<number> {
  const r = await request.get(`${API_BASE}/notifications/unread-count`, { headers: auth(token) });
  expect(r.status()).toBe(200);
  return ((await r.json()) as { count: number }).count;
}

test.describe('PW-NOTIF', () => {
  test.describe.configure({ timeout: 120_000 });

  test('PW-NOTIF-01 giao viec tao thong bao rieng cho nguoi nhan; nguoi khac khong danh dau duoc', async ({ request }) => {
    const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
    const emp = await loginViaApi(request, ACCOUNTS.empIt.email, ACCOUNTS.empIt.pwd);
    const before = await unread(request, emp.accessToken);
    const task = await seedFreshSubtaskTask(request);
    expect(task.id, 'seed task').not.toBeNull();
    try {
      await expect.poll(() => unread(request, emp.accessToken), { timeout: 20_000 }).toBe(before + 1);
      const list = await (await request.get(`${API_BASE}/notifications?pageSize=10`, { headers: auth(emp.accessToken) })).json();
      const item = (list.items as Array<{ id: string; type: string; taskId: string | null; content?: unknown }>)
        .find((n) => n.type === 'task_assigned' && n.taskId === task.id);
      expect(item, 'thong bao giao viec').toBeTruthy();

      // Negative: the actor (admin) got nothing for its own action, and cannot mark someone else's row.
      const adminList = await (await request.get(`${API_BASE}/notifications?pageSize=50`, { headers: auth(admin.accessToken) })).json();
      expect((adminList.items as Array<{ taskId: string | null }>).some((n) => n.taskId === task.id)).toBe(false);
      expect((await request.post(`${API_BASE}/notifications/${item!.id}/read`, { headers: auth(admin.accessToken) })).status()).toBe(404);
      expect((await request.get(`${API_BASE}/notifications`)).status()).toBe(401);

      expect((await request.post(`${API_BASE}/notifications/${item!.id}/read`, { headers: auth(emp.accessToken) })).status()).toBe(204);
      expect(await unread(request, emp.accessToken)).toBe(before);
    } finally {
      await request.post(`${API_BASE}/tasks/${task.id}/archive`, { headers: auth(admin.accessToken) });
    }
  });

  test('PW-NOTIF-02 chuong cap nhat ngay khi co binh luan moi (realtime) va mo dung cong viec', async ({ page }) => {
    const admin = await loginViaApi(page.request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
    const task = await seedFreshSubtaskTask(page.request);
    expect(task.id, 'seed task').not.toBeNull();
    try {
      await loginAs(page, 'empIt');
      await page.goto('/dashboard');
      const bell = page.getByTestId('notification-bell');
      await expect(bell).toBeVisible();
      const badge = page.getByTestId('notification-badge');
      const read = async () => ((await badge.count()) ? Number((await badge.textContent())?.trim() || 0) : 0);
      await expect.poll(read, { timeout: 15_000 }).toBeGreaterThan(0); // assignment from the seed
      const start = await read();

      // No reload: the badge must move through the realtime channel well before the 60 s polling fallback.
      const c = await page.request.post(`${API_BASE}/tasks/${task.id}/comments`, {
        headers: auth(admin.accessToken), data: { content: 'PW-NOTIF binh luan' }
      });
      expect(c.ok()).toBeTruthy();
      await expect.poll(read, { timeout: 25_000, message: 'badge tang qua SignalR (khong doi polling 60s)' }).toBe(start + 1);

      await bell.click();
      const item = page.locator('.panel .item', { hasText: 'Có bình luận mới' }).first();
      await expect(item).toBeVisible();
      await shot(page, 'PW-NOTIF-02');
      await item.click();
      await expect(page).toHaveURL(new RegExp(`/tasks\\?taskId=${task.id}`));
    } finally {
      await page.request.post(`${API_BASE}/tasks/${task.id}/archive`, { headers: auth(admin.accessToken) });
    }
  });
});
