# TC-IDR — Inter-Department Requests

Yêu cầu liên phòng ban. Mọi route `AuthenticatedUser` + scope. Base `{{baseUrl}}`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-IDR-01 | List theo scope | P2 | qa.manager.it | GET `/inter-department-requests?page=1` | 200; envelope; chỉ request thuộc scope |
| TC-IDR-02 | Options & SLA | P3 | qa.employee.it | GET `/department-options`, `/owner-options`, `/sla-policies` | 200; dữ liệu thật |
| TC-IDR-03 | Tạo request | P1 | qa.employee.it | POST `/inter-department-requests` (dept tiếp nhận, type, priority, due) | 201; trả id |
| TC-IDR-04 | Acknowledge | P2 | qa.manager.hr (phòng tiếp nhận) | POST `/{id}/acknowledge` | 204; trạng thái chuyển |
| TC-IDR-05 | Assign owner | P2 | qa.manager.hr | POST `/{id}/assign-owner` `{ownerId}` | 204 |
| TC-IDR-06 | Update status hợp lệ | P1 | qa.manager.hr | POST `/{id}/status` | 204 |
| TC-IDR-07 | Update status sai trạng thái | P1 | qa.manager.hr | chuyển trạng thái không hợp lệ | **409** InvalidState |
| TC-IDR-08 | Thêm message | P3 | qa.employee.it | POST `/{id}/messages` | 200; trả id message |
| TC-IDR-09 | Close & scope âm | P1 | qa.employee.hr (ngoài scope) | POST `/{id}/close` request không thuộc scope | **403/404** |

## Ghi chú

- SLA policies seed: procurement/asset/it-support/payment/recruitment/communication-design/legal (target/warn hours khác nhau). Chỉ hiển thị, chưa có worker tính breach (JOB — out of scope).
- Workflow mutation hiện giữ hợp đồng optimistic ở FE nhưng tải lại theo query sau khi API xác nhận; kiểm bằng reload.
