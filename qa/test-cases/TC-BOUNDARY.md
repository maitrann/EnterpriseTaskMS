# TC-BOUNDARY — Boundary Value Analysis (BVA) & Negative

Ca biên theo **đúng ràng buộc trong code** (DataAnnotations/IValidatableObject). Validation chạy ở tầng model-binding → trả **400** trước khi tới DB, nên ca "không hợp lệ" không tạo/sửa dữ liệu. Phần lớn được tự động hoá trong `scripts/Run-Boundary.ps1`. Base `{{baseUrl}}`.

> Nguồn ràng buộc: `TaskListQuery`, `ScopedListQuery`, `CreateTaskRequest`, `UpdateTaskRequest`, `CreateSubTaskRequest`, `UpdateSubTaskRequest`, `AddTaskCommentRequest`, `DuplicateTaskRequest`.

## 1. Phân trang & truy vấn list — `GET /api/tasks` (và projects/IDR tương tự)

| ID | Trường | Giá trị | Kỳ vọng |
| --- | --- | --- | --- |
| TC-BND-01 | pageSize | 0 | 400 (Range 1–100) |
| TC-BND-02 | pageSize | 1 | 200 (biên dưới hợp lệ) |
| TC-BND-03 | pageSize | 100 | 200 (biên trên hợp lệ) |
| TC-BND-04 | pageSize | 101 | 400 |
| TC-BND-05 | page | 0 | 400 (Range ≥1) |
| TC-BND-06 | page | 1 | 200 |
| TC-BND-07 | page | 100000 (vượt trang cuối) | 200, `items` rỗng, `total` thật |
| TC-BND-08 | search | đúng 200 ký tự | 200 (StringLength 200) |
| TC-BND-09 | search | 201 ký tự | 400 |
| TC-BND-10 | statusIds | `1` và `9` (biên hợp lệ) | 200 |
| TC-BND-11 | statusIds | `10` (ngoài 1–9) | 400 ("Invalid status IDs.") |
| TC-BND-12 | statusIds | >9 phần tử | 400 |
| TC-BND-13 | sort | giá trị ngoài allowlist | 400 ("Unsupported sort.") |
| TC-BND-14 | direction | khác asc/desc | 400 ("Unsupported direction.") |
| TC-BND-15 | dueFrom/dueTo | dueFrom > dueTo | 400 (date range) |

> ScopedListQuery (projects/IDR): sort allowlist là `createdAt|updatedAt|title|dueDate`; Status/Type/Priority `StringLength(50)` → 51 ký tự → 400.

## 2. Tạo công việc — `POST /api/tasks` (`CreateTaskRequest`)

| ID | Trường | Giá trị | Kỳ vọng |
| --- | --- | --- | --- |
| TC-BND-20 | Title | rỗng/khoảng trắng | 400 (Required) |
| TC-BND-21 | Title | đúng 300 ký tự | 200/201 (tạo được — biên trên) |
| TC-BND-22 | Title | 301 ký tự | 400 (StringLength 300) |
| TC-BND-23 | EstimatedHours | -0.01 | 400 (≥0) |
| TC-BND-24 | StartDate/DueDate | DueDate < StartDate | 400 ("Due date must not precede start date.") |

## 3. Cập nhật công việc — `PUT /api/tasks/{id}` (`UpdateTaskRequest`)

| ID | Trường | Giá trị | Kỳ vọng |
| --- | --- | --- | --- |
| TC-BND-30 | Title | rỗng | 400 (Required) |
| TC-BND-31 | StatusId | thiếu (null) | 400 (Required) |
| TC-BND-32 | ExpectedRevision | thiếu (null) | 400 (Required) |
| TC-BND-33 | Progress | -1 | 400 (Range 0–100) |
| TC-BND-34 | Progress | 0 và 100 | hợp lệ (qua validation; kết quả cuối theo scope/revision) |
| TC-BND-35 | Progress | 101 | 400 |
| TC-BND-36 | ActualHours | < 0 | 400 |

> Lưu ý thứ tự: validation (400) chạy TRƯỚC kiểm scope (404) và revision (409). Muốn chạm 404/409 phải gửi body hợp lệ (xem `TC-SEC`/`TC-TASK`).

## 4. Bình luận — `POST /api/tasks/{id}/comments` (`AddTaskCommentRequest`)

| ID | Trường | Giá trị | Kỳ vọng |
| --- | --- | --- | --- |
| TC-BND-40 | Content | rỗng | 400 (Required) |
| TC-BND-41 | Content | đúng 10000 ký tự | hợp lệ (biên trên; sẽ tạo comment thật) |
| TC-BND-42 | Content | 10001 ký tự | 400 (StringLength 10000) |

## 5. Nhiệm vụ con — subtasks (`CreateSubTaskRequest` / `UpdateSubTaskRequest`)

| ID | Route | Trường | Giá trị | Kỳ vọng |
| --- | --- | --- | --- | --- |
| TC-BND-50 | POST subtasks | Title | rỗng | 400 (Required) |
| TC-BND-51 | POST subtasks | Title | 301 ký tự | 400 (StringLength 300) |
| TC-BND-52 | POST subtasks | Progress | -1 | 400 (Range 0–100) |
| TC-BND-53 | POST subtasks | Progress | 101 | 400 |
| TC-BND-54 | PUT subtasks | Title | " " (chỉ khoảng trắng) | 400 ("Title must not be blank.") |
| TC-BND-55 | PUT subtasks | ClearAssignee=true + AssigneeId≠null | 400 ("Conflicting assignee fields.") |
| TC-BND-56 | PUT subtasks | ClearDueDate=true + DueDate≠null | 400 ("Conflicting due-date fields.") |
| TC-BND-57 | PUT subtasks | Progress=50 + Done=true | 400 ("Progress and completion disagree.") |

## 6. Khác

| ID | Mục | Giá trị | Kỳ vọng |
| --- | --- | --- | --- |
| TC-BND-60 | `DuplicateTaskRequest.Title` | 301 ký tự | 400 (StringLength 300) |
| TC-BND-61 | `POST /auth/login` | body thiếu email/password | 400/401 (ghi nhận hành vi) |
| TC-BND-62 | route `{id:guid}` | id không phải GUID (vd `/tasks/abc`) | 404 (route constraint không khớp) |

## Tự động hoá

`scripts/Run-Boundary.ps1` chạy phần lớn các ca mục 1–5 (tự dò 1 task id admin truy cập được cho comment/subtask), so status với kỳ vọng, ghi evidence vào `evidence/runs/boundary-<timestamp>/`. Ca "biên hợp lệ tạo dữ liệu" (TC-BND-21/41) tạo bản ghi tiền tố `SMOKE-BND` → dọn bằng `teardown-test-data.sql` (khớp `SMOKE%`).
