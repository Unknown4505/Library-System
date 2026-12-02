# Luồng Nghiệp Vụ (Business Pipeline) — BookKiosk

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

> **Mục tiêu:** Mô tả chi tiết logic xử lý phía Backend cho các chức năng cốt lõi. Đây là cẩm nang để Backend Dev code luồng xử lý giỏ hàng và thanh toán mà không bị hổng (loophole).

## 0. Nguyên tắc lõi về Tồn Kho (Inventory Rule)

Để Kiosk luôn hiển thị đúng số lượng sách thực tế đang có trên kệ tủ (khớp với vật lý), hệ thống tuân thủ nguyên tắc **Tồn kho khả dụng (AvailableStock)**:

`AvailableStock = StockQuantity (Tồn vật lý) - ReservedQuantity (Tồn đang bị tạm giữ bởi các đơn Pending)`

- **Khi khách Search sách (`GET /api/books`):** Backend **bắt buộc** phải trả về `AvailableStock`. Nếu Khách A đang cầm 1 cuốn ra màn hình quét QR (`Reserved` + 1), Khách B search sẽ thấy hụt đi 1 cuốn — điều này khớp 100% với thực tế vì cuốn đó không còn nằm trên kệ nữa!
- **Khi khách Hủy đơn (Cancelled):** Backend nhả `Reserved` - 1. `AvailableStock` tự động tăng lại, khớp với việc khách A sẽ bỏ lại sách ra quầy.

---

## 1. Luồng Mua Hàng & Giữ Chỗ Kho (Kiosk Checkout Pipeline)

Đây là quy trình diễn ra khi khách hàng bấm nút "Thanh toán" trên Kiosk.

### Bước 1: Validate Giỏ hàng
- Backend nhận request gồm mảng `items` (bookId, quantity) và `pointsToUse` (nếu khách là thành viên).
- Lặp qua từng sách để kiểm tra tồn kho khả dụng: `Available = StockQuantity - ReservedQuantity`.
- Nếu có cuốn sách nào `Available < quantity` yêu cầu -> Ngưng toàn bộ, ném lỗi 409 (Message: `"Sách [Tên sách] đã hết hàng..."`).

### Bước 2: Khóa dòng để tính toán & chống Deadlock
- Backend **LUÔN SORT** mảng `items` theo `BookId` từ nhỏ đến lớn trước khi mở Transaction.
- Dùng `ExecuteUpdate` (Atomic) để cộng số lượng sách vào cột `ReservedQuantity`.

### Bước 3: Áp dụng Khuyến mãi (Promotion)
- Hệ thống lấy tất cả CTKM đang ở trạng thái `IsActive = true` và `Ngày hiện tại` nằm trong khoảng StartDate - EndDate.
- Tính tổng tiền hàng (`SubTotal`).
- Chuẩn hóa thời gian hiệu lực bằng UTC và loại Promotion có type/detail không hợp lệ.
- `OrderDiscount`: benefit là `MIN(DiscountAmount, SubTotal)` khi `MinOrderValue <= SubTotal`.
- `ProductDiscount`: với từng dòng thuộc Promotion, `DiscountPerUnit = MIN(ConfiguredDiscount, UnitPriceAtTime)`; benefit là tổng `DiscountPerUnit × Quantity`.
- Kiosk chọn đúng một Promotion có benefit lớn nhất; đồng hạng chọn `PromotionId ASC`. POS chỉ áp `PromotionId` nhân viên chọn và trả lỗi nếu không hợp lệ.
- Snapshot Promotion, điểm, tên sách và discount theo dòng được chốt khi tạo `Pending`; không tính lại khi chuyển `Paid`.

#### Discount Stacking Matrix — APPROVED V7.1

| Tổ hợp | Rule |
|---|---|
| OrderDiscount + Points | **ALLOWED** |
| ProductDiscount + Points | **ALLOWED** |
| OrderDiscount + ProductDiscount | **NOT ALLOWED** |
| 2 OrderDiscount | **NOT ALLOWED** |
| 2 ProductDiscount Promotions | **NOT ALLOWED** |
| OrderDiscount + ProductDiscount + Points | **NOT ALLOWED** |

Một ProductDiscount Promotion được chứa nhiều `BookId`; các dòng đó vẫn thuộc cùng một Promotion, không phải stacking nhiều Promotion.

### Bước 4: Trừ Điểm & Tính Tổng Tiền
- Backend phải validate `0 <= pointsToUse <= 100` cho mỗi đơn, không chỉ dựa vào kiểm tra ở Frontend.
- Đảm bảo `pointsToUse` <= Số điểm hiện có của Member.
- Quy đổi: 1 điểm = 1.000 VNĐ.
- Tính toán: `TotalAmount = SubTotal - SelectedPromotionDiscount - PointsUsedAmount`.
- Nếu kết quả `<= 0`, Backend trả HTTP 400 `BAD_REQUEST`, rollback giữ kho/điểm và không tạo QR/Pending. Không clamp về 0 và không âm thầm giảm quyền lợi khách yêu cầu.

