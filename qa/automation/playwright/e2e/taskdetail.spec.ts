import { test, expect } from '@playwright/test';
import { loginAs, shot, ensureSeedTasks, seedFreshSubtaskTask, API_BASE, loginViaApi, ACCOUNTS } from '../fixtures/auth';

async function pickSelect(page: any, labelText: string, optionName?: string) {
  const field = page.locator('.field-stack').filter({ has: page.locator('label.field-label', { hasText: labelText }) });
  await field.locator('app-custom-select .p-select').click();
  const overlay = page.locator('.p-select-overlay').last();
  await overlay.waitFor({ state: 'visible' });
  if (optionName) await overlay.locator('.p-select-option', { hasText: optionName }).first().click();
  else await overlay.locator('.p-select-option').first().click();
}

/**
 * TC-UI-TASKDETAIL — drawer chi tiet + create/edit modal (mo tu /tasks).
 * Nguon: ../../test-cases/ui/TC-UI-TASKDETAIL.md | Selector: ../SELECTORS.md
 * Du lieu test tao moi nen prefix 'PW-' de don bang teardown (khop SMOKE% -> can prefix SMOKE neu muon auto-clean).
 */
test.describe('TC-UI-TASKDETAIL', () => {
  test.beforeAll(async ({ request }) => {
    await ensureSeedTasks(request);
  });

  // --- Create modal ---
  test('TC-UI-TD-01 mo modal tao', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    await expect(page.getByRole('heading', { name: 'Tạo công việc mới' })).toBeVisible();
    await expect(page.getByText('Mã công việc')).toBeVisible();
    await expect(page.getByText('Trạng thái khởi tạo')).toBeVisible();
    await expect(page.getByText('Người tạo')).toBeVisible();
    await expect(page.getByText('Chưa hỗ trợ tải tệp khi tạo công việc.')).toBeVisible();
    await page.locator('.modal-header .close-btn').click();
    await shot(page, 'TC-UI-TD-01');
  });

  test('TC-UI-TD-02 tao cong viec hop le', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    const taskName = `SMOKE-PW-${Date.now().toString().slice(-4)}`;
    await page.locator('#task-title').fill(taskName);
    await pickSelect(page, 'Loại công việc');
    await pickSelect(page, 'Phòng ban phụ trách');
    await pickSelect(page, 'Người xử lý chính');
    await page.locator('.modal-footer').getByRole('button', { name: 'Tạo công việc' }).click();
    await expect(page.locator('.modal')).toHaveCount(0);
    await expect(page.locator('.board')).toContainText(taskName);
    await shot(page, 'TC-UI-TD-02');
  });

  test('TC-UI-TD-03 thieu ten cong viec', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await page.getByRole('button', { name: 'Tạo công việc' }).first().click();
    await page.locator('#task-title').fill('');
    const createBtn = page.locator('.modal-footer').getByRole('button', { name: 'Tạo công việc' });
    await expect(createBtn).toBeDisabled();
    await expect(page.locator('.modal-footer .validation-message')).toContainText('Tên công việc là trường bắt buộc.');
    await page.locator('.modal-header .close-btn').click();
    await shot(page, 'TC-UI-TD-03');
  });

  // --- Edit modal ---
  test('TC-UI-TD-04 sua va luu', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.edit-btn').click();
    await expect(page.getByRole('heading', { name: 'Chỉnh sửa công việc' })).toBeVisible();
    await page.locator('#task-title').fill('PW-TASK-001 (Updated)');
    await page.locator('.modal-footer').getByRole('button', { name: 'Lưu thay đổi' }).click();
    await expect(page.locator('.modal')).toHaveCount(0);
    await shot(page, 'TC-UI-TD-04');
  });

  test('TC-UI-TD-05 loi khi luu giu nguyen nhap', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.edit-btn').click();
    await expect(page.getByRole('heading', { name: 'Chỉnh sửa công việc' })).toBeVisible();
    const draftText = 'Draft title with conflict';
    await page.locator('#task-title').fill(draftText);
    await page.route('**/api/tasks/*', async (route) => {
      if (route.request().method() === 'PUT') {
        await route.fulfill({ status: 409, json: { message: 'Xung đột phiên bản dữ liệu.' } });
      } else {
        await route.continue();
      }
    });
    await page.locator('.modal-footer').getByRole('button', { name: 'Lưu thay đổi' }).click();
    await expect(page.locator('.modal-footer [role="alert"]')).toBeVisible();
    await expect(page.locator('#task-title')).toHaveValue(draftText);
    await page.unroute('**/api/tasks/*');
    await page.locator('.modal-header .close-btn').click();
    await shot(page, 'TC-UI-TD-05');
  });

  // --- Drawer ---
  test('TC-UI-TD-06 mo drawer', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks');
    await page.locator('.task-item').first().click();
    await expect(page.getByText('Tiến độ tổng thể')).toBeVisible();
    await expect(page.getByText('Thao tác công việc')).toBeVisible();
    await expect(page.getByText('Thông tin xử lý')).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();
    await expect(page.getByText('Lịch sử hoạt động')).toBeVisible();
    await shot(page, 'TC-UI-TD-06');
  });

  test('TC-UI-TD-07 gui phan hoi (comment trong drawer)', async ({ page }) => {
    // P2-01: khoi "Phan hoi xu ly" cu (processingNotes/.response-list) da duoc thay bang
    // <app-task-comments>. Gui phan hoi = tao 1 comment, hien trong danh sach comment.
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.title').click();
    await expect(page.locator('app-task-comments .comments')).toBeVisible();
    const feedbackText = 'Phản hồi kiểm thử UI ' + Date.now();
    await page.locator('#task-comment-content').fill(feedbackText);
    await page.getByRole('button', { name: 'Gửi phản hồi' }).click();
    await expect(page.getByText('Đã gửi bình luận.')).toBeVisible();
    await expect(page.locator('app-task-comments .comment .comment-content', { hasText: feedbackText })).toBeVisible();
    await expect(page.locator('#task-comment-content')).toHaveValue('');
    await shot(page, 'TC-UI-TD-07');
  });

  test('TC-UI-TD-08 chuyen nguoi xu ly (mgrIt co quyen)', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.title').click();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();
    const transferBox = page.locator('.action-box', { hasText: 'Chuyển xử lý' });
    await transferBox.locator('app-custom-select .p-select').click();
    const overlay = page.locator('.p-select-overlay').last();
    await overlay.waitFor({ state: 'visible' });
    // Chuyen sang mot tai khoan QA (trong IT) thay vi nguoi that "Do Gia Linh" -> khong cham du lieu that.
    // "QA Manager IT" = qa.manager.it (manager cung phong IT, assignee hop le).
    const targetOption = overlay.locator('.p-select-option', { hasText: 'QA Manager IT' }).first();
    await expect(targetOption).toBeVisible();
    await targetOption.click();
    const reasonInput = transferBox.locator('textarea[placeholder="Lý do chuyển người xử lý"]');
    await reasonInput.fill('Chuyển việc test (QA)');
    await transferBox.getByRole('button', { name: 'Chuyển người xử lý' }).click();
    const assigneeOverview = page.locator('.overview-item', { hasText: 'Người phụ trách' });
    await expect(assigneeOverview).toContainText('QA Manager IT');
    await expect(reasonInput).toHaveValue('');
    await shot(page, 'TC-UI-TD-08');
  });

  test('TC-UI-TD-09 employee khong chuyen nguoi -> 403', async ({ page }) => {
    await loginAs(page, 'empIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.title').click();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();
    const transferBox = page.locator('.action-box', { hasText: 'Chuyển xử lý' });
    await transferBox.locator('app-custom-select .p-select').click();
    const overlay = page.locator('.p-select-overlay').last();
    await overlay.waitFor({ state: 'visible' });
    const options = overlay.locator('.p-select-option');
    if (await options.count() > 1) {
      await options.nth(1).click();
    } else {
      await options.first().click();
    }
    await transferBox.locator('textarea[placeholder="Lý do chuyển người xử lý"]').fill('Employee thu chuyen');
    await transferBox.getByRole('button', { name: 'Chuyển người xử lý' }).click();
    await expect(page.locator('.action-message')).toBeVisible();
    await expect(page.locator('.action-message')).toContainText('không có quyền');
    await shot(page, 'TC-UI-TD-09');
  });

  // Helper: them 1 subtask (title + progress) va cho no hien trong list.
  async function addSubtask(page: any, title: string, progress: string) {
    await page.locator('input[placeholder="Thêm nhiệm vụ con..."]').fill(title);
    await page.locator('.add-subtask-fields .progress-input').fill(progress);
    await page.locator('.add-subtask button', { hasText: 'Thêm' }).click();
    await expect(page.locator('.subtask-item', { hasText: title })).toBeVisible();
  }

  test('TC-UI-TD-10 tien do cha tat dinh (0/100/50) + xoa child cuoi', async ({ page }) => {
    // Task MOI khong subtask -> phep tinh tat dinh (khong dung PW-TASK-001 vi tich luy subtask).
    const fresh = await seedFreshSubtaskTask(page.request);
    expect(fresh.id, 'seed task P1-06 phai thanh cong').not.toBeNull();
    await loginAs(page, 'mgrIt');
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(fresh.title)}`);
    await page.waitForLoadState('networkidle');
    await page.locator('.task-item', { hasText: fresh.title }).first().locator('.title').click();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();

    const parentProgress = page.locator('.hero-progress strong');
    const modeText = page.locator('p', { hasText: 'Tiến độ công việc:' });
    const autoToggle = page.locator('label').filter({ hasText: 'Tự đồng bộ tiến độ công việc' }).locator('input[type="checkbox"]');
    // Dam bao AUTO-SYNC bat (cha tinh tu subtask).
    if (!(await autoToggle.isChecked())) {
      await autoToggle.click();
      await expect(modeText).toContainText('Đồng bộ tự động');
    }

    // Chua co subtask -> cha = 0%.
    await expect(parentProgress).toHaveText('0%');

    // ST-100 (progress 100 + danh dau done) -> cha = 100% (dung voi ca avg lan ti-le-done).
    await addSubtask(page, 'ST-100', '100');
    await page.locator('.subtask-item', { hasText: 'ST-100' }).locator('.subtask-main input[type="checkbox"]').check();
    await expect(parentProgress).toHaveText('100%');

    // Them ST-0 (progress 0, chua done) -> cha = 50% (avg(100,0)=50 == done-ratio(1/2)=50).
    await addSubtask(page, 'ST-0', '0');
    await expect(parentProgress).toHaveText('50%');

    // Xoa child cuoi (ST-0) -> cha quay lai 100%.
    await page.locator('.subtask-item', { hasText: 'ST-0' }).locator('.subtask-delete').click();
    await page.getByTestId('confirm-dialog').getByRole('button', { name: 'Xóa', exact: true }).click();
    await expect(page.locator('.subtask-item', { hasText: 'ST-0' })).toHaveCount(0);
    await expect(parentProgress).toHaveText('100%');

    await shot(page, 'TC-UI-TD-10');
  });

  test('TC-UI-TD-11 thu cong khong bi child ghi de + bat auto tinh lai + reload', async ({ page }) => {
    // Nhieu buoc (seed + 2 subtask + 3 lan doi che do + reload) tren DB hosted mat ~40s: cho 90s.
    test.setTimeout(90_000);
    const fresh = await seedFreshSubtaskTask(page.request);
    expect(fresh.id, 'seed task P1-06 phai thanh cong').not.toBeNull();
    await loginAs(page, 'mgrIt');
    await page.goto(`/tasks?view=all&search=${encodeURIComponent(fresh.title)}`);
    await page.waitForLoadState('networkidle');
    await page.locator('.task-item', { hasText: fresh.title }).first().locator('.title').click();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();

    const parentProgress = page.locator('.hero-progress strong');
    const modeText = page.locator('p', { hasText: 'Tiến độ công việc:' });
    const autoToggle = page.locator('label').filter({ hasText: 'Tự đồng bộ tiến độ công việc' }).locator('input[type="checkbox"]');

    // Chuan bi: AUTO + 2 subtask -> cha 50%.
    if (!(await autoToggle.isChecked())) { await autoToggle.click(); }
    await expect(modeText).toContainText('Đồng bộ tự động');
    await addSubtask(page, 'MST-100', '100');
    await page.locator('.subtask-item', { hasText: 'MST-100' }).locator('.subtask-main input[type="checkbox"]').check();
    await addSubtask(page, 'MST-0', '0');
    await expect(parentProgress).toHaveText('50%');

    // Chuyen THU CONG: nhan doi + cha GIU 50% du child thay doi (khong bi ghi de).
    await autoToggle.click();
    await expect(modeText).toContainText('Cập nhật thủ công');
    await page.locator('.subtask-item', { hasText: 'MST-0' }).locator('.subtask-main input[type="checkbox"]').check();
    await expect(parentProgress).toHaveText('50%');

    // Bat lai AUTO -> tinh lai: ca 2 done -> cha 100%.
    await autoToggle.click();
    await expect(modeText).toContainText('Đồng bộ tự động');
    await expect(parentProgress).toHaveText('100%');

    // Reload + mo lai drawer -> che do auto duoc giu (persist) + cha van 100%.
    await page.reload();
    await page.waitForLoadState('networkidle');
    await page.locator('.task-item', { hasText: fresh.title }).first().locator('.title').click();
    await expect(page.getByRole('heading', { name: 'Nhiệm vụ con' })).toBeVisible();
    await expect(autoToggle).toBeChecked();
    await expect(parentProgress).toHaveText('100%');

    await shot(page, 'TC-UI-TD-11');
  });

  test('TC-UI-TD-12 luu tru cong viec (admin)', async ({ page }) => {
    await loginAs(page, 'admin');
    await page.goto('/tasks?search=PW-TASK-ARCHIVE');
    await page.waitForLoadState('networkidle');

    // Nếu chưa có PW-TASK-ARCHIVE trên board (do run trước đã archive), seed lại 1 task
    if (await page.locator('.task-item', { hasText: 'PW-TASK-ARCHIVE' }).count() === 0) {
      const adminAuth = await loginViaApi(page.request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
      await page.request.post(`${API_BASE}/tasks`, {
        headers: { Authorization: `Bearer ${adminAuth.accessToken}` },
        data: {
          title: 'PW-TASK-ARCHIVE (seed e2e)',
          departmentId: 1,
          priorityId: 2,
          dueDate: '2026-12-31'
        }
      });
      await page.reload();
      await page.waitForLoadState('networkidle');
    }

    const archiveCard = page.locator('.task-item', { hasText: 'PW-TASK-ARCHIVE' }).first();
    await expect(archiveCard).toBeVisible();
    await archiveCard.locator('.title').click();
    // Drawer mở — đợi nút "Lưu trữ công việc" hiện trong drawer
    const archiveBtn = page.getByRole('button', { name: 'Lưu trữ công việc' });
    await expect(archiveBtn).toBeVisible();
    await archiveBtn.click();
    // Hộp xác nhận hiện
    await expect(
      page.getByText('Công việc sẽ được ẩn khỏi danh sách. Dữ liệu và lịch sử vẫn được giữ lại.')
    ).toBeVisible();
    await page.getByRole('button', { name: 'Xác nhận lưu trữ' }).click();
    // Sau khi archive: thẻ biến mất khỏi board
    await expect(page.locator('.task-item', { hasText: 'PW-TASK-ARCHIVE' })).toHaveCount(0);
    // Đợi board tải lại hoàn chỉnh trước khi chụp (tránh ảnh trắng)
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.board')).toBeVisible();
    await expect(page.locator('.column').first()).toBeVisible();
    await shot(page, 'TC-UI-TD-12');
  });

  test('TC-UI-TD-13 sao chep / tao tuong tu', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all');
    const targetCard = page.locator('.task-item', { hasText: 'PW-TASK-001' }).first();
    await expect(targetCard).toBeVisible();
    await targetCard.locator('.title').click();
    await expect(page.getByRole('button', { name: 'Sao chép công việc' })).toBeVisible();
    await expect(page.getByRole('button', { name: 'Tạo công việc tương tự' })).toBeVisible();
    await page.getByRole('button', { name: 'Tạo công việc tương tự' }).click();
    await expect(page.locator('.drawer-header, .drawer-title, .detail-header, h2, h3').filter({ hasText: '(bản sao)' }).first()).toBeVisible();
    await shot(page, 'TC-UI-TD-13');
  });

  test('TC-UI-TD-14 khong sua checklist khi task da dong', async ({ page }) => {
    await loginAs(page, 'mgrIt');
    await page.goto('/tasks?view=all&search=PW-TASK-CLOSED');
    await page.waitForLoadState('networkidle');
    const closedCard = page.locator('.task-item', { hasText: 'PW-TASK-CLOSED' }).first();
    await expect(closedCard).toBeVisible();
    await closedCard.locator('.title').click();
    await expect(page.getByText('Không thể sửa nhiệm vụ con khi công việc đã đóng hoặc hủy.')).toBeVisible();
    await shot(page, 'TC-UI-TD-14');
  });
});
