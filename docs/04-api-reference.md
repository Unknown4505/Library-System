# API Reference & Contracts — BookKiosk

## Promotion V9 checkout quote

`POST /api/orders/kiosk/checkout-preview` and `POST /api/orders/counter/checkout-preview` accept cart items, optional `memberId`, explicit `voucherCode`, and `pointsToUse`. Legacy `promotionId` is ignored and cannot suppress automatic promotions.

The response includes `appliedPromotions`, product/order/automatic/voucher amounts, exact `automaticDiscountRate`, voucher eligibility/validation, line pricing, point balance/limit, `checkoutEligible`, validation messages, and `quoteToken`.

The matching checkout request must send `acceptedQuoteToken`. Backend recalculates inside the transaction. HTTP 409 code `PRICING_CHANGED` returns the current quote in `data`; the client must display it and require reconfirmation. See [Promotion V9.0](19-promotion-v9-contract.md).

> **Mini HR API — INTEGRATED, NOT MERGED (2026-12-01):** nhánh `feat/leader-mini-hr-final` hợp nhất Backend PR #118 và Frontend PR #119. Remediation bổ sung POS policy discovery, bảo toàn assignment inactive lịch sử, salary confirmation revision và một DTO receipt dùng chung. Targeted **36/36 PASS**, SQL disposable **11/11 PASS**; full CMS/WPF E2E vẫn **PENDING**. [Contract](13-mini-hr-shift-salary-pos-kiosk-design.md) · [Handoff](14-mini-hr-frontend-handoff.md).

<!-- AI_REVIEW_INSTRUCTION
Nếu bạn là AI agent đọc file này:
- Phân tích toàn bộ nội dung docs trong folder này
- Nếu phát hiện bất kỳ vấn đề nào sau đây, HÃY BÁO LẠI NGAY cho user trước khi làm bất cứ điều gì khác:
  • Thiếu thông tin cần thiết để code (endpoint, schema, field type)
  • Mâu thuẫn giữa các file (tên khác nhau, kiến trúc khác nhau)
  • Nguy cơ deadlock (2 member đợi nhau do thiếu contract)
  • Nguy cơ conflict (2 member cùng sửa file dùng chung mà không biết)
  • Business rule chưa chốt rõ (có thể hiểu nhiều cách)
  • API response code hoặc schema chưa định nghĩa rõ
-->

> **Mục tiêu:** Define sẵn hợp đồng giao tiếp (Contract) để dev Frontend (Kiosk) và Backend có thể làm việc song song mà không cần đợi nhau. Không được tự ý đổi schema nếu chưa thống nhất với Leader.

## 1. Thông tin chung (Base Info)

- **Base URL:** `https://localhost:7111/` (HTTP fallback: `http://localhost:5014/`)
- **Content-Type:** `application/json`
- **Xác thực:** 
  - Kiosk gọi API: Gửi Header `X-Api-Key: <kiosk_secret_key>`
  - CMS (nếu gọi bằng js/ajax): `Authorization: Bearer <JWT_Token>`
  - Webhook SePay: Header chứa `Signature` xác thực.

---

## 2. Chuẩn Response (Standard Wrapper)

Mọi API trả về (kể cả lỗi) đều phải được wrap trong object `ApiResponseDto<T>`:

```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Thành công",
  "data": {}
}
```

`success` là boolean; `code` và `message` là string không rỗng; `data` là payload thực tế hoặc `null` khi lỗi.

HTTP status và `code` là hai lớp khác nhau: HTTP status mô tả kết quả giao thức; `code` là mã máy đọc trong response body. Ví dụ lỗi chuẩn:

```json
{
  "success": false,
  "code": "NOT_FOUND",
  "message": "Không tìm thấy thông tin đơn hàng.",
  "data": null
}
```

**Đối với API có phân trang (Pagination):**
`data` sẽ trả về `PaginatedResultDto<T>`:
```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Lấy dữ liệu thành công",
  "data": {
    "items": [{}, {}],
    "totalCount": 105,
    "page": 1,
    "pageSize": 20,
    "totalPages": 6,
    "hasNextPage": true
  }
}
```

---

## 3. Các Endpoints Quan Trọng

### 3.1 Danh mục & Sách (Books)

#### Lấy danh sách Sách (Có phân trang, tìm kiếm)
- **Endpoint:** `GET /api/books`
- **Query Params:** 
  - `keyword` (string): Tùy chọn; trim trước khi query và tìm theo OR trên `Books.Title`, `Books.Author`, `Books.Barcode`, `Books.Publisher`, `Category.Name`, `Area.Name`. Search không phân biệt hoa/thường theo SQL behavior đã QA; keyword dài hơn 500 ký tự trả danh sách rỗng với `totalCount=0`.
  - `categoryId` (int): Lọc theo danh mục (tùy chọn).
  - `page` (int): Mặc định `1`.
  - `pageSize` (int): Mặc định `12` theo source hiện tại.
- **Extended Search — IMPLEMENTED / MERGED — PR #83 — 2026-11-10:** [Issue #60](https://github.com/Unknown4505/Library-System/issues/60) BE-01 được merge vào `main` qua commit `eeb5ceedeb9326efec9e92196725f5e6e2263738` từ exact HEAD `b13874677e0e8db61cb2478da208909edcc54d88`. API giữ nguyên route, DTO, response wrapper, active-book filter, `categoryId` và pagination; sort ổn định `Title ASC, BookId ASC`, chống overflow ở extreme page và không tạo duplicate từ Category/Area joins. Release build PASS; developer SQL acceptance 7 PASS và independent HTTP/SQL acceptance **8/8 PASS**, cleanup database disposable còn 0 leftover.
- [x] #60 BE-01 implementation, independent Backend QA và merge PR #83.
- [ ] #60 full FE/Kiosk WPF/real-camera E2E — chưa hoàn thành; merge Backend targeted không thay thế acceptance #61.
- [x] #60 BE-02 sửa Barcode — **MERGED / INDEPENDENT TARGETED QA PASS — PR #84** theo `BOOK-BARCODE-BE02-01`; exact HEAD `f853733759d70cfa95ddaa1b672d673d8a066881` đã merge vào `main` qua `7edf343f6456091ec326c8646869f6ad5ab8a08b` ngày 2026-11-11. Issue #60 và FE/Kiosk E2E vẫn OPEN.
- **Response (Success - 200 OK):**
```json
{
  "data": {
    "items": [
      {
        "bookId": 1,
        "barcode": "9786043652873",
        "title": "Cây Cam Ngọt Của Tôi",
        "author": "José Mauro de Vasconcelos",
        "imageUrl": "https://example.test/uploads/books/cay-cam.jpg",
        "sellingPrice": 105000,
        "availableStock": 15,
        "areaName": "Kệ A1 - Văn học"
      }
    ],
    "totalCount": 1,
    "page": 1,
    "pageSize": 12,
    "totalPages": 1,
    "hasNextPage": false
  }
}
```
*(Lưu ý: API luôn trả về `availableStock` thay vì `StockQuantity` vật lý).*

#### Lấy chi tiết 1 cuốn sách (khi quét mã vạch)
- **Endpoint:** `GET /api/books/barcode/{barcode}`
- **Response:** Trả về Object giống 1 item trong mảng `items` ở trên. Lỗi `404 Not Found` nếu mã không tồn tại.

#### Đổi Barcode có kiểm soát — MERGED / INDEPENDENT TARGETED QA PASS — PR #84

**Leader decision `BOOK-BARCODE-BE02-01` (08/11/2026):** Issue #60 BE-02 được duyệt cho `@thien33` theo phương án **direct cutover có kiểm soát**, giữ nguyên `BookId`, không lưu Barcode Alias và không thêm migration/schema. PR #84 exact HEAD `f853733759d70cfa95ddaa1b672d673d8a066881` đã independent targeted QA PASS và merge vào `main` qua commit `7edf343f6456091ec326c8646869f6ad5ab8a08b` ngày 2026-11-11.

- **Endpoint:** `POST /api/books/{id:int}/change-barcode`
- **Authorization:** JWT role `Admin` duy nhất; unauthenticated trả `401`, Manager/Staff trả `403`.
- **Request:**
```json
{
  "newBarcode": "9786043652874",
  "reason": "Tem cũ bị hỏng, cần cấp mã thay thế"
}
```
- `newBarcode`: bắt buộc, trim trước khi lưu, dài `1..50`, tương thích `varchar(50)`, không chứa control character; không giả định mọi mã là EAN-13. Mã sau normalize phải khác mã hiện tại và không trùng Barcode của sách khác theo unique index/collation của database.
- `reason`: bắt buộc, trim, dài `5..500`; chỉ dùng cho audit, không được chứa secret.
- **Success `200`:** shared `ApiResponseDto`, `data` gồm `bookId`, `oldBarcode`, `newBarcode`, `requiresLabelReprint=true`, `changedAtUtc`; message yêu cầu in và dán tem mới ngay.
- **Errors:** `400 BAD_REQUEST` cho contract/format hoặc mã không đổi; `404 NOT_FOUND` khi Book không tồn tại; `409 CONFLICT` khi mã mới đã được dùng, `ReservedQuantity > 0`, hoặc conditional update mất race. Không trả raw provider/SQL exception.
- **Transaction/concurrency:** kiểm tra Book, `ReservedQuantity == 0`, uniqueness và cập nhật trong một transaction. Update phải có điều kiện trên `BookId + old Barcode + ReservedQuantity == 0`; affected row khác 1 trả `409`. Unique index là chốt cuối cho hai request cùng chọn một mã; chỉ provider unique violation thật được map thành `409`.
- **Audit/rollback:** sau commit ghi structured security audit gồm actor UserId, BookId, old/new Barcode, reason, UTC timestamp và correlation id; không log token. Rollback nghiệp vụ dùng lại chính endpoint với mã cũ và reason mới, vẫn chịu uniqueness/reservation/concurrency rules; nếu mã cũ đã được cấp cho sách khác thì trả `409`.
- **Compatibility:** Order, Payment, Inventory receipt và ProductDiscount tiếp tục tham chiếu `BookId`, nên không đổi FK/lịch sử. Kiosk/CMS phải dùng mã mới ngay; mã cũ trả `404` sau cutover và không được resolve như alias. `requiresLabelReprint=true` là điều kiện vận hành bắt buộc. Source hiện không có module Borrowing/Loan; nếu bổ sung module này về sau phải dùng `BookId` và qua review riêng.
- **Out of scope:** sửa `PUT /api/books/{id}` để nhận Barcode; Barcode Alias/PreviousBarcode; bảng audit/migration mới; đổi Kiosk/CMS UI; tự động in tem; sửa lịch sử Order/Inventory; mở rộng PR #68.
- **QA evidence trước merge:** Release build 0 errors; unit/service tests; independent API+SQL tests cho 401/403, validation, 404, success/audit, duplicate tuần tự và đồng thời, hai update đồng thời trên cùng Book, reservation race, rollback khi persistence lỗi, old-code 404/new-code lookup, và regression Books Search/Inventory/Checkout/Order/Payment. Developer tests không thay independent QA evidence; merge không thay thế FE/Kiosk/full E2E acceptance.

