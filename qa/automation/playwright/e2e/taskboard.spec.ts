import { test, expect } from '@playwright/test';
import { loginAs, shot, ensureSeedTasks } from '../fixtures/auth';

async function pickSelect(page: any, labelText: string, optionName?: string) {
  const field = page.locator('label.field-label', { hasText: labelText }).locator('xpath=..');
  await field.locator('app-custom-select .p-select').click();
  const overlay = page.locator('.p-select-overlay').last();
  await overlay.waitFor({ state: 'visible' });
  if (optionName) await overlay.locator('.p-select-option', { hasText: optionName }).first().click();
  else await overlay.locator('.p-select-option').first().click();
}

/**
 * TC-UI-TASKBOARD — /tasks (Kanban).
 * Nguon: ../../test-cases/ui/TC-UI-TASKBOARD.md | Selector/bay: ../SELECTORS.md
 * Luu y: canEditTask gate theo PHONG BAN, khong theo permission (xem TB-09).
 */
test.describe('TC-UI-TASKBOARD', () => {
  test.beforeAll(async ({ request }) => {
    await ensureSeedTasks(request);
  });

  test('TC-UI-TB-01 hien thi bang + tong so', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await expect(page.getByText('Trung tâm điều phối')).toBeVisible();
    await expect(page.locator('.search-input')).toBeVisible();
    await expect(page.locator('.result-pill')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Tạo công việc' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Xóa bộ lọc' })).toBeVisible();
    await expect(page.locator('.board')).toBeVisible();
    await expect(page.locator('.page-controls')).toContainText('Trang 1');
    await shot(page, 'TC-UI-TB-01');
  });

  test('TC-UI-TB-02 trang thai loading / rong', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?search=__khong_ton_tai__zzz');
    await expect(page.getByText('Không có công việc phù hợp với bộ lọc.')).toBeVisible();
    await expect(page.getByText('Khung này đang trống theo bộ lọc hiện tại.').first()).toBeVisible();
    await shot(page, 'TC-UI-TB-02');
  });

  test('TC-UI-TB-03 tim kiem (debounce 300ms)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await page.locator('.search-input').fill('PW');
    await page.waitForTimeout(400);
    await expect(page).toHaveURL(/search=PW/);
    await shot(page, 'TC-UI-TB-03');
  });

  test('TC-UI-TB-04 loc + sap xep (server filters)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    const sortSelect = page.locator('label').filter({ hasText: 'Sắp xếp' }).locator('select');
    await sortSelect.selectOption('dueDate');
    const dirSelect = page.locator('label').filter({ hasText: 'Thứ tự' }).locator('select');
    await dirSelect.selectOption('asc');
    await expect(page).toHaveURL(/sort=dueDate/);
    await expect(page).toHaveURL(/direction=asc/);
    await expect(page.locator('.page-controls')).toContainText('Trang 1');
    await shot(page, 'TC-UI-TB-04');
  });

  test('TC-UI-TB-05 phan trang + so dong', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    const pageSizeSelect = page.locator('.page-controls select');
    await pageSizeSelect.selectOption('10');
    await expect(page.locator('.page-controls button', { hasText: 'Trang trước' })).toBeDisabled();
    await expect(page.locator('.page-controls')).toContainText('Trang 1');
    await shot(page, 'TC-UI-TB-05');
  });

  test('TC-UI-TB-06 khoi phuc trang thai qua URL', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?pageSize=10&sort=dueDate&direction=asc');
    const pageSizeSelect = page.locator('.page-controls select');
    const sortSelect = page.locator('label').filter({ hasText: 'Sắp xếp' }).locator('select');
    const dirSelect = page.locator('label').filter({ hasText: 'Thứ tự' }).locator('select');
    await expect(pageSizeSelect).toHaveValue('10');
    await expect(sortSelect).toHaveValue('dueDate');
    await expect(dirSelect).toHaveValue('asc');
    await page.reload();
    await expect(pageSizeSelect).toHaveValue('10');
    await expect(sortSelect).toHaveValue('dueDate');
    await expect(dirSelect).toHaveValue('asc');
    await shot(page, 'TC-UI-TB-06');
  });

  test('TC-UI-TB-07 xoa bo loc', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?search=abc');
    await page.getByRole('button', { name: 'Xóa bộ lọc' }).click();
    await expect(page.locator('.search-input')).toHaveValue('');
    await expect(page).not.toHaveURL(/search=abc/);
    await shot(page, 'TC-UI-TB-07');
  });

  test('TC-UI-TB-08 keo-tha doi trang thai (mgrIt, cung phong)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    const taskCard = page.locator('#task-column-2 .task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(taskCard).toBeVisible();
    await taskCard.scrollIntoViewIfNeeded();

    const targetColumn = page.locator('#task-column-3');
    await expect(targetColumn).toBeVisible();

    const b1 = await taskCard.boundingBox();
    const b2 = await targetColumn.boundingBox();
    expect(b1).not.toBeNull();
    expect(b2).not.toBeNull();

    const startX = b1!.x + b1!.width / 2;
    const startY = b1!.y + 30;
    const targetX = b2!.x + b2!.width / 2;
    const targetY = b1!.y + 30;

    await page.mouse.move(startX, startY);
    await page.mouse.down();
    await page.mouse.move(startX + 10, startY + 5, { steps: 5 });
    await page.waitForTimeout(100);
    await page.mouse.move(targetX, targetY, { steps: 25 });
    await page.waitForTimeout(200);
    await page.mouse.up();

    await expect(page.locator('.transition-note')).toBeVisible();
    await expect(page.locator('.transition-note')).toContainText('Đã chuyển trạng thái');
    await shot(page, 'TC-UI-TB-08');
  });

  test('TC-UI-TB-09 watcher: FE cho keo nhung API chan / khong tao', async ({ page }) => {
    await loginAs(page, 'watcher');
    await page.goto('/tasks?view=all');
    const taskCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(taskCard).toBeVisible();
    await taskCard.scrollIntoViewIfNeeded();

    const targetColumn = page.locator('#task-column-3');
    await expect(targetColumn).toBeVisible();

    const b1 = await taskCard.boundingBox();
    const b2 = await targetColumn.boundingBox();
    expect(b1).not.toBeNull();
    expect(b2).not.toBeNull();

    const startX = b1!.x + b1!.width / 2;
    const startY = b1!.y + 30;
    const targetX = b2!.x + b2!.width / 2;
    const targetY = b1!.y + 30;

    await page.mouse.move(startX, startY);
    await page.mouse.down();
    await page.mouse.move(startX + 10, startY + 5, { steps: 5 });
    await page.waitForTimeout(100);
    await page.mouse.move(targetX, targetY, { steps: 25 });
    await page.waitForTimeout(200);
    await page.mouse.up();

    // Assert API rejection / error message on transition
    await expect(page.locator('.transition-note')).toBeVisible();
    await expect(page.locator('.transition-note')).toContainText('Bạn không có quyền');

    // Reload and assert task did NOT move
    await page.reload();
    await expect(page.locator('#task-column-3').locator('.task-item', { hasText: 'PW-TASK-001' })).toHaveCount(0);

    // Watcher tries to create task -> 403
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    await page.locator('#task-title').fill('Watcher test task');
    await pickSelect(page, 'Loại công việc');
    await pickSelect(page, 'Phòng ban phụ trách');
    await pickSelect(page, 'Người xử lý chính');

    const createBtn = page.locator('.modal-footer').getByRole('button', { name: 'Tạo công việc' });
    await createBtn.click();
    await expect(page.locator('.modal-footer [role="alert"]')).toBeVisible();
    await expect(page.locator('.modal-footer [role="alert"]')).toContainText('Bạn không có quyền');
    await shot(page, 'TC-UI-TB-09');
  });

  test('TC-UI-TB-10 phan vung theo scope (mgrHr khong thay task IT)', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/tasks');
    await expect(page.locator('.board')).toBeVisible();
    await expect(page.locator('.task-item').filter({ hasText: 'PW-TASK-001' })).toHaveCount(0);
    await shot(page, 'TC-UI-TB-10');
  });
});
