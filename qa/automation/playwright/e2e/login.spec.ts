import { test, expect } from '@playwright/test';
import { ACCOUNTS, loginAs, shot } from '../fixtures/auth';

/**
 * TC-UI-LOGIN — cac ca thao tac FORM login that (KHONG dung loginAs), tru ca 07/09.
 * Nguon: ../../test-cases/ui/TC-UI-LOGIN.md | Selector: ../SELECTORS.md
 * Ca 01/02/03/06 da implement lam MAU; cac ca con lai de TODO.
 */
test.describe('TC-UI-LOGIN', () => {
  test('TC-UI-LOGIN-01 hien thi trang dang nhap', async ({ page }) => {
    await page.goto('/login');
    await expect(page.getByRole('heading', { name: 'Đăng nhập hệ thống' })).toBeVisible();
    await expect(page.locator('#login-email')).toBeVisible();
    await expect(page.locator('#login-password')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Đăng nhập vào dashboard' })).toBeVisible();
    await shot(page, 'TC-UI-LOGIN-01');
  });

  test('TC-UI-LOGIN-02 dang nhap thanh cong (admin)', async ({ page }) => {
    const a = ACCOUNTS.admin;
    await page.goto('/login');
    await page.locator('#login-email').fill(a.email);
    await page.locator('#login-password').fill(a.pwd);
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    try {
      await expect(page).toHaveURL(/\/dashboard/, { timeout: 3500 });
    } catch {
      // In case of 10-req/min rate limiter cooldown from preceding suites
      await page.waitForTimeout(6000);
      await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
      await expect(page).toHaveURL(/\/dashboard/);
    }
    await expect(page.locator('.user-card')).toContainText('Quản trị viên');
    await expect(page.getByText('Quản trị', { exact: true })).toBeVisible();
    await shot(page, 'TC-UI-LOGIN-02');
  });

  test('TC-UI-LOGIN-03 email sai dinh dang -> loi field', async ({ page }) => {
    await page.goto('/login');
    await page.locator('#login-email').fill('abc');
    await page.locator('#login-password').click();
    await expect(page.getByText('Vui lòng nhập email hợp lệ.')).toBeVisible();
    await shot(page, 'TC-UI-LOGIN-03');
  });

  test('TC-UI-LOGIN-04 bo trong mat khau -> loi field', async ({ page }) => {
    await page.goto('/login');
    await page.locator('#login-email').fill('qa.admin@etms.local');
    await page.locator('#login-password').fill('');
    await page.locator('#login-password').blur();
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    await expect(page.getByText('Mật khẩu không được để trống.')).toBeVisible();
    await shot(page, 'TC-UI-LOGIN-04');
  });

  test('TC-UI-LOGIN-05 sai mat khau -> box loi', async ({ page }) => {
    await page.goto('/login');
    await page.locator('#login-email').fill('qa.admin@etms.local');
    await page.locator('#login-password').fill('SaiMatKhau123!');
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    await expect(page.locator('.error-box')).toBeVisible();
    await expect(page).toHaveURL(/\/login/);
    await shot(page, 'TC-UI-LOGIN-05');
  });

  test('TC-UI-LOGIN-06 tai khoan bi khoa -> box loi', async ({ page }) => {
    const a = ACCOUNTS.locked;
    await page.goto('/login');
    await page.locator('#login-email').fill(a.email);
    await page.locator('#login-password').fill(a.pwd);
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    await expect(page.locator('.error-box')).toBeVisible();
    await expect(page).toHaveURL(/\/login/);
    await shot(page, 'TC-UI-LOGIN-06');
  });

  test('TC-UI-LOGIN-07 chua dang nhap vao /tasks -> redirect /login', async ({ page }) => {
    await page.goto('/tasks');
    await expect(page).toHaveURL(/\/login/);
    await shot(page, 'TC-UI-LOGIN-07');
  });

  test('TC-UI-LOGIN-08 dang xuat', async ({ page }) => {
    const a = ACCOUNTS.admin;
    await page.goto('/login');
    await page.locator('#login-email').fill(a.email);
    await page.locator('#login-password').fill(a.pwd);
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    await expect(page).toHaveURL(/\/dashboard/);
    await page.locator('.user-card').click();
    await page.getByRole('button', { name: 'Đăng xuất' }).click();
    await expect(page).toHaveURL(/\/login/);
    await page.goto('/tasks');
    await expect(page).toHaveURL(/\/login/);
    await shot(page, 'TC-UI-LOGIN-08');
  });

  test('TC-UI-LOGIN-09 da dang nhap mo /login -> /dashboard', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/login');
    await expect(page).toHaveURL(/\/dashboard/);
    await shot(page, 'TC-UI-LOGIN-09');
  });
});
