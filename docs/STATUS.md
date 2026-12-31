# Tiến độ dự án và việc tiếp theo

Cập nhật: **30/12/2026**. Người mới vào dự án nên đọc trang này trước.

Đây là nguồn đúng nhất về **đã làm tới đâu**. [Roadmap gốc](audit/12-implementation-roadmap.md) và [bảng đối chiếu yêu cầu](audit/11-srs-traceability-matrix.md) viết từ tháng 10/2026: vẫn dùng để xem mục tiêu và tiêu chí nghiệm thu của từng mục, nhưng nhiều dòng trạng thái trong đó đã cũ.

## Tóm tắt

- **Dùng được từ đầu đến cuối:** công việc, dự án, phòng ban, phân quyền, yêu cầu liên phòng, bình luận, tệp đính kèm, thông báo, nhắc hạn, lịch, mẫu và việc lặp lại, báo cáo, nhật ký hệ thống.
- **Chưa làm:** email, các tính năng AI, đưa app lên mạng.
- App hiện chạy trên máy cá nhân, dữ liệu nằm trên Supabase.

## Đã xong

| Mã | Hạng mục | Chi tiết |
| --- | --- | --- |
| P0 | Migration, bộ test, trạng thái công việc, đăng nhập có xoay vòng token | [Roadmap](audit/12-implementation-roadmap.md) |
| P1-01 | Phân quyền theo vai trò, phòng ban và công việc bảo mật | [Ma trận quyền](../qa/02-rbac-permission-matrix.md) |
| P1-03 | Cây phòng ban, trưởng phòng, ngừng hoạt động | [Roadmap](audit/12-implementation-roadmap.md) |
| P1-04 | Tạo, sửa, lưu trữ, sao chép công việc; giao việc khác phòng; đủ thông tin thì giao thẳng cho người nhận | [P1-04](progress/P1-04.md) |
| P1-05 | Phân trang, lọc, tìm kiếm trên máy chủ | [P1-05](progress/P1-05.md) |
| P1-06 | Nhiệm vụ con và tiến độ công việc cha | [P1-06](progress/P1-06.md) |
| P2-01 | Bình luận, trả lời, nhắc tên, ghi chú nội bộ | [P2-01](progress/P2-01.md) |
| P2-02 | Tệp đính kèm riêng tư | [P2-02](progress/P2-02.md) |
| P2-03 | Nhật ký thay đổi chỉ ghi thêm | [P2-03](progress/P2-03.md) |
| P3-01 | Nhắc hạn công việc (trước 3 ngày, đúng ngày, khi trễ) và yêu cầu liên phòng (sắp đến hạn, quá hạn) | [P3-01](progress/P3-01.md) |
| P3-03 | Báo cáo theo thời gian, phòng ban, người xử lý; xuất Excel | [P3-03](progress/P3-03.md) |
| P3-06 | Mẫu công việc và công việc lặp lại theo tuần, theo tháng (ngoài roadmap gốc) | [P3-06](progress/P3-06.md) |
| P3-05 | Lọc nhanh, bộ lọc tự lưu, giới hạn số việc mỗi cột (ngoài roadmap gốc) | [P3-05](progress/P3-05.md) |
| P3-04 | Nhãn màu, lịch theo hạn (kéo thả để đổi hạn), thứ tự công việc, bảng tự cập nhật (ngoài roadmap gốc) | [P3-04](progress/P3-04.md) |
| P3-07 | Tạo, sửa, kết thúc dự án và quản lý thành viên; thông báo gia hạn và trao đổi liên phòng; cửa sổ hỏi lại trước khi bỏ nội dung chưa lưu | [P3-07](progress/P3-07.md) |
| P3-08 | Đổi mật khẩu; quản trị viên tạo, sửa tài khoản và đặt lại mật khẩu; sửa, xóa bình luận; khôi phục công việc đã lưu trữ; sửa, rút phiếu liên phòng | [P3-08](progress/P3-08.md) |
| Giao diện | Nền sáng/tối, điện thoại, dấu đang tải, tiếng Việt thống nhất | |
| CI | Mỗi lần push đều build và chạy test với PostgreSQL tạm, không cần khóa bí mật | [ci.yml](../.github/workflows/ci.yml) |

## Làm được một phần

| Mã | Đã có | Còn thiếu |
| --- | --- | --- |
| P1-02 Quản trị người dùng | Danh sách, tạo, sửa, khóa/mở, đặt lại mật khẩu, cấp vai trò và phạm vi | Sửa quyền của từng vai trò |
| P2-04 Thông báo | Lưu lại, đếm chưa đọc, hiện ngay qua SignalR | **Email** (đã quyết định hoãn 14/12/2026), nên quên mật khẩu thì phải nhờ quản trị viên đặt lại; người dùng chưa chọn được loại thông báo muốn nhận |
| P3-02 Dashboard | Số liệu theo phạm vi của từng người | Màn hình riêng cho giám đốc. Xu hướng theo thời gian đã có ở trang Báo cáo |
| P3-03 Báo cáo | Công việc, Excel | PDF; báo cáo cho yêu cầu liên phòng |
| Yêu cầu liên phòng | Toàn bộ các bước xử lý, sửa và rút phiếu, nhắc hạn, trao đổi | Đính kèm tệp |
| Tệp đính kèm | Thêm ở chi tiết công việc | Thêm ngay khi tạo công việc |
| Tìm kiếm | Tìm trong từng danh sách; ô trên cùng tìm công việc | Tìm một lần ra cả dự án, yêu cầu và người |

