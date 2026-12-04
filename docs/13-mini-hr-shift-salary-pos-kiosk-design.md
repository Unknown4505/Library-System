# Nhân sự, ca làm, lương và nhân viên trên hóa đơn — LEADER-HR-01

**Implementation baseline:** `origin/main@b5da888a572b735bd34d02b3540227e9b3df9a72`. **Trạng thái consolidated integration 2026-12-01:** Backend PR #118 của Leader và Frontend PR #119 của Khang đã được hợp nhất sạch vào `feat/leader-mini-hr-final`; Leader remediation các contract cross-layer. Targeted 36/36, SQL disposable 11/11 và CMS regression subset 21/21 PASS. Chưa MERGED và không phải bằng chứng full E2E/production PASS.

**Kiến trúc chuẩn trên `c8` từ 2026-12-04:** tên feature tạm `MiniHr` không còn dùng trong production controller/service/view/asset. Thành phần dùng chung dùng `HR`/`HumanResources`; module nghiệp vụ dùng `Employees`, `WorkShifts`, `SalaryPayments`. Tên migration, commit, nhánh tích hợp và QA record cũ được giữ nguyên như bằng chứng lịch sử. CMS giữ nguyên sidebar và public URL.

**Employee–User onboarding:** CMS không còn bắt Admin nhập `UserId` thủ công. Endpoint SQL-paged `GET /api/employees/account-candidates` chỉ trả tài khoản active, chưa liên kết; riêng tài khoản hiện tại vẫn được trả để hiển thị an toàn kể cả đã inactive. Tạo User đi qua API Users hiện hữu, không lưu password trong draft Employee. Link mới yêu cầu User active và unique. Khi Employee đã có SalaryPayment Paid, mọi unlink/relink bị từ chối fail-closed cho tới khi có chính sách chuyển quyền lịch sử được duyệt; giữ nguyên link hiện tại vẫn hợp lệ.

## 1. Quyết định và ranh giới ứng dụng

`LEADER-HR-01`, `LEADER-HR-KIOSK-01`, `LEADER-HR-RECEIPT-01` và `HR-POS-SHIFT-01` được Leader duyệt. Một ca có nhiều nhân viên; Admin nhập giờ thực tế và chốt ca. POS dùng tài khoản quầy chung, chọn nhân viên trong ca đang hoạt động một lần cho phiên bán. Kiosk tự phục vụ không có lựa chọn nhân viên: Backend giải quyết người phụ trách máy theo ca. Cả hai Order lưu snapshot mã/tên nhân viên khi tạo Pending; cả hai receipt đọc snapshot đó. Không thêm PIN, check-in/out, camera integration, thuế, bảo hiểm hoặc tự chuyển lương.

```mermaid
erDiagram
    USER ||--o| EMPLOYEE : optional_personal_account
    EMPLOYEE ||--o{ EMPLOYEE_SHIFT_ASSIGNMENT : works
    WORK_SHIFT ||--o{ EMPLOYEE_SHIFT_ASSIGNMENT : contains
    KIOSK ||--o{ EMPLOYEE_SHIFT_ASSIGNMENT : assigned_primary
    EMPLOYEE_SHIFT_ASSIGNMENT ||--o{ ORDER : responsible_for
    KIOSK ||--o{ ORDER : originated_at
    EMPLOYEE ||--o{ SALARY_PAYMENT : receives
```

`Orders.UserId` tiếp tục chỉ tài khoản CMS/JWT tạo đơn, không đồng nghĩa nhân viên được chọn. Tài khoản POS chung không map vào một Employee. Chỉ JWT tài khoản cá nhân map duy nhất qua `Employees.UserId` mới được xem lương cá nhân Paid.

## 2. Schema và giới hạn ràng buộc

