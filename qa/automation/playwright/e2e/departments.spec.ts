import { test, expect } from '@playwright/test';
import { loginAs, shot } from '../fixtures/auth';

/**
 * TC-UI-DEPARTMENTS — /departments (so lieu that tu API; cac nut chua noi chuc nang).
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
    await expect(page.getByRole('button', { name: 'Xem chi tiết' }).first()).toBeVisible();
    await shot(page, 'TC-UI-DEP-01');
  });

  test('TC-UI-DEP-02 nut mau chua hoat dong (ghi nhan)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/departments');
    const btnAdd = page.getByRole('button', { name: 'Thêm phòng ban mẫu' });
    const btnView = page.getByRole('button', { name: 'Xem chi tiết' }).first();
    await expect(btnAdd).toBeVisible();
    await expect(btnView).toBeVisible();
    await btnAdd.click();
    await expect(page).toHaveURL(/\/departments/);
    await btnView.click();
    await expect(page).toHaveURL(/\/departments/);
    await shot(page, 'TC-UI-DEP-02');
  });
});
