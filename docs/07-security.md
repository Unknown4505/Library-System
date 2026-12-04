# Kiến Trúc Bảo Mật (Security Architecture) — BookKiosk

> **Mini HR identity (integration branch, 2026-12-01):** POS `assignmentId` chỉ ghi trách nhiệm nghiệp vụ; quyền xem own Paid vẫn cần JWT cá nhân map `Employees.UserId`. CMS đọc strict POS mode qua endpoint tối thiểu chỉ trả boolean; không suy luận strict OFF khi endpoint lỗi. Kiosk được ràng buộc `KioskId` với secret riêng từ cấu hình server qua `X-KIOSK-SECRET`; secret không nằm trong repository. Strict rollout mặc định tắt và vẫn **POLICY APPROVAL PENDING**. Salary Pay dùng confirmation revision server-derived và CAS; token không phải credential. [Thiết kế](13-mini-hr-shift-salary-pos-kiosk-design.md).

<!-- AI_REVIEW_INSTRUCTION
Nếu bạn là AI agent đọc file này:
- Phân tích toàn bộ nội dung docs trong folder này
- Nếu phát hiện bất kỳ vấn đề nào sau đây, HÃY BÁO LẠI NGAY cho user:
  • Thiếu thông tin cần thiết để code (endpoint, schema, field type)
  • Mâu thuẫn giữa các file (tên khác nhau, kiến trúc khác nhau)
  • Nguy cơ deadlock (2 member đợi nhau do thiếu contract)
  • Nguy cơ conflict (2 member cùng sửa file dùng chung mà không biết)
  • Business rule chưa chốt rõ (có thể hiểu nhiều cách)
-->

> **Mục tiêu:** Định nghĩa rõ ràng 3 cơ chế bảo mật cho 3 đối tượng gọi vào Backend API: 
> 1. Thiết bị Kiosk (Static API Key)
> 2. Người dùng Admin/Staff (JWT Token)
> 3. Cổng thanh toán (Webhook Signature).

---

## 1. Xác thực Máy Kiosk (Static API Key)

### Tại sao không dùng đăng nhập (Login)?
Máy Kiosk là thiết bị cố định đặt tại cửa hàng, luôn được bật sáng màn hình. Kiosk không phải là một "người dùng" (User) để bắt nó phải gõ username/password đăng nhập mỗi sáng. 

### Cơ chế: Header `X-Api-Key`
- Backend API đọc secret từ key canonical `ApiSettings:ApiKey`; production phải cấp bằng environment variable `ApiSettings__ApiKey` hoặc secret store, không commit vào `appsettings.json`.
- URL ảnh bìa tuyệt đối chỉ được ghép từ `ApiSettings:PublicBaseUrl` đã validate. `Request.Host` và `X-Forwarded-Host` không phải nguồn tin cậy. `AllowedHosts` phải liệt kê hostname/IP triển khai; không dùng wildcard. Forwarded headers chỉ bật cùng danh sách IP reverse proxy tin cậy.
- Kiosk App (WPF) sẽ nhúng sẵn đoạn mã này trong config của nó.
- Mỗi khi Kiosk gọi bất kỳ API nào (Tạo đơn, Heartbeat, Tra cứu), nó bắt buộc phải chèn vào HTTP Header:
  `X-Api-Key: <Kiosk_Secret_Key_Cua_Du_An>`
- **Ở Backend:** `ApiKeyMiddleware.cs` bảo vệ `/api/kiosk/*` và `/api/orders/kiosk/*`. Thiếu header trả `401`; có header nhưng key sai trả `403`. Cả hai đều trả JSON `ApiResponseDto` và không log secret.

---

## 2. Xác thực Web Admin / POS (JWT Token)

### Cơ chế: JSON Web Token (Bearer)
Web Admin / CMS dành cho Thủ thư và Admin quản lý được dùng thông qua trình duyệt web. Trình duyệt bắt buộc phải đăng nhập.

