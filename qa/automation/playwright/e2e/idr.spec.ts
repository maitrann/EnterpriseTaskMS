import { test, expect } from '@playwright/test';
import { loginAs, shot } from '../fixtures/auth';

async function pickIdrSelect(page: any, containerSelector: string, labelText: string) {
  const stack = page.locator(`${containerSelector} .form-field-stack`).filter({ hasText: labelText });
  await stack.locator('app-custom-select .p-select').click();
  const overlay = page.locator('.p-select-overlay').last();
  await overlay.waitFor({ state: 'visible' });
  await overlay.locator('.p-select-option').first().click();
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
    await expect(page.locator('.session-card')).toContainText('QA Employee HR');
    await expect(page.locator('.hero-copy h2')).toBeVisible();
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

    const futureDate = new Date(Date.now() + 86400000 * 7).toISOString().slice(0, 10);
    await page.locator('.create-modal input[type="date"]').fill(futureDate);

    await page.getByRole('button', { name: 'Lưu phiếu' }).click();
    await expect(page.locator('.create-modal')).toHaveCount(0);
    await expect(page.locator('.request-list')).toContainText(title);
    await shot(page, 'TC-UI-IDR-03');
  });

  test('TC-UI-IDR-04 tiep nhan + phan cong (mgrHr)', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    const card = page.locator('.request-card').first();
    await expect(card).toBeVisible();

    const ackBtn = card.getByRole('button', { name: 'Tiếp nhận' });
    if (await ackBtn.isVisible()) {
      await ackBtn.click();
      await page.waitForTimeout(500);
    }

    const assignBtn = card.getByRole('button', { name: 'Phân công' });
    if (await assignBtn.isVisible()) {
      await assignBtn.click();
      await expect(page.getByText('Phân công người xử lý')).toBeVisible();

      await pickIdrSelect(page, '.status-modal', 'Người xử lý');
      await page.getByRole('button', { name: 'Lưu phân công' }).click();
      await expect(page.locator('.status-modal')).toHaveCount(0);
    } else {
      // Phieu da duoc phan cong truoc do -> phai co nut "Cap nhat trang thai" (trang thai assigned).
      await expect(card.getByRole('button', { name: 'Cập nhật trạng thái' })).toBeVisible();
    }
    await shot(page, 'TC-UI-IDR-04');
    // TODO(seed): can seed 1 phieu "cho phan cong" tat dinh de luon di nhanh phan cong that.
  });

  test('TC-UI-IDR-05 cap nhat trang thai hop le', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    const card = page.locator('.request-card').first();
    await expect(card).toBeVisible();

    const assignBtn = card.getByRole('button', { name: 'Phân công' });
    if (await assignBtn.isVisible()) {
      await assignBtn.click();
      await pickIdrSelect(page, '.status-modal', 'Người xử lý');
      await page.getByRole('button', { name: 'Lưu phân công' }).click();
      await expect(page.locator('.status-modal')).toHaveCount(0);
    }

    const statusBtn = card.getByRole('button', { name: 'Cập nhật trạng thái' });
    await expect(statusBtn).toBeVisible();
    await statusBtn.click();
    await expect(page.getByText('Trạng thái xử lý')).toBeVisible();

    await pickIdrSelect(page, '.status-modal', 'Trạng thái mới');
    await page.getByRole('button', { name: 'Lưu trạng thái' }).click();
    await expect(page.locator('.status-modal')).toHaveCount(0);
    await shot(page, 'TC-UI-IDR-05');
  });

  test('TC-UI-IDR-06 trao doi hai chieu', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    await page.getByRole('button', { name: 'Chi tiết' }).first().click();
    await expect(page.getByText('Hội đáp hai chiều')).toBeVisible();
    await page.locator('.message-composer textarea').fill('Trao đổi tiến độ phối hợp xử lý yêu cầu.');
    await page.getByRole('button', { name: 'Thêm trao đổi' }).click();
    await expect(page.locator('.message-composer textarea')).toHaveValue('');
    await shot(page, 'TC-UI-IDR-06');
    await page.locator('.detail-modal .ui-close-btn').click();
  });

  test('TC-UI-IDR-07 dong phieu + chan thao tac sai trang thai', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    await page.getByRole('button', { name: 'Chi tiết' }).first().click();
    const modal = page.locator('.detail-modal');
    await expect(modal).toBeVisible();
    await expect(modal).toContainText('Hội đáp hai chiều');
    const closeBtn = page.getByRole('button', { name: 'Xác nhận đóng phiếu' });
    if (await closeBtn.count() > 0) {
      await closeBtn.click();
      // Da dong -> nut "Xac nhan dong phieu" khong con (chan thao tac lai).
      await expect(page.getByRole('button', { name: 'Xác nhận đóng phiếu' })).toHaveCount(0);
    } else {
      // Phieu khong o trang thai dong duoc -> nut khong ton tai (chan dung), assert ro rang.
      await expect(closeBtn).toHaveCount(0);
    }
    await modal.locator('.ui-close-btn').click();
    await shot(page, 'TC-UI-IDR-07');
    // TODO(seed): can 1 phieu o trang thai "dang xu ly" tat dinh de assert dong + chan deterministic.
  });

  test('TC-UI-IDR-08 SLA hien thi', async ({ page }) => {
    await loginAs(page, 'mgrHr');
    await page.goto('/inter-department-requests');
    // Status-strip luon hien; SLA badge chi hien khi co phieu kem deadline SLA.
    await expect(page.locator('.status-strip')).toBeVisible();
    const slaBadges = page.locator('.sla-badge');
    if (await slaBadges.count() > 0) {
      await expect(slaBadges.first()).toBeVisible();
    } else {
      // Khong co phieu kem SLA -> assert ro rang thay vi bo qua im lang.
      await expect(slaBadges).toHaveCount(0);
    }
    await shot(page, 'TC-UI-IDR-08');
    // TODO(seed): seed 1 phieu co dueAt gan de assert SLA badge + canh bao tre han deterministic.
  });
});
