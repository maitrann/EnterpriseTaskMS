# Fix-Prompt — sửa nhóm ca tương tác thành test THẬT

Lần chạy trước: 70 pass / 1 skip / 0 fail, NHƯNG nhiều ca tương tác **pass giả** do bọc `if (count>0)` + sai selector + thiếu seed → assertion bị bỏ qua, ảnh chụp trống. Dùng prompt dưới để Antigravity sửa và chạy lại cho thật.

## Prompt dán vào Antigravity

```
Nhiều test UI đang PASS GIẢ (bọc if(count>0) nên bỏ qua assertion khi selector/dữ liệu không khớp). Hãy sửa cho ĐÚNG, KHÔNG để pass giả.

ĐỌC LẠI:
- qa/automation/SELECTORS.md, mục "Tương tác ĐÚNG (Playwright)" — có snippet chuẩn cho app-custom-select (p-select), drawer "Chuyển xử lý", kéo-thả CDK bằng mouse, và seed data.
- fixtures/auth.ts — đã có sẵn ensureSeedTasks(request) tạo PW-TASK-001 (IT, gán empIt) và PW-TASK-CLOSED.

NGUYÊN NHÂN đã xác định (sửa đúng chỗ này):
1. Nhãn field là <label class="field-label"> TÁCH RIÊNG; app-custom-select chỉ chứa helperLabel generic ("Chọn một người"...). => KHÔNG lọc app-custom-select bằng text nhãn. Chọn giá trị theo snippet pickSelect: label.field-label -> xpath=.. -> app-custom-select -> getByRole('combobox') -> .p-select-overlay getByRole('option').
2. Các control chọn (tạo/sửa task, chuyển người, trạng thái, phòng ban, mức ưu tiên) KHÔNG phải .p-select trực tiếp mà nằm trong app-custom-select. (Riêng màn ADMIN mới dùng p-select trực tiếp — giữ nguyên.)
3. Kéo-thả: #task-column-{statusId} là ĐÚNG, nhưng dragTo() không kích hoạt CDK -> dùng page.mouse down/move(steps)/up theo snippet.
4. Thiếu seed -> dùng test.beforeAll(async ({request}) => { await ensureSeedTasks(request); }) ở taskboard.spec.ts và taskdetail.spec.ts; dùng title bắt đầu 'PW-TASK-001' / 'PW-TASK-CLOSED' để tìm thẻ.

LÀM:
- BỎ các guard if(count>0) ở bước BẮT BUỘC của các ca sau; nếu element/dữ liệu không có thì để test FAIL (đừng im lặng). Sửa & chạy lại các ca: TB-08, TB-09, TD-02, TD-04, TD-05, TD-08, TD-09, TD-10, TD-11, TD-13, TD-14, và các ca IDR có thao tác control (IDR-03/04/05/06).
- Dùng đúng snippet trong SELECTORS.md cho: chọn người xử lý/phòng ban/mức ưu tiên/trạng thái (pickSelect), ô "Chuyển xử lý" trong drawer, và kéo-thả.
- TD-09 (employee không chuyển người): sau seed PW-TASK-001 (empIt là assignee -> empIt thấy task), KHÔNG skip nữa; thực hiện thao tác "Chuyển người xử lý" rồi assert bị từ chối (hiện lỗi / không đổi người). Nếu UI không chặn và không báo lỗi -> đây là DEFECT, ghi vào báo cáo.
- TB-09 (watcher): kéo-thả thật (mouse). Vì canEditTask gate theo phòng ban nên watcher cùng phòng kéo được trên FE; assert thả xong KHÔNG đổi cột / có báo lỗi (API 403). Nếu đổi cột mà không revert -> DEFECT.
- TD-14: dùng PW-TASK-CLOSED, mở thẻ, assert thấy "Không thể sửa nhiệm vụ con khi công việc đã đóng hoặc hủy." (assert THẬT, không guard).

SAU KHI SỬA:
- npx playwright test ; kiểm ảnh trong evidence KHÔNG còn trống (các ca trên).
- Báo cáo: ca nào giờ PASS thật, ca nào FAIL (và vì sao — selector/dữ liệu/defect), đặc biệt nêu rõ defect nếu FE không chặn watcher-drag / employee-transfer.
- KHÔNG sửa code sản phẩm; nếu cần data-testid thì liệt kê đề xuất.
```

## Ghi chú vận hành
- Seed tạo task tiền tố `PW-TASK-*` trên Supabase thật → dọn bằng `../scripts/teardown-test-data.sql` (bổ sung khớp `PW-%` nếu cần; hiện teardown khớp `SMOKE%`/`QA-*`).
- `ensureSeedTasks` dùng tài khoản admin đi hết workflow để đóng task; nếu bước →completed/closed trả lỗi (vd yêu cầu tiến độ 100), Antigravity cần điều chỉnh (set progress trước) — log `[seed]` sẽ chỉ ra chặng dừng.
