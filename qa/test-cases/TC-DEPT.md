# TC-DEP — Department Hierarchy (P1-03)

`cards`/`options` cho người đã đăng nhập (theo scope); list/tree/create/update/manager/deactivate là `AdminOnly`. Base `{{baseUrl}}`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-DEP-01 | Cards theo scope | P2 | qa.manager.it | GET `/departments/cards` | 200; chỉ phòng trong scope |
| TC-DEP-02 | Options active | P3 | qa.employee.it | GET `/departments/options` | 200; danh sách phòng active |
| TC-DEP-03 | Admin list (include inactive) | P2 | qa.admin | GET `/departments?includeInactive=true` | 200; cả inactive |
| TC-DEP-04 | Tree | P2 | qa.admin | GET `/departments/tree` | 200; cây parent/child |
| TC-DEP-05 | Non-admin gọi list | P1 | qa.manager.it | GET `/departments` | **403** |
| TC-DEP-06 | Tạo phòng ban | P1 | qa.admin | POST `/departments` (companyId, code, name) | 201; trả id |
| TC-DEP-07 | Trùng code/name | P1 | qa.admin | tạo trùng code hoặc name trong cùng company | **409** DuplicateCodeOrName |
| TC-DEP-08 | Tên rỗng | P2 | qa.admin | POST name rỗng | **400** |
| TC-DEP-09 | Cập nhật tạo chu trình/self-parent | P1 | qa.admin | PUT parent = chính nó / tạo vòng | **409** SelfParent/Cycle |
| TC-DEP-10 | Deactivate khi còn task/child active | P1 | qa.admin | POST `/departments/{id}/deactivate` phòng còn task/child | **409** ActiveTasks/ActiveChildren |
| TC-DEP-11 | Gán manager active | P2 | qa.admin | PUT `/departments/{id}/manager` `{managerId}` | 204; manager không active → 404 ManagerNotFound |

## Ghi chú

- Dữ liệu seed sẵn: company `DEMO`, phòng `IT/HR/ACC/MKT`. Dùng ACC/MKT làm phòng nháp để tạo/deactivate không ảnh hưởng dữ liệu IT/HR test.
- Audit ghi theo transaction cho create/update/manager/deactivate (xác minh gián tiếp qua hành vi; truy vấn `audit_logs` trực tiếp là follow-up của dev).
- Deactivate dùng trạng thái inactive, không xoá vật lý.
