# TC-UI-SEARCH: Tìm kiếm, việc trùng, tạo việc từ một câu (P3-11)

Tự động: `search.spec.ts`. Mỗi ca tự tạo dữ liệu của mình. Các câu mơ hồ được kiểm ở `quick-task.spec.ts`, ngưỡng so chữ ở `TitleMatchPolicyTests`, phần không lộ việc bảo mật ở `TaskSearchTests`.

- [ ] **TC-UI-SEA-01 — Tìm không dấu** · P0: gõ "ban" ra cả "bàn" và "bán"; gõ "bàn" chỉ ra "bàn"; thứ tự từ không quan trọng.
- [ ] **TC-UI-SEA-02 — Gõ sai một chữ** · P1: không có kết quả thì được hỏi "Có phải bạn tìm"; bấm vào mở đúng công việc.
- [ ] **TC-UI-SEA-03 — Báo việc trùng** · P0: tên giống việc đang mở thì được báo, mở ở thẻ mới; đổi tên khác thì hết báo; người không được xem việc đó không được báo.
- [ ] **TC-UI-SEA-04 — Tạo việc từ một câu** · P0: điền đúng tên, hạn, mức ưu tiên; "cho ai đó" thì hỏi chứ không tự giao; chưa bấm tạo thì chưa lưu.
- [ ] **TC-UI-SEA-05 — Ô chọn người tìm không dấu** · P1.
