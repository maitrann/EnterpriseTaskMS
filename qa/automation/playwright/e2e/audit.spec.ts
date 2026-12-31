import { test, expect } from '@playwright/test';
import { ACCOUNTS, API_BASE, loginAs, loginViaApi } from '../fixtures/auth';

// P2-03 hosted acceptance. Only the unique PW-AUD-* task created here is mutated; it is archived at the end.
test.describe.serial('Central audit and timeline (P2-03)', () => {
  let admin: Awaited<ReturnType<typeof loginViaApi>>;
  let task: { id: string; title: string };
  const auth = (token: string) => ({ Authorization: `Bearer ${token}` });

  test.beforeAll(async ({ request }) => {
    admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
    const deps = await (await request.get(`${API_BASE}/departments`, { headers: auth(admin.accessToken) })).json();
    const departmentId = deps.find((d: { code: string }) => d.code === 'IT')?.id ?? 1;
    const title = `PW-AUD-${Date.now()}`;
    const created = await request.post(`${API_BASE}/tasks`, { headers: auth(admin.accessToken), data: {
      title, departmentId, assigneeId: (admin.user as { id: string }).id, priorityId: 2 } });
    expect(created.status()).toBe(201);
    task = { id: (await created.json()).id, title };
    // A second, separate request so the timeline has two correlation groups. (A task created with an
    // assignee already starts as "assigned", so a status change to 2 is refused with 409.)
    const comment = await request.post(`${API_BASE}/tasks/${task.id}/comments`, { headers: auth(admin.accessToken), data: { content: 'PW-AUD comment' } });
    expect(comment.ok()).toBeTruthy();
  });

  test.afterAll(async ({ request }) => {
    if (!task) return;
    const archive = await request.post(`${API_BASE}/tasks/${task.id}/archive`, { headers: auth(admin.accessToken) });
    expect(archive.status()).toBe(204);
  });

  test('task timeline lists the events, correlated and without IP/user agent', async ({ request }) => {
    const res = await request.get(`${API_BASE}/tasks/${task.id}/timeline?page=1&pageSize=20`, { headers: auth(admin.accessToken) });
    expect(res.status()).toBe(200);
    const page = await res.json();
    const actions: string[] = page.items.map((i: { action: string }) => i.action);
    expect(actions.some((a) => a.startsWith('task.'))).toBeTruthy();
    for (const item of page.items) {
      expect(item.ipAddress).toBeUndefined();
      expect(item.userAgent).toBeUndefined();
      expect(item.correlationId).toBeTruthy();
      expect(item.actorId).toBe((admin.user as { id: string }).id);
    }
  });

  test('audit-log API: admin sees the task rows with user agent; roles are enforced', async ({ request }) => {
    const res = await request.get(`${API_BASE}/audit-logs?taskId=${task.id}&pageSize=50`, { headers: auth(admin.accessToken) });
    expect(res.status()).toBe(200);
    const page = await res.json();
    expect(page.totalItems).toBeGreaterThan(0);
    expect(page.items.every((i: { taskId: string }) => i.taskId === task.id)).toBeTruthy();
    expect(page.items.some((i: { userAgent: string | null }) => !!i.userAgent)).toBeTruthy();

    const emp = await loginViaApi(request, ACCOUNTS.empIt.email, ACCOUNTS.empIt.pwd);
    expect((await request.get(`${API_BASE}/audit-logs`, { headers: auth(emp.accessToken) })).status()).toBe(403);
    const dir = await loginViaApi(request, ACCOUNTS.director.email, ACCOUNTS.director.pwd);
    expect((await request.get(`${API_BASE}/audit-logs`, { headers: auth(dir.accessToken) })).status()).toBe(403);
    expect((await request.get(`${API_BASE}/audit-logs`)).status()).toBe(401);

    const hr = await loginViaApi(request, ACCOUNTS.mgrHr.email, ACCOUNTS.mgrHr.pwd);
    const hrRes = await request.get(`${API_BASE}/audit-logs?taskId=${task.id}`, { headers: auth(hr.accessToken) });
    expect(hrRes.status()).toBe(200);
    expect((await hrRes.json()).totalItems).toBe(0);
    expect((await request.get(`${API_BASE}/tasks/${task.id}/timeline`, { headers: auth(hr.accessToken) })).status()).toBe(404);
  });

  test('drawer shows "Lịch sử thay đổi" and admin page lists the task', async ({ page }, info) => {
    await loginAs(page, 'admin');
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(task.title)}`);
    await page.locator('.task-item', { hasText: task.title }).first().locator('.title').click();
    const timeline = page.locator('app-task-audit-timeline');
    await expect(timeline.getByText('Lịch sử thay đổi')).toBeVisible();
    await expect(timeline.locator('[data-testid="audit-group"]').first()).toBeVisible();
    await page.screenshot({ path: info.outputPath('audit-timeline.png'), fullPage: true });

    await page.goto('/admin/audit');
    await expect(page.getByRole('heading', { name: 'Nhật ký hệ thống' })).toBeVisible();
    await page.locator('input[name=entityId]').fill(task.id);
    const filter = page.getByRole('button', { name: 'Lọc', exact: true });
    await expect(filter).toBeEnabled();
    await filter.click();
    // The table shows the short form of the id.
    await expect(page.locator('p-table tbody tr').first()).toContainText(task.id.slice(0, 8));
    await page.screenshot({ path: info.outputPath('admin-audit.png'), fullPage: true });
  });

  test('employee does not see the audit menu and is redirected from /admin/audit', async ({ page }) => {
    await loginAs(page, 'empIt');
    await page.goto('/admin/audit');
    await expect(page).not.toHaveURL(/admin\/audit/);
  });
});
