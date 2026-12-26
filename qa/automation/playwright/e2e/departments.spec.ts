import { test, expect } from '@playwright/test';
import { loginAs, shot } from '../fixtures/auth';

/**
 * TC-UI-DEPARTMENTS — /departments (so lieu that tu API).
 * Nguon: ../../test-cases/ui/TC-UI-DEPARTMENTS.md | Selector: ../SELECTORS.md
 * Luu y: quan ly phong ban THAT o /admin/departments (xem admin.spec.ts).
 */
test.describe('TC-UI-DEPARTMENTS', () => {
  test('TC-UI-DEP-01 hien thi bo cuc phong ban', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/departments');
    await expect(page.getByText('Phòng ban và cơ cấu', { exact: true })).toBeVisible();
    await expect(page.locator('.department-card').first()).toBeVisible();
    await expect(page.locator('.summary-strip')).toBeVisible();
    await expect(page.getByText('Thành viên').first()).toBeVisible();
    await expect(page.locator('.department-card').getByText('Đang mở').first()).toBeVisible();
    await expect(page.getByText('Đã hoàn tất').first()).toBeVisible();
    await expect(page.getByText('Đầu mối').first()).toBeVisible();
    await expect(page.getByText('Tỷ lệ hoàn tất').first()).toBeVisible();
    await expect(page.getByRole('link', { name: /^Xem công việc của/ }).first()).toBeVisible();
    await shot(page, 'TC-UI-DEP-01');
  });

  test('TC-UI-DEP-02 mo cong viec cua phong ban', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/departments');
    await expect(page.getByRole('link', { name: 'Quản lý phòng ban' })).toHaveCount(0); // admin only
    await page.getByRole('link', { name: /^Xem công việc của/ }).first().click();
    await expect(page).toHaveURL(/\/tasks\?departmentId=\d+&view=all/);
    await expect(page.locator('app-task-card').first()).toBeVisible({ timeout: 20_000 });
    await shot(page, 'TC-UI-DEP-02');
  });

  test('TC-UI-DEP-03 admin mo man quan tri phong ban', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/departments');
    await page.getByRole('link', { name: 'Quản lý phòng ban' }).click();
    await expect(page).toHaveURL(/\/admin\/departments/);
    await shot(page, 'TC-UI-DEP-03');
  });
});