### Bước 5: Lưu Đơn Hàng & Sinh QR Code
- Lưu bảng `Orders` (Status: `Pending`).
- Lưu bảng `OrderDetails`.
- Lấy `TotalAmount` và `OrderCode` ghép vào link API của SePay để sinh link ảnh QR Động.
- Commit Transaction. Trả về `sepayQrCodeUrl` cho Kiosk.

---

## 2. Luồng Xử Lý Webhook Thanh Toán (SePay Pipeline)

Khi khách dùng app ngân hàng quét mã QR và chuyển khoản thành công, SePay sẽ bắn một HTTP POST request (Webhook) về Backend.

### Bước 1: Xác thực & Chống trùng lặp (Idempotent)
- Xác thực `Signature` ở HTTP Header để đảm bảo request thực sự đến từ SePay.
- Trích xuất `ReferenceCode` (mã tham chiếu giao dịch của ngân hàng) từ payload.
- Kiểm tra trong bảng `PaymentTransactions`, nếu `ReferenceCode` đã tồn tại -> Đây là webhook gọi lặp -> Trả về HTTP 200 OK ngay lập tức và bỏ qua.

### Bước 2: Đối soát dữ liệu
- Dùng Regex để tìm `OrderCode` trong chuỗi `transactionContent`.
- Query lấy đơn hàng từ DB lên. Nếu không thấy -> Bỏ qua.
- Nếu `OrderStatus != Pending` -> Bỏ qua.
- **Kiểm tra số tiền (`amountIn` vs `Order.TotalAmount`):**
  - **Trường hợp LỆCH (Khách tự sửa số tiền chuyển sai):** 
    - Giữ `OrderStatus` = `Pending` (không đổi trạng thái).
    - Insert vào `PaymentTransactions` để lưu vết giao dịch lệch.
    - Cảnh báo ra màn hình Kiosk ("Chờ nhân viên hỗ trợ") và bắn Notification cho Staff Admin. KHÔNG nhả sách.
  - **Trường hợp ĐÚNG:** Sang Bước 3.

### POLICY-REV-01 — Snapshot-authoritative mismatch classification — APPROVED 2026-11-11