#### Lấy danh sách Danh mục
- **Endpoint:** `GET /api/categories`
- **Response (Success - 200 OK):** Mảng các object chứa `categoryId`, `name`, `description`.

#### Lấy danh sách Khu vực kệ
- **Endpoint:** `GET /api/areas`
- **Response (Success - 200 OK):** Backend vẫn trả `areaId`, `name`, `mapCoordinates` để tương thích contract legacy. Theo **LEADER-AREA-01**, CMS chỉ sử dụng `areaId` và `name`; không còn nhập, tìm kiếm hoặc hiển thị tọa độ.

---

### 3.2 Khách hàng & Thành viên (Members)

#### Tra cứu thành viên bằng SĐT (Kiosk & POS)
- **Endpoint:** `GET /api/members/{phoneNumber}`
- **Response (Success - 200 OK):**
```json
{
  "data": {
    "memberId": 12,
    "fullName": "Nguyễn Văn A",
    "phoneNumber": "0901234567",
    "points": 150
  }
}
```

`points=150` tương đương 150.000 VNĐ theo tỷ giá 1 điểm = 1.000 VNĐ.

---

### 3.3 Đơn hàng & Thanh toán (Checkout Flow)

#### Tạo đơn hàng từ Kiosk (Tự phục vụ)
- **Endpoint:** `POST /api/orders/kiosk/checkout`
- **Auth:** `X-Api-Key`
- **Request Body:**
```json
{
  "memberId": 12,
  "pointsToUse": 50,
  "items": [
    { "bookId": 1, "quantity": 2 }
  ]
}
```
`memberId` nullable nếu khách không nhập số điện thoại; `pointsToUse` tối đa 100 điểm/đơn. Kiosk gọi `/api/books/barcode/{barcode}` để lấy `bookId` trước khi checkout.
- **Xử lý Backend:** 
  - Tự động tính benefit của mọi Promotion hợp lệ bằng thời gian UTC, chọn đúng một Promotion giảm nhiều nhất; đồng hạng chọn `promotionId` nhỏ nhất.
  - Validate `pointsToUse` không âm, không vượt quá **100 điểm/đơn** và không vượt quá số điểm hiện có của thành viên.
  - Quy đổi điểm: **1 điểm = 1.000 VNĐ**.
  - Tính toán lại giá, trừ `pointsToUse * 1000` VNĐ.
  - Tăng `ReservedQuantity` cho các sách. Lưu trạng thái `Pending`.
- **Response (Success - 200 OK):**
```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Tạo đơn hàng thành công. Vui lòng quét mã QR để thanh toán.",
  "data": {
    "orderId": 105,
    "orderCode": "ORD-20261101-0105",
    "subTotal": 210000,
    "promotionId": 8,
    "promotionName": "Tuần lễ sách Việt",
    "promotionType": 2,
    "discountAmount": 50000,
    "pointsUsedAmount": 50000,
    "totalAmount": 110000,
    "sepayQrCodeUrl": "https://qr.sepay.vn/img?bank=demo&amount=110000&code=ORD-20261101-0105",
    "items": [
      {
        "bookId": 1,
        "bookTitle": "Cây Cam Ngọt Của Tôi",
        "quantity": 2,
        "unitPriceAtTime": 105000,
        "discountPerUnit": 25000,
        "lineTotal": 210000,
        "lineDiscountAmount": 50000,
        "netLineTotal": 160000
      }
    ]
  }
}
```

`discountPerUnit` là field API ánh xạ từ snapshot `OrderDetails.DiscountPerUnitAtTime`; không phải nguồn tính tiền thứ hai. Nếu kết quả sau Promotion và điểm `<= 0`, Backend trả HTTP 400 với wrapper `BAD_REQUEST`, `data=null`, rollback transaction và không tạo QR/Pending.

#### Xem trước Checkout (không mutation) — Promotion V8.0

- Kiosk: `POST /api/orders/kiosk/checkout-preview` với device credential hiện hành.
- POS: `POST /api/orders/counter/checkout-preview` với JWT role `Admin,Staff`.
- Request dùng `items`, `memberId`, `pointsToUse`, optional `promotionId` (POS) hoặc `voucherCode`; không được gửi đồng thời hai lựa chọn Promotion.
- Response trả `subTotal`, Promotion/tier đã áp dụng, `discountAmount`, `pointsUsedAmount`, `totalAmount`, `nextTierMinOrderValue`, `remainingAmountToNextTier` và `voucherValid` khi có voucher.
- Preview dùng cùng calculator/validation nhưng không tạo Order, QR, reservation kho/quota hoặc trừ điểm. Checkout luôn revalidate trong transaction; preview không phải cam kết giữ quota/tồn kho.

#### Khách tự hủy đơn trên Kiosk (Bấm nút X)
- **Endpoint:** `POST /api/orders/kiosk/{orderId}/cancel`
- **Auth:** `X-Api-Key`
- **Xử lý Backend:** 
  - Kiểm tra `OrderStatus == Pending`, nếu không → 409.
  - Đổi `OrderStatus = Cancelled`.
  - Nhả kho: `ReservedQuantity -= quantity`.
- **Lý do:** Giúp nhả tồn kho ngay lập tức thay vì bắt hệ thống/khách hàng khác chờ 4 phút timeout (dù thực tế khách vẫn cầm cuốn sách trên tay, nhưng về mặt số liệu kho phần mềm sẽ được mở khóa ngay để cho phép thanh toán ở quầy hoặc kiosk khác).

#### Tạo đơn hàng tại quầy (POS) — Đơn nháp
- **Trạng thái:** Implemented trong source hiện hành; final HTTP/SQL E2E vẫn RETEST REQUIRED.
- **Endpoint:** `POST /api/orders/counter/checkout`
- **Auth:** `Bearer <token>` (Role Staff)
- **Request Body:** Giống Kiốsk, thêm `promotionId` (nhân viên bấm áp KM thủ công) và `paymentMethod` (Cash / QR).
- **Xử lý Backend:**
  - Giữ chỗ kho: `ReservedQuantity += quantity` (giống Kiosk).
  - Chỉ áp `promotionId` nhân viên chọn; không tự thay bằng Promotion khác. Promotion hết hạn, sai type/detail hoặc không thỏa điều kiện phải trả lỗi có message.
  - Lưu Order trạng thái **`Pending`**.
- **Response:** Dùng cùng promotion metadata và item discount breakdown như Kiosk (`discountPerUnit`, `lineDiscountAmount`, `netLineTotal`) để nhân viên xác nhận với khách.

#### Xác nhận thanh toán tại quầy (Thu tiền mặt hoặc QR khách đã trả)
- **Trạng thái:** Implemented trong source hiện hành; final HTTP/SQL E2E vẫn RETEST REQUIRED.
- **Endpoint:** `POST /api/orders/counter/{orderId}/confirm-payment`
- **Auth:** `Bearer <token>` (Role Staff)
- **Xử lý Backend:**
  - Kiểm tra `OrderStatus == Pending`, nếu không → 409.
  - Đổi `OrderStatus = Paid`, cập nhật `CompletedAt`.
  - Trừ kho: `StockQuantity -= quantity`, `ReservedQuantity -= quantity`.
  - Tích điểm cho Member (nếu có).
- **Response:** Trả về thông tin Order hoàn chỉnh để in bill.

#### Hủy đơn nháp tại quầy (Khách từ chối)
- **Trạng thái:** Implemented trong source hiện hành; final HTTP/SQL E2E vẫn RETEST REQUIRED.
- **Endpoint:** `POST /api/orders/counter/{orderId}/cancel`
- **Auth:** `Bearer <token>` (Role Staff)
- **Xử lý Backend:**
  - Kiểm tra `OrderStatus == Pending`, nếu không → 409.
  - Đổi `OrderStatus = Cancelled`.
  - Nhả kho: `ReservedQuantity -= quantity`.