Migration mới `AddMiniHrShiftsAndOrderEmployeeSnapshots` bổ sung `Employees.EmploymentType` (1 FullTime, 2 PartTime; legacy backfill 1), `HourlyRate decimal(18,0)`; `SalaryPayments.EmploymentTypeSnapshot`, `WorkedHoursSnapshot decimal(7,2)`, `HourlyRateSnapshot decimal(18,0)`; `Orders.EmployeeShiftAssignmentId`, `KioskId`, `EmployeeCodeAtTime varchar(50)`, `EmployeeNameAtTime nvarchar(255)`. Các cột Order nullable cho dữ liệu cũ và đơn chưa có phân công. Không sửa migration HR lịch sử. Migration `EnforcePositiveMiniHrIds` (`20261201075412`) bổ sung xử lý dữ liệu `Id <= 0` / reseed `IDENTITY` và thêm ràng buộc `CHECK ([Id] >= 1)` (`CK_*_Positive`) cho `Employees`, `WorkShifts`, `EmployeeShiftAssignments`, `SalaryPayments`.

`WorkShifts`: tên, ngày bắt đầu địa phương, giờ bắt đầu/kết thúc, status Open/Finalized/Cancelled, actor và UTC time chốt. `EmployeeShiftAssignments`: ca, nhân viên, `AssignedKioskId` nullable, giờ thực tế nullable, active, note. Unique `(WorkShiftId, EmployeeId)` và filtered unique `(WorkShiftId, AssignedKioskId)` khi Kiosk khác null và assignment active. Một nhân viên phụ trách chính tối đa một máy mỗi ca; các người hỗ trợ máy không được biểu diễn như người phụ trách chính. Một máy có tối đa một người phụ trách chính trong cùng ca. Ca chồng thời gian giữa nhiều WorkShift không thể được DB unique bảo vệ: Backend phải tìm tất cả ca hợp lệ trong transaction và yêu cầu đúng một assignment cho từng Kiosk. Không chọn theo thứ tự ID.

FK ca, nhân viên, Kiosk và Order assignment dùng `RESTRICT`. Không xóa cứng Employee, ca hay assignment được tham chiếu. Unique EmployeeCode/UserId filtered và unique kỳ lương hiện hữu vẫn giữ. DB check enum, tiền/giờ không âm và status; điều kiện thời gian, active, cross-table, công thức lương, bảo vệ Paid thuộc Backend. `WorkedHours <= 744` là trần kỹ thuật; Backend còn kiểm giới hạn theo ca. Implementation hiện coi `EndTime < StartTime` là qua ngày và dùng interval `[start,end)`; `EndTime == StartTime` bị từ chối vì cách hiểu ca 24 giờ chưa được duyệt. Quy tắc này cần Leader nghiệm thu trước production.

## 3. Ca và lương

Admin tạo ca Open, phân công nhiều nhân viên, nhập giờ từng người và chốt. Chỉ assignment active thuộc ca Finalized có giờ hợp lệ mới góp vào lương Part-time. Không cho sửa giờ đã góp vào SalaryPayment Paid; Draft phải tính lại nếu nguồn giờ/rate thay đổi. Full-time dùng `CurrentBaseSalary`; Part-time dùng tổng giờ ca Finalized trong kỳ × `HourlyRate`. Backend chụp employment type, giờ, rate, base amount vào SalaryPayment, rồi tính `NetSalary = BaseSalarySnapshot + AllowanceAmount - DeductionAmount`. Đề xuất làm tròn VNĐ một lần sau phép nhân bằng `MidpointRounding.AwayFromZero`; cần Leader xác nhận. Không tin NetSalary client gửi.

Giữ `HR-DEC-01/02/03`: tháng 1–12, năm 2000–2100, unique employee/year/month; Draft không có actor/time Paid; chỉ Admin chuyển Draft→Paid atomically với actor JWT và UTC server; concurrent pay chỉ một lần; Paid bất biến. Manager/Staff chỉ xem own Paid khi có JWT cá nhân map Employee. Không có mapping thì deny.

