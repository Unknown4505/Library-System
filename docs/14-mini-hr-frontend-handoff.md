# Human Resources Frontend Handoff — Khang

**Backend base:** `main@b5da888a572b735bd34d02b3540227e9b3df9a72`

**Backend commits:** implementation `3bc830f`, active-actor/privacy hardening `858564a`, checkout regression compatibility `9692abc` trên `feat/leader-mini-hr-backend`

**Owner:** Backend `@Unknown4505`; Frontend `@lehuukhang`

**Status:** Backend PR #118 và Frontend PR #119 đã được hợp nhất qua PR #120. Source FE hiện có remediation CMS Nhân sự trên `c8`; Backend/SQL đã được kiểm tra độc lập, còn visual/browser acceptance do Leader tự nghiệm thu. Không suy rộng kết quả Backend/SQL thành full E2E PASS.

## Kiến trúc CMS chuẩn hóa trên `c8` (2026-12-04)

- `EmployeesController`, `WorkShiftsController`, `SalaryPaymentsController` sở hữu view/proxy route của từng resource; public URL vẫn là `/Employees`, `/WorkShifts`, `/SalaryPayments`.
- `HumanResourcesApi` là adapter HTTP dùng chung; không tạo thêm service song song cho từng resource và không đổi Backend API contract.
- View nằm tại `Views/Employees`, `Views/WorkShifts`, `Views/SalaryPayments`; asset gồm `hr.css`, `hr-common.js` và JavaScript riêng từng resource.
- Lỗi validation hiển thị cạnh input và trong editor thay vì chỉ ở đầu trang; thông báo thành công tự ẩn sau timeout, lỗi cần xử lý vẫn giữ cho tới khi người dùng sửa hoặc đóng form.
- Sidebar giữ nguyên nhóm **NHÂN SỰ**, ba menu **Nhân viên / Ca làm / Lương**, icon, thứ tự, role visibility; **Tài khoản người dùng** tiếp tục ở **HỆ THỐNG**.
- Tên `MiniHr` chỉ còn trong migration/commit/QA record lịch sử. Không đổi tên migration đã áp dụng.

### Onboarding tài khoản Employee

Form Employee có ba lựa chọn: không liên kết, chọn tài khoản eligible, hoặc tạo User mới trong modal. Lookup hỗ trợ keyword và SQL pagination, hiển thị username/họ tên/role/status; không hiển thị password hash. Modal tạo User giữ nguyên draft Employee, xóa password sau thành công và chỉ hoàn tất liên kết khi Admin lưu Employee. Đổi/gỡ link cần xác nhận rõ ảnh hưởng quyền xem lương.

Policy bảo mật fail-closed: link mới chỉ nhận User active và chưa liên kết; link hiện tại có thể giữ khi User đã inactive. Nếu Employee đã có phiếu Paid, Backend từ chối unlink/relink để không chuyển quyền xem lịch sử lương âm thầm. Policy này phải được thay bằng quy trình audit/migration được phê duyệt nếu nghiệp vụ sau này cho phép chuyển quyền.

**QA trên `c8` ngày 2026-12-04:** canonical Release solution build PASS (0 warning, 0 error); JavaScript syntax và `git diff --check` PASS; targeted HR/controller/onboarding regression **56/56 PASS**; SQL Server disposable HR regression + onboarding + HTTP account-candidate **15/15 PASS** và fixture cleanup thành công. Nhóm Razor/Dashboard bị DataProtection sandbox chặn đã chạy ngoài sandbox **21/21 PASS**. Full suite trong sandbox ghi nhận 298 PASS, 55 environment-gated SKIP và 8 DataProtection failures nói trên; không ghi full-suite PASS từ lần chạy đó. Browser/visual acceptance vẫn chưa chạy, vì vậy không suy rộng thành full E2E/UI acceptance.

## 0. CMS Mini HR workflow sau remediation ngày 01/12/2026

