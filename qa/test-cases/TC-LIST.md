# TC-LIST — Paging, Filter, Search, Sort (P1-05)

Áp cho 3 list: `/tasks`, `/projects`, `/inter-department-requests`. Response envelope: `{items,total,page,pageSize}`. `page≥1`, `pageSize 1..100` (mặc định 25). Base `{{baseUrl}}`.

| ID | Tiêu đề | Ưu tiên | Tài khoản | Các bước / Dữ liệu | Kết quả kỳ vọng |
| --- | --- | --- | --- | --- | --- |
| TC-LIST-01 | Envelope mặc định (tasks) | P1 | qa.manager.it | GET `/tasks` | 200; có `items,total,page=1,pageSize=25` |
| TC-LIST-02 | Phân trang ổn định | P1 | qa.manager.it | GET `/tasks?page=1&pageSize=10` rồi `page=2` | không trùng/sót item giữa 2 trang (cùng mốc dữ liệu) |
| TC-LIST-03 | pageSize vượt max | P1 | qa.manager.it | `pageSize=101` | **400** (không tự nới) |
| TC-LIST-04 | page=0 | P2 | qa.manager.it | `page=0` | **400** |
| TC-LIST-05 | Search theo tên/mã/mô tả | P1 | qa.manager.it | `search=<chuỗi>` | chỉ trả item khớp; `total` phản ánh đúng |
| TC-LIST-06 | Search ký tự wildcard literal | P2 | qa.manager.it | `search=50%_x\` | `%`,`_`,`\` coi là ký tự thường, không phải wildcard |
| TC-LIST-07 | Search tiếng Việt hoa/thường | P2 | qa.manager.it | `search=cÔng` | khớp không phân biệt hoa/thường, vẫn phân biệt dấu |
| TC-LIST-08 | Filter + sort (tasks) | P1 | qa.manager.it | `statusIds=3&priorityId=3&sort=dueDate&direction=asc` | lọc đúng; null-last; thứ tự có khóa phụ ID |
| TC-LIST-09 | Sort không hợp lệ | P2 | qa.manager.it | `sort=hacker` | **400** (allowlist) |
| TC-LIST-10 | Scope trong COUNT (tasks) | P1 | qa.manager.hr | GET `/tasks` (mặc định) | `total` KHÔNG đếm task IT/confidential ngoài scope |
| TC-LIST-11 | Projects list scoped | P2 | qa.manager.it, qa.employee.hr | GET `/projects?page=1` | envelope; scope đúng theo role |
| TC-LIST-12 | IDR list scoped | P2 | qa.manager.it | GET `/inter-department-requests?status=...` | envelope; chỉ request thuộc scope (phòng tiếp nhận/owner) |

## Oracle & ghi chú

- **Scope trước LIMIT/OFFSET (TC-LIST-10)**: điều kiện scope/confidential/archive nằm trong cả COUNT và SELECT → `total` không được lộ số lượng ngoài quyền. Đây là ca chống rò rỉ quan trọng.
- **Tham số tasks**: `statusIds` (lặp lại, giá trị 1..9), `priorityId`, `departmentId`, `projectId`, `assigneeId`, `dueFrom`, `dueTo`; sort ∈ `createdAt|updatedAt|dueDate|title|priority|progress`.
- **Tham số projects/IDR** (`ScopedListQuery`): `departmentId`, `ownerId`, `status`, `type`(IDR), `priority`(IDR), `dueFrom`, `dueTo`; sort ∈ `createdAt|updatedAt|title|dueDate`.
- **FE URL restoration**: trên task board, đổi filter/trang → URL đổi; reload/back/forward khôi phục đúng trạng thái; search debounce 300ms; đổi filter đưa về trang 1. Kiểm trên UI và ghi evidence ảnh.
- **Giới hạn đã biết**: OFFSET sâu và substring có thể scan; chưa có trigram/full-text. Không coi là lỗi.