## Chưa làm

| Mã | Hạng mục | Ghi chú |
| --- | --- | --- |
| P4-01 đến P4-03 | AI: soạn công việc, tóm tắt, gợi ý ưu tiên và rủi ro | Chỉ có bảng dữ liệu, chưa có xử lý. Cần nhà cung cấp AI và chi phí, chưa quyết định |
| P5-01 đến P5-05 | AI: gợi ý người nhận, tìm theo ngữ nghĩa, chatbot, tự phân loại, tạo việc từ email | Làm sau P4 |
| Đưa app lên mạng | | Địa chỉ API trong `app.constants.ts` và CORS trong `Program.cs` đang ghi cứng `localhost`. Cần thêm tài khoản demo bị giới hạn quyền |

## Kế hoạch kế tiếp

Thứ tự đề xuất, có thể đổi:

1. Quay video giới thiệu.
2. Đưa app lên mạng, nếu cần cho người khác dùng thử.

**Đã cân nhắc và không làm:** sprint, story point và burndown (không hợp với công việc văn phòng); tự tạo cột và quy trình riêng (đụng vào phân quyền, nhắc hạn và số liệu hiện có).

## Những điểm cần biết trước khi sửa code

- **Migration chỉ thêm, không sửa file cũ.** Mới nhất là `0017`. Ở máy phát triển, chạy `POST /api/dev/migrate`. Xem [hướng dẫn](../backend/EnterpriseTask/EnterpriseTask.Infrastructure/Persistence/Migrations/README.md).
- **Quyền do máy chủ quyết định.** Giao diện chỉ ẩn những gì máy chủ sẽ từ chối. Mọi số liệu dùng chung `PostgresTaskQueries.ScopeSql` và `TaskMetricSql`; không viết định nghĩa "trễ hạn" thứ hai.
- **Ngày tính theo giờ Việt Nam**, dùng `BusinessDate`.
- **Đừng đọc signal khi gọi API bên trong `effect()`** của Angular nếu không bọc `untracked()`: trang sẽ tải lại không dừng. Lỗi này đã xảy ra một lần.
- **Test:** `pwsh scripts/Test-Integration.ps1 -Browser` cho máy chủ, `npm test` cho giao diện, `pwsh scripts/Test-Playwright.ps1` cho cả app trên trình duyệt. Tắt API trước khi build lại trên Windows.
- **Dữ liệu demo:** [reset-demo-data.sql](../scripts/demo-data/reset-demo-data.sql) xóa dữ liệu nghiệp vụ hiện có, đọc kỹ đầu file.

## Nợ kỹ thuật

- Công việc trễ được tính theo ngày, không tự đổi sang trạng thái "Quá hạn".
- Yêu cầu liên phòng chưa có cột "thời điểm hoàn tất", nên thời gian trễ của phiếu đã xong nhưng chưa đóng tính theo lần cập nhật cuối.
- Nhắc hạn và công việc lặp lại chỉ chạy khi API đang bật. Bật lại thì công việc lặp chỉ tạo bù kỳ gần nhất.
- Khi một kỳ lặp không tạo được việc, app chỉ báo trên trang mẫu, chưa gửi thông báo.
- Bộ Playwright (103 ca) chạy đủ và đạt ngày 31/12/2026 trên môi trường dùng xong bỏ, với phần đăng nhập và lưu tệp của Supabase được giả lập. Bộ này chạy bằng tay, chưa nằm trong CI.
- Mỗi lần gọi Supabase từ máy cá nhân thường mất khoảng 0,5–2 giây, đôi khi lâu hơn.
- Lọc ngày ở nhật ký hệ thống tính theo giờ UTC, lệch 7 tiếng so với giờ Việt Nam.
- Tín hiệu cập nhật bảng gửi tới mọi người đang mở app. Nếu có rất nhiều người dùng, nên chia theo phòng ban.
- Sau khi đổi mật khẩu hoặc chuyển phòng ban, mã truy cập đã cấp vẫn dùng được cho tới khi hết hạn (mặc định 60 phút).
- App nhắc nhưng chưa bắt buộc đổi mật khẩu tạm.
- Chưa đo tải khi nhiều người dùng cùng lúc.
- Màn quản lý người dùng, phòng ban và đăng nhập chỉ được kiểm bằng Playwright, chưa có test riêng cho từng component.
- Vài file rỗng còn lại từ khung ban đầu: `role.guard.ts`, `company.service.ts`, `team.service.ts`, `priority-color.pipe.ts`.

## Cách giữ trang này đúng

Xong một hạng mục thì sửa trang này trong cùng lần commit: chuyển dòng sang bảng "Đã xong", cập nhật ngày, và thêm ghi chú trong `docs/progress/` nếu có quyết định cần giải thích.