**HR-QA-04 — APPROVED 2026-12-01:** quy trình nghỉ việc tối giản, không thêm schema. Admin phải chốt/gỡ phân công active trong ca Open và xử lý hết Salary Draft trước khi chuyển Employee sang inactive; Backend trả `409` nếu còn một trong hai nguồn tồn đọng. Employee inactive không được nhận assignment, checkout hoặc Salary Draft mới. Một Draft hợp lệ đã tồn tại trong trạng thái dữ liệu lịch sử vẫn được cập nhật/Pay để tránh treo quyết toán; lịch sử shift/salary/order và snapshot hóa đơn giữ nguyên.

## 4. POS và Kiosk identity

POS GET ca hiện tại trả đúng assignment active/Employee active. Nếu nhiều ca cùng hoạt động, người bán chọn ca rõ. FE giữ lựa chọn cho phiên; đổi người/ca, hết ca hoặc assignment mất hiệu lực thì chọn lại. Checkout gửi `assignmentId`; Backend kiểm tra lại trong transaction và snapshot EmployeeCode/FullName lúc tạo Order Pending. Đổi lựa chọn sau đó chỉ ảnh hưởng Order mới. Nếu Pending chọn nhầm, hủy/tạo lại; confirm/Paid không âm thầm đổi người phụ trách.

Kiosk lấy `KioskSettings:KioskId` từ cấu hình WPF (hiện dùng cho heartbeat). Backend branch ràng buộc ID với secret riêng từng máy lấy từ server configuration `HrIdentity:KioskCredentials:{id}` và header `X-KIOSK-SECRET`, rồi yêu cầu đúng một assignment active có `AssignedKioskId` trong ca hiện tại. Không nhận EmployeeId từ WPF. Nếu ID/secret sai, không có/mâu thuẫn phân công hoặc Employee inactive, Backend không gán mã giả hay chọn ngẫu nhiên. **Chính sách cấp/thu hồi credential và go-live strict còn cần Leader duyệt**; strict gate mặc định tắt, nhưng request đã gửi KioskId không được fallback khi secret sai. Order Pending giữ snapshot ban đầu khi ca chuyển.

`Orders.KioskId` truy vết máy. `EmployeeShiftAssignmentId` truy vết ca/người; snapshot code/name bảo vệ hóa đơn khi hồ sơ đổi hoặc nhân viên nghỉ. Backend guard không cho đổi Kiosk/giờ hoặc xóa phân công làm sai Order/Paid salary history. Receipt POS (`PosReceiptDto`) và Kiosk (`ReceiptDto`) đã thêm `employeeCode`, `employeeName` nullable cho legacy. POS có thể có label “Thu ngân”, Kiosk “Nhân viên phụ trách”; không expose salary, phone, email, UserId hoặc EmployeeId cho WPF. CMS POS hiện ghi đè CashierName bằng tên user đăng nhập; FE phải bỏ hành vi đó sau khi tích hợp. Không thay đổi luồng thanh toán và trạng thái Order hiện hữu.

## 5. API — implemented in branch, chưa merged

Tất cả dùng `ApiResponseDto<T>` hiện hữu; 400 input sai, 401 thiếu auth, 403 sai quyền, 404 không tồn tại, 409 xung đột trạng thái/unique.