#### Kiểm tra trạng thái đơn (Kiosk polling sau khi hiện QR)
- **Endpoint:** `GET /api/orders/kiosk/{orderId}/payment-status`
- **Auth:** `X-Api-Key`
- **Response:**
```json
{
  "data": {
    "orderId": 105,
    "orderCode": "ORD-20261101-0105",
    "status": "Paid"
  }
}
```
`status` nhận một trong các giá trị `Pending`, `Paid`, `Cancelled`.

#### Lấy hóa đơn đã thanh toán (contract đã chốt, Backend chưa implement)
- **Endpoint:** `GET /api/orders/kiosk/{orderId}/receipt`
- **Auth:** `X-Api-Key`
- **Nguồn dữ liệu:** Backend đọc `Orders` và `OrderDetails`; không nhận danh sách sách, giá hoặc tổng tiền từ Kiosk.
- **Điều kiện:** Chỉ order có `OrderStatus = Paid` và `CompletedAt` hợp lệ mới được trả hóa đơn.
- **Response (200 OK):** `ApiResponseDto<ReceiptDto>`.

```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Lấy hóa đơn thành công.",
  "data": {
    "orderId": 105,
    "orderCode": "ORD-20261101-0105",
    "createdAt": "2026-11-01T03:14:00Z",
    "completedAt": "2026-11-01T03:15:00Z",
    "promotionId": 8,
    "promotionName": "Tuần lễ sách Việt",
    "promotionType": 2,
    "items": [
      {
        "bookId": 1,
        "bookTitle": "Cây Cam Ngọt Của Tôi",
        "quantity": 2,
        "unitPriceAtTime": 105000,
        "discountPerUnit": 25000,
        "lineTotal": 210000,
        "lineDiscountAmount": 50000,
        "netLineTotal": 160000
      }
    ],
    "subTotal": 210000,
    "discountAmount": 50000,
    "pointsUsed": 50,
    "pointsUsedAmount": 50000,
    "totalAmount": 110000,
    "paymentMethod": "QR"
  }
}
```

- Order không tồn tại: `404 NOT_FOUND`.
- Order còn `Pending` hoặc đã `Cancelled`: `409 CONFLICT`; không trả payload hóa đơn.
- Không trả `CostPrice`, số điện thoại hoặc dữ liệu cá nhân thành viên.
- Đơn mới đọc snapshot `BookTitleAtTime`, `PromotionNameAtTime`, `PromotionTypeAtTime`, `DiscountPerUnitAtTime`, `PointsUsedAmountAtTime` và các tổng persisted; không tính lại từ Promotion hiện tại.
- Đơn legacy: title fallback `Book.Title` hiện tại hoặc nhãn an toàn theo `BookId`; tiền điểm fallback `PointsUsed × 1000`; promotion name nullable/`"Khuyến mãi"`; promotion type nullable. Không suy đoán ProductDiscount và không sửa ngược đơn Paid.

---

### 3.4 Webhook SePay (Chốt thanh toán Kiosk)
- **Endpoint:** `POST /api/payments/sepay-webhook`
- **Request Body:** (Theo chuẩn tài liệu API của SePay)
```json
{
  "id": 123456,
  "gateway": "Vietcombank",
  "transactionDate": "2026-11-01 10:15:00",
  "accountNumber": "0123456789",
  "subAccount": null,
  "amountIn": 233500,
  "amountOut": 0,
  "accumulated": 1000000,
  "code": "Thanh toan ORD-20261101-0105",
  "transactionContent": "Thanh toan ORD-20261101-0105",
  "referenceCode": "VCB.123456",
  "description": ""
}
```
- **Xử lý Backend:** 
  - Regex chuỗi `transactionContent` tìm ra `OrderCode`.
  - Check Idempotent: Nếu `referenceCode` đã lưu trong `PaymentTransactions` -> không xử lý lại và trả `200` với response success; không dùng `409 DUPLICATE_WEBHOOK`.
  - So khớp `amountIn` với `Order.TotalAmount`:
    - **Nếu ĐÚNG:** Cập nhật Order -> `Paid`. Trừ kho thật sự (`StockQuantity -= qty`, `ReservedQuantity -= qty`). Cộng điểm cho Member.
    - **Nếu LỆCH (Khách tự sửa số tiền):** Vẫn giữ Order -> `Pending`. Insert `PaymentTransactions` để lưu vết giao dịch lệch. Gửi Notification cho Staff kiểm tra và xử lý thủ công. Kiosk hiển thị màn hình "Chờ nhân viên hỗ trợ". Không nhả sách.

**POLICY-REV-01 — APPROVED, snapshot-authoritative (2026-11-11):**

