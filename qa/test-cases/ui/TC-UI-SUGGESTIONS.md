# TC-UI-SUGGESTIONS: Gợi ý dựa trên quy tắc (P3-10)

Tự động: `suggestions.spec.ts`. Mỗi ca tự tạo dữ liệu của mình. Ngưỡng của từng quy tắc được kiểm ở `TaskSuggestionPolicyTests`, phần không lộ việc bảo mật ở `TaskSuggestionTests`.

- [ ] **TC-UI-SUG-01 — Nguy cơ trễ trong chi tiết công việc** · P0: nêu mức và từng lý do; bỏ việc phải chờ thì mức đổi ngay; việc đã xong không còn cảnh báo.
- [ ] **TC-UI-SUG-02 — Mục "Có thể sẽ trễ" ở trang tổng quan** · P1: có việc và lý do; bấm vào mở đúng công việc.
- [ ] **TC-UI-SUG-03 — Gợi ý khi tạo công việc** · P0: bấm chọn thì điền vào form, chưa lưu thì chưa có gì được tạo; lưu xong dữ liệu đúng như đã chọn.
- [ ] **TC-UI-SUG-04 — Nhân viên không có quyền phân công** · P0: chỉ thấy gợi ý ưu tiên; gọi thẳng API cũng không có danh sách người; xem nguy cơ của việc không được phép thì nhận 404.
