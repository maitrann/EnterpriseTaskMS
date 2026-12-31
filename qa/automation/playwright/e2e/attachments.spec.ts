import { test, expect } from '@playwright/test';
import { createHash } from 'crypto';
import { ACCOUNTS, API_BASE, loginAs, loginViaApi } from '../fixtures/auth';

// Real hosted Storage acceptance. Only the unique QA task created here is mutated.
test.describe.serial('Secure task attachments', () => {
  let task: { id: string; title: string };
  let admin: Awaited<ReturnType<typeof loginViaApi>>;
  let attachmentId: string;
  const name = '<img src=x onerror=alert(1)>.txt';
  const bytes = Buffer.from('Tài liệu kiểm chứng có dấu\n' + 'a'.repeat(1024 * 1024));
  const headers = () => ({ Authorization: `Bearer ${admin.accessToken}` });
  const url = () => `${API_BASE}/tasks/${task.id}/attachments`;
  test.beforeAll(async ({ request }) => {
    admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
    const watcher = await loginViaApi(request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd);
    const deps = await (await request.get(`${API_BASE}/departments`, { headers: headers() })).json();
    const departmentId = deps.find((d: {code: string}) => d.code === 'IT')?.id ?? 1;
    const title = `PW-FILE-${Date.now()}`;
    const response = await request.post(`${API_BASE}/tasks`, { headers: headers(), data: {
      title, departmentId, assigneeId: (admin.user as { id: string }).id,
      watcherIds: [(watcher.user as { id: string }).id], priorityId: 2, securityLevel: 'confidential'
    }});
    expect(response.status()).toBe(201); task = { id: (await response.json()).id, title };
  });
  test.afterAll(async ({ request }) => {
    if (!task) return;
    const response = await request.get(url(), { headers: headers() });
    if (response.ok()) for (const row of (await response.json()).items) if (row.canDownload) {
      const deletion = await request.delete(`${url()}/${row.id}`, { headers: headers() }); expect(deletion.status()).toBe(204);
    }
    const archive = await request.post(`${API_BASE}/tasks/${task.id}/archive`, { headers: headers() }); expect(archive.status()).toBe(204);
  });
  async function open(page: any) {
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(task.title)}`);
    await page.locator('.task-item', { hasText: task.title }).first().locator('.title').click();
    await expect(page.locator('app-task-attachments input[type=file]')).toBeVisible();
  }
  test('uploads real bytes with progress and renders hostile filenames as text', async ({ page }, info) => {
    await loginAs(page, 'admin'); await open(page);
    const area = page.locator('app-task-attachments');
    await area.locator('input[type=file]').setInputFiles({ name, mimeType: 'text/plain', buffer: bytes });
    const saved = page.waitForResponse(r => r.url().endsWith(`/tasks/${task.id}/attachments`) && r.request().method() === 'POST');
    await area.getByRole('button', { name: 'Tải lên', exact: true }).click();
    await expect(area.getByRole('progressbar')).toBeVisible();
    const response = await saved; expect(response.status()).toBe(201);
    const body = await response.json(); attachmentId = body.id; expect(body.objectKey).toBeUndefined();
    await expect(area.getByText('Đã tải tệp lên.', { exact: true })).toBeVisible();
    await expect(area.locator('.file-name')).toHaveText(name); await expect(area.locator('img,script')).toHaveCount(0);
    await page.screenshot({ path: info.outputPath('attachments-browser.png'), fullPage: true });
  });
  test('survives reload and downloads the exact stored bytes through the API', async ({ page }) => {
    await loginAs(page, 'admin'); await open(page); await page.reload();
    await page.locator('.task-item', { hasText: task.title }).first().locator('.title').click();
    const area = page.locator('app-task-attachments'); await expect(area.locator('.file-name')).toHaveText(name);
    const pending = page.waitForEvent('download'); await area.getByRole('button', { name: 'Tải xuống', exact: true }).click();
    const download = await pending; const stream = await download.createReadStream(); const chunks: Buffer[] = [];
    for await (const chunk of stream!) chunks.push(Buffer.from(chunk));
    expect(createHash('sha256').update(Buffer.concat(chunks)).digest('hex')).toBe(createHash('sha256').update(bytes).digest('hex'));
  });
  test('enforces read-only watcher capability and confidential IDOR concealment', async ({ page, request }) => {
    await loginAs(page, 'watcher');
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(task.title)}`);
    await page.locator('.task-item', { hasText: task.title }).first().locator('.title').click();
    const area = page.locator('app-task-attachments'); await expect(area.locator('.file-name')).toHaveText(name);
    await expect(area.locator('input[type=file]')).toHaveCount(0); await expect(area.getByRole('button', { name: 'Xóa', exact: true })).toHaveCount(0);
    const watcher = await loginViaApi(request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd);
    expect((await request.post(url(), { headers: { Authorization: `Bearer ${watcher.accessToken}` }, multipart: { file: {name:'x.txt',mimeType:'text/plain',buffer:Buffer.from('x')} } })).status()).toBe(403);
    const hr = await loginViaApi(request, ACCOUNTS.mgrHr.email, ACCOUNTS.mgrHr.pwd);
    const h = { Authorization: `Bearer ${hr.accessToken}` };
    expect((await request.get(url(), {headers:h})).status()).toBe(404);
    expect((await request.get(`${url()}/${attachmentId}/download`, {headers:h})).status()).toBe(404);
    expect((await request.delete(`${url()}/${attachmentId}`, {headers:h})).status()).toBe(404);
  });
  test('rejects invalid files and deletes only after confirmation', async ({ page, request }) => {
    await loginAs(page, 'admin'); await open(page); const area = page.locator('app-task-attachments');
    await area.locator('input[type=file]').setInputFiles({name:'x.exe',mimeType:'application/octet-stream',buffer:Buffer.from('MZ')});
    await expect(area.getByRole('alert')).toContainText('Loại tệp không được hỗ trợ');
    await area.locator('input[type=file]').setInputFiles({name:'large.txt',mimeType:'text/plain',buffer:Buffer.alloc(10485761,97)});
    await expect(area.getByRole('alert')).toContainText('vượt quá dung lượng');
    expect((await request.post(url(), { headers: headers(), multipart: { file: {name:'fake.png',mimeType:'image/png',buffer:Buffer.from('not a PNG')} } })).status()).toBe(415);
    await area.getByRole('button', {name:'Xóa',exact:true}).click(); await expect(area.getByRole('group', {name:'Xác nhận xóa tệp'})).toBeVisible();
    await area.getByRole('button', {name:'Hủy',exact:true}).click(); await expect(area.locator('.file-name')).toHaveText(name);
    await area.getByRole('button', {name:'Xóa',exact:true}).click(); await area.getByRole('button', {name:'Xác nhận xóa',exact:true}).click();
    await expect(area.getByText('Đã xóa tệp.', { exact: true })).toBeVisible(); await expect(area.locator('.file-name')).toHaveCount(0);
    expect((await request.get(`${url()}/${attachmentId}/download`, {headers:headers()})).status()).toBe(404);
  });
});