| Method | Route | Role | Request / Response và validation chính |
|---|---|---|---|
| GET/POST | `/api/employees` | Admin | Filter/paging hoặc tạo hồ sơ; code/UserId unique, type/rate hợp lệ |
| GET | `/api/employees/account-candidates` | Admin | Lookup tài khoản eligible theo keyword/currentEmployeeId, phân trang tại SQL; không trả password hash |
| GET/PUT/PATCH | `/api/employees/{id}` / `{id}/status` | Admin | Chi tiết, cập nhật, vô hiệu hóa; không hard delete |
| GET/POST | `/api/work-shifts` | Admin | Lọc ngày/status hoặc tạo ca |
| PUT | `/api/work-shifts/{id}` | Admin | Sửa ca Open chưa khóa lịch sử |
| PUT | `/api/work-shifts/{id}/assignments` | Admin | Phân công, AssignedKioskId, giờ, active; unique và conflict |
| POST | `/api/work-shifts/{id}/finalize` | Admin | Chốt actor/time; thiếu giờ hoặc đã chốt trả 409 |
| GET | `/api/pos/active-shifts` | Admin, Staff | Ca hiện tại và nhân viên hợp lệ; không fallback toàn bộ |
| GET | `/api/pos/assignment-policy` | Admin, Staff | Chỉ trả boolean strict POS; không lộ secret hoặc cấu hình khác |
| GET | `/api/hr/kiosks` | Admin | Lookup Kiosk tối thiểu cho màn hình phân công; không trả credential/telemetry nhạy cảm |
| GET/POST | `/api/salary-payments` | Admin | Lọc kỳ hoặc tạo Draft do Backend tính |
| GET/PUT | `/api/salary-payments/{id}` | Admin; own Paid GET theo JWT cá nhân | Chi tiết/sửa Draft; row ownership |
| POST | `/api/salary-payments/{id}/pay` | Admin | Body confirmation revision; Draft→Paid CAS atomic, 400 malformed và 409 stale/race |
| GET | `/api/salary-payments/me` | Manager, Staff tài khoản cá nhân | Chỉ own Paid; shared POS không dùng selected employee |

POS checkout nhận `assignmentId`; Kiosk checkout nhận `kioskId` và header `X-KIOSK-SECRET`; Order detail/list/receipt trả snapshot. `HrIdentity:StrictPosAssignment` và `HrIdentity:StrictKioskIdentity` mặc định `false`; strict mode không fallback. Secret từng Kiosk chỉ đến từ server configuration/environment, không commit vào repository. DTO cụ thể: `EmployeeDto`, `WorkShiftDto` với assignments, `SalaryPaymentDto`, `PosReceiptDto` và `ReceiptDto` mở rộng. Backend lấy actor và employee snapshot từ dữ liệu server.

## 6. QA, migration và handoff

**Consolidated evidence 2026-12-01:** Debug/Release build PASS; targeted Backend/CMS contract Release 36/36; SQL disposable 11/11; nhóm CMS regression từng có 8 lỗi baseline nay 21/21 PASS ngoài sandbox; full repository Release 258 PASS/41 environment-gated SKIP/0 FAIL. Coverage mới gồm POS legacy/strict matrix, inactive assignment history giữ read-only, salary stale revision kể cả cùng Net nhưng khác thành phần, và ReceiptDto dùng chung. Không suy rộng automated QA thành browser/WPF/physical-device E2E hoặc production PASS.

**Backend Mini HR @Unknown4505 (Leader):** Employee API → Shift/Assignment API → POS validation/snapshot → Kiosk device validation/responsibility resolution → Salary Draft/Paid → receipt contract. **Frontend @lehuukhang:** CMS Employees → CMS Shifts → POS chọn người trong ca/receipt → CMS Salary → WPF Kiosk device config/receipt hiển thị mã/tên Backend trả → integration tests. **@thien33 không còn owner Backend của riêng Mini HR**, ownership module khác giữ nguyên. Kiosk không có UI chọn nhân viên. Các GitHub issues dưới đây chỉ là draft, chưa tạo.

## 7. Quyết định còn chờ trước khi bật production

1. Credential định danh riêng cho từng Kiosk và chính sách cấp/thu hồi; `KioskId` trong JSON hoặc heartbeat hiện chưa đủ tin cậy.
2. Chặn checkout mới khi thiếu/mâu thuẫn phân công Kiosk; thời điểm bật gate sau khi backfill cấu hình/QA.
3. Thời điểm cho phép finalize sớm trước khi ca kết thúc; hiện Backend revalidate giờ/overlap/Paid source nhưng chưa chặn theo đồng hồ vì policy chưa được duyệt.
4. Quy tắc ca qua nửa đêm, ca chồng giờ và giới hạn giờ thực tế.
5. Làm tròn tiền giờ lẻ; khóa/điều chỉnh nguồn giờ sau Draft/Paid.
6. Một nhân viên phụ trách chính tối đa một Kiosk mỗi ca theo schema tối giản; nếu cửa hàng cần nhiều máy/người, phải xét bảng mapping riêng.

