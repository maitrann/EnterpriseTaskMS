import { test, expect } from '@playwright/test';
import { type Page } from '@playwright/test';
import { loginAs, shot, loginViaApi, dueIn, ACCOUNTS, API_BASE } from '../fixtures/auth';

/** Tim dong phong ban theo ten, lat qua cac trang cua bang (PrimeNG paginator). */
async function findDepartmentRow(page: Page, name: string) {
  const row = page.locator('tr', { hasText: name }).first();
  const next = page.locator('.p-paginator-next');
  for (let i = 0; i < 20; i++) {
    if (await row.isVisible()) return row;
    if ((await next.count()) === 0 || (await next.isDisabled())) break;
    await next.click();
  }
  await expect(row, `tim thay phong "${name}" trong bang`).toBeVisible();
  return row;
}

/**
 * TC-UI-ADMIN — /admin/users + /admin/departments (admin-only).
 * Nguon: ../../test-cases/ui/TC-UI-ADMIN.md | Selector: ../SELECTORS.md
 * Dung role admin (qa.admin). Notice: .notice.success / .notice.error.
 */
test.describe('TC-UI-ADMIN-USERS', () => {
  test('TC-UI-ADM-01 hien thi bang user', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await expect(page.locator('.ds-hero-title')).toContainText('Người dùng và phân quyền');
    await expect(page.locator('.summary-strip')).toContainText('Tổng người dùng');
    await expect(page.locator('.summary-strip')).toContainText('Đang hoạt động');
    await expect(page.locator('.summary-strip')).toContainText('Đã khóa');
    await expect(page.locator('.admin-prime-table th').first()).toContainText('Người dùng');
    await expect(page.locator('.self-pill')).toContainText('Đang đăng nhập');
    await expect(page.locator('p-tag').first()).toBeVisible();
    await shot(page, 'TC-UI-ADM-01');
  });

  test('TC-UI-ADM-02 tim kiem + loc trang thai', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.locator('.toolbar input[type="search"]').fill('NONEXISTENT_USER_XYZ');
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    await expect(page.locator('.empty-table')).toContainText('Không có người dùng phù hợp với bộ lọc hiện tại.');
    await page.locator('.toolbar input[type="search"]').fill('qa.watcher');
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    await expect(page.locator('.user-cell').first()).toContainText('qa.watcher@etms.local');
    await shot(page, 'TC-UI-ADM-02');
  });

  test('TC-UI-ADM-03 khoa / mo khoa user', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.locator('.toolbar input[type="search"]').fill('qa.watcher');
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    const row = page.locator('tr').filter({ hasText: 'qa.watcher@etms.local' });
    await expect(row).toBeVisible();

    const lockBtn = row.getByRole('button', { name: 'Khóa' });
    const unlockBtn = row.getByRole('button', { name: 'Mở khóa' });

    if (await lockBtn.count() > 0) {
      await lockBtn.click();
      await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Khóa tài khoản', exact: true }).click();
      await expect(page.locator('.notice.success')).toBeVisible();
      await expect(row.locator('p-tag')).toContainText('Đã khóa');
      await row.getByRole('button', { name: 'Mở khóa' }).click();
      await expect(page.locator('.notice.success')).toBeVisible();
      await expect(row.locator('p-tag')).toContainText('Đang hoạt động');
      await loginViaApi(page.request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd, true);
    } else if (await unlockBtn.count() > 0) {
      await unlockBtn.click();
      await expect(page.locator('.notice.success')).toBeVisible();
      await expect(row.locator('p-tag')).toContainText('Đang hoạt động');
      await loginViaApi(page.request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd, true);
    }
    await shot(page, 'TC-UI-ADM-03');
  });

  test('TC-UI-ADM-04 khong thao tac tren chinh minh', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    const selfRow = page.locator('tr').filter({ has: page.locator('.self-pill') });
    await expect(selfRow).toContainText('Đang đăng nhập');
    // Own details may be corrected; locking yourself out or resetting your own password here may not.
    await expect(selfRow.getByRole('button', { name: 'Sửa' })).toBeEnabled();
    await expect(selfRow.getByRole('button', { name: 'Khóa' })).toBeDisabled();
    await expect(selfRow.getByRole('button', { name: 'Đặt lại mật khẩu' })).toHaveCount(0);
    const buttons = selfRow.locator('.management-cell button');
    const btnCount = await buttons.count();
    for (let i = 0; i < btnCount; i++) {
      await expect(buttons.nth(i)).toBeDisabled();
    }
    await shot(page, 'TC-UI-ADM-04');
  });

  test('TC-UI-ADM-05 gan / go role', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.locator('.toolbar input[type="search"]').fill('qa.watcher');
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    const row = page.locator('tr').filter({ hasText: 'qa.watcher@etms.local' });
    await expect(row).toBeVisible();
    await expect(row.locator('.chip').first()).toBeVisible();

    const roleCell = row.locator('.management-cell').first();
    const select = roleCell.locator('.p-select');
    await select.click();
    const opt = page.locator('.p-select-overlay .p-select-option').first();
    await expect(opt, 'dropdown role phai co it nhat 1 option').toBeVisible();
    const optText = (await opt.textContent())?.trim() ?? '';
    await opt.click();
    await roleCell.locator('button', { hasText: 'Gán' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();

    // Role vua gan PHAI xuat hien thanh chip
    const addedChip = roleCell.locator('.chip').filter({ hasText: optText });
    await expect(addedChip.first()).toBeVisible();
    // Cleanup: go lai de qa.watcher giu role goc
    await addedChip.locator('button').first().click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Gỡ vai trò', exact: true }).click();
    await expect(addedChip).toHaveCount(0);
    await loginViaApi(page.request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd, true);
    await shot(page, 'TC-UI-ADM-05');
  });

  test('TC-UI-ADM-06 gan / go department scope', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/users');
    await page.locator('.toolbar input[type="search"]').fill('qa.watcher');
    await page.locator('.toolbar button', { hasText: 'Áp dụng' }).click();
    const row = page.locator('tr').filter({ hasText: 'qa.watcher@etms.local' });
    await expect(row).toBeVisible();

    const scopeCell = row.locator('.management-cell').nth(1);
    const select = scopeCell.locator('.p-select');
    await select.click();
    const opt = page.locator('.p-select-overlay .p-select-option').first();
    await expect(opt, 'dropdown scope phai co it nhat 1 option').toBeVisible();
    const optText = (await opt.textContent())?.trim() ?? '';
    await opt.click();
    await scopeCell.locator('button', { hasText: 'Gán' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();

    // Scope vua gan PHAI xuat hien thanh chip, roi go lai de tra ve trang thai goc
    const addedChip = scopeCell.locator('.chip').filter({ hasText: optText });
    await expect(addedChip.first()).toBeVisible();
    await addedChip.locator('button').first().click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Gỡ phạm vi', exact: true }).click();
    await expect(addedChip).toHaveCount(0);
    await shot(page, 'TC-UI-ADM-06');
  });
});

