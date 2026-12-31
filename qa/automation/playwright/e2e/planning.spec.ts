import { test, expect, type Page } from '@playwright/test';
import { apiAs, createTask, dueIn, loginAs, shot, userId } from '../fixtures/auth';

/** TC-UI-PLANNING: extensions, waiting tasks, calendar, templates, reports, projects, corrections (P3-03 to P3-08). */
async function openTask(page: Page, title: string) {
  await page.goto(`/tasks?view=all&search=${encodeURIComponent(title)}`);
  await page.locator('.task-item', { hasText: title }).first().locator('.title').click();
  await expect(page.locator('.drawer h2')).toContainText(title);
}
const vn = (iso: string) => iso.split('-').reverse().join('/');

test.describe('TC-UI-PLANNING', () => {
  test.describe.configure({ timeout: 60_000 });

  test('TC-UI-PLN-01 nhan vien xin gia han, nguoi giao duyet, han doi', async ({ page, browser }) => {
    const title = `PW-EXT-${Date.now()}`, wanted = dueIn(20);
    const id = await createTask(page.request, title, {}, 'mgrIt');
    await loginAs(page, 'empIt');
    await openTask(page, title);
    const box = page.locator('.action-box', { hasText: 'Gửi yêu cầu gia hạn' });
    await box.locator('input[type=date]').fill(wanted);
    await box.locator('textarea').first().fill('Chờ thiết bị về');
    await box.getByRole('button', { name: 'Xin gia hạn' }).click();
    await expect(box).toContainText(`Đang chờ duyệt đến ${vn(wanted)}`);
    await expect(box.getByRole('button', { name: 'Duyệt' })).toHaveCount(0); // not one's own request
    const giver = await (await browser.newContext()).newPage();
    await loginAs(giver, 'mgrIt');
    await openTask(giver, title);
    await giver.locator('.extension-review').getByRole('button', { name: 'Duyệt' }).click();
    await expect(giver.locator('.extension-review')).toHaveCount(0);
    expect((await (await apiAs(page.request, 'empIt', 'get', `/tasks/${id}`)).json()).dueDate).toContain(wanted);
    await shot(giver, 'TC-UI-PLN-01');
    await giver.context().close();
  });

  test('TC-UI-PLN-02 viec phai cho viec khac thi chua hoan thanh duoc; khong tao duoc vong', async ({ page }) => {
    const stamp = Date.now(), first = `PW-DEP-A-${stamp}`, second = `PW-DEP-B-${stamp}`;
    const firstId = await createTask(page.request, first, {}, 'mgrIt'), secondId = await createTask(page.request, second, {}, 'mgrIt');
    await loginAs(page, 'mgrIt');
    await openTask(page, second);
    const links = page.locator('app-task-dependencies');
    await links.locator('input').fill(first);
    await links.locator('.found button', { hasText: first }).click();
    await expect(links.locator('li', { hasText: first })).toBeVisible();
    await expect(page.locator('.blocked-note')).toContainText('còn 1 việc phải xong trước');
    await expect(page.locator('.drawer').getByRole('button', { name: 'Hoàn thành', exact: true })).toBeDisabled();
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${secondId}/status`, { statusId: 3 })).ok()).toBeTruthy();
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${secondId}/status`, { statusId: 5 })).status()).toBe(409);
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${firstId}/dependencies`, { dependsOnId: secondId })).status()).toBe(409);
    await shot(page, 'TC-UI-PLN-02');
  });

  test('TC-UI-PLN-03 keo viec tren lich doi han, hoan tac tra lai', async ({ page }) => {
    // Two days in the middle of next month, away from its edges.
    const now = new Date(Date.now() + 7 * 3600_000), month = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() + 1, 1)).toISOString().slice(0, 7);
    const title = `PW-CAL-${Date.now()}`, id = await createTask(page.request, title, { dueDate: `${month}-14` }, 'mgrIt');
    const due = async () => (await (await apiAs(page.request, 'mgrIt', 'get', `/tasks/${id}`)).json()).dueDate as string;
    await loginAs(page, 'mgrIt');
    await page.goto(`/tasks?mode=calendar&month=${month}&search=${encodeURIComponent(title)}`);
    const entry = page.locator('.entry.movable', { hasText: title });
    await expect(entry).toBeVisible();
    await page.waitForLoadState('networkidle');
    const target = page.locator('.day:not(.outside)').filter({ has: page.locator('.day-number', { hasText: /15$/ }) });
    await target.scrollIntoViewIfNeeded();
    const from = (await entry.boundingBox())!, to = (await target.boundingBox())!;
    await page.mouse.move(from.x + 20, from.y + 8);
    await page.mouse.down();
    await page.mouse.move(from.x + 40, from.y + 20, { steps: 5 });
    await page.mouse.move(to.x + to.width / 2, to.y + to.height / 2, { steps: 15 });
    await page.waitForTimeout(200);
    await page.mouse.up();
    await expect(page.locator('.transition-note')).toContainText('Đã chuyển hạn');
    expect(await due()).toContain(`${month}-15`);
    await shot(page, 'TC-UI-PLN-03');
    await page.locator('.undo').click();
    await expect.poll(due).toContain(`${month}-14`);
  });

  test('TC-UI-PLN-04 mau cong viec: tao, dung de dien nhanh, xoa', async ({ page }) => {
    const name = `PW mẫu ${Date.now()}`, title = `Việc từ mẫu ${Date.now()}`;
    await loginAs(page, 'mgrIt');
    await page.goto('/task-templates');
    await page.getByRole('button', { name: 'Tạo mẫu' }).first().click();
    const form = page.locator('.modal');
    await form.locator('#template-name').fill(name);
    if (await form.getByText('Chọn phòng ban', { exact: true }).count()) {
      await form.locator('.field-stack').filter({ has: page.getByText('Phòng ban', { exact: true }) }).locator('app-custom-select').click();
      await page.getByRole('option', { name: 'Công nghệ thông tin' }).click();
    }
    await form.locator('#template-title').fill(title);
    await form.locator('#template-days').fill('5');
    await form.getByRole('button', { name: 'Lưu mẫu' }).click();
    await expect(page.locator('.template', { hasText: name })).toBeVisible();
    await page.goto('/tasks');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const create = page.locator('app-task-create-modal');
    await expect(create.getByText('Điền nhanh từ mẫu')).toBeVisible();
    await create.locator('app-custom-select').first().click();
    await page.getByRole('option', { name }).click();
    await expect(create.locator('#task-title')).toHaveValue(title);
    await expect(create.locator('#due-date')).toHaveValue(dueIn(5));
    await shot(page, 'TC-UI-PLN-04');
    await page.goto('/task-templates');
    const card = page.locator('.template', { hasText: name });
    await card.getByRole('button', { name: /^Xóa mẫu/ }).click();
    await card.getByRole('button', { name: /^Xác nhận xóa/ }).click();
    await expect(card).toHaveCount(0);
  });

  test('TC-UI-PLN-05 bao cao va tep Excel; nhan vien khong xem duoc', async ({ page, browser }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/reports');
    await expect(page.getByRole('region', { name: 'Theo phòng ban' })).toContainText('Công nghệ thông tin');
    const pending = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Xuất Excel' }).click();
    const download = await pending;
    expect(download.suggestedFilename()).toMatch(/\.xlsx$/);
    const chunks: Buffer[] = [];
    for await (const chunk of (await download.createReadStream())!) chunks.push(Buffer.from(chunk));
    const file = Buffer.concat(chunks);
    expect(file.subarray(0, 2).toString()).toBe('PK'); // a real workbook, not an error page
    expect(file.length).toBeGreaterThan(3000);
    await shot(page, 'TC-UI-PLN-05');
    const employee = await (await browser.newContext()).newPage();
    await loginAs(employee, 'empIt');
    await employee.goto('/reports');
    await expect(employee).not.toHaveURL(/reports/);
    await expect(employee.getByRole('link', { name: 'Báo cáo' })).toHaveCount(0);
    expect((await apiAs(page.request, 'empIt', 'get', `/reports/tasks?from=${dueIn(-30)}&to=${dueIn(0)}`)).status()).toBe(403);
    await employee.context().close();
  });

  test('TC-UI-PLN-06 tao du an; con viec dang mo thi khong ket thuc duoc', async ({ page }) => {
    const name = `PW dự án ${Date.now()}`;
    await loginAs(page, 'mgrIt');
    await page.goto('/projects');
    await page.locator('.create-project').click();
    const form = page.locator('app-project-form');
    const pick = async (label: string, option: string) => {
      await form.locator('.field-stack', { hasText: label }).locator('.p-select').click();
      await page.locator('.p-select-option', { hasText: option }).first().click();
    };
    await form.locator('#project-name').fill(name);
    if (await form.getByText('Chọn phòng ban', { exact: true }).count()) await pick('Phòng ban', 'Công nghệ thông tin');
    await form.getByRole('button', { name: 'Tạo dự án' }).click();
    await expect(form).toHaveCount(0);
    const row = page.locator('.project-row', { hasText: name });
    await expect(row).toBeVisible();
    const projects = (await (await apiAs(page.request, 'mgrIt', 'get', '/projects?pageSize=100')).json()) as { items?: Array<{ id: string; name: string }> } | Array<{ id: string; name: string }>;
    const project = (Array.isArray(projects) ? projects : projects.items ?? []).find((p) => p.name === name)!;
    await createTask(page.request, `PW-PRJ-${Date.now()}`, { projectId: project.id }, 'mgrIt');
    await page.reload();
    await row.click();
    await page.getByRole('button', { name: 'Sửa dự án' }).click();
    await pick('Trạng thái', 'Hoàn thành');
    await form.getByRole('button', { name: 'Lưu thay đổi' }).click();
    await expect(form.locator('.validation-message')).toContainText('công việc');
    await shot(page, 'TC-UI-PLN-06');
    // Leaving with unsaved changes asks first.
    await page.keyboard.press('Escape');
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Bỏ thay đổi' }).click();
    await expect(form).toHaveCount(0);
  });

  test('TC-UI-PLN-07 quan tri khoi phuc cong viec da luu tru; truong phong khong co muc nay', async ({ page, browser }) => {
    const title = `PW-RST-${Date.now()}`, id = await createTask(page.request, title);
    expect((await apiAs(page.request, 'admin', 'post', `/tasks/${id}/archive`)).status()).toBe(204);
    expect((await apiAs(page.request, 'empIt', 'get', `/tasks/${id}`)).status()).toBe(404);
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${id}/restore`)).status()).toBe(403);
    await loginAs(page, 'admin');
    await page.goto('/admin/archived-tasks');
    await page.getByRole('searchbox', { name: 'Tìm công việc đã lưu trữ' }).fill(title);
    await page.getByRole('button', { name: 'Tìm', exact: true }).click();
    const row = page.locator('.row', { hasText: title });
    await row.getByRole('button', { name: /^Khôi phục/ }).click();
    await expect(page.locator('.saved-note')).toContainText('Đã khôi phục');
    await expect(row).toHaveCount(0);
    expect((await apiAs(page.request, 'empIt', 'get', `/tasks/${id}`)).status()).toBe(200);
    await shot(page, 'TC-UI-PLN-07');
    const manager = await (await browser.newContext()).newPage();
    await loginAs(manager, 'mgrIt');
    await manager.goto('/admin/archived-tasks');
    await expect(manager).toHaveURL(/\/dashboard/);
    await manager.context().close();
  });

  test('TC-UI-PLN-08 tac gia sua, xoa binh luan; cau tra loi van con; nguoi khac khong sua duoc', async ({ page }) => {
    const title = `PW-COR-${Date.now()}`, id = await createTask(page.request, title, { watcherIds: [await userId(page.request, 'watcher')] }, 'mgrIt');
    const posted = await apiAs(page.request, 'mgrIt', 'post', `/tasks/${id}/comments`, { content: 'Số liệu tháng 11' });
    const comment = (await posted.json()) as { id: string };
    await apiAs(page.request, 'empIt', 'post', `/tasks/${id}/comments`, { content: 'Đã nhận', parentCommentId: comment.id });
    expect((await apiAs(page.request, 'empIt', 'put', `/tasks/${id}/comments/${comment.id}`, { content: 'Sửa hộ', mentionedUserIds: [] })).status()).toBe(403);
    await loginAs(page, 'mgrIt');
    await openTask(page, title);
    const area = page.locator('app-task-comments'), own = area.locator('.comment').filter({ has: page.locator('.comment-content', { hasText: 'Số liệu tháng' }) });
    await own.getByRole('button', { name: 'Sửa', exact: true }).click();
    await area.locator('.correction textarea').fill('Số liệu tháng 12');
    await area.locator('.correction').getByRole('button', { name: 'Lưu', exact: true }).click();
    await expect(own.locator('.comment-content')).toHaveText('Số liệu tháng 12');
    await expect(own.locator('.edited')).toBeVisible();
    await own.getByRole('button', { name: 'Xóa', exact: true }).click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Xóa', exact: true }).click();
    await expect(area.locator('.deleted')).toHaveText('Bình luận đã bị xóa.');
    await expect(area).not.toContainText('Số liệu tháng 12');
    await expect(area.locator('.comment-content', { hasText: 'Đã nhận' })).toBeVisible();
    await shot(page, 'TC-UI-PLN-08');
  });
});