- WorkShift dùng trạng thái UI tường minh `CREATE`, `EDIT`, `READ-ONLY`. Nút **Tạo ca** luôn xóa ID và state phân công cũ rồi gọi create; **Lưu thay đổi** chỉ gửi ID của ca đang chọn. Sau create, danh sách được tải lại và thông báo nếu bản ghi mới bị bộ lọc hiện tại che khuất.
- Form giờ thực tế dùng hai số nguyên **giờ/phút**. Để trống được gửi `null`; nhập `0 giờ 0 phút` được gửi `0`. Phút giới hạn `0..59` và theo bước 3 phút để quy đổi chính xác sang contract `decimal(7,2)` mà không làm tròn ngầm; dữ liệu lịch sử không biểu diễn tròn theo phút được giữ nguyên nếu người dùng không nhập lại. Backend tiếp tục là validation cuối cùng.
- Phân công vẫn theo full replacement atomic. Dòng chỉ chuyển thành dirty state sau **Thêm / cập nhật dòng**, rồi Admin bấm **Lưu phân công** một lần. Kiosk là tùy chọn; lookup rỗng hợp lệ không khóa lưu, lookup lỗi thì khóa mutation, hiển thị lỗi và cho tải lại để tránh ghi đè `AssignedKioskId` đã lưu bằng dữ liệu không xác định.
- **Chốt ca** chỉ bật khi ca Open, có assignment active, mọi assignment active có WorkedHours (kể cả `0`), không còn thay đổi chưa lưu và không có request/conflict yêu cầu reload. Ca Finalized chuyển read-only.
- Employees, WorkShifts và SalaryPayments dùng cùng page header, card, editor panel, spacing và responsive rules. Thay đổi này không thêm API, migration hay nghiệp vụ mới.
- Migration `20261201075412_EnforcePositiveMiniHrIds` xử lý các bản ghi `Id <= 0` (nếu có), reseed `IDENTITY` và bổ sung `CHECK ([Id] >= 1)` cho `Employees`, `WorkShifts`, `EmployeeShiftAssignments`, `SalaryPayments` để đảm bảo API luôn trả `employeeId >= 1` cho các dropdown phân công ca và bảng lương.

**QA tại working tree `c8` trước commit:** Debug/Release build PASS bằng output tách riêng do API/CMS local đang khóa output mặc định; `MiniHrBackendTests` 33/33 PASS; `MiniHrSqlAcceptanceTests` 12/12 PASS trên database disposable `MSI\SQLEXPRESS02`; toàn bộ namespace Backend + SQL 175/175 PASS. Browser/visual QA và screenshot **NOT RUN — LEADER ACCEPTANCE**, theo chỉ đạo Leader; không ghi UI PASS hoặc full E2E PASS. AutoMapper 13.0.1 và `System.Security.Cryptography.Pkcs` 9.0.11 vẫn có advisory NuGet và là security dependency follow-up riêng.

## 1. Response và lỗi chung

Tất cả endpoint dùng `ApiResponseDto<T>`. HTTP: `400` input sai; `401` thiếu/sai authentication; `403` sai role/ownership/credential; `404` không tồn tại; `409` duplicate, stale state hoặc concurrency conflict. FE phải hiển thị `message`, không suy luận business rule từ exception text hay tự tính lương.

## 2. Endpoints và role