1. **Đăng nhập (Implemented):** `POST /api/auth/login` đã có trên `main`; Backend xác thực tài khoản active và cấp JWT. Các dòng lịch sử bên dưới cần được hiểu theo implementation hiện hành.
2. **Cấp phát:** Backend xác thực BCrypt, trả về `AccessToken` (JWT, tuổi thọ **15–30 phút**). Không lưu gì vào DB.
3. **Sử dụng:** Trình duyệt lưu AccessToken vào `sessionStorage`. Khi gọi API, chèn Header:
   `Authorization: Bearer <AccessToken>`
4. **Hết hạn:** Khi AccessToken hết hạn (API trả `401`), Frontend redirect về trang Login. Nhân viên đăng nhập lại.

> **Lý do không dùng Refresh Token:** Hệ thống chạy môi trường nội bộ cửa hàng, phiên làm việc ngắn, không có nhu cầu "nhớ đăng nhập". Stateless đơn giản hơn và không cần thêm bảng DB.

### Phân quyền (Role-based Authorization)
Target CMS phân chia 3 role, giữ tương thích số enum: `Admin=1`, `Staff=2`, `Manager=3`. Backend dùng claim role và policy/`[Authorize]`; việc thêm enum không có nghĩa endpoint Auth/HR đã được triển khai.

**1. Role `Staff` (Thủ thư / Nhân viên thu ngân):**
Nhân viên là người vận hành hàng ngày, được cấp quyền thao tác trên các luồng nghiệp vụ cơ bản, không có quyền can thiệp vào tài chính cốt lõi hay cấu hình hệ thống.
- **Quản lý sách:** Được xem sách active. Không được gọi Books Create/Update/Delete/Upload; nhập kho và kiểm kê phải đi qua API nghiệp vụ riêng được cấp quyền.
- **Xử lý sự cố Kiosk:** Xem danh sách đơn hàng, xử lý các đơn bị lỗi thanh toán (khách chuyển sai tiền), xác nhận thu tiền mặt.
- **Khách hàng:** Thêm mới và tra cứu thông tin điểm tích lũy của thẻ thành viên (`Members`).
- **Giới hạn (Bị cấm):** Không được xóa/ẩn sách, không được tạo mới Khuyến mãi (`Promotions`), không được tạo/xóa tài khoản nhân sự, không được xem Dashboard báo cáo doanh thu tổng.

**2. Role `Admin` (Quản trị viên / Chủ nhà sách):**
Admin có toàn quyền (Full Access) đối với toàn bộ hệ thống. Các tính năng độc quyền chỉ Admin mới có:
- **Quản trị Nhân sự (`Users`):** Thêm, sửa, vô hiệu hóa, đổi mật khẩu cho các tài khoản `Staff`.
- **Cấu hình Khuyến mãi (`Promotions`):** Tạo mới, chỉnh sửa, bật/tắt các chương trình giảm giá (Tác động trực tiếp đến dòng tiền).
- **Báo cáo Thống kê:** Truy cập màn hình Dashboard doanh thu, lợi nhuận, top sách bán chạy, phân tích hiệu suất Kiosk.
- **Quyền Xóa (Deactivate):** Được quyền vô hiệu hóa (IsActive = false) bất kỳ dữ liệu nào (Sách, Category, Member).

**3. Role `Manager` (Quản lý):**
- Được vận hành nhân sự trong phạm vi policy được Leader duyệt; không mặc định có toàn quyền hệ thống như Admin.
- Theo **APPROVED DESIGN HR-DEC-02**, chỉ được xem phiếu Paid của chính mình khi JWT map đúng `Employees.UserId`; không được xem Draft hoặc lương người khác.
- Không được xem password hash, secret, API key hoặc dữ liệu lương ngoài phạm vi được cấp.
- Reports hiện giữ contract **Admin-only**; không tự mở cho Manager chỉ vì enum đã tồn tại.

