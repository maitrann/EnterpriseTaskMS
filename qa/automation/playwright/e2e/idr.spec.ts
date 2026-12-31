import { test, expect } from '@playwright/test';
import { apiAs, createRequest, dueIn, loginAs, shot } from '../fixtures/auth';

async function pickIdrSelect(page: any, containerSelector: string, labelText: string, option?: string) {
  const stack = page.locator(`${containerSelector} .form-field-stack`).filter({ hasText: labelText });
  await stack.locator('app-custom-select .p-select').click();
  const overlay = page.locator('.p-select-overlay').last();
  await overlay.waitFor({ state: 'visible' });
  await overlay.locator('.p-select-option', option ? { hasText: option } : {}).first().click();
}

/**
 * TC-UI-IDR — /inter-department-requests.
 * Nguon: ../../test-cases/ui/TC-UI-IDR.md | Selector: ../SELECTORS.md
 */
test.describe('TC-UI-IDR', () => {
  test('TC-UI-IDR-01 hien thi danh sach phieu', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    await expect(page.locator('.hero-copy h2')).toContainText('Theo dõi luồng gửi yêu cầu');
    await expect(page.getByRole('button', { name: 'Tạo phiếu yêu cầu' })).toBeVisible();
    await expect(page.locator('.filter-bar')).toContainText('Loại yêu cầu');
    await expect(page.locator('.filter-bar')).toContainText('Bên nhận');
    await expect(page.locator('.filter-bar')).toContainText('Trạng thái');
    await expect(page.getByRole('button', { name: 'Xóa lọc' })).toBeVisible();
    await expect(page.locator('.request-card').first()).toBeVisible();
    await shot(page, 'TC-UI-IDR-01');
  });

  test('TC-UI-IDR-02 phan vung theo scope (empHr)', async ({ page }) => {
    await loginAs(page, 'empHr');
    await page.goto('/inter-department-requests');
    await expect(page.locator('.user-card')).toContainText('QA Employee HR');
    // A request between two other departments stays out of the list and out of reach by its address.
    const all = (await (await apiAs(page.request, 'admin', 'get', '/inter-department-requests?pageSize=100')).json()) as { items: Array<{ id: string; title: string; requesterDepartment: string; targetDepartment: string }> };
    const foreign = all.items.find((r) => ![r.requesterDepartment, r.targetDepartment].includes('Nhân sự'));
    expect(foreign, 'co phieu giua hai phong khac').toBeTruthy();
    const mine = await createRequest(page.request, `PW-REQ-SCOPE-${Date.now()}`);
    expect((await apiAs(page.request, 'empHr', 'get', `/inter-department-requests/${foreign!.id}`)).status()).toBe(404);
    await page.reload();
    await expect(page.locator('.request-card').first()).toBeVisible();
    await expect(page.locator('.request-card', { hasText: foreign!.title })).toHaveCount(0);
    expect(mine).toBeTruthy();
    await shot(page, 'TC-UI-IDR-02');
  });

  test('TC-UI-IDR-03 tao phieu yeu cau (empIt)', async ({ page }) => {
    await loginAs(page, 'empIt');
    await page.goto('/inter-department-requests');
    await page.getByRole('button', { name: 'Tạo phiếu yêu cầu' }).click();
    await expect(page.getByText('Tạo yêu cầu liên phòng ban theo mẫu')).toBeVisible();
    const title = 'PW-REQ-' + Date.now().toString().slice(-4);
    await page.locator('.create-modal input[placeholder="Nhập tiêu đề ngắn gọn cho yêu cầu"]').fill(title);
    await page.locator('.create-modal textarea[placeholder="Mô tả bối cảnh, đầu vào, kết quả mong muốn"]').fill('Mô tả test IDR Playwright');

    await pickIdrSelect(page, '.create-modal', 'Loại yêu cầu');
    await pickIdrSelect(page, '.create-modal', 'Bên nhận');
    await pickIdrSelect(page, '.create-modal', 'Mức ưu tiên');

    await page.locator('.create-modal input[type="date"]').fill(dueIn(7));

    await page.getByRole('button', { name: 'Lưu phiếu' }).click();
    await expect(page.locator('.create-modal')).toHaveCount(0);
    await expect(page.locator('.request-list')).toContainText(title);
    await shot(page, 'TC-UI-IDR-03');
  });

  // Each case below has a request of its own, already in the state it needs.
  async function openCard(page: any, title: string) {
    await page.goto('/inter-department-requests');
    const card = page.locator('.request-card', { hasText: title });
    await expect(card).toBeVisible();
    return card;
  }

  test('TC-UI-IDR-04 tiep nhan + phan cong (mgrHr)', async ({ page }) => {
    const title = `PW-REQ-A-${Date.now()}`;
    await createRequest(page.request, title);
    await loginAs(page, 'mgrHr');
    const card = await openCard(page, title);
    await expect(card.getByRole('button', { name: 'Phân công' })).toHaveCount(0);
    await card.getByRole('button', { name: 'Tiếp nhận' }).click();
    await expect(card.locator('.status-badge')).toContainText('Đã tiếp nhận');
    await card.getByRole('button', { name: 'Phân công' }).click();
    await expect(page.getByText('Phân công người xử lý')).toBeVisible();
    await pickIdrSelect(page, '.status-modal', 'Người xử lý', 'QA Employee HR');
    await page.getByRole('button', { name: 'Lưu phân công' }).click();
    await expect(page.locator('.status-modal')).toHaveCount(0);
    await expect(card).toContainText('QA Employee HR');
    await expect(card.getByRole('button', { name: 'Tiếp nhận' })).toHaveCount(0);
    await shot(page, 'TC-UI-IDR-04');
  });

  test('TC-UI-IDR-05 cap nhat trang thai hop le', async ({ page }) => {
    const title = `PW-REQ-B-${Date.now()}`;
    await createRequest(page.request, title, 'processing');
    await loginAs(page, 'mgrHr');
    const card = await openCard(page, title);
    const before = (await card.locator('.status-badge').innerText()).trim();
    await card.getByRole('button', { name: 'Cập nhật trạng thái' }).click();
    await expect(page.getByText('Trạng thái xử lý')).toBeVisible();
    await pickIdrSelect(page, '.status-modal', 'Trạng thái mới', 'Chờ');
    await page.getByRole('button', { name: 'Lưu trạng thái' }).click();
    await expect(page.locator('.status-modal')).toHaveCount(0);
    await expect(card.locator('.status-badge')).toContainText('Chờ');
    expect(before).not.toContain('Chờ');
    await shot(page, 'TC-UI-IDR-05');
  });

  test('TC-UI-IDR-06 trao doi hai chieu', async ({ page, browser }) => {
    const title = `PW-REQ-C-${Date.now()}`, question = `Cần thêm thông tin ${Date.now()}`;
    await createRequest(page.request, title, 'processing');
    await loginAs(page, 'mgrHr');
    await (await openCard(page, title)).getByRole('button', { name: 'Chi tiết' }).click();
    await expect(page.getByText('Hội đáp hai chiều')).toBeVisible();
    await page.locator('.message-composer textarea').fill(question);
    await page.getByRole('button', { name: 'Thêm trao đổi' }).click();
    await expect(page.locator('.message-composer textarea')).toHaveValue('');
    await expect(page.locator('.message-item', { hasText: question })).toBeVisible();
    await shot(page, 'TC-UI-IDR-06');
    // The other side reads the same message.
    const other = await (await browser.newContext()).newPage();
    await loginAs(other, 'empIt');
    await (await openCard(other, title)).getByRole('button', { name: 'Chi tiết' }).click();
    await expect(other.locator('.message-item.role-processor', { hasText: question })).toBeVisible();
    await other.context().close();
  });

  test('TC-UI-IDR-07 dong phieu + chan thao tac sai trang thai', async ({ page }) => {
    const open = `PW-REQ-D-${Date.now()}`, done = `PW-REQ-E-${Date.now()}`;
    const openId = await createRequest(page.request, open, 'processing');
    await createRequest(page.request, done, 'done');
    await loginAs(page, 'empIt');
    const modal = page.locator('.detail-modal'), close = modal.getByRole('button', { name: 'Xác nhận đóng phiếu' });
    // Unfinished: no button, and the server refuses as well.
    await (await openCard(page, open)).getByRole('button', { name: 'Chi tiết' }).click();
    await expect(modal).toContainText('Hội đáp hai chiều');
    await expect(close).toHaveCount(0);
    expect((await apiAs(page.request, 'empIt', 'post', `/inter-department-requests/${openId}/close`)).status()).toBe(409);
    await modal.locator('.ui-close-btn').click();
    // Finished: the sender closes it, once.
    const card = page.locator('.request-card', { hasText: done });
    await card.getByRole('button', { name: 'Chi tiết' }).click();
    await close.click();
    await expect(close).toHaveCount(0);
    await modal.locator('.ui-close-btn').click();
    await expect(card.locator('.status-badge')).toContainText('Đã đóng');
    await shot(page, 'TC-UI-IDR-07');
  });

  test('TC-UI-IDR-08 SLA hien thi', async ({ page }) => {
    const title = `PW-REQ-F-${Date.now()}`;
    await createRequest(page.request, title);
    await loginAs(page, 'mgrHr');
    const card = await openCard(page, title);
    await expect(page.locator('.status-strip')).toBeVisible();
    await expect(card.locator('.sla-badge')).toContainText('Tuyển dụng');
    await expect(card.locator('.sla-badge')).not.toHaveClass(/is-breached/);
    // The demo data holds one HR request that is past its deadline.
    const late = page.locator('.request-card', { hasText: 'Mua 10 ghế văn phòng cho tầng 2' }).locator('.sla-badge');
    await expect(late).toHaveClass(/is-breached/);
    await expect(late).toContainText(/Quá \d+h/);
    await shot(page, 'TC-UI-IDR-08');
  });

  test('TC-UI-IDR-10 nguoi gui sua roi rut phieu; da tiep nhan thi khong sua duoc', async ({ page }) => {
    const title = `PW-REQ-G-${Date.now()}`, taken = `PW-REQ-H-${Date.now()}`;
    const id = await createRequest(page.request, title);
    await createRequest(page.request, taken, 'received');
    await loginAs(page, 'empIt');
    const card = await openCard(page, title), form = page.locator('.create-modal');
    await card.getByRole('button', { name: 'Sửa phiếu' }).click();
    await form.locator('textarea').first().fill('Mô tả đã sửa');
    await form.getByRole('button', { name: 'Lưu thay đổi' }).click();
    await expect(form).toHaveCount(0);
    await expect(card).toContainText('Mô tả đã sửa');
    await card.getByRole('button', { name: 'Rút phiếu' }).click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Rút phiếu', exact: true }).click();
    await expect(card.locator('.status-badge')).toContainText('Đã rút');
    await expect(card.getByRole('button', { name: 'Sửa phiếu' })).toHaveCount(0);
    expect((await apiAs(page.request, 'mgrHr', 'post', `/inter-department-requests/${id}/acknowledge`)).status()).toBe(409);
    const other = page.locator('.request-card', { hasText: taken });
    await expect(other.getByRole('button', { name: 'Sửa phiếu' })).toHaveCount(0);
    await expect(other.getByRole('button', { name: 'Rút phiếu' })).toBeVisible();
    await shot(page, 'TC-UI-IDR-10');
  });

  test('TC-UI-IDR-11 gui tep kem phieu, ben nhan tai duoc; rut phieu thi khong them tep duoc', async ({ page, browser }) => {
    const title = `PW-REQ-F-${Date.now()}`, area = (p: any) => p.locator('.detail-modal app-task-attachments');
    await loginAs(page, 'empIt');
    await page.goto('/inter-department-requests');
    await page.getByRole('button', { name: 'Tạo phiếu yêu cầu' }).click();
    const form = page.locator('.create-modal');
    await form.locator('input[placeholder="Nhập tiêu đề ngắn gọn cho yêu cầu"]').fill(title);
    await form.locator('textarea').first().fill('Có báo giá kèm theo');
    await pickIdrSelect(page, '.create-modal', 'Bên nhận', 'Nhân sự');
    await form.locator('app-file-picker input[type=file]').setInputFiles({ name: 'bao-gia.txt', mimeType: 'text/plain', buffer: Buffer.from('Báo giá: 9.500.000 đ') });
    await form.getByRole('button', { name: 'Lưu phiếu' }).click();
    await expect(form).toHaveCount(0);

    const other = await (await browser.newContext()).newPage();
    await loginAs(other, 'mgrHr');
    await (await openCard(other, title)).getByRole('button', { name: 'Chi tiết' }).click();
    await expect(area(other).locator('.file-name')).toHaveText('bao-gia.txt');
    await expect(area(other).getByRole('button', { name: 'Xóa', exact: true })).toHaveCount(0); // not the uploader
    const pending = other.waitForEvent('download');
    await area(other).getByRole('button', { name: 'Tải xuống', exact: true }).click();
    const chunks: Buffer[] = [];
    for await (const chunk of (await (await pending).createReadStream())!) chunks.push(Buffer.from(chunk));
    expect(Buffer.concat(chunks).toString()).toBe('Báo giá: 9.500.000 đ');
    await shot(other, 'TC-UI-IDR-11');
    await other.context().close();

    const list = (await (await apiAs(page.request, 'empIt', 'get', `/inter-department-requests?search=${title}`)).json()) as { items: Array<{ id: string }> };
    expect((await apiAs(page.request, 'mgrHr', 'get', `/inter-department-requests/${list.items[0].id}/attachments`)).status()).toBe(200);
    // Withdrawn: the files stay readable but nothing can be added.
    await (await openCard(page, title)).getByRole('button', { name: 'Chi tiết' }).click();
    await expect(area(page).locator('input[type=file]')).toBeAttached();
    await page.locator('.detail-modal').getByRole('button', { name: 'Rút phiếu' }).click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Rút phiếu', exact: true }).click();
    await expect(area(page).locator('input[type=file]')).toHaveCount(0);
    await expect(area(page).locator('.file-name')).toHaveText('bao-gia.txt');
  });
});
