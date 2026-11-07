import { test, expect } from '@playwright/test';
import { loginAs, loginViaApi, ACCOUNTS, API_BASE, shot } from '../fixtures/auth';

/**
 * TC-UI-COMMENTS (P2-01) — bình luận / mention / internal-note visibility.
 * Component: <app-task-comments> nhúng trong task-detail-drawer.
 * Selector nguồn: task-comments.component.html (.comments, .comment, .comment-content,
 *   .badge "Nội bộ", #task-comment-content, label "Ghi chú nội bộ", nút "Gửi phản hồi").
 */

// Tao 1 task QA moi: assignee=empIt, watcher=watcher -> comment bat dau rong, tat dinh.
async function seedCommentTask(request: any): Promise<{ id: string; title: string }> {
  const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
  const empIt = await loginViaApi(request, ACCOUNTS.empIt.email, ACCOUNTS.empIt.pwd);
  const watcher = await loginViaApi(request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd);
  const depRes = await request.get(`${API_BASE}/departments`, { headers: { Authorization: `Bearer ${admin.accessToken}` } });
  const deps = depRes.ok() ? await depRes.json() : [];
  const itDeptId = (deps.find((d: any) => (d.code || '').toUpperCase() === 'IT')?.id) ?? 1;
  const title = `PW-CMT-${Date.now().toString().slice(-6)}`;
  const c = await request.post(`${API_BASE}/tasks`, {
    headers: { Authorization: `Bearer ${admin.accessToken}` },
    data: { title, departmentId: itDeptId, assigneeId: (empIt.user as any).id,
      watcherIds: [(watcher.user as any).id], taskType: 'feature', priorityId: 2, dueDate: '2026-12-31' }
  });
  const id = (await c.json()).id as string;
  return { id, title };
}

async function openDrawer(page: any, title: string) {
  await page.goto(`/tasks?view=all&search=${encodeURIComponent(title)}`);
  await page.waitForLoadState('networkidle');
  await page.locator('.task-item', { hasText: title }).first().locator('.title').click();
  await expect(page.locator('app-task-comments .comments')).toBeVisible();
}

test.describe('TC-UI-COMMENTS (P2-01)', () => {
  let task: { id: string; title: string };
  test.beforeAll(async ({ request }) => { task = await seedCommentTask(request); });

  test('TC-UI-CMT-01 gui binh luan cong khai', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await openDrawer(page, task.title);
    const content = 'Public comment ' + Date.now();
    await page.locator('#task-comment-content').fill(content);
    await page.getByRole('button', { name: 'Gửi phản hồi' }).click();
    await expect(page.getByText('Đã gửi bình luận.')).toBeVisible();
    await expect(page.locator('app-task-comments .comment .comment-content', { hasText: content })).toBeVisible();
    await shot(page, 'TC-UI-CMT-01');
  });

  test('TC-UI-CMT-02 gui ghi chu noi bo co badge "Noi bo"', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await openDrawer(page, task.title);
    const internalToggle = page.locator('label').filter({ hasText: 'Ghi chú nội bộ' }).locator('input[type="checkbox"]');
    await expect(internalToggle).toBeEnabled();
    await internalToggle.check();
    const content = 'Internal note ' + Date.now();
    await page.locator('#task-comment-content').fill(content);
    await page.getByRole('button', { name: 'Gửi phản hồi' }).click();
    await expect(page.getByText('Đã gửi bình luận.')).toBeVisible();
    const card = page.locator('app-task-comments .comment', { hasText: content });
    await expect(card).toBeVisible();
    await expect(card.locator('.badge', { hasText: 'Nội bộ' })).toBeVisible();
    await shot(page, 'TC-UI-CMT-02');
  });

  test('TC-UI-CMT-03 noi dung HTML hien thi plain-text (chong XSS)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await openDrawer(page, task.title);
    let dialogShown = false;
    page.on('dialog', async (d) => { dialogShown = true; await d.dismiss(); });
    const marker = 'XSS' + Date.now();
    const payload = `<img src=x onerror=alert(1)><script>window.__x=1</script>${marker}`;
    await page.locator('#task-comment-content').fill(payload);
    await page.getByRole('button', { name: 'Gửi phản hồi' }).click();
    await expect(page.getByText('Đã gửi bình luận.')).toBeVisible();
    const card = page.locator('app-task-comments .comment .comment-content', { hasText: marker });
    await expect(card).toBeVisible();
    // Phai la text nguyen van: khong parse thanh the con, khong chay script/alert.
    await expect(card).toContainText('<script>');
    await expect(card.locator('img')).toHaveCount(0);
    await expect(card.locator('script')).toHaveCount(0);
    expect(dialogShown).toBeFalsy();
    await shot(page, 'TC-UI-CMT-03');
  });

  test('TC-UI-CMT-04 watcher khong thay internal + khong gui duoc internal', async ({ page }) => {
    await loginAs(page, 'watcher');
    await openDrawer(page, task.title);
    // Ghi chu noi bo (tao o CMT-02) KHONG duoc hien voi watcher.
    await expect(page.locator('app-task-comments .comment .badge', { hasText: 'Nội bộ' })).toHaveCount(0);
    // Neu watcher co composer (comment.create) thi toggle internal PHAI bi disable.
    const composer = page.locator('app-task-comments fieldset');
    if (await composer.count() > 0) {
      await expect(page.locator('label').filter({ hasText: 'Ghi chú nội bộ' }).locator('input[type="checkbox"]')).toBeDisabled();
    }
    await shot(page, 'TC-UI-CMT-04');
  });

  test('TC-UI-CMT-05 mention user co quyen -> @badge tren binh luan', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await openDrawer(page, task.title);
    await page.locator('#task-comment-content').fill('Mention test ' + Date.now());
    await page.locator('app-task-comments details summary').click();
    await page.getByRole('button', { name: 'Tìm người' }).click();
    const firstCandidate = page.locator('app-task-comments label.candidate').first();
    await expect(firstCandidate).toBeVisible();
    await firstCandidate.locator('input[type="checkbox"]').check();
    await page.getByRole('button', { name: 'Gửi phản hồi' }).click();
    await expect(page.getByText('Đã gửi bình luận.')).toBeVisible();
    // Binh luan moi nhat (tren cung) phai co @badge nhac nguoi.
    await expect(page.locator('app-task-comments .comment').first().locator('.badge', { hasText: '@' })).toBeVisible();
    await shot(page, 'TC-UI-CMT-05');
  });
});