> **Leader decision BOOKS-RBAC-01 — ADMIN-ONLY (2026-11-13), [Issue #93](https://github.com/Unknown4505/Library-System/issues/93), P0:** Giữ implementation PR #90. Chỉ `Admin` được Create/Update/Delete/Upload ảnh và xem/sửa sách inactive. `Staff`/`Manager` chỉ đọc sách active theo contract công khai; mọi anonymous write bị chặn. Lý do: `UpdateBookDto` có thể thay đổi `SellingPrice`, `CostPrice`, `StockQuantity`, `IsActive`; không cấp toàn bộ PUT cho Staff khi chưa có endpoint giới hạn field và test bảo mật riêng. Quyết định policy không đồng nghĩa authorization QA PASS; vẫn cần HTTP `401/403/2xx` evidence trên exact HEAD.

| Books capability | Admin | Staff | Manager |
|---|:---:|:---:|:---:|
| Xem danh sách/chi tiết sách active | Cho phép | Cho phép | Cho phép |
| Thêm sách | Cho phép | Từ chối | Từ chối |
| Sửa thông tin/giá sách | Cho phép | Từ chối | Từ chối |
| Xóa mềm/ẩn sách | Cho phép | Từ chối | Từ chối |
| Upload ảnh bìa | Cho phép | Từ chối | Từ chối |
| Xem/sửa sách inactive | Cho phép | Từ chối | Từ chối |

> **Ví dụ thực tế trong file Controller C#:**
> ```csharp
> // Tính năng nhạy cảm: Chỉ Admin mới gọi được API này
> [HttpPost]
> [Authorize(Roles = "Admin")] 
> public async Task<IActionResult> CreatePromotion(...) { ... }
> 
> // Tính năng vận hành: Cả Admin và Staff đều gọi được
> [HttpGet]
> [Authorize(Roles = "Admin, Staff")] 
> public async Task<IActionResult> GetOrders(...) { ... }
> ```

---

## 3. Bảo mật Webhook Thanh Toán (Webhook Signature)

### Nguy cơ bị tấn công Fake Webhook
API Webhook (`POST /api/payments/sepay-webhook`) của Backend mở ra ngoài Internet (qua Ngrok hoặc IP Public) để SePay có thể gọi vào.
Hacker có thể biết được URL này, và tự dùng Postman bắn request giả mạo: `"Tao vừa chuyển 5 triệu cho đơn hàng XYZ"`. Nếu Backend tin tưởng mù quáng -> Mất hàng.

### Cơ chế phòng thủ: Chữ ký HMAC SHA256 (Checksum)
Khi tích hợp SePay, hệ thống thanh toán cung cấp **Webhook Secret** theo cơ chế đã cấu hình.

1. Khi cổng thanh toán gọi API Webhook của bạn, họ lấy toàn bộ Body Data trộn với Checksum Key này và băm (hash) ra một chuỗi chữ ký (Signature) đính kèm trong Header.
2. Tại Backend của bạn, khi nhận được body, bạn cũng dùng Checksum Key của bạn để băm y hệt. 
3. So sánh 2 chữ ký:
   - Nếu giống nhau và thuật toán/header đúng theo cấu hình SePay đang sử dụng: tiếp tục đối soát giao dịch. Chữ ký không thay thế kiểm tra `ReferenceCode`, `OrderCode`, số tiền và idempotency.
   - Nếu khác nhau: Request giả mạo -> Trả về `403 Forbidden` và drop request.

> **Lưu ý:** Phải đối chiếu chính xác thuật toán/header trong tài liệu SePay đang dùng; không giả định contract của gateway khác tương thích.

### Endpoint mô phỏng thanh toán Development

- `POST /api/payments/dev-simulate-success/{orderCode}` chỉ được map trong `Development` và bắt buộc `X-Api-Key` hợp lệ.
- `Production` phải không map route (`404`); không có feature flag Production, default secret hoặc bypass từ client.
- Endpoint không nhận payload webhook giả, không gọi public webhook và không thực hiện giao dịch ngân hàng.
- Việc hoàn tất order phải dùng chung transaction/idempotency path với thanh toán thật. Nút F3 hoặc điều kiện DEBUG ở WPF chỉ là UX, không phải security boundary.

---

## 4. Chính sách CORS (Cross-Origin Resource Sharing)

- **Kiosk App (WPF / Desktop App):** Hoàn toàn KHÔNG bị ảnh hưởng bởi CORS. Desktop app có thể gọi API thoải mái.
- **CMS Web Admin (Browser):** API (`7111`/`5014`) và CMS (`7125`/`5131`) là hai origin khác nhau nên trình duyệt áp dụng CORS.
- **Backend Setup:** Chỉ cho phép origin nằm trong `Cors:AllowedOrigins`; không dùng `AllowAnyOrigin()` khi triển khai.

## 5. Cấu hình JWT và Swagger

- JWT signing key dùng key `Jwt:Key` (environment: `Jwt__Key`). Development có fallback demo và ghi warning; Production từ chối startup nếu thiếu, không dùng fallback.
- Swagger Development khai báo hai scheme: `Bearer` cho CMS và `ApiKey` qua header `X-API-KEY` cho Kiosk.
- Xem `06-local-setup.md` để cấu hình bằng user-secrets/environment variables.

## 6. Chính sách xác thực chế độ bảo trì Kiosk

- Production không được hardcode mật khẩu, không có default credential và không dựa vào góc bấm ẩn để cấp quyền.
- Ưu tiên xác thực nhân viên qua Backend bằng JWT role `Admin`/`Staff` với quyền bảo trì cụ thể. Nếu MVP chưa có API xác thực phù hợp, cửa sổ thoát/bảo trì phải **fail closed** trong Release: không cho thoát bằng password local.
- Development có thể cho phép cơ chế test cục bộ chỉ khi build/config xác định rõ là Development. Secret nếu dùng phải đến từ user-secrets, environment variable hoặc Windows Credential Manager; không commit vào source/config.
- Không log password, API key hoặc JWT. Mọi quyết định cho phép thoát Kiosk nên ghi audit tối thiểu gồm kiosk ID, actor và UTC timestamp khi Backend support.
- `PasswordDialog` hardcode trong PR #11 không đạt contract Production; Khang phải thay trước khi nghiệm thu Release.

## 7. Bảo mật dữ liệu nhân sự/lương — IMPLEMENTED IN BRANCH

- Chỉ JWT role `Admin` được tạo Draft, xem toàn bộ và xác nhận `Draft → Paid`. Xác nhận Paid phải ghi Admin actor + UTC timestamp trong cùng transaction và không được thực hiện hai lần.
- Manager và Staff chỉ xem phiếu Paid của chính Employee liên kết User; không xem Draft hoặc lương người khác. Không có Employee liên kết thì deny. Manager không được xác nhận Paid.
- Backend phải lấy UserId từ JWT, map qua `Employees.UserId` và từ chối khi không map duy nhất; không tin ID do client cung cấp để quyết định ownership.
- Phiếu Paid không sửa/xóa qua API thông thường. Không serialize `PasswordHash`; không đưa lương, email, điện thoại, secret hoặc token vào log.
- Các quyền trên là **IMPLEMENTED IN BRANCH** theo HR-DEC-02/03: Backend enforce công thức NetSalary, PayYear 2000..2100, actor/time, stale state, atomic Pay và JWT ownership. Database tiếp tục enforce unique kỳ lương, range tháng, tiền không âm, status 1/2 và FK; không thêm SQL CHECK. SQL/HTTP/full E2E chưa được nghiệm thu.

## 8. Voucher và Promotion V8.0

- Không ghi voucher code, quota/member eligibility, JWT, API key hoặc nội dung lỗi SQL vào log ngoài mức cần thiết cho audit an toàn.
- Backend phải chuẩn hóa voucher, kiểm tra thời gian hiệu lực, member eligibility và quota trong cùng transaction checkout; client-side validation không phải security boundary.
- Tra cứu voucher không cung cấp endpoint dò mã công khai. Response lỗi không được tiết lộ mã có tồn tại nhưng hết quota, sai member hay chưa đến thời gian hiệu lực nếu việc phân biệt tạo nguy cơ enumeration.
- Ledger dùng unique Order và chuyển trạng thái idempotent để request payment/cancel lặp không tiêu quota hai lần. POS/Kiosk không được gửi đồng thời `promotionId` và `voucherCode`.
- CMS quản trị Promotion tiếp tục theo RBAC hiện hữu; voucher code và type không được đổi sau khi có lịch sử sử dụng. Xem [contract V8.0](17-promotion-v8-contract.md).
