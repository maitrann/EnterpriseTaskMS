import { test, expect, type Page } from '@playwright/test';
import { apiAs, loginAs, shot, API_BASE } from '../fixtures/auth';

/** TC-UI-ACCOUNTS (P3-08): accounts are created here, so run it only against throw-away data. */
async function signIn(page: Page, email: string, password: string) {
  await page.goto('/login');
  await page.locator('#login-email').fill(email);
  await page.locator('#login-password').fill(password);
  // The server allows 10 sign-ins a minute, shared with the other files.
  await expect(async () => {
    const answer = page.waitForResponse((r) => r.url().endsWith('/auth/login') && r.request().method() === 'POST');
    await page.getByRole('button', { name: 'Đăng nhập vào dashboard' }).click();
    expect((await answer).status()).not.toBe(429);
  }).toPass({ intervals: [10_000], timeout: 80_000 });
}

test.describe('TC-UI-ACCOUNTS', () => {
  test.describe.configure({ timeout: 240_000 });

  test('TC-UI-ACC-01 tao tai khoan, tu doi mat khau, quan tri dat lai', async ({ page, browser }) => {
    const email = `pw.${Date.now()}@etms.local`, name = `PW Người Mới ${Date.now()}`, own = 'mat-khau-tu-dat-1', reset = 'mat-khau-dat-lai-2';
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.getByRole('button', { name: 'Tạo tài khoản' }).click();
    const form = page.locator('app-user-form');
    await form.locator('#user-email').fill(email);
    await form.locator('#user-name').fill(name);
    const temporary = await form.locator('#user-password').inputValue();
    expect(temporary.length).toBeGreaterThanOrEqual(12);
    await form.getByRole('button', { name: 'Tạo tài khoản' }).click();
    await expect(form).toHaveCount(0);
    await expect(page.locator('.notice.success')).toContainText(email);
    await expect(page.locator('body')).not.toContainText(temporary);

    const context = await browser.newContext(), user = await context.newPage();
    await signIn(user, email, temporary);
    // Nothing else opens before the temporary password is replaced.
    await expect(user).toHaveURL(/\/first-password/);
    await user.goto('/tasks');
    await expect(user).toHaveURL(/\/first-password/);
    const change = user.locator('app-change-password');
    const fill = async (current: string) => { await user.fill('#password-current', current); await user.fill('#password-next', own); await user.fill('#password-again', own); };
    await fill('sai-mat-khau');
    await change.locator('button[type=submit]').click();
    await expect(change.getByRole('alert')).toContainText('Mật khẩu hiện tại chưa đúng.');
    await fill(temporary);
    await change.locator('button[type=submit]').click();
    await expect(user).toHaveURL(/\/dashboard/);
    await expect(user.locator('.kpi-grid strong').first()).toBeVisible();
    await shot(user, 'TC-UI-ACC-01');
    // Later changes start from the user menu.
    await user.locator('.user-card').click();
    await user.getByRole('button', { name: 'Đổi mật khẩu' }).click();
    await user.fill('#password-current', own); await user.fill('#password-next', own + 'x'); await user.fill('#password-again', own + 'x');
    await change.locator('button[type=submit]').click();
    await expect(change.getByRole('status')).toContainText('Đã đổi mật khẩu.');
    await context.close();

    // The administrator sets a new one; the person's own no longer works.
    await page.locator('.toolbar input[type="search"]').fill(email);
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    await page.locator('tr', { hasText: email }).getByRole('button', { name: 'Đặt lại mật khẩu' }).click();
    await form.locator('#user-password').fill(reset);
    await form.getByRole('button', { name: 'Đặt mật khẩu' }).click();
    await expect(form).toHaveCount(0);
    const again = await (await browser.newContext()).newPage();
    await signIn(again, email, own + 'x');
    await expect(again.locator('.error-box')).toBeVisible();
    await signIn(again, email, reset);
    await expect(again).toHaveURL(/\/first-password/);
    await again.context().close();
  });

  test('TC-UI-ACC-02 email trung bi tu choi; nguoi khong phai quan tri khong tao duoc', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.getByRole('button', { name: 'Tạo tài khoản' }).click();
    const form = page.locator('app-user-form');
    await form.locator('#user-email').fill('qa.watcher@etms.local');
    await form.locator('#user-name').fill('Trùng email');
    await form.getByRole('button', { name: 'Tạo tài khoản' }).click();
    await expect(form.getByRole('alert')).toContainText('Email này đã có tài khoản.');
    await expect(form.locator('#user-name')).toHaveValue('Trùng email');
    const body = { email: 'pw.no@etms.local', fullName: 'Không được', roleId: 1, password: 'mat-khau-123' };
    expect((await apiAs(page.request, 'mgrIt', 'post', '/users', body)).status()).toBe(403);
    expect((await page.request.post(`${API_BASE}/users`, { data: body })).status()).toBe(401);
    await shot(page, 'TC-UI-ACC-02');
  });
});