- Nhánh mismatch/reconciliation được phân loại theo `Order.TotalAmount` ở lần đọc đầu tiên và không tự đổi sang Paid nếu persisted amount thay đổi sau đó, kể cả khi giá trị mới bằng webhook amount.
- Trước khi insert reconciliation ledger, Backend đọc lại và khóa persisted Order trong transaction; amount hiện tại phải `> 0`. Nhánh này giữ nguyên Order status/kho/reserved/points và idempotent theo `referenceCode`.
- Response webhook thành công hoặc giá trị xử lý nội bộ `accepted = true` trong nhánh mismatch chỉ xác nhận webhook đã được ghi nhận để đối soát; **không biểu thị Order đã `Paid`**. Client phải dựa vào persisted `OrderStatus`/polling, không suy diễn từ response nhận webhook.
- Nhánh webhook khớp initial snapshot chỉ được Paid khi amount hiện tại trong database vẫn dương và đúng bằng webhook amount; guard amount và `Pending → Paid` phải atomic, giữ lock đến commit/rollback. Drift dương/0/âm làm điều kiện không còn đúng phải reject không ledger, không stock/reserved/points mutation và không stale tracked `PaymentTransaction`.
- Policy không tạo endpoint, HTTP status hoặc DTO mới; chi tiết nghiệp vụ xem [Business Pipeline](05-business-pipeline.md#policy-rev-01--snapshot-authoritative-mismatch-classification--approved-2026-11-11).

#### F3 mô phỏng thanh toán thành công trong Development (contract đã chốt, Backend chưa implement)
- **Endpoint:** `POST /api/payments/dev-simulate-success/{orderCode}`
- **Auth:** `X-Api-Key` theo cùng `ApiSettings:ApiKey` của Kiosk; endpoint phải tự áp dụng xác thực nếu middleware hiện tại chưa bao phủ `/api/payments/*`.
- **Request body:** Không có. Client không được gửi payload webhook SePay giả.
- **Development:** Route chỉ được map khi `IHostEnvironment.IsDevelopment()` là `true`.
- **Production/Release:** Không map route, kết quả phải là `404`; không có config/bypass để bật lại trong Production.
- **Xử lý:** Tìm order theo `orderCode`, chỉ hoàn tất order `Pending`, rồi gọi đúng một transaction/finalization path dùng chung với webhook thật. Transaction phải ghi một reference DEV duy nhất, chuyển `Paid`, trừ `StockQuantity` và `ReservedQuantity` đúng một lần, cập nhật điểm đúng một lần và đặt `CompletedAt` UTC.
- **Idempotency:** Gọi lại với order đã `Paid` trả `200` cùng trạng thái hiện tại, không lặp tác dụng phụ. Order `Cancelled` trả `409`. Order không tồn tại trả `404`.
- **Response (200 OK):** `ApiResponseDto<PaymentStatusDto>` với `orderId`, `orderCode`, `status = "Paid"`.
- **Security:** Không ghi API key vào log/source; không gọi ngược public webhook; không tạo giao dịch ngân hàng thật.

---

### 3.5 Quản lý thiết bị (Kiosk Heartbeat)

- **Trạng thái:** Backend đã có trên `main` qua PR #17; Heartbeat worker của Kiosk vẫn ở PR #11/HOLD và chưa được nghiệm thu runtime.
- **Endpoint:** `POST /api/kiosk/heartbeat`
- **Auth:** `X-Api-Key`
- **Request Body:**
```json
{
  "kioskId": 1,
  "status": 1,
  "errorCode": null,
  "errorMessage": null
}
```
- `status`: `1=Online`, `2=Offline`, `3=Error`.
- `errorCode` có thể là `CAM_DISCONNECTED`, `PRINTER_OUT_OF_PAPER` hoặc `null`.
- **Validation:** `kioskId` là số nguyên dương đã tồn tại; `status` chỉ nhận `1`, `2`, `3`. Giá trị khác phải trả `400 BAD_REQUEST`; ID không tồn tại trả `404 NOT_FOUND`.
- **Xử lý Backend:** Update `LastPingAt` bằng UTC và tạo `KioskIncident` nếu có lỗi chưa fix. `kioskId` là khóa database được cấp ở bước đăng ký/cấu hình thiết bị và lưu trong cấu hình Kiosk; không hardcode `1` và không gửi mã hiển thị như `KIOSK-01`.

#### 3.5.1 CMS Kiosk Monitoring — OUT OF SCOPE / NOT REQUIRED

- [Issue #65](https://github.com/Unknown4505/Library-System/issues/65) đã **CLOSED — NOT PLANNED** theo quyết định Leader dựa trên yêu cầu giảng viên. Đồ án không yêu cầu triển khai GET danh sách/tổng hợp trạng thái thiết bị cho CMS.
- Quyết định này không xóa hoặc thay đổi `POST /api/kiosk/heartbeat` hiện có. Heartbeat vẫn là API kỹ thuật của hệ thống, nhưng CMS Monitoring không còn là Backend dependency hoặc tiêu chí nghiệm thu bắt buộc.
- `KioskStatusSummaryDto { online, offline, error, openIncidents }` được giữ như dấu vết contract/source hiện hữu; việc DTO tồn tại không tạo nghĩa vụ triển khai endpoint Monitoring.

### 3.6 Admin Catalog CRUD (contract nghiệm thu Task 9.1)

- Theo **BOOKS-RBAC-01 — ADMIN-ONLY**, tất cả Books write endpoint phải yêu cầu JWT role `Admin`; `Staff`/`Manager` chỉ đọc sách active và anonymous write luôn bị chặn. Nhập kho/kiểm kê dùng API nghiệp vụ riêng, không cấp Books PUT cho Staff. Quyết định này giữ implementation PR #90 nhưng authorization chỉ được nghiệm thu sau HTTP `401/403/2xx` evidence theo [#93](https://github.com/Unknown4505/Library-System/issues/93).
- Categories: `POST /api/categories`, `PUT /api/categories/{id}`, `DELETE /api/categories/{id}` dùng `CreateCategoryDto`/`UpdateCategoryDto` (`name` bắt buộc, tối đa 255 ký tự).
- Areas: `POST /api/areas`, `PUT /api/areas/{id}`, `DELETE /api/areas/{id}` dùng `CreateAreaDto`/`UpdateAreaDto` (`name` bắt buộc, tối đa 255). Backend vẫn nhận `mapCoordinates` tối đa 500 ký tự cho client legacy; khi property không được gửi, PUT chỉ sửa tên và bảo toàn tọa độ cũ. CMS không còn gửi property này.
- **Historical behavior, superseded for implementation scope:** Category đang được Book tham chiếu không được hard-delete; Area DELETE hiện có thể kích hoạt FK `SET NULL`; Supplier có thể hard-delete khi chưa có phiếu nhập. Theo `CMS-SOFT-DELETE-01`, bốn resource Books/Categories/Areas/Suppliers phải dùng soft delete/status guard thống nhất và không được kích hoạt hard-delete/`SET NULL` từ application path.
- **Baseline audit `main@9bfe52d`:** list `GetPagedAsync()` lọc `IsActive`; `BookService.GetBookByBarcodeAsync()` cũng chặn `null`/inactive dù repository barcode không lọc; chỉ public GET detail theo ID chưa chặn. Vì vậy barcode là regression cần bảo toàn, không phải bug chưa sửa. Theo dõi detail ID tại [#94](https://github.com/Unknown4505/Library-System/issues/94).
- **Current implementation after PR #90:** Books write endpoints có Admin authorization; upload giới hạn JPG/PNG/WEBP tối đa 5 MB và dùng tên UUID; detail ID có inactive guard; `test-error` được bọc `#if DEBUG`. Upload vẫn phải xác minh magic bytes/chữ ký nội dung thay vì chỉ tin extension và client `ContentType` trước khi #93 PASS. Theo #95, phải xóa hẳn route `test-error` khỏi application source và chuyển exception-middleware check sang automated test; `#if DEBUG` không bảo vệ khi deploy nhầm Debug build. [#93](https://github.com/Unknown4505/Library-System/issues/93), [#94](https://github.com/Unknown4505/Library-System/issues/94), [#95](https://github.com/Unknown4505/Library-System/issues/95) vẫn OPEN và chưa có HTTP/Release QA evidence. Task 9.1 chưa được đánh dấu acceptance PASS.

#### 3.6.1 Cảnh báo tồn kho thấp cho CMS Dashboard

- **Endpoint nguồn:** `GET /api/inventory/stock?lowOnly=true`.
- Backend hiện lọc theo tồn khả dụng `StockQuantity - ReservedQuantity <= 5`; service trả `AvailableStock = max(0, StockQuantity - ReservedQuantity)`. Không thay đổi route hoặc ngưỡng này trong quyết định Dashboard.
- Response hiện tại trả toàn bộ `Book` thỏa điều kiện, không paginate hoặc giới hạn top 10 ở repository/service, và chưa có trường `totalCount`. Mỗi phần tử tương ứng một `BookId`, nên CMS có thể đếm toàn bộ response mà không cộng lặp theo các bản ghi nhập kho.
- CMS dùng toàn bộ response để tính **Low Stock KPI**. Việc sắp xếp `AvailableStock` tăng dần và lấy tối đa 10 mục chỉ là presentation rule cho **Low Stock Preview**, không phải ý nghĩa hoặc giới hạn của KPI.
- API lỗi hoặc không trả được dữ liệu không mang nghĩa tổng cảnh báo bằng 0; CMS phải biểu diễn trạng thái dữ liệu không khả dụng riêng với empty response hợp lệ.
- Chi tiết business requirement và acceptance cases được đồng bộ tại [SRS](10-srs-functional-requirements.md) và [E2E Test Plan](11-end-to-end-test-plan.md).

#### 3.6.2 Supplier ContactName persistence — IMPLEMENTED

- Các endpoint Supplier hiện hữu (`GET /api/suppliers`, `GET /api/suppliers/{id}`, `POST /api/suppliers`, `PUT /api/suppliers/{id}`) dùng thêm field nullable `contactName`.
- `contactName` được trim trước khi lưu; chuỗi null/trắng được lưu `NULL`; tối đa 100 ký tự, vượt giới hạn trả validation `400` theo contract `[ApiController]`.
- Response Create/Update và các GET map từ entity đã persist, không phản chiếu tạm giá trị request. Supplier cũ có `contactName = null` vẫn hợp lệ.
- Trạng thái: source + migration **IMPLEMENTED**; targeted regression ngoài repository tại `D:\BookKiosk_Tests\BookKiosk.Tests\Backend\Validation\SupplierAreaRegressionTests.cs` **4/4 PASS**. Full CMS/SQL E2E không được suy ra từ targeted evidence này.

#### 3.6.3 CMS Soft Delete / Restore — FOUNDATION IMPLEMENTED / BE & FE PENDING / QA PENDING

- Canonical contract: [CMS-SOFT-DELETE-01](15-cms-soft-delete-contract.md). Backend [#123](https://github.com/Unknown4505/Library-System/issues/123) (`@thien33`), Frontend [#124](https://github.com/Unknown4505/Library-System/issues/124) (`@lehuukhang`); pagination dependencies [#121](https://github.com/Unknown4505/Library-System/issues/121) / [#122](https://github.com/Unknown4505/Library-System/issues/122).
- **Foundation đã có:** `Category`/`Area` và DTO đọc tương ứng có `IsActive`; EF configuration dùng `NOT NULL DEFAULT true`; migration `20261201111207_AddCatalogSoftDeleteStatus`; shared status/filter DTO chuẩn hóa pagination mặc định 10 mục/trang. Đây không phải bằng chứng các management endpoint/status guard đã triển khai.
- **Planned Admin management lists:** `GET /api/{resource}/management` với `resource` là `books`, `categories`, `areas`, `suppliers`; query `isActive` nullable (bỏ qua = tất cả), `page`, `pageSize=10` cho CMS và filter/search hiện hữu. Response là `ApiResponseDto<PaginatedResultDto<T>>` với `items`, `page`, `pageSize`, `totalCount`, `totalPages`, `hasNextPage`, `hasPreviousPage`.
- **Planned status mutation:** `PATCH /api/{resource}/{id}/status`, body `{ "isActive": false|true }`, Admin-only và idempotent. Legacy DELETE của bốn resource phải delegate cùng nghiệp vụ deactivate, không hard-delete.
- `400` input invalid; `401` unauthenticated; `403` unauthorized; `404` not found; `409` business conflict. Create/PUT/status/legacy DELETE đều phải dùng cùng guard; không được bypass bằng `isActive` hoặc đổi FK.
- Public/Kiosk/POS và dropdown nghiệp vụ vẫn active-only; management/history có quyền mới được đọc inactive. Legacy API giữ response shape hiện hữu.
- Backend phải bảo vệ race giữa disable/restore với checkout, reservation, tạo phiếu nhập và gán FK. Không đánh dấu endpoint/business workflow IMPLEMENTED hoặc QA PASS trước exact-HEAD HTTP/SQL evidence.

### 3.7 Reports (contract typed response)

> **CMS-REPORTING-01 extension:** contract analytics tháng/quý/năm tại [16-cms-reporting-contract.md](16-cms-reporting-contract.md). Tất cả route dưới đây Admin-only, dùng UTC+7 và trả `ApiResponseDto<AnalyticsReportDto>`; hai route legacy bên dưới vẫn giữ tương thích.

- `GET /api/reports/overview`
- `GET /api/reports/sales`
- `GET /api/reports/products` và `GET /api/reports/products/{bookId}`
- `GET /api/reports/inventory`
- `GET /api/reports/members`
- `GET /api/reports/promotions`
- `GET /api/reports/hr`

Query period/filter, typed response, metric keys và giới hạn lịch sử được chốt tại Docs 16. Tổ hợp query invalid trả 400; detail cố định 10 items/trang.

- `GET /api/reports/revenue?year={year}` → `ApiResponseDto<RevenueReportDto>` gồm `year` và `data[] { month, revenue, totalOrders }`.
- `GET /api/reports/top-books?top={n}` → `ApiResponseDto<List<TopSellingBookDto>>` gồm `bookId`, `title`, `imageUrl`, `totalSold`, `totalRevenue`.
- Cả hai endpoint chỉ dành cho JWT role `Admin`; tiền chỉ tính từ order `Paid`.
- Hai endpoint Revenue/Top Books đã được triển khai trên Backend; source CMS trong PR [#64](https://github.com/Unknown4505/Library-System/pull/64) không thay đổi trạng thái Backend này. Runtime CMS↔BE↔DB vẫn cần QA/E2E riêng.

**REVENUE-MONTHLY-01 — APPROVED (2026-11-06):**

- Backend sở hữu phép tổng hợp tài chính. Trong response thành công, mỗi `month` chỉ xuất hiện tối đa một lần, là số nguyên từ `1` đến `12`, và các row được sắp xếp `month ASC`; chỉ order `Paid` hợp lệ theo Revenue contract hiện hữu được tính.
- Dữ liệu tháng thưa là hợp lệ. CMS phải kiểm tra range/uniqueness, zero-fill tháng thiếu và chuẩn hóa thành đúng 12 row có thứ tự trước khi tính annual revenue/total orders. Dashboard và Reports chart/table/KPI phải dùng cùng một dataset đã kiểm tra.
- Duplicate month hoặc month ngoài `1..12` làm toàn bộ Revenue response không hợp lệ. CMS không được âm thầm `GroupBy + Sum`, không render totals chưa tin cậy và không cập nhật UI từng phần; Backend phải điều tra nếu API thực tế vi phạm contract.
- Empty `data[]` thành công được zero-fill thành 12 tháng bằng 0. API unavailable hoặc payload `null`/malformed không phải doanh thu 0 hợp lệ và phải hiển thị trạng thái unavailable/invalid riêng.
- Backend hiện đã group theo tháng và trả 12 row có thứ tự; đây là contract của endpoint hiện hữu, không phải yêu cầu tạo route hay DTO mới. CMS chịu trách nhiệm validation/normalization và rollback nguyên tử khi response không hợp lệ.

**REVENUE-NEGATIVE-01 — APPROVED (2026-11-06):**

- Mọi order `Paid` hợp lệ phải có `Order.TotalAmount > 0`. Monthly `revenue` và `totalOrders` phải lần lượt thỏa `Revenue >= 0` và `TotalOrders >= 0`; tháng hợp lệ không có order `Paid` được trả `revenue = 0`, `totalOrders = 0`.
- Monthly Revenue âm là response Backend vi phạm contract (`InvalidContract`). CMS phải reject toàn bộ response nguyên tử, không clamp số âm về 0, không cập nhật chart/table/KPI từng phần và phải biểu diễn unavailable/invalid khác với tháng thành công có doanh thu 0. AJAX invalid phải giữ last-good year theo `REVENUE-MONTHLY-01`.
- Refund, reversal và negative adjustment chưa thuộc Revenue contract hiện hành. Mọi mô hình net revenue/refund tương lai cần contract và phê duyệt Leader riêng; quyết định này không thêm route, DTO field hoặc HTTP error code.
- **Implementation đã xác minh:** Kiosk/POS checkout từ chối và rollback khi payable `<= 0`; Revenue repository cộng `TotalAmount` của order `Paid`; `totalOrders` được lấy từ `Count()`.
- **PR #86 hardening — MERGED (2026-11-13):** exact HEAD `c341077b922cdba67ebc0ed0eae7ef924dbc90a2` đã merge qua `a971bc0`. Conflict resolution giữ Users repository/UoW isolation và Revenue atomic amount/lock/replay behavior; `POLICY-REV-01` tiếp tục áp dụng. Full CMS/Kiosk E2E và mọi Production constraint vẫn là gate riêng.
- `CONTRACT/POLICY APPROVED` và exact-head targeted QA PASS không đồng nghĩa Production merge hoặc full CMS/Kiosk E2E PASS. Không có migration/CHECK mới được phê duyệt trong quyết định này; `docs/init.sql` không phải bằng chứng schema đang deploy.
- `KioskStatusSummaryDto { online, offline, error, openIncidents }` vẫn tồn tại ở mức contract lịch sử, nhưng CMS Kiosk Monitoring đã **OUT OF SCOPE / NOT REQUIRED**; Issue #65 **CLOSED — NOT PLANNED** và không yêu cầu Backend triển khai endpoint tổng hợp.

### 3.8 Auth/Users và Backend Nhân sự

Trạng thái phải tách riêng giữa authentication hiện hữu và các API quản trị chưa triển khai:

- `POST /api/auth/login`: **IMPLEMENTED**; xác thực tài khoản active và trả JWT có role `Admin`, `Manager` hoặc `Staff`.
- [Issue #66](https://github.com/Unknown4505/Library-System/issues/66) được giao cho `@thien33`. Users implementation ở PR [#85](https://github.com/Unknown4505/Library-System/pull/85) exact HEAD `49ce68f3c274b0f5092be76016c1652bc988576c` đã **MERGED** vào `main` qua `3503737d52245378cbeafab6c7f3cd1aff179126` ngày 2026-11-12. `GET /api/users` hỗ trợ `keyword`, `role`, `isActive`, `page`, `pageSize`; detail trả `404 NOT_FOUND` khi không tồn tại. Route Admin-only và response allowlist chỉ gồm `userId`, `username`, `fullName`, `role`, `isActive`; không trả `PasswordHash`, token, secret, `Email` hoặc `CreatedAt`. PR #68 chỉ còn là historical targeted-QA evidence và đã CLOSED WITHOUT MERGE; CMS E2E vẫn là gate riêng.
- [x] #66 BE-01/BE-02 implementation ở PR #85; [x] historical targeted auth/security evidence.
- [x] #66 Backend merge qua PR #85; [ ] full CMS E2E — chưa hoàn thành; merge Backend không được suy rộng thành full security/CMS regression PASS.
- **Leader decision USER-MGMT-BE02-01 (2026-11-04): IMPLEMENTED / MERGED VIA PR #85.** `@thien33` triển khai `POST /api/users`, `PUT /api/users/{id}` chỉ sửa `fullName`/`role`, `PATCH /api/users/{id}/status` để activate/deactivate và `POST /api/users/{id}/reset-password` nhận mật khẩu mới. Chỉ role `Admin` được gọi; `Manager`/`Staff` phải nhận `403`.
- Không triển khai hard-delete hoặc đổi `username`. Không cho Admin tự vô hiệu hóa hoặc vô hiệu hóa Admin active cuối cùng. Username unique không phân biệt hoa/thường và phải xử lý cạnh tranh tạo trùng; password tối thiểu 8 ký tự, có chữ hoa/chữ thường/số, được hash bằng cơ chế hiện hữu và không xuất hiện trong response/log.
- Không thêm `Email`, `CreatedAt`, `MustChangePassword` hoặc bảng audit/migration mới trong BE-02. CMS phải bỏ/ẩn các mock field không có trong entity. PR #85 đã merge nhưng không đồng nghĩa CMS E2E PASS.
- **CMS dependency [#91](https://github.com/Unknown4505/Library-System/issues/91), owner `@lehuukhang`, P0 — IMPLEMENTED / MERGED VIA PR #100:** baseline `9bfe52d` từng dùng mock/empty-state và mô tả sai rằng `/api/users` chưa tồn tại. PR #100 exact HEAD `22915901264a0fdb0c4b1dfe588621ef530bd3ce` đã merge vào `main` qua `322a9f5eeec2532211b928389b6519d8197acb1b`; targeted QA xác nhận validation mật khẩu/form, role badges, phân biệt empty/unavailable và API binding trong phạm vi thay đổi (**28/28 PASS**). Backend/SQL integration smoke và full CMS E2E chưa chạy, nên không suy rộng targeted QA thành E2E PASS hoặc tự động đóng Issue #91. Backend #66 giữ nguyên **MERGED/CLOSED**.
- `/api/employees`: Admin-only CRUD/status, filter/paging; không hard-delete. CMS có thể tạo User qua API Users hiện hữu trước khi lưu liên kết Employee.
- `/api/employees/account-candidates`: Admin-only lookup SQL-paged theo `keyword`, `currentEmployeeId`, `page`, `pageSize`; chỉ trả tài khoản active chưa liên kết và tài khoản hiện tại để giữ hiển thị lịch sử. Response không chứa password hash. Link mới bắt buộc User active/unique; Employee đã có Paid salary không được unlink/relink nếu chưa có policy chuyển quyền lịch sử.
- `/api/work-shifts`: Admin quản lý ca/phân công/finalize. Full replacement giữ nguyên assignment inactive lịch sử ở chế độ read-only; không cho sửa/reactivate khi Employee vẫn inactive.
- `GET /api/pos/active-shifts`: Admin/Staff lấy assignment hiện hành. `GET /api/pos/assignment-policy` chỉ trả `{ strictAssignmentRequired }`, không lộ secret/cấu hình khác; Backend vẫn là authority khi checkout.
- `GET /api/hr/kiosks`: Admin-only lookup cho phân công, chỉ trả ID/tên/status/khu vực; không trả device secret hoặc biến thành CMS monitoring.
- `/api/salary-payments`: Admin quản lý Draft/Paid; Manager/Staff chỉ đọc own Paid qua JWT→Employee. `POST /api/salary-payments/{id}/pay` bắt buộc body `{ confirmationRevision }`; thiếu/sai định dạng trả `400`, revision stale hoặc race trả `409` và FE phải reload/review, không tự retry.
- POS checkout nhận `assignmentId`; Kiosk checkout nhận `kioskId` và header `X-KIOSK-SECRET`. Hai gate `HrIdentity:StrictPosAssignment` và `HrIdentity:StrictKioskIdentity` mặc định `false` để rollout tương thích. Khi client chủ động gửi KioskId thì credential đúng vẫn bắt buộc.
- `ReceiptDto`, `PosReceiptDto`, `OrderDetailDto` và order list trả `employeeCode`/`employeeName` nullable từ Order snapshot; legacy Order không bị backfill.

**Contract tạo Draft — IMPLEMENTED IN BRANCH:**

- Chỉ Admin được tạo; mỗi `(EmployeeId, PayYear, PayMonth)` có tối đa một phiếu (`409` khi trùng).
- `PayMonth` phải thuộc 1..12; theo **APPROVED DESIGN HR-DEC-01**, `PayYear` phải thuộc 2000..2100 (bao gồm hai đầu) khi tạo hoặc cập nhật Draft. Ngoài khoảng trả validation error theo response wrapper hiện có.
- Các khoản tiền không âm; Backend tính và kiểm `NetSalary = BaseSalarySnapshot + AllowanceAmount - DeductionAmount`, kết quả không âm.
- Phải xác định `BaseSalarySnapshot` hợp lệ. Nếu `CurrentBaseSalary` null thì trả validation error hoặc áp dụng quy tắc riêng đã được Leader duyệt; không ngầm đổi thành 0.
- Draft phải có `Status=Draft`, `PaidByUserId=null`, `PaidAt=null`.
- Employee inactive không được tạo Draft mới. Theo `HR-QA-04` đã duyệt ngày 2026-12-01, PATCH inactive trả `409` nếu còn assignment active thuộc ca Open hoặc Salary Draft; Draft hợp lệ đã tồn tại trong dữ liệu lịch sử vẫn được update/Pay để hoàn tất quyết toán, không tự sinh lương mới.

**Contract xác nhận Paid — IMPLEMENTED IN BRANCH:**

- Chỉ JWT role `Admin`; chỉ chuyển `Draft → Paid`.
- Ghi `PaidByUserId` từ UserId của Admin trong token và `PaidAt` theo UTC, cùng thay đổi status trong một transaction.
- Request lặp không được xác nhận Paid lần hai. Phiếu Paid không được sửa/xóa qua API thông thường.

**Quyền đọc — IMPLEMENTED IN BRANCH:**

- Admin xem toàn bộ.
- Manager chỉ được xem phiếu Paid của chính mình khi mapping `Employees.UserId` khớp UserId JWT; không xem Draft hoặc phiếu người khác.
- Staff chỉ xem phiếu **Paid** của chính Employee liên kết User khi self-service được triển khai.
- Manager/Staff không có Employee liên kết thì deny. Backend lấy identity từ JWT và enforce row ownership; không tin EmployeeId/UserId do client gửi và không cho đổi ID trong URL để đọc lương người khác.
- Manager không được xác nhận Paid. Quyền xác nhận Paid chỉ thuộc Admin dù Manager có quyền quản lý vận hành.

**DB ENFORCED hiện tại:** unique kỳ lương, tháng 1..12, tiền không âm, status 1/2 và FK/RESTRICT. Backend enforce PayYear 2000..2100, công thức `NetSalary`, actor/time theo status, confirmation revision server-derived, compare fixed-time, CAS atomic Pay và current-DB-role/JWT row authorization. Leader giữ migration hiện tại, không thêm SQL CHECK. Validation trùng `EmployeeCode`, trùng kỳ lương hoặc input sai trả `409`/`400`; không trả password hash hoặc lương người khác. Đây là ledger ghi nhận trả lương, không phải API chuyển tiền ngân hàng. Trạng thái: **IMPLEMENTED ON INTEGRATION BRANCH / TARGETED 36/36 / SQL DISPOSABLE 11/11 / FULL E2E PENDING**.

### 3.9 Kiosk Idle Advertising API — Approved Contract V1

Trạng thái: **CONTRACT V1 / BACKEND IMPLEMENTED & MERGED / TARGETED QA VERIFIED**. Backend [Issue #37](https://github.com/Unknown4505/Library-System/issues/37) đã merge qua PR #52 (`e537971`); Frontend [Issue #38](https://github.com/Unknown4505/Library-System/issues/38) tại PR #54 HEAD `9431b33` đã **IMPLEMENTED / TARGETED QA VERIFIED**. Final WPF visual/real-API/real Paid E2E vẫn **BLOCKED**; chưa có full UI/E2E PASS.

| Decision ID | Quyết định Contract V1 đã duyệt |
|---|---|
| ADS-DEC-01 | New Arrivals và Best Sellers dùng cửa sổ rolling 30 ngày theo UTC. |
| ADS-DEC-02 | Mỗi nhóm tối đa 10 đầu sách, mỗi sách chỉ xuất hiện một lần trong cùng nhóm. |
| ADS-DEC-03 | New Arrivals sort lần nhập gần nhất giảm dần rồi `BookId ASC`; Best Sellers sort `totalSold DESC` rồi `BookId ASC`. |
| ADS-DEC-04 | Một phần nguồn lỗi trả HTTP 200, `success=true`, `code=PARTIAL_SUCCESS`, shape cố định và allow-list `unavailableSections`; rỗng hợp lệ không phải lỗi. |
| ADS-DEC-05 | FE cache tối đa 5 phút, không giữ promotion quá hạn, không fetch theo slide và dispose timer khi rời Idle. |
| ADS-DEC-06 | Tối đa một retry tự động mỗi lượt Idle, sau ít nhất 30 giây; sau đó fallback/cooldown an toàn. |
| ADS-DEC-07 | Toàn bộ ba nguồn không khả dụng trả HTTP 503, `SERVICE_UNAVAILABLE`, message tiếng Việt và `data=null`; lỗi ngoài dự kiến vẫn là 500 an toàn. |

#### 3.9.1 Đối chiếu source và convention hiện hữu

**EXISTING CONVENTION:**

- `KioskController` dùng route gốc `api/[controller]`; vì vậy action `[HttpGet("advertising")]` sẽ tạo `GET /api/kiosk/advertising`.
- `ApiKeyMiddleware` bảo vệ mọi path bắt đầu bằng `/api/kiosk` và `/api/orders/kiosk`; header HTTP không phân biệt hoa/thường, tên convention là `X-Api-Key`.
- Thiếu key hiện trả HTTP 401, code `UNAUTHORIZED`; key sai trả HTTP 403, code `FORBIDDEN`. Cả hai dùng `ApiResponseDto<object>` và JSON camelCase.
- `ApiResponseDto<T>` có shape cố định `success`, `code`, `message`, `data`; `Ok(...)` hiện chỉ sinh code `SUCCESS`, `Error(...)` đặt `data = null`.
- ASP.NET Core controller hiện dùng System.Text.Json web defaults; enum không có string-enum converter, nên `PromotionType` phải là JSON number: `1 = OrderDiscount`, `2 = ProductDiscount`.

**IMPLEMENTED BACKEND:** `KioskController`, `KioskAdvertisingService`, repository/query, shared DTO và wrapper `PARTIAL_SUCCESS`/`SERVICE_UNAVAILABLE` đã có trên `main`. Targeted Backend QA đã xác minh route, API key, auth/error wrapper, success/empty/partial/503 và các query 30 ngày. Cache, retry, slideshow, inactivity và fallback UI vẫn thuộc FE #38, chưa được suy ra PASS từ Backend.

| Dữ liệu | Source hiện có | Phân loại | Giới hạn hiện tại |
|---|---|---|---|
| Ảnh và thông tin sách | Advertising DTO/query dùng `ImageUrl`, `SellingPrice`, `AvailableStock`; static files | **IMPLEMENTED / MERGED** | FE vẫn phải dùng placeholder khi URL null/lỗi |
| Khuyến mãi | Query riêng trong `KioskAdvertisingRepository`; không nới quyền endpoint CMS | **IMPLEMENTED / MERGED** | Chỉ quảng cáo promotion có căn cứ Checkout hỗ trợ theo Contract V1 |
| Sách mới về | `ImportReceipt.CreatedAt` + `ImportReceiptDetail.BookId`; rolling 30 ngày UTC | **IMPLEMENTED / BACKEND QA PASS** | Distinct, active/còn hàng, limit 10 và tie-break theo contract |
| Sách bán chạy | `Orders.CompletedAt`, `OrderStatus`, `OrderDetails.Quantity`; Paid-only rolling 30 ngày UTC | **IMPLEMENTED / BACKEND QA PASS** | Active/còn hàng, limit 10 và tie-break theo contract |

#### 3.9.2 Endpoint

| Thuộc tính | Contract V1 đã duyệt |
|---|---|
| Method/route | `GET /api/kiosk/advertising` |
| Request body | Không có |
| Authentication | `X-Api-Key: <kiosk_secret_key>`; không dùng JWT CMS |
| Success response | `ApiResponseDto<KioskAdvertisingDto>`; JSON camelCase |
| Side effect | Không; read-only và gọi lặp không ghi dữ liệu |
| Dữ liệu cấm | `CostPrice`, API key, thông tin thành viên/nhân viên, email, số điện thoại và chi tiết nội bộ |

Request mẫu:

```http
GET /api/kiosk/advertising HTTP/1.1
Host: localhost:7111
Accept: application/json
X-Api-Key: <kiosk_secret_key>
```

#### 3.9.3 DTO C# và JSON mapping

```csharp
public sealed class KioskAdvertisingDto
{
    public List<AdvertisingPromotionDto> ActivePromotions { get; init; } = new();
    public List<AdvertisingNewArrivalDto> NewArrivals { get; init; } = new();
    public List<AdvertisingBestSellerDto> BestSellers { get; init; } = new();
    public List<string> UnavailableSections { get; init; } = new();
}

public sealed class AdvertisingPromotionDto
{
    public int PromotionId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public PromotionType PromotionType { get; init; }
    public AdvertisingOrderDiscountDto? OrderDiscount { get; init; }
    public List<AdvertisingProductDiscountDto> ProductDiscounts { get; init; } = new();
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
}

public sealed class AdvertisingOrderDiscountDto
{
    public decimal MinOrderValue { get; init; }
    public decimal DiscountAmount { get; init; }
}

public class AdvertisingBookDto
{
    public int BookId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? ImageUrl { get; init; }
    public decimal SellingPrice { get; init; }
    public int AvailableStock { get; init; }
}

public sealed class AdvertisingProductDiscountDto : AdvertisingBookDto
{
    public decimal DiscountAmount { get; init; }
}

public sealed class AdvertisingNewArrivalDto : AdvertisingBookDto
{
    public DateTime LastImportedAt { get; init; }
}

public sealed class AdvertisingBestSellerDto : AdvertisingBookDto
{
    public int TotalSold { get; init; }
}
```

| JSON field | C# type/nullability | Nguồn | Quy tắc |
|---|---|---|---|
| `activePromotions` | array, không null | `Promotions` | Chỉ active và trong thời gian hiệu lực |
| `promotionType` | number (`PromotionType`) | `Promotion.PromotionType` | `1=OrderDiscount`, `2=ProductDiscount` |
| `orderDiscount` | object hoặc `null` | `PromotionOrderDiscount` | Có object khi type 1; type 2 trả `null` |
| `productDiscounts` | array, không null | `PromotionProductDiscounts` + `Books` | Type 1 trả `[]`; type 2 có từng sách/mức giảm |
| `description`, `imageUrl` | `string?` | entity tương ứng | JSON field luôn tồn tại và có thể là `null` |
| các field tiền | `decimal` | entity tương ứng | JSON number; FE format VNĐ, không trả chuỗi đã format |
| `startDate`, `endDate`, `lastImportedAt` | `DateTime`, không null | timestamp tương ứng | ISO 8601 UTC có hậu tố `Z` |
| `newArrivals`, `bestSellers` | array, không null | nhập kho; order detail | Không dữ liệu trả `[]` |
| `unavailableSections` | array, không null | trạng thái tổng hợp service | Chỉ chứa `activePromotions`, `newArrivals`, `bestSellers`; rỗng nếu không có section lỗi |

Response shape luôn cố định: không bỏ field. `null` chỉ dùng cho field được khai báo nullable; collection luôn là `[]` khi rỗng; lỗi toàn endpoint mới trả `data: null`.

#### 3.9.4 Business rules

**ĐÃ ĐỐI CHIẾU SOURCE / GIỮ NGUYÊN:**

- Promotion chỉ hợp lệ khi `IsActive=true` và UTC hiện tại nằm trong khoảng bao gồm hai biên `StartDate <= now <= EndDate`.
- `OrderDiscount`: `orderDiscount` chứa `minOrderValue` và `discountAmount`; `productDiscounts=[]`.
- `ProductDiscount`: `orderDiscount=null`; `productDiscounts` chứa từng `bookId` và `discountAmount`, không gộp thành một mức giảm chung.
- Best sellers chỉ tổng `OrderDetails.Quantity` của order `Paid`; loại `Pending`, `Cancelled` và cart local.
- Chỉ trả sách active, `AvailableStock > 0`; không trả `CostPrice`.

**APPROVED DESIGN / CONTRACT V1:**

- New arrivals lấy lần nhập gần nhất từ `MAX(ImportReceipt.CreatedAt)` theo `ImportReceiptDetails.BookId`, không dùng `Books.CreatedAt`; cửa sổ rolling 30 ngày UTC; mỗi sách một dòng; sort `LastImportedAt DESC, BookId ASC`; tối đa 10.
- Source đủ để query vì `ImportReceipt` có UTC `CreatedAt`, detail có `BookId`, navigation tới `Book`, và service hiện tạo phiếu/tăng kho trong cùng transaction. Không có blocker schema; query/API vẫn chưa implement.
- Best sellers dùng order `Paid` có `CompletedAt >= utcNow - 30 ngày`, tổng `OrderDetails.Quantity` theo sách, tối đa 10; sort `TotalSold DESC, BookId ASC`.
- Không có dữ liệu phù hợp trả HTTP 200 với ba array rỗng, `unavailableSections=[]`; không dùng 404.
- Partial success: HTTP 200, nhóm lỗi trả `[]`, nhóm tốt vẫn có dữ liệu, `unavailableSections` ghi nhóm lỗi, `success=true`, code `PARTIAL_SUCCESS`. Mô hình đã duyệt nhưng factory/convention hiện tại chưa sinh code success khác `SUCCESS`: **IMPLEMENTATION GAP**.
- `ProductDiscount` vẫn có DTO shape theo từng sách, nhưng source Checkout Kiosk hiện chưa chứng minh tự áp dụng loại giảm này. Advertising V1 phải lọc/không quảng cáo `ProductDiscount` như ưu đãi áp dụng tại Kiosk cho đến khi checkout support được xác minh và duyệt ở scope riêng; task #37 không sửa checkout.

#### 3.9.5 Response mẫu — contract sample, chưa runtime-test

HTTP 200 có đủ ba nhóm. Mẫu nội dung Kiosk chỉ quảng cáo `OrderDiscount` mà checkout hiện đã có bằng chứng áp dụng:

```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Lấy dữ liệu quảng cáo thành công.",
  "data": {
    "activePromotions": [
      {
        "promotionId": 11,
        "name": "Giảm 20000 cho đơn từ 200000",
        "description": "Áp dụng cho toàn đơn đủ điều kiện.",
        "promotionType": 1,
        "orderDiscount": {
          "minOrderValue": 200000,
          "discountAmount": 20000
        },
        "productDiscounts": [],
        "startDate": "2026-10-01T00:00:00Z",
        "endDate": "2026-10-31T23:59:59Z"
      }
    ],
    "newArrivals": [
      {
        "bookId": 8,
        "title": "Nhà Giả Kim",
        "imageUrl": null,
        "sellingPrice": 79000,
        "availableStock": 7,
        "lastImportedAt": "2026-10-20T08:30:00Z"
      }
    ],
    "bestSellers": [
      {
        "bookId": 5,
        "title": "Clean Code",
        "imageUrl": "/uploads/books/clean-code.jpg",
        "sellingPrice": 300000,
        "availableStock": 4,
        "totalSold": 18
      }
    ],
    "unavailableSections": []
  }
}
```

Shape DTO dành cho `ProductDiscount` được giữ trong contract để không làm mất semantics theo từng sách, nhưng payload này **không được đưa vào nội dung Kiosk hiện tại** cho đến khi luồng Checkout hỗ trợ đã được xác minh:

```json
{
  "promotionId": 12,
  "name": "Ưu đãi sách chọn lọc",
  "description": null,
  "promotionType": 2,
  "orderDiscount": null,
  "productDiscounts": [
    {
      "bookId": 5,
      "title": "Clean Code",
      "imageUrl": "/uploads/books/clean-code.jpg",
      "sellingPrice": 300000,
      "availableStock": 4,
      "discountAmount": 30000
    },
    {
      "bookId": 8,
      "title": "Nhà Giả Kim",
      "imageUrl": null,
      "sellingPrice": 79000,
      "availableStock": 7,
      "discountAmount": 10000
    }
  ],
  "startDate": "2026-10-10T00:00:00Z",
  "endDate": "2026-11-10T23:59:59Z"
}
```

HTTP 200 không có nội dung phù hợp:

```json
{
  "success": true,
  "code": "SUCCESS",
  "message": "Hiện chưa có nội dung quảng cáo phù hợp.",
  "data": {
    "activePromotions": [],
    "newArrivals": [],
    "bestSellers": [],
    "unavailableSections": []
  }
}
```

HTTP 200 partial success — **IMPLEMENTED / BACKEND TARGETED QA VERIFIED**:

```json
{
  "success": true,
  "code": "PARTIAL_SUCCESS",
  "message": "Một số nội dung quảng cáo tạm thời không khả dụng.",
  "data": {
    "activePromotions": [],
    "newArrivals": [
      {
        "bookId": 8,
        "title": "Nhà Giả Kim",
        "imageUrl": null,
        "sellingPrice": 79000,
        "availableStock": 7,
        "lastImportedAt": "2026-10-20T08:30:00Z"
      }
    ],
    "bestSellers": [],
    "unavailableSections": [
      "activePromotions",
      "bestSellers"
    ]
  }
}
```

#### 3.9.6 HTTP status, code và message

Mọi response Advertising phải có `message` tiếng Việt, không rỗng, không chứa stack trace, SQL detail, API key hoặc cấu hình nội bộ.

| HTTP | `success` | `code` | `message` chuẩn | Trạng thái convention |
|---:|:---:|---|---|---|
| 200 | true | `SUCCESS` | `Lấy dữ liệu quảng cáo thành công.` | Code hiện có |
| 200 empty | true | `SUCCESS` | `Hiện chưa có nội dung quảng cáo phù hợp.` | Code hiện có |
| 200 partial | true | `PARTIAL_SUCCESS` | `Một số nội dung quảng cáo tạm thời không khả dụng.` | **IMPLEMENTED / BACKEND QA PASS** |
| 400 | false | `BAD_REQUEST` | `Thông tin yêu cầu không hợp lệ.` | Code hiện có; V1 không có body/query nên bình thường không phát sinh |
| 401 | false | `UNAUTHORIZED` | `Thiếu thông tin xác thực Kiosk.` | Status/code hiện có; message target khác source |
| 403 | false | `FORBIDDEN` | `Kiosk không có quyền truy cập chức năng này.` | Status/code hiện có; message target khác source |
| 500 | false | `INTERNAL_ERROR` | `Hệ thống gặp sự cố. Vui lòng thử lại sau.` | Code hiện có; message target cần đồng bộ |
| 503 | false | `SERVICE_UNAVAILABLE` | `Nội dung quảng cáo tạm thời không khả dụng.` | **IMPLEMENTED / BACKEND QA PASS** |

Mẫu lỗi xác thực target (401; 403 có cùng shape với code/message tương ứng):

```json
{
  "success": false,
  "code": "UNAUTHORIZED",
  "message": "Thiếu thông tin xác thực Kiosk.",
  "data": null
}
```

Mẫu lỗi 500:

```json
{
  "success": false,
  "code": "INTERNAL_ERROR",
  "message": "Hệ thống gặp sự cố. Vui lòng thử lại sau.",
  "data": null
}
```

Mẫu lỗi 503 — **IMPLEMENTED / BACKEND TARGETED QA VERIFIED**:

```json
{
  "success": false,
  "code": "SERVICE_UNAVAILABLE",
  "message": "Nội dung quảng cáo tạm thời không khả dụng.",
  "data": null
}
```

#### 3.9.7 Cache, retry và hiệu năng — APPROVED DESIGN

- Backend giới hạn tối đa 10 item mỗi nhóm, query projection trực tiếp và tránh N+1; không sửa/nới quyền CMS reports/promotions.
- FE cache payload tối đa 5 phút nhưng thời điểm hết hạn thực tế là mốc sớm hơn giữa 5 phút và `endDate` gần nhất của promotion; không hiển thị promotion quá hạn từ cache.
- Chỉ tải khi vào `IdlePage` và cache không còn hợp lệ; không gọi API theo mỗi slide 8 giây.
- Khi lỗi, FE dùng fallback và tối đa một background retry trong một lượt vào Idle, không sớm hơn 30 giây. Nếu vẫn lỗi thì giữ fallback/cooldown; không retry theo slideshow timer hoặc tạo request storm khi vào lại Idle.
- Dừng/dispose slideshow timer khi rời `IdlePage`; không giữ nhiều timer/request song song.
- FE phải xét cả HTTP status và `success`/`code`/`message`/`data`; HTTP 200 không đồng nghĩa thành công nếu wrapper báo lỗi. Background refresh/slideshow/inactivity không hiện toast lặp; chỉ log an toàn và hiển thị fallback thân thiện.

Owner: Backend [#37](https://github.com/Unknown4505/Library-System/issues/37) `@thien33`; Frontend [#38](https://github.com/Unknown4505/Library-System/issues/38) `@lehuukhang`. Backend implementation đã merge qua PR #52 (`e537971`) và targeted runtime QA PASS; Frontend #38 vẫn theo trạng thái riêng. Không tạo bảng `Advertisements` hoặc migration Advertising.

---

### 3.10 Promotion CRUD — V8.0

Contract chuẩn hiện hành: [Promotion V8.0](17-promotion-v8-contract.md). V8 mở rộng enum thành `1=OrderDiscount`, `2=ProductDiscount`, `3=VoucherDiscount`; type 1 gửi `orderDiscountTiers` đúng ba mức, type 3 gửi `voucherDiscount`, và checkout Kiosk/POS nhận `voucherCode`. Response checkout/receipt/order detail trả snapshot `appliedTierLevel`, `appliedMinOrderValue`, `voucherCodeAtTime` khi tương ứng. Voucher không được auto-select hoặc quảng cáo; quota dùng lifecycle `Reserved → Redeemed/Released` trong transaction.

Phần V7.1 dưới đây được giữ làm lịch sử tương thích cho ProductDiscount và payload cũ; nếu mâu thuẫn, contract V8 là nguồn ưu tiên.

#### ProductDiscount Shared Contract — APPROVED V7.1 (historical compatibility)

Các route hiện hữu `GET/POST /api/promotions` và `PUT /api/promotions/{id}` tiếp tục dùng `ApiResponseDto<T>`; không tạo endpoint update detail riêng nếu PUT hiện tại mở rộng được.

#### Create/Update request

```json
{
  "name": "Tuần lễ sách Việt",
  "description": "Giảm theo từng đầu sách trong chương trình.",
  "promotionType": 2,
  "startDate": "2026-11-01T00:00:00Z",
  "endDate": "2026-11-07T23:59:59Z",
  "isActive": true,
  "orderDiscount": null,
  "productDiscounts": [
    { "bookId": 12, "discountAmount": 15000 },
    { "bookId": 18, "discountAmount": 20000 }
  ]
}
```

- `promotionType=1`: `orderDiscount` bắt buộc; `productDiscounts=[]`.
- `promotionType=2`: `orderDiscount=null`; `productDiscounts` bắt buộc không rỗng, `bookId` không trùng, mỗi `discountAmount > 0`.
- Money là JSON number và phải là số tiền nguyên VNĐ ở validation layer; timestamp là ISO 8601 UTC.
- `PUT` dùng **replace-all**: validate toàn payload rồi đồng bộ toàn bộ detail trong một transaction; lỗi phải rollback và không để detail cũ sót lại.

Response trả lại cùng shape và thêm `promotionId`. V8 dùng `PromotionType` JSON number `1/2/3`, không serialize thành chuỗi.

#### Selection, non-stacking và zero payable

- Một Order tối đa một Promotion. Kiosk chọn benefit cao nhất; đồng hạng chọn `PromotionId ASC`. POS chỉ dùng Promotion được chọn thủ công.
- OrderDiscount và ProductDiscount không cộng chung; không cộng hai Promotion cùng loại. Cả hai được kết hợp với điểm thành viên.
- ProductDiscount benefit: `SUM(MIN(configuredDiscount, unitPriceAtTime) × quantity)` cho các sách thuộc Promotion.
- Nếu `TotalAmount <= 0`, không clamp, không tạo Pending/QR và không giữ kho/trừ điểm vĩnh viễn.

```json
{
  "success": false,
  "code": "BAD_REQUEST",
  "message": "Tổng tiền thanh toán sau khuyến mãi và điểm thành viên phải lớn hơn 0 đồng.",
  "data": null
}
```

Shared DTO/Domain/mapping và Backend Promotion CRUD/calculation/persistence/Receipt runtime đã merge qua PR #52 (`e537971`) và targeted QA PASS. Các phần CMS/Kiosk/PDF Frontend vẫn thuộc task riêng và chưa được suy ra hoàn thành.

---

## 4. Bảng mã Lỗi Chuẩn (Error Codes)

Nếu `success = false`, Backend nên trả về HTTP Status Code chuẩn:
- `400 Bad Request`: Validation Error (Gửi thiếu/sai tham số).
- `401 Unauthorized`: Thiếu thông tin xác thực (không có Token/API Key) hoặc JWT không hợp lệ/hết hạn.
- `403 Forbidden`: API Key được gửi nhưng sai, hoặc danh tính đã xác thực không đủ quyền.
- `404 Not Found`: Không tìm thấy Resource (Mã sách sai, mã đơn sai).
- `409 Conflict`: Lỗi Logic nghiệp vụ (Ví dụ: Thanh toán lố hàng, Khách không đủ điểm).
  - *Lúc này `message` sẽ chứa câu tiếng Việt giải thích lỗi để Kiosk show lên ngay.*
- `500 Internal Server Error`: Lỗi sập server (Exception unhandled).

---

## 5. Từ điển Message Chuẩn (Standard Messages Dictionary)

Để đảm bảo Frontend Kiosk và Web Admin hiển thị thông báo (Toast/Alert/Popup) nhất quán và thân thiện với người dùng, Backend CẦN sử dụng bộ message chuẩn sau đây trả về trong field `"message"`. Frontend có thể lấy trực tiếp field `"message"` này để show cho người dùng mà không cần tự dịch lại mã lỗi.

### 5.1 Thông báo Thành công (Success - 200)
- `"Lấy dữ liệu thành công."`
- `"Tạo đơn hàng thành công. Vui lòng quét mã QR để thanh toán."`
- `"Thanh toán thành công. Đang xuất sách..."`
- `"Áp dụng khuyến mãi thành công."`

### 5.2 Lỗi Nghiệp vụ (Conflict - 409)
- `"Sách [Tên sách] đã hết hàng hoặc vừa bị mua mất, vui lòng chọn cuốn khác."`
- `"Số điểm của bạn không đủ để thực hiện quy đổi."`
- `"Khuyến mãi không tồn tại, chưa đến ngày hoặc đã hết hạn."`
- `"Đơn hàng chưa đạt giá trị tối thiểu để áp dụng khuyến mãi này."`
- `"Thanh toán lỗi: Số tiền chuyển khoản không khớp. Vui lòng đợi nhân viên hỗ trợ!"` (Trường hợp khách chuyển sai số tiền, đơn vẫn Pending)

### 5.3 Lỗi Tìm kiếm / Tồn tại (Not Found - 404)
- `"Không tìm thấy sách với mã vạch này."`
- `"Số điện thoại chưa được đăng ký thành viên. Vui lòng đăng ký ở quầy."`
- `"Không tìm thấy thông tin đơn hàng."`

### 5.4 Lỗi Hệ thống / Thiết bị / Validation (400, 500)
- `"Thông tin nhập vào không hợp lệ. Vui lòng kiểm tra lại."` (Lỗi 400 - Thường đi kèm mảng chi tiết lỗi)
- `"Máy Kiosk đang bảo trì hoặc gặp sự cố phần cứng. Xin vui lòng liên hệ nhân viên."` (Lỗi từ Heartbeat Kiosk trả về UI)
- `"Hệ thống máy chủ đang quá tải hoặc gặp sự cố, xin vui lòng thử lại sau."` (Lỗi 500)