- Lần đọc `Order` đầu tiên của request là snapshot dùng để **phân loại** webhook. Nếu `webhook.amount != initial Order.TotalAmount`, request đó giữ nguyên nhánh mismatch/reconciliation; việc `TotalAmount` persisted đổi sau lần đọc đầu không tự biến request thành thanh toán hợp lệ.
- Trước khi ghi reconciliation ledger, Backend phải đọc lại Order trong transaction và giữ consistency bằng SQL lock thích hợp (implementation PR #86 dùng `UPDLOCK, HOLDLOCK`). Persisted `TotalAmount` phải `> 0`, `ReferenceCode` chưa tồn tại và Order không được phát sinh Paid transition. Nếu persisted amount `<= 0`, reject mà không ghi ledger hoặc mutation nghiệp vụ.
- Reconciliation thành công chỉ ghi đúng một `PaymentTransaction`, giữ nguyên `OrderStatus`, `StockQuantity`, `ReservedQuantity` và điểm. Kết quả nhận webhook/`accepted = true` ở nhánh này **không có nghĩa Order đã Paid**; Staff vẫn phải đối soát thủ công.
- Nếu webhook khớp initial snapshot và đi vào nhánh Paid, Backend phải kiểm tra `webhook.amount == current persisted Order.TotalAmount` và amount `> 0` trong cùng atomic SQL transition. Positive drift làm amount không còn khớp phải reject Paid, không ghi ledger mới cho nhánh bị từ chối và không để lại tracked transaction/tác dụng phụ.
- Trường hợp chuẩn đã duyệt: initial amount `1000`, webhook `1500`, persisted amount đổi thành `1500` sau initial read → ghi một reconciliation ledger, Order vẫn `Pending`, không đổi stock/reserved/points; replay cùng `ReferenceCode` không tạo ledger thứ hai.
- Dev simulation và POS Cash cũng phải bind Paid transition với current persisted amount. Valid Paid/Cancelled race và idempotency hiện hữu được giữ nguyên; policy này không thêm tự động sửa amount, refund, reversal hoặc thanh toán bổ sung.

> **💡 LƯU Ý QUAN TRỌNG VỀ VIỆC KHÓA CỨNG SỐ TIỀN QR (CHỐNG GIAN LẬN)**
> - Nếu hệ thống dùng **Mã VietQR Chuyển khoản cá nhân** (như gói miễn phí của SePay/Casso), mã QR mang cờ lệnh "Chuyển tiền". Nhiều App ngân hàng sẽ cho phép khách chạm vào và sửa số tiền. Do đó bắt buộc phải có luồng bắt lỗi **"Trường hợp LỆCH"** như trên.
> - **Khuyến nghị nâng cấp:** Để khóa cứng 100% ô nhập tiền khiến khách tuyệt đối không thể sửa, dự án nên sử dụng API của các **Cổng thanh toán Merchant QR** hoặc **Tài khoản ảo (Virtual Account)**:
>   1. **PayOS (phương án tham khảo, không phải gateway hiện tại):** Có thể dùng tài khoản ảo định danh để khóa số tiền, nhưng việc chuyển gateway cần quyết định riêng.
>   2. **VNPAY / MoMo / ZaloPay:** Mã QR chuẩn Merchant (Thanh toán hóa đơn). Mọi app khi quét trúng sẽ bị vô hiệu hóa ô nhập tiền, chỉ có thể bấm Xác nhận/Hủy. (Yêu cầu ĐKKD).
>   3. **SePay / Casso (Gói Doanh nghiệp - Virtual Account):** Cấp 1 số Tài khoản ảo riêng cho từng hóa đơn. Khách chuyển sai số tiền sẽ bị ngân hàng từ chối và hoàn tiền tự động ngay lập tức.

### Bước 3: Hoàn tất Đơn hàng (Thành công)
Mở Transaction:
1. Insert vào bảng `PaymentTransactions`.
2. Đổi `OrderStatus` = `Paid` (2), Cập nhật `CompletedAt`.
3. **Cập nhật Kho thực sự:** 
   - `StockQuantity = StockQuantity - quantity`
   - `ReservedQuantity = ReservedQuantity - quantity`
4. **Tích điểm (Nếu có Member):**
   - Trừ điểm khách đã dùng: Insert `PointTransactions` (Type: `Redeemed`).
   - Cộng thêm điểm thưởng mới: mọi 10.000đ TotalAmount = 1 điểm (làm tròn xuống).
   - Cập nhật `Members.Points` mới nhất.
5. Gửi tín hiệu (SignalR/WebSocket hoặc Kiosk Polling) báo Kiosk hiển thị màn hình thành công và ra lệnh máy in in hóa đơn.
6. Commit Transaction.

### Nhánh mô phỏng F3 trong Development

- `POST /api/payments/dev-simulate-success/{orderCode}` không mô phỏng một HTTP webhook và không nhận payload giao dịch từ client.
- Route chỉ tồn tại trong `Development`, bắt buộc `X-Api-Key`, và phải đi vào cùng hàm hoàn tất thanh toán/transaction safety của webhook thật.
- Reference mô phỏng phải duy nhất và được lưu để idempotent. Gọi lặp không được trừ kho, đổi điểm hoặc ghi nhận Paid lần hai.
- `Production` không map route này; việc ẩn nút F3 trên giao diện không phải biện pháp bảo vệ Backend.

### Xuất hóa đơn sau thanh toán

- Kiosk chỉ gọi `GET /api/orders/kiosk/{orderId}/receipt` sau khi polling nhận `Paid`.
- Backend dựng hóa đơn từ `Orders` và `OrderDetails`; không tin cart, giá, chiết khấu hoặc tổng tiền do client giữ cục bộ.
- `Pending` và `Cancelled` không được nhận payload hóa đơn. Hóa đơn không chứa giá vốn hoặc dữ liệu cá nhân thành viên.
- Schema hiện tại snapshot được giá bán, số lượng và thành tiền nhưng chưa snapshot tên sách. Cho tới khi checkout ghi `BookTitleAtTime` trong cùng transaction, tên trên bản in lại được đọc từ `Books` và có giới hạn lịch sử đã nêu trong API reference.

---

## 3. Luồng Dọn Dẹp Đơn Hàng Treo (Background Worker)

Khách ra Kiosk tạo đơn hàng (đã giữ chỗ kho) nhưng đứng ngó rồi bỏ đi, không thanh toán. Chúng ta cần Background Job (Dùng `IHostedService` hoặc `Hangfire` trong C#) để nhả kho.

### Logic chạy định kỳ:
- Chạy mỗi 1 phút / lần.
- Quét bảng `Orders` tìm các đơn:
  - `OrderStatus == Pending`
  - `CreatedAt` < Thời điểm hiện tại trừ đi **`OrderTimeoutMinutes`** phút (config trong `appsettings.json`, mặc định **4 phút**).
  - Áp dụng cho **cả Kiosk lẫn Quầy** (phòng nhân viên tạo đơn nháp quầy rồi bỏ quên).
- Mở Transaction lặp qua từng đơn:
  - Cập nhật `OrderStatus = Cancelled`.
  - Nhả tồn kho: `ReservedQuantity = ReservedQuantity - quantity`.
  - Commit.

---

## 4. Sổ lương tháng — PLANNED

1. Admin tạo bản ghi `SalaryPayment` ở trạng thái `Draft`, snapshot mức lương cơ bản hiện tại và nhập phụ cấp/khấu trừ không âm.
2. Backend tương lai validate tháng 1..12, unique `(EmployeeId, PayYear, PayMonth)` và tính/kiểm tra `NetSalary` theo contract được duyệt.
3. Khi chốt, chuyển một chiều `Draft → Paid`, ghi `PaidByUserId` và `PaidAt` UTC. Bản ghi Paid là immutable; sửa sai phải có quy trình điều chỉnh riêng, không update âm thầm.

Đây là **PLANNED**: chưa có service/API/CMS và không bao gồm thuế, chuyển khoản ngân hàng hay payroll đầy đủ.

---

## 5. CMS Soft Delete / Restore — APPROVED / NOT IMPLEMENTED

Luồng chuẩn theo [CMS-SOFT-DELETE-01](15-cms-soft-delete-contract.md):

1. CMS Admin tải management list có `isActive`, `page` và `pageSize=10`; Kiosk/POS/public vẫn chỉ nhận dữ liệu active.
2. Admin xác nhận vô hiệu hóa/khôi phục; FE gửi PATCH status và không tự đổi UI trước kết quả Backend.
3. Backend mở transaction phù hợp, đọc trạng thái hiện tại và kiểm tra guard:
   - Book disable: chặn khi có Order `Pending` liên quan hoặc `ReservedQuantity > 0`; không tự hủy Order. Book còn tồn kho vẫn có thể disable và tiếp tục được quản lý kho, nhưng không bán mới.
   - Category disable: chặn khi còn Book active tham chiếu.
   - Area disable: chặn khi còn bất kỳ Book nào tham chiếu; không tự `SET NULL`.
   - Supplier disable: luôn soft delete; Supplier inactive không được dùng cho phiếu nhập mới.
   - Book restore: Category phải active và Area (nếu có) phải active.
4. Cùng trạng thái thì trả kết quả idempotent; vi phạm nghiệp vụ trả `409` với message an toàn. Legacy DELETE và Create/PUT có field trạng thái/FK phải đi qua cùng guard.
5. Sau success, FE tải lại trang hiện tại từ API; nếu trang rỗng thì chuyển về trang hợp lệ gần nhất. Sau failure, FE giữ trạng thái cũ và hiển thị lý do từ Backend.

Backend phải xử lý race với checkout/reservation, tạo phiếu nhập, gán FK và restore; pre-check không thay thế transaction/constraint. Trạng thái hiện tại là **QA PENDING**, chưa có HTTP/SQL/browser evidence.

---

## 6. Promotion V8.0 — implementation pending final integration QA

- `OrderDiscount` có đúng ba mức tăng dần; Checkout áp dụng mức đủ điều kiện cao nhất.
- `VoucherDiscount` chỉ được áp dụng khi client gửi mã voucher rõ ràng. Mã được chuẩn hóa trim + uppercase; không tự chọn và không xuất hiện trong Advertising.
- Mỗi đơn chỉ dùng một Promotion. Promotion được tính trước điểm thành viên; số tiền phải trả không được bằng hoặc nhỏ hơn 0.
- Checkout giữ quota voucher bằng trạng thái `Reserved`; thanh toán chuyển sang `Redeemed`; hủy, timeout hoặc rollback chuyển sang `Released`. Quota tính cả `Reserved + Redeemed` để chống vượt hạn mức khi đồng thời.
- Receipt, PDF, Orders và analytics đọc snapshot đã lưu, không tính lại từ cấu hình Promotion hiện tại.

Contract chi tiết và trạng thái kiểm chứng nằm tại [Promotion V8.0 Contract](17-promotion-v8-contract.md). Migration/runtime SQL và browser/WPF E2E vẫn **RETEST REQUIRED**, không suy ra PASS từ source hoặc build.

# CMS analytics pipeline (CMS-REPORTING-01)

`Admin filter (month/quarter/year)` → `CMS /Reports/Data proxy` → `Admin-only /api/reports/{section}` → `ReportPeriodResolver UTC+7` → `EF Core GroupBy/projection trên SQL` → `typed period/summary/series/breakdowns/rankings/details` → `shared analytics.js` → `KPI/chart/Top 5/detail/CSV`.

Sales/promotion lấy Paid Order theo CompletedAt; import theo receipt CreatedAt; member/point/HR dùng nguồn thời gian được chốt tại [Docs 16](16-cms-reporting-contract.md). Pipeline reporting chỉ đọc dữ liệu, không mutate checkout, payment, salary hoặc promotion engine.