| Method | Route | Role | Ghi chú |
|---|---|---|---|
| GET/POST | `/api/employees` | Admin | Filter `keyword`, `employmentType`, `isActive`, `page`, `pageSize`; POST tạo hồ sơ |
| GET | `/api/employees/account-candidates` | Admin | Filter `keyword`, `currentEmployeeId`, paging; chỉ trả metadata tài khoản an toàn |
| GET/PUT | `/api/employees/{id}` | Admin | Detail/update; không hard-delete |
| PATCH | `/api/employees/{id}/status` | Admin | Body `{ "isActive": false }` |
| GET/POST | `/api/work-shifts` | Admin | Filter `fromDate`, `toDate`, `status`, paging; POST tạo ca Open |
| PUT | `/api/work-shifts/{id}` | Admin | Chỉ ca Open chưa khóa lịch sử |
| PUT | `/api/work-shifts/{id}/assignments` | Admin | Full replacement atomic của danh sách phân công |
| POST | `/api/work-shifts/{id}/finalize` | Admin | Actor từ JWT; mọi assignment active phải có `workedHours` |
| GET | `/api/pos/active-shifts` | Admin, Staff | Chỉ ca/assignment/Employee đang hợp lệ; không fallback toàn bộ Employees |
| GET | `/api/pos/assignment-policy` | Admin, Staff | `{ strictAssignmentRequired }`; nếu request lỗi, FE không được tự suy luận strict OFF |
| GET | `/api/hr/kiosks` | Admin | Nguồn lookup an toàn khi phân công; chỉ `kioskId`, `kioskName`, `status`, `areaName` |
| GET/POST | `/api/salary-payments` | Admin | Filter hoặc tạo Draft do server tính |
| GET/PUT | `/api/salary-payments/{id}` | Admin; GET own Paid cho Manager/Staff | PUT chỉ Draft |
| POST | `/api/salary-payments/{id}/pay` | Admin | Body `{ confirmationRevision }`; malformed 400; stale/concurrent 409 và bắt buộc reload/review |
| GET | `/api/salary-payments/me` | Manager, Staff | Chỉ Paid của Employee map đúng JWT UserId |
| POST | `/api/orders/counter/checkout` | Admin, Staff | Thêm `assignmentId` nullable trong rollout legacy |
| POST | `/api/orders/kiosk/checkout` | API key + device credential khi có `kioskId` | Thêm `kioskId`; header `X-KIOSK-SECRET` |

## 3. JSON contract mẫu

### Employee

```json
{
  "employeeCode": "NV-001",
  "userId": null,
  "fullName": "Nguyễn Văn An",
  "phoneNumber": "0900000000",
  "email": "an@example.com",
  "position": "Nhân viên bán hàng",
  "hireDate": "2026-11-30T00:00:00",
  "currentBaseSalary": null,
  "employmentType": 2,
  "hourlyRate": 30000
}
```

`EmployeeCode` trim + uppercase, unique; FullTime dùng `currentBaseSalary`, PartTime dùng `hourlyRate`; tiền VNĐ là số nguyên không âm. `UserId` tùy chọn, phải tồn tại và chỉ map một Employee.

Khi PATCH status sang inactive, Backend trả `409` nếu Employee còn assignment active trong ca Open hoặc Salary Draft chưa thanh toán. FE phải hướng Admin chốt/gỡ ca và Pay Draft trước; không tự bỏ qua cảnh báo. Employee inactive không xuất hiện trong nguồn chọn ca/checkout và không được tạo Salary Draft mới. Draft hợp lệ đã tồn tại do dữ liệu lịch sử vẫn có thể update/Pay; không tạo module quyết toán riêng.

### Ca và phân công

```json
{
  "shiftName": "Ca tối",
  "workDate": "2026-11-30",
  "startTime": "22:00:00",
  "endTime": "06:00:00"
}
```

```json
{
  "assignments": [
    { "employeeId": 12, "assignedKioskId": 1, "workedHours": 8.0, "isActive": true, "note": null },
    { "employeeId": 13, "assignedKioskId": null, "workedHours": 7.5, "isActive": true, "note": null }
  ]
}
```

Danh sách assignment PUT là full replacement. `workedHours=null` nghĩa chưa nhập, khác `0`. FE không cho finalize khi còn null. Ca qua đêm dùng ngày bắt đầu; interval `[start,end)`. `startTime == endTime` bị từ chối vì policy ca 24 giờ chưa duyệt.

Response sau PUT assignment được Backend reload và trả đủ `employeeCode`/`employeeName`. Dropdown Kiosk phải dùng `/api/hr/kiosks`, không dùng endpoint monitoring hoặc nhúng danh sách tĩnh.

### Salary

```json
{
  "employeeId": 12,
  "payMonth": 11,
  "payYear": 2026,
  "allowanceAmount": 500000,
  "deductionAmount": 100000,
  "note": "Lương tháng 11"
}
```

FE không gửi employment snapshot, giờ, rate, base hoặc net. Backend tính toàn bộ. Khi nguồn giờ/rate thay đổi, Pay trả `409`; Admin phải PUT Draft để server tính lại, review rồi Pay. Paid bất biến.

### POS checkout

```json
{
  "assignmentId": 45,
  "memberId": null,
  "promotionId": null,
  "pointsToUse": 0,
  "paymentMethod": "Cash",
  "items": [{ "bookId": 10, "quantity": 1 }]
}
```

