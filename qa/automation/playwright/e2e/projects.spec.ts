import { test, expect } from '@playwright/test';
import { loginAs, shot, ensureSeedTasks } from '../fixtures/auth';

/**
 * TC-UI-PROJECTS — /projects.
 * Nguon: ../../test-cases/ui/TC-UI-PROJECTS.md | Selector: ../SELECTORS.md
 */
test.describe('TC-UI-PROJECTS', () => {
  test.beforeAll(async ({ request }) => {
    await ensureSeedTasks(request);
  });

  test('TC-UI-PRJ-01 hien thi danh sach du an', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/projects');
    await expect(page.getByText('Phân hệ dự án', { exact: true })).toBeVisible();
    await expect(page.locator('.project-row').first()).toBeVisible();
    await expect(page.locator('.ds-muted-text').first()).toContainText('phần công việc đã tải');
    await shot(page, 'TC-UI-PRJ-01');
  });

  test('TC-UI-PRJ-02 loc theo phong ban / trang thai', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/projects');
    const statusSelect = page.locator('label').filter({ hasText: 'Trạng thái' }).locator('select');
    await statusSelect.selectOption('planning');
    await expect(page.locator('.project-row')).toContainText(['PW-PRJ-EMPTY']);
    await shot(page, 'TC-UI-PRJ-02');
  });

  test('TC-UI-PRJ-03 xem chi tiet du an', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.goto('/projects');
    await page.locator('.project-row').filter({ hasText: 'PW-PRJ-01' }).click();
    await expect(page.getByText('Tiến độ dự án', { exact: true })).toBeVisible();
    await expect(page.getByText('Công việc đang mở', { exact: true })).toBeVisible();
    await expect(page.getByText('Trễ hạn', { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Công việc thuộc dự án' })).toBeVisible();
    await expect(page.locator('.task-table')).toBeVisible();
    await shot(page, 'TC-UI-PRJ-03');
  });

  test('TC-UI-PRJ-04 mo task tu du an', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.goto('/projects');
    await page.locator('.project-row').filter({ hasText: 'PW-PRJ-01' }).click();
    await page.locator('.task-row').first().click();
    await expect(page.getByRole('heading', { name: 'Thao tác công việc' })).toBeVisible();
    await shot(page, 'TC-UI-PRJ-04');
  });

  test('TC-UI-PRJ-05 du an rong', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/projects');
    await page.locator('.project-row').filter({ hasText: 'PW-PRJ-EMPTY' }).click();
    await expect(page.getByText('Dự án chưa có công việc')).toBeVisible();
    await expect(page.getByText('Tạo công việc mới và chọn dự án này trong form công việc.')).toBeVisible();
    await shot(page, 'TC-UI-PRJ-05');
  });

  test('TC-UI-PRJ-06 mau han xu ly', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    await page.goto('/projects');
    await page.locator('.project-row').filter({ hasText: 'PW-PRJ-01' }).click();
    const taskDue = page.locator('.task-due').first();
    await expect(taskDue).toBeVisible();
    const classList = await taskDue.getAttribute('class');
    expect(classList).toMatch(/overdue|normal/);
    await shot(page, 'TC-UI-PRJ-06');
  });
});