test.describe('TC-UI-ADMIN-DEPARTMENTS', () => {
  const uniqueSuffix = Date.now().toString().slice(-4);
  const testDeptCode = 'QA' + uniqueSuffix;
  const testDeptName = 'AAA Dept ' + uniqueSuffix;

  test('TC-UI-ADM-07 hien thi + form', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    await expect(page.locator('.ds-hero-title')).toContainText('Phòng ban và cấu trúc quản lý');
    await expect(page.locator('.summary-strip')).toContainText('Tổng phòng ban');
    await expect(page.locator('.summary-strip')).toContainText('Đang hoạt động');
    await expect(page.locator('.summary-strip')).toContainText('Đã vô hiệu hóa');
    await expect(page.locator('.department-form')).toBeVisible();
    await expect(page.locator('.admin-prime-table th').first()).toContainText('Phòng ban');
    await shot(page, 'TC-UI-ADM-07');
  });

  test('TC-UI-ADM-08 tao phong ban', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    await page.locator('.department-form input[placeholder="VD: HR"]').fill(testDeptCode);
    await page.locator('.department-form input[placeholder="Nhập tên phòng ban"]').fill(testDeptName);
    await page.locator('.form-actions button', { hasText: 'Tạo phòng ban' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();

    const row = page.locator('tr', { hasText: testDeptCode }).first();
    await expect(row).toBeVisible();
    await shot(page, 'TC-UI-ADM-08');
  });

  test('TC-UI-ADM-09 trung ma/ten -> notice error', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    // Try to create department with existing code 'IT' and name 'Công nghệ thông tin'
    await page.locator('.department-form input[placeholder="VD: HR"]').fill('IT');
    await page.locator('.department-form input[placeholder="Nhập tên phòng ban"]').fill('Công nghệ thông tin');
    await page.locator('.form-actions button', { hasText: 'Tạo phòng ban' }).click();
    await expect(page.locator('.notice.error')).toBeVisible();
    await shot(page, 'TC-UI-ADM-09');
  });

  test('TC-UI-ADM-10 sua + chon Manager/Parent', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    const row = page.locator('.admin-prime-table tbody tr').nth(1);
    await row.getByRole('button', { name: 'Sửa' }).click();
    await expect(page.locator('.form-head h3')).toContainText('Cập nhật phòng ban');
    const mgrField = page.locator('.department-form .field').filter({ hasText: 'Trưởng phòng' });
    await mgrField.locator('.p-select').click();
    const opt = page.locator('.p-select-overlay .p-select-option').first();
    if (await opt.count() > 0) {
      await opt.click();
    }
    await page.locator('.form-actions button', { hasText: 'Cập nhật phòng ban' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();
    await shot(page, 'TC-UI-ADM-10');
  });

  test('TC-UI-ADM-11 chan tu lam cha cua chinh minh (self-parent)', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    await page.waitForLoadState('networkidle');
    // Dung ngay dong dau o trang 1 (luon co) -> khong phu thuoc phan trang, khong tao/mutate phong.
    const firstRow = page.locator('.admin-prime-table tbody tr').first();
    await expect(firstRow).toBeVisible();
    const deptName = (await firstRow.locator('strong').first().textContent())?.trim() ?? '';
    expect(deptName, 'doc duoc ten phong o dong dau').not.toBe('');
    await firstRow.getByRole('button', { name: 'Sửa' }).click();
    await expect(page.locator('.form-head h3')).toContainText('Cập nhật phòng ban');
    // Mo dropdown "Phong ban cha": phai co option VA KHONG duoc chua chinh no
    // (chong chu trinh toi thieu o UI). Khong luu -> khong mutate.
    const parentField = page.locator('.department-form .field').filter({ hasText: 'Phòng ban cha' });
    await parentField.locator('.p-select').click();
    const overlay = page.locator('.p-select-overlay').last();
    await overlay.waitFor({ state: 'visible' });
    await expect(overlay.locator('.p-select-option').first()).toBeVisible();
    await expect(
      overlay.locator('.p-select-option', { hasText: deptName }),
      'phong khong duoc tu lam cha cua chinh no'
    ).toHaveCount(0);
    await shot(page, 'TC-UI-ADM-11');
  });

  test('TC-UI-ADM-12 vo hieu hoa: rang buoc (error) + thanh cong (success)', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    await page.waitForLoadState('networkidle');

    // (1) RANG BUOC: tao phong "AAA Busy..." (ten AAA -> luon o trang 1) qua form UI,
    //     gan 1 task active qua API -> vo hieu hoa PHAI bi tu choi (notice error). Khong dung phong that.
    const busyCode = `AB${Date.now().toString().slice(-5)}`;
    const busyName = `AAA Busy Dept ${busyCode}`;
    await page.locator('.department-form input[placeholder="VD: HR"]').fill(busyCode);
    await page.locator('.department-form input[placeholder="Nhập tên phòng ban"]').fill(busyName);
    await page.locator('.form-actions button', { hasText: 'Tạo phòng ban' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();

    const admin = await loginViaApi(page.request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
    const depRes = await page.request.get(`${API_BASE}/departments`, { headers: { Authorization: `Bearer ${admin.accessToken}` } });
    const deps = (await depRes.json()) as Array<{ id: number; code?: string }>;
    const busyId = deps.find((d) => d.code === busyCode)?.id ?? null;
    expect(busyId, 'tim duoc id phong busy vua tao').not.toBeNull();
    const taskRes = await page.request.post(`${API_BASE}/tasks`, {
      headers: { Authorization: `Bearer ${admin.accessToken}` },
      data: { title: `PW-TASK-BUSY-${busyCode}`, departmentId: busyId, priorityId: 2, dueDate: dueIn(14) }
    });
    expect(taskRes.ok(), 'tao task active trong phong busy').toBeTruthy();
    await page.reload();
    await page.waitForLoadState('networkidle');

    const busyTaskId = (await taskRes.json()).id as string;
    try {
    const busyRow = await findDepartmentRow(page, busyName);
    await busyRow.getByRole('button', { name: 'Vô hiệu hóa' }).click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Ngừng hoạt động', exact: true }).click();
    await expect(page.locator('.notice.error')).toBeVisible();

    // (2) THANH CONG: Tao phong nhap khong co task/child -> vo hieu OK -> notice success
    const draftCode = `QD${Date.now().toString().slice(-4)}`;
    const draftName = `AAA Draft Dept ${draftCode}`;
    await page.locator('.department-form input[placeholder="VD: HR"]').fill(draftCode);
    await page.locator('.department-form input[placeholder="Nhập tên phòng ban"]').fill(draftName);
    await page.locator('.form-actions button', { hasText: 'Tạo phòng ban' }).click();
    await expect(page.locator('.notice.success')).toBeVisible();

    // Tim theo ten qua cac trang (khong gia dinh phong moi nam o Trang 1).
    const newRow = await findDepartmentRow(page, draftName);
    await newRow.getByRole('button', { name: 'Vô hiệu hóa' }).click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Ngừng hoạt động', exact: true }).click();
    await expect(page.locator('.notice.success')).toBeVisible();
    await expect(newRow.getByRole('button', { name: 'Vô hiệu hóa' })).toBeDisabled();

    // Đợi bảng ổn định trước khi chụp — đảm bảo bảng + notice đều hiện
    await expect(page.locator('.admin-prime-table')).toBeVisible();
    await shot(page, 'TC-UI-ADM-12');
    } finally {
      // Tu don: luu tru task busy roi vo hieu phong busy, de lan chay sau khong bi du lieu ton dong.
      const h = { Authorization: `Bearer ${admin.accessToken}` };
      await page.request.post(`${API_BASE}/tasks/${busyTaskId}/archive`, { headers: h });
      const cleanup = await page.request.post(`${API_BASE}/departments/${busyId}/deactivate`, { headers: h });
      expect(cleanup.status(), 'don phong busy: task da luu tru khong con chan vo hieu hoa').toBe(204);
    }
  });

  test('TC-UI-ADM-13 hien phong da vo hieu', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/admin/departments');
    const checkbox = page.locator('.toolbar input[type="checkbox"]');
    await checkbox.check();
    await expect(checkbox).toBeChecked();
    const inactiveTag = page.locator('p-tag').filter({ hasText: 'Ngừng hoạt động' });
    await expect(inactiveTag.first()).toBeVisible();
    await shot(page, 'TC-UI-ADM-13');
  });
});