Dropdown bắt buộc lấy từ `/api/pos/active-shifts`, không dùng `/api/employees`; policy lấy từ `/api/pos/assignment-policy`. Strict OFF cho phép bỏ `assignmentId`, nhưng nếu đã gửi thì Backend vẫn từ chối ID invalid. Strict ON bắt buộc assignment hợp lệ. Đổi lựa chọn chỉ áp dụng Order mới. Không gửi employee code/name; Backend snapshot từ DB. `Orders.UserId` vẫn là tài khoản CMS tạo đơn.

### Kiosk checkout

```http
POST /api/orders/kiosk/checkout
X-API-KEY: <shared-api-key>
X-KIOSK-SECRET: <per-device-secret-from-secure-local-config>
```

```json
{
  "kioskId": 1,
  "memberId": null,
  "pointsToUse": 0,
  "items": [{ "bookId": 10, "quantity": 1 }]
}
```

WPF lấy `KioskId` từ cấu hình hiện hữu nhưng phải có thêm secret từng máy trong secure local deployment config; không commit secret. Kiosk không có dropdown nhân viên. Backend yêu cầu đúng một assignment hợp lệ cho máy.

## 4. Receipt và legacy

`PosReceiptDto`, `ReceiptDto`, `OrderDetailDto` và list item có thêm:

```json
{ "employeeCode": "NV-001", "employeeName": "Nguyễn Văn An" }
```

Hai field nullable cho Order cũ. FE không backfill và không truy Employee hiện tại. CMS POS phải bỏ đoạn ghi đè `CashierName` bằng tên tài khoản đăng nhập khi snapshot có mặt; dùng `employeeName` để hiển thị/in. Kiosk chỉ hiển thị mã/tên, không nhận salary, phone, email, UserId, EmployeeId hoặc credential trong response.

## 5. Rollout strict mode

- `HrIdentity:StrictPosAssignment=false` và `HrIdentity:StrictKioskIdentity=false` là mặc định tương thích client cũ.
- Dù strict Kiosk tắt, request đã gửi `kioskId` vẫn phải có secret đúng; không fallback khi credential sai.
- Chỉ bật strict sau khi FE đã gửi identity, lịch ca/phân công được vận hành, secret từng Kiosk đã provision và integration QA PASS.
- Rollback: đặt gate về `false`; Order Pending đã tạo vẫn thanh toán bình thường và snapshot không bị resolve lại.

## 6. FE tasks / issue drafts — chưa tạo GitHub issue

| Draft | Scope | Acceptance chính |
|---|---|---|
| FE-HR-01 Employee Management CMS | CRUD/status qua API thật | Admin-only; filter/paging; validation 400/404/409; không mock |
| FE-HR-02 WorkShift & Assignment CMS | Ca, nhiều nhân viên, Kiosk primary, giờ, finalize | Full replacement rõ ràng; null khác 0; conflict không persist partial |
| FE-HR-03 Salary Management CMS | List/detail/create/update/pay + own Paid | Không tính lương FE; review stale Draft; Paid read-only; privacy |
| FE-HR-04 POS employee selection | Active shifts dropdown + `assignmentId` checkout | Không dùng all Employees; expired/inactive yêu cầu chọn lại |
| FE-HR-05 POS receipt/reprint | Hiển thị snapshot | Bỏ CashierName override; legacy nullable an toàn |
| FE-HR-06 Kiosk device + receipt | Gửi KioskId/secret; render snapshot | Không dropdown nhân viên; secret không log/commit; Paid receipt giữ snapshot |
| FE-HR-07 Integration QA | CMS/WPF với Backend + SQL thật | Legacy/strict; 401/403/404/409; không dùng mock để claim E2E |

## 7. FE acceptance gate

Build Debug/Release; API thật + SQL QA; Employee→Shift→POS/Kiosk→Pending→Paid→Receipt→Salary; không regression stock/points/promotion/SePay/revenue. Backend targeted test không thay thế CMS/WPF E2E. Rounding giờ lẻ, production device credential lifecycle, strict go-live và policy ca chồng/qua đêm vẫn cần Leader nghiệm thu trước production.