## 8. GitHub issue drafts — chưa tạo issue

| Title | Owner | Priority | Dependencies | Files dự kiến | Scope và acceptance |
|---|---|---|---|---|---|
| HR-DB SQL disposable verification | @Unknown4505 | P0 | Migration mới | Infrastructure/Migrations, QA evidence ngoài project | Apply/rollback trên DB disposable; HR-DB-01..08 PASS, legacy Orders còn đọc được |
| HR Employee API | @Unknown4505 | P0 | HR-DB | API/Controllers, Application/Services/DTOs, Infrastructure/Repositories | **IMPLEMENTED IN BRANCH**; Admin CRUD/status; unique EmployeeCode/UserId; không hard delete |
| HR Shift/Assignment API | @Unknown4505 | P0 | Employee API | API, Application, Infrastructure | **IMPLEMENTED IN BRANCH**; nhiều nhân viên/ca; finalize; overlap/inactive/paid guards |
| HR Salary Draft/Paid API | @Unknown4505 | P0 | Shift API | API, Application, Infrastructure | **IMPLEMENTED IN BRANCH**; Full-time/Part-time snapshot, atomic Pay, own-Paid authorization |
| HR POS employee resolution | BE @Unknown4505; FE @lehuukhang; remediation Leader | P0 | Shift API | OrdersController, OrderService, CMS POS | **INTEGRATED / NOT MERGED**; legacy/strict policy contract implemented; rollout pending |
| HR Kiosk device/responsibility resolution | @Unknown4505 | P0 | Shift API, device credential decision | Kiosk/Orders API, Application | **IMPLEMENTED IN BRANCH / PRODUCTION ROLLOUT PENDING** |
| HR receipt backend contract | @Unknown4505 | P0 | POS/Kiosk resolution | PosReceiptDto, ReceiptDto, OrderService | **IMPLEMENTED IN BRANCH**; snapshot-first, legacy nullable |
| HR combined automated QA | @Unknown4505 | P0 | BE+FE tasks | BookKiosk.Tests | Targeted 36/36 + SQL disposable 11/11 + CMS subset 21/21 PASS; full E2E pending |
| HR Employee CMS | @lehuukhang | P0 | Employee API | CMS Controllers/Views/Models | CRUD/status với API thật; tiền chỉ Admin thấy |
| HR Shift CMS | @lehuukhang | P0 | Shift API | CMS Controllers/Views/Models | Phân công, Kiosk primary, nhập giờ, chốt; không cho sửa Paid source |
| HR Salary CMS | @lehuukhang | P0 | Salary API | CMS Controllers/Views/Models | Draft/Paid và lịch sử trên một màn hình; không tính tiền ở FE |
| HR POS selection and receipt | @lehuukhang | P0 | POS BE/receipt | CMS Pos Views/Controller/Models | Chỉ assignment ca hiện tại; giữ lựa chọn theo phiên; bỏ override CashierName; mã/tên snapshot |
| HR WPF Kiosk receipt | @lehuukhang | P0 | Receipt BE | Kiosk Receipt DTO/View | Chỉ hiện/in employeeCode/name server trả; không có chọn nhân viên trên WPF |
| HR FE integration QA | @lehuukhang | P0 | FE tasks | Bộ test ngoài project theo quy ước Leader | CMS/Kiosk integration evidence, không dùng mock để kết luận E2E |
| HR independent E2E | @Unknown4505 | P0 | Tất cả API/UI, device credential | docs/11 và QA evidence | Employee→Shift→POS/Kiosk→Receipt→Salary trên SQL QA; không regression thanh toán |
