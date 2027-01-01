import { test, expect } from '@playwright/test';
import { apiAs, createTask, dueIn, loginAs, shot, userId } from '../fixtures/auth';

/** TC-UI-SUGGESTIONS: rule-based advice (P3-10). It explains itself, fills the form on request and saves nothing by itself. */
test.describe('TC-UI-SUGGESTIONS', () => {
  test.describe.configure({ timeout: 60_000 });

  test('TC-UI-SUG-01 chi tiet neu nguy co tre va ly do; viec xong thi khong con', async ({ page }) => {
    const stamp = Date.now(), title = `PW-RISK-${stamp}`;
    const first = await createTask(page.request, `PW-RISK-A-${stamp}`, { dueDate: dueIn(9) }, 'mgrIt');
    const id = await createTask(page.request, title, { startDate: dueIn(0), dueDate: dueIn(1) }, 'mgrIt');
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${id}/dependencies`, { dependsOnId: first })).ok()).toBeTruthy();
    await loginAs(page, 'mgrIt');
    await page.goto(`/tasks?taskId=${id}`);
    const risk = page.locator('app-task-risk');
    await expect(risk).toContainText('Nguy cơ trễ cao');
    await expect(risk.locator('li')).toContainText(['Còn phải chờ 1 việc khác', 'Chỉ còn 1 ngày', '1 việc phải chờ có hạn muộn hơn việc này']);
    await shot(page, 'TC-UI-SUG-01');
    // Removing the cause changes the answer at once.
    await page.locator('app-task-dependencies .remove').click();
    await expect(risk).toContainText('Chưa thấy dấu hiệu trễ');
    for (const statusId of [3, 5]) expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${id}/status`, { statusId })).ok()).toBeTruthy();
    await page.reload();
    await expect(page.locator('.drawer h2')).toContainText(title);
    await expect(page.locator('app-task-dependencies')).toContainText('Không phải chờ việc nào');
    await expect(risk.locator('.risk')).toHaveCount(0);
  });

  test('TC-UI-SUG-02 tong quan liet ke viec co the tre, mo dung viec', async ({ page }) => {
    const title = `PW-ATRISK-${Date.now()}`;
    const first = await createTask(page.request, `${title}-A`, { dueDate: dueIn(9) }, 'mgrIt');
    const id = await createTask(page.request, title, { startDate: dueIn(0), dueDate: dueIn(0) }, 'mgrIt');
    expect((await apiAs(page.request, 'mgrIt', 'post', `/tasks/${id}/dependencies`, { dependsOnId: first })).ok()).toBeTruthy();
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    const row = page.locator('app-at-risk-panel li', { hasText: title });
    await expect(row).toContainText('Hạn là hôm nay');
    await shot(page, 'TC-UI-SUG-02');
    await row.getByRole('link').click();
    await expect(page.locator('.drawer h2')).toContainText(title);
  });

  test('TC-UI-SUG-03 goi y dien vao form, nguoi dung luu moi co hieu luc', async ({ page }) => {
    const title = `PW-SUG-${Date.now()}`;
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const modal = page.locator('app-task-create-modal'), advice = modal.locator('app-task-suggestions');
    const pick = async (label: string, option: string) => {
      await modal.locator('.field-stack', { hasText: label }).locator('.p-select').first().click();
      await page.locator('.p-select-option', { hasText: option }).first().click();
    };
    await modal.locator('#task-title').fill(title);
    await expect(advice).toContainText('Chọn phòng ban phụ trách để có gợi ý');
    await pick('Phòng ban phụ trách', 'Công nghệ thông tin');
    await pick('Loại công việc', 'Vận hành');
    await modal.locator('#due-date').fill(dueIn(1));
    await expect(advice.getByRole('button', { name: 'Đặt ưu tiên Cao' })).toBeVisible();
    const person = advice.locator('li').first(), name = (await person.locator('b').innerText()).trim();
    await person.getByRole('button', { name: /^Chọn / }).click();
    await advice.getByRole('button', { name: 'Đặt ưu tiên Cao' }).click();
    await expect(advice.locator('em')).toHaveCount(2);
    await expect(modal.locator('.field-stack', { hasText: 'Người xử lý chính' })).toContainText(name);
    await advice.scrollIntoViewIfNeeded();
    await shot(page, 'TC-UI-SUG-03');
    const found = async () => (await (await apiAs(page.request, 'mgrIt', 'get', `/tasks?search=${title}`)).json()).items as Array<{ priorityId: number; assigneeId: string }>;
    expect(await found()).toHaveLength(0);
    await modal.locator('.modal-footer').getByRole('button', { name: 'Tạo công việc' }).click();
    await expect(modal).toHaveCount(0);
    const [saved] = await found();
    expect(saved.priorityId).toBe(3);
    expect(saved.assigneeId).toBeTruthy();
  });

  test('TC-UI-SUG-04 nhan vien khong thay goi y nguoi nhan, ke ca khi goi thang API', async ({ page }) => {
    await loginAs(page, 'empIt');
    await page.goto('/tasks?view=all');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const modal = page.locator('app-task-create-modal'), advice = modal.locator('app-task-suggestions');
    await modal.locator('#due-date').fill(dueIn(1));
    await expect(advice).toContainText('Nên đặt mức ưu tiên');
    await expect(advice).not.toContainText('Nên giao cho');
    await expect(advice).not.toContainText('Chọn phòng ban phụ trách');
    const task = await createTask(page.request, `PW-SUG-API-${Date.now()}`);
    const departmentId = (await (await apiAs(page.request, 'empIt', 'get', `/tasks/${task}`)).json()).departmentId as number;
    const body = await (await apiAs(page.request, 'empIt', 'get', `/tasks/suggestions?departmentId=${departmentId}&taskId=${task}`)).json();
    expect(body.assignees).toBeNull();
    const other = await createTask(page.request, `PW-SUG-HID-${Date.now()}`, { assigneeId: await userId(page.request, 'mgrIt') });
    expect((await apiAs(page.request, 'empIt', 'get', `/tasks/${other}/risk`)).status()).toBe(404);
  });
});
