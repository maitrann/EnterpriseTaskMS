import { test, expect } from '@playwright/test';
import { apiAs, createTask, dueIn, loginAs, shot, userId } from '../fixtures/auth';

/** TC-UI-SEARCH: forgiving search, similar titles and a task from one sentence (P3-11). */
const letters = () => Math.random().toString(36).replace(/[^a-z]/g, '').slice(0, 6).padEnd(6, 'q');

test.describe('TC-UI-SEARCH', () => {
  test.describe.configure({ timeout: 60_000 });

  test('TC-UI-SEA-01 go khong dau van ra viec co dau; go co dau thi dung dau', async ({ page }) => {
    const mark = letters();
    await createTask(page.request, `Sửa bàn họp ${mark}`, {}, 'mgrIt');
    await createTask(page.request, `Chốt bán hàng ${mark}`, {}, 'mgrIt');
    await loginAs(page, 'mgrIt');
    await page.goto('/dashboard');
    await page.getByRole('searchbox', { name: 'Tìm kiếm công việc' }).fill(`ban ${mark}`);
    await page.keyboard.press('Enter');
    await expect(page.locator('.task-item')).toHaveCount(2);
    await page.locator('.search-input').fill(`${mark} bàn`);
    await expect(page.locator('.task-item')).toHaveCount(1);
    await expect(page.locator('.task-item')).toContainText('Sửa bàn họp');
    await shot(page, 'TC-UI-SEA-01');
  });

  test('TC-UI-SEA-02 go sai mot chu thi duoc hoi, bam la mo dung viec', async ({ page }) => {
    const mark = letters(), title = `Khảo sát ${mark}`;
    await createTask(page.request, title, {}, 'mgrIt');
    await loginAs(page, 'mgrIt');
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(`khao sta ${mark}`)}`);
    const hint = page.locator('app-similar-tasks');
    await expect(hint).toContainText('Có phải bạn tìm');
    await shot(page, 'TC-UI-SEA-02');
    await hint.getByRole('button', { name: title }).click();
    await expect(page.locator('.drawer h2')).toContainText(title);
  });

  test('TC-UI-SEA-03 ten giong viec dang mo thi duoc bao, van tao duoc; khong lo viec cua nguoi khac', async ({ page }) => {
    const mark = letters(), title = `Đối chiếu công nợ nhà cung cấp ${mark}`;
    await createTask(page.request, title, { assigneeId: await userId(page.request, 'mgrIt') }, 'mgrIt');
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const modal = page.locator('app-task-create-modal');
    await modal.locator('#task-title').fill(`doi chieu cong no nha cung cap ${mark}`);
    const link = modal.locator('app-similar-tasks a');
    await expect(link).toHaveText(title);
    await expect(link).toHaveAttribute('target', '_blank');
    await shot(page, 'TC-UI-SEA-03');
    await modal.locator('#task-title').fill(`Việc khác hẳn ${mark}`);
    await expect(modal.locator('app-similar-tasks .similar')).toHaveCount(0);
    const other = await apiAs(page.request, 'empIt', 'get', `/tasks/similar?mode=duplicate&text=${encodeURIComponent(title)}`);
    expect(await other.json()).toEqual([]);
  });

  test('TC-UI-SEA-04 tao viec tu mot cau; cho chua ro thi hoi', async ({ page }) => {
    const mark = letters(), person = (await (await apiAs(page.request, 'mgrIt', 'get', '/tasks/form-options')).json()).users.find((user: { id: string }) => !!user.id) as { id: string; label: string };
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const modal = page.locator('app-task-create-modal'), quick = modal.locator('#quick-task');
    await quick.fill(`kiểm kê ${mark} cho ${person.label}, 3 ngày nữa, gấp`);
    await quick.press('Enter');
    await expect(modal.locator('#task-title')).toHaveValue(new RegExp(`^Kiểm kê ${mark} cho`));
    await expect(modal.locator('#due-date')).toHaveValue(dueIn(3));
    await expect(modal.locator('.field-stack', { hasText: 'Mức ưu tiên' })).toContainText('Cao');
    await expect(modal.locator('.validation-message')).toContainText('người xử lý chính'); // "cho" alone assigns nobody
    await modal.locator('.choices button').first().click();
    await expect(modal.locator('.quick [role=status]')).toContainText('người xử lý');
    await shot(page, 'TC-UI-SEA-04');
    const found = async () => (await (await apiAs(page.request, 'mgrIt', 'get', `/tasks?search=${mark}`)).json()).items as Array<{ priorityId: number; dueDate: string; assigneeId: string }>;
    expect(await found()).toHaveLength(0);
    await modal.locator('.modal-footer').getByRole('button', { name: 'Tạo công việc' }).click();
    await expect(modal).toHaveCount(0);
    const [saved] = await found();
    expect(saved).toMatchObject({ priorityId: 3 });
    expect(saved.dueDate).toContain(dueIn(3));
    expect(saved.assigneeId).toBeTruthy();
  });

  test('TC-UI-SEA-05 o chon nguoi tim duoc khi go khong dau', async ({ page }) => {
    const users = (await (await apiAs(page.request, 'mgrIt', 'get', '/tasks/form-options')).json()).users as Array<{ label: string }>;
    const marked = users.find((user) => user.label.normalize('NFD') !== user.label)!.label;
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    await page.locator('app-task-create-modal .field-stack', { hasText: 'Người xử lý chính' }).locator('.p-select').click();
    await page.locator('.p-select-overlay input').fill(marked.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase());
    await expect(page.locator('.p-select-option', { hasText: marked }).first()).toBeVisible();
  });
});
