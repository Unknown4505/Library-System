# Đặc tả Yêu cầu Chức năng (Functional Requirements) - Cấp độ 1, 2, 3

> **LEADER-HR-01 — IMPLEMENTED ON INTEGRATION BRANCH / NOT MERGED:** Một ca nhiều nhân viên, Admin chốt giờ, Full-time lương tháng, Part-time theo giờ ca chốt. POS chọn người trong ca theo policy legacy/strict do Backend công bố; Kiosk tự resolve người phụ trách máy; hai receipt dùng snapshot mã/tên Order. API và UI đã được hợp nhất từ PR #118/#119 và remediation ngày 2026-12-01; full E2E/production rollout còn pending. [Thiết kế Mini HR](13-mini-hr-shift-salary-pos-kiosk-design.md).

Tài liệu này đặc tả các yêu cầu phần mềm theo cấu trúc phân cấp, chi tiết đến các chức năng cụ thể cùng Đầu vào (Input) và Đầu ra (Output) dựa trên nghiệp vụ của hệ thống BookKiosk.

---

## 1. Hệ thống Kiosk (Khách hàng tự phục vụ)

### 1.1. Tra cứu và Gợi ý Sách
* **1.1.1. Hiển thị gợi ý sách**
  * **Input:** Request màn hình trang chủ (khi Kiosk ở trạng thái Idle).
  * **Output:** Danh sách sách Bán chạy nhất, Tìm kiếm nhiều nhất, Mới nhập kho (hiển thị ảnh bìa, tên sách, giá, số lượng tồn kho khả dụng).
* **1.1.2. Tìm kiếm sách**
  * **Input:** Từ khóa tìm kiếm (nhập tên sách, tên tác giả, hoặc thể loại).
  * **Output:** Danh sách sách khớp từ khóa, hiển thị trạng thái "Còn hàng" (Available > 0) hoặc "Hết hàng".
* **1.1.3. Xem vị trí kệ sách**
  * **Input:** Lựa chọn Xem vị trí của một cuốn sách cụ thể.
  * **Output:** Hiển thị tên khu vực/kệ sách (`AreaName`, ví dụ "Kệ B2 — Tầng 2") để khách đối chiếu bảng chỉ dẫn; không yêu cầu sơ đồ tọa độ.

### 1.2. Giỏ hàng và Checkout (Self-Checkout)
* **1.2.1. Thêm sản phẩm qua quét mã vạch**
  * **Input:** Tín hiệu quét từ Webcam (Mã vạch/ISBN) khi khách đưa sách vào.
  * **Output:** Thông vị sách được thêm vào giỏ hàng hiển thị trên màn hình. Nếu số lượng thêm vượt quá `AvailableStock`, cảnh báo "Sách đã hết hàng".
* **1.2.2. Nhập mã thủ công [DEV-ONLY]**
  * **Input:** Mã sách nhập bằng tay qua bàn phím ảo (chỉ khả dụng môi trường Development).
  * **Output:** Sách được thêm vào giỏ (tương tự 1.2.1).

### 1.3. Thanh toán và Thẻ Thành viên tại Kiosk
* **1.3.1. Xác thực thẻ thành viên**
  * **Input:** Số điện thoại nhập từ màn hình Kiosk.
  * **Output:** Thông tin thành viên (Tên hiển thị, số điểm tích lũy hiện có).
* **1.3.2. Áp dụng điểm tích lũy**
  * **Input:** Số điểm khách muốn sử dụng (tối đa 100 điểm = 100,000 VNĐ).
  * **Output:** Số tiền thanh toán được trừ đi tương ứng (`TotalAmount = SubTotal - Discount - Points`).
* **1.3.3. Tạo đơn hàng & Chờ thanh toán QR**
  * **Input:** Yêu cầu Thanh toán với danh sách sách, điểm TV sử dụng, ID của máy Kiosk.
  * **Output:** Tạo đơn hàng ở trạng thái `Pending`, cộng dồn vào `ReservedQuantity` (tạm giữ kho), tạo và hiển thị QR Code động SePay, bắt đầu đếm ngược timeout 3-4 phút.
* **1.3.4. ProductDiscount và chọn Promotion tốt nhất**
  * **Input:** Giỏ hàng cùng các Promotion active trong khoảng UTC, có detail đúng `PromotionType`.
  * **Output:** Backend tính benefit thực tế của từng Promotion, chọn tối đa một Promotion có benefit lớn nhất; đồng hạng chọn `PromotionId ASC`. ProductDiscount giảm mỗi đơn vị tối đa bằng `UnitPriceAtTime`.
* **1.3.5. Promotion kết hợp điểm và zero payable**
  * **Input:** Promotion đã chọn và số điểm hợp lệ do khách yêu cầu.
  * **Output:** Cho phép Promotion + points, không stacking nhiều Promotion. Nếu tổng cuối `<= 0`, trả 400 `BAD_REQUEST`, rollback toàn bộ và không tạo QR/Pending.
* **1.3.6. Snapshot tại Pending**
  * **Input:** Checkout đã chọn Promotion và tính tổng hợp lệ.
  * **Output:** Persist promotion name/type, points amount, book title, unit price và discount per unit trong cùng transaction; không tính lại khi Paid.
* **1.3.7. Hoàn tất thanh toán Kiosk**
  * **Input:** Tín hiệu từ Backend (SignalR/Polling) thông báo đơn hàng đã Paid.
  * **Output:** Giao diện hiển thị "Thanh toán thành công", hiển thị điểm vừa được cộng thêm, sinh file hóa đơn PDF để hiển thị; hoàn tất Receipt rồi dọn phiên và về `SearchPage`.

### 1.4. Idle Advertising và vòng đời điều hướng — IMPLEMENTED / TARGETED QA VERIFIED; FINAL UI/E2E BLOCKED

> Trạng thái triển khai: Backend #37 đã merge; FE #38 tại PR #54 HEAD `9431b33` đã PASS targeted implementation QA. WPF visual, real three-group rendering, Search inactivity 60 giây và Paid → Receipt/PDF → Search E2E chưa có đủ integration evidence nên không được coi là full E2E PASS.

* **1.4.1. Auto Ads khi Idle**
  * **Input:** App vừa khởi động hoặc Kiosk chuyển về `IdlePage`.
  * **Output:** Slideshow tự động; mặc định đề xuất 8 giây/slide và có thể cấu hình; không tạo timer/request trùng.
* **1.4.2. Current Promotions**
  * **Input:** Dữ liệu promotion từ Backend.
  * **Output:** Chỉ hiển thị promotion `IsActive` trong `StartDate..EndDate`; `promotionType=1` dùng order discount, `promotionType=2` dùng danh sách product discount; tiền là numeric và không suy diễn mức giảm.
* **1.4.3. New Arrivals**
  * **Input:** Backend lấy lần nhập gần nhất từ `ImportReceipt.CreatedAt`/`ImportReceiptDetail.BookId` trong rolling 30 ngày UTC.
  * **Output:** Tối đa 10 sách active và `AvailableStock > 0`, mỗi sách một lần; sort lần nhập gần nhất giảm dần rồi `BookId ASC`; hiển thị ảnh bìa, tên, giá, tồn và lần nhập; không dùng `Books.CreatedAt` hoặc mock/local inference.
* **1.4.4. Best Sellers**
  * **Input:** Backend tổng `OrderDetails.Quantity` từ order `Paid` có `CompletedAt` trong rolling 30 ngày UTC.
  * **Output:** Tối đa 10 sách active và `AvailableStock > 0`; sort tổng bán giảm dần rồi `BookId ASC`; không tính cart local, `Pending` hoặc `Cancelled`.
* **1.4.5. Touch to Start**
  * **Input:** Khách chạm màn hình quảng cáo.
  * **Output:** Dừng/dispose slideshow timer và điều hướng tới `SearchPage`.
* **1.4.6. Inactivity to Idle**
  * **Input:** Không có tương tác hợp lệ trong 60 giây tại `SearchPage`.
  * **Output:** Chuyển về Idle Advertising; không áp dụng tại `BookDetailPage` hoặc khi phiên member/checkout/payment/receipt đang hoạt động.
* **1.4.7. Paid Receipt to Search**
  * **Input:** Backend xác nhận `Paid`, Receipt đã tải/hiển thị/in an toàn và hết mốc 5 giây hiện hành.
  * **Output:** Xóa cart và state giao dịch đã hoàn tất, không gọi cancel, điều hướng `SearchPage`; sau đó inactivity timer mới bắt đầu phiên mới.
* **1.4.8. Error/Offline fallback**
  * **Input:** API advertising lỗi, timeout hoặc không có dữ liệu hợp lệ.
  * **Output:** Không crash; bỏ nhóm rỗng và hiển thị “Chạm để bắt đầu”/asset tĩnh đã duyệt; không giả promotion thực tế.
* **1.4.9. Contract response, cache và retry**
  * **Input:** `ApiResponseDto<KioskAdvertisingDto>` từ `GET /api/kiosk/advertising`.
  * **Output:** FE xử lý shape cố định, enum 1/2, nullable image, empty arrays, `success/code/message/data`; HTTP 200 `PARTIAL_SUCCESS` với allow-list `unavailableSections`; HTTP 503 `SERVICE_UNAVAILABLE` khi toàn bộ nguồn lỗi; cache tối đa 5 phút nhưng không vượt `endDate`; không request mỗi slide; tối đa một retry mỗi lượt Idle sau ít nhất 30 giây và fallback/cooldown an toàn.
* **1.4.10. An toàn ProductDiscount**
  * **Input:** Contract có thể chứa `promotionType=2` và danh sách `productDiscounts` theo từng sách.
  * **Output:** Không quảng cáo hoặc tự tính ProductDiscount như ưu đãi Kiosk cho đến khi Checkout thực tế hỗ trợ và được xác minh; mở rộng Checkout là scope riêng, không thuộc Advertising #37/#38.

---

## 2. Hệ thống Quản trị (Web Admin / CMS)

### 2.1. Quản lý Danh mục và Tồn kho
* **2.1.1. Cập nhật thông tin Danh mục sách**
  * **Input:** Form thông tin (Tên sách, Tác giả, ISBN, Giá, Thể loại, Ảnh).
  * **Output:** Dữ liệu sách được cập nhật trong CSDL.
* **2.1.2. Lập Phiếu nhập kho**
  * **Input:** Phiếu nhập gồm (Nhà cung cấp, danh sách sách nhập, số lượng mỗi loại, giá nhập).
  * **Output:** Phiếu nhập được lưu lại, tự động tăng số lượng `StockQuantity` thực tế.
* **2.1.3. Quản lý Nhà cung cấp**
  * **Input:** Tên nhà cung cấp, người đại diện/liên hệ tùy chọn (`ContactName`, tối đa 100 ký tự), số điện thoại, email, địa chỉ và trạng thái.
  * **Output:** Dữ liệu nhà cung cấp được persist; `ContactName` null/trắng hợp lệ và vẫn nhất quán sau refresh/mở lại form Edit.
* **2.1.4. Quản lý Khu vực/Kệ sách**
  * **Input:** Tên khu vực/kệ sách, tối đa 255 ký tự.
  * **Output:** CRUD theo tên và giữ quan hệ Books → Areas. CMS không nhập/hiển thị `MapCoordinates`; cột legacy trong database chưa bị drop.
* **2.1.5. Vô hiệu hóa và khôi phục dữ liệu danh mục — CMS-SOFT-DELETE-01**
  * **Trạng thái:** **APPROVED FOR IMPLEMENTATION / NOT IMPLEMENTED / QA PENDING**. Theo dõi tại Backend [#123](https://github.com/Unknown4505/Library-System/issues/123) và Frontend [#124](https://github.com/Unknown4505/Library-System/issues/124).
  * **Input:** Admin chọn Books, Categories, Areas hoặc Suppliers; lọc `Tất cả / Hoạt động / Ngừng hoạt động`; xác nhận vô hiệu hóa/khôi phục. Danh sách cố định 10 items/trang theo [#121](https://github.com/Unknown4505/Library-System/issues/121)/[#122](https://github.com/Unknown4505/Library-System/issues/122).
  * **Output:** Chỉ cập nhật `IsActive`, không xóa record/PK/FK/lịch sử và không tái sử dụng unique key. Kiosk/POS/public và dropdown nghiệp vụ chỉ thấy active; màn quản trị có quyền xem inactive.
  * **Business guard:** Category còn Book active, Area còn bất kỳ Book, Book còn Pending Order/`ReservedQuantity > 0`, Book restore với Category/Area inactive đều bị từ chối `409`; Supplier inactive không được dùng cho phiếu nhập mới. Không tự hủy Order hoặc tự xóa `AreaId`.
  * **Compatibility:** DELETE legacy của bốn resource phải cùng deactivate service; Create/PUT/status không được bypass guard. FE reload từ API sau mutation và không giả lập success khi lỗi.
  * **Canonical contract:** [docs/15-cms-soft-delete-contract.md](15-cms-soft-delete-contract.md).

### 2.2. Bán hàng tại quầy (POS)
* **2.2.1. Tạo đơn hàng POS**
  * **Input:** Danh sách sách (quét bằng USB scanner), thông tin thành viên, thao tác click áp dụng chiết khấu/khuyến mãi (thủ công từ nhân viên).
  * **Output:** Đơn hàng POS trạng thái `Pending`, cộng `ReservedQuantity` (tạm giữ kho).
* **2.2.2. Xác nhận thanh toán tiền mặt / mã QR**
  * **Input:** Lệnh click "Đã nhận đủ tiền" từ nhân viên sau khi nhận tiền từ khách.
  * **Output:** Chuyển trạng thái đơn thành `Paid`, trừ kho vật lý `StockQuantity`, tích điểm cho khách (nếu có), xuất dữ liệu hóa đơn.
* **2.2.3. Hủy đơn hàng POS**
  * **Input:** Lệnh "Hủy đơn" từ nhân viên POS.
  * **Output:** Đổi trạng thái `Cancelled`, nhả kho `ReservedQuantity` trở lại.

### 2.3. Quản lý Thẻ Thành viên
* **2.3.1. Đăng ký thành viên mới**
  * **Input:** Số điện thoại, Họ tên khách hàng.
  * **Output:** Tài khoản thành viên mới được khởi tạo (Điểm ban đầu = 0).

### 2.4. Quản lý Khuyến mãi (Promotion)
* **2.4.1. Thiết lập quy tắc Khuyến mãi**
  * **Input:** Tham số KM (Điều kiện tổng đơn tối thiểu, Số tiền giảm, Ngày bắt đầu - kết thúc, trạng thái).
  * **Output:** Luật khuyến mãi được lưu để Backend tự động tính toán (ở tính năng 3.3.1).
* **2.4.2. ProductDiscount nhiều sách**
  * **Input:** Promotion type 2 cùng danh sách không rỗng các `bookId` duy nhất và `discountAmount > 0`.
  * **Output:** Persist toàn bộ detail; mỗi sách có mức giảm riêng, không dùng phần trăm.
* **2.4.3. PUT replace-all**
  * **Input:** Toàn bộ state đích của Promotion và detail.
  * **Output:** Validate trước, thay thế detail trong một transaction; lỗi rollback, không để bản ghi cũ dư lại và không tính lại đơn đã chốt.
* **2.4.4. OrderDiscount ba mức — Promotion V8**
  * **Input:** Chính xác ba mức 1/2/3; ngưỡng và tiền giảm nguyên VND dương, tăng dần; tiền giảm nhỏ hơn ngưỡng.
  * **Output:** Backend áp mức cao nhất mà `SubTotal` đạt được và lưu snapshot mức/ngưỡng trên Order. Dữ liệu legacy một mức không tự sinh hai mức còn thiếu.
* **2.4.5. VoucherDiscount và quota**
  * **Input:** Mã voucher hợp lệ, điều kiện đơn, giới hạn tổng/theo thành viên và trạng thái hiệu lực.
  * **Output:** Checkout giữ lượt trong transaction; Paid đổi thành Redeemed, cancel/timeout đổi thành Released. Voucher không tự áp dụng, không stacking và không xuất hiện trong Advertising. Chi tiết tại [Promotion V8](17-promotion-v8-contract.md).

### 2.5. Báo cáo & Thống kê

**FR-REPORT-ANALYTICS-01:** Admin chọn tháng/quý/năm, năm, kiểu nhóm và dimension hợp lệ để xem Dashboard/Reports cho bán hàng, sản phẩm, kho, thành viên, khuyến mãi và nhân sự. KPI/chart/Top 5/detail/CSV phải dùng cùng period/filter, UTC+7 `[fromUtc,toUtcExclusive)`, Paid-only theo CompletedAt và không giả lập số khi API invalid. Product analytics phải tra cứu được mọi BookId kể cả inactive. Chi tiết và giới hạn dữ liệu xem [Docs 16](16-cms-reporting-contract.md).
* **2.5.1. Xem Dashboard Doanh thu**
  * **Input:** Khoảng thời gian (Ngày/Tuần/Tháng).
  * **Output:** Biểu đồ/bảng số liệu doanh thu tổng, có phân nhóm Kiosk vs Bán tại quầy.
* **2.5.2. Cảnh báo tồn kho thấp trên Dashboard Admin — APPROVED 21/10/2026**
  * **Nguồn dữ liệu:** Toàn bộ đầu sách do Backend trả về từ `GET /api/inventory/stock?lowOnly=true` theo contract tại [API Reference](04-api-reference.md).
  * **LOW-STOCK-KPI-01:** KPI là tổng số đầu sách đang thuộc nhóm tồn kho thấp tại thời điểm tải dữ liệu; KPI không bị giới hạn bởi số mục preview và không tính một đầu sách nhiều lần.
  * **LOW-STOCK-LIST-01:** Preview dùng cùng tập dữ liệu với KPI, sắp xếp `AvailableStock` tăng dần và chỉ hiển thị tối đa 10 đầu sách. Khi Backend trả 18 cảnh báo, KPI là 18 còn preview là 10.
  * Liên kết xem tất cả phải dẫn đến danh sách tồn kho với bộ lọc tương ứng, theo route hiện có `/Inventory/Stock?lowOnly=true`.
  * **LOW-STOCK-ERROR-01:** Khi không tải được dữ liệu Backend, Dashboard phải hiển thị trạng thái không khả dụng; không được diễn giải lỗi thành KPI 0 hoặc tự tạo số lượng giả.
  * Staff Workspace chỉ dùng preview tối đa 10 mục và không công bố KPI tổng, nên không mở rộng ý nghĩa KPI Admin sang widget này.
  * **Trạng thái triển khai:** PR #40 đã merge KPI tổng, preview, sorting và trạng thái API unavailable. PR #100 exact HEAD `22915901264a0fdb0c4b1dfe588621ef530bd3ce` đã merge qua `322a9f5eeec2532211b928389b6519d8197acb1b`; targeted QA xác nhận nút **“Xem sách tồn thấp”** truyền `lowOnly=true`, trang Inventory giữ checkbox/filter tương ứng và truy cập mặc định không bị ép lọc. Ca 5 items `CMS-LOWSTOCK-05` vẫn **RETEST REQUIRED**; targeted QA này không phải full E2E.
* **2.5.3. REVENUE-MONTHLY-01 — Strict Monthly Revenue Validation (APPROVED 06/11/2026)**
  * Backend aggregation là nguồn tài chính có thẩm quyền: mỗi tháng chỉ xuất hiện tối đa một lần, `month` thuộc `1..12`, sắp xếp tăng dần và chỉ tính order `Paid` hợp lệ.
  * CMS phải validate range/uniqueness, zero-fill tháng thiếu thành 12 tháng có thứ tự, rồi dùng cùng dataset đã xác minh cho chart, bảng, annual totals và KPI trên Dashboard/Reports.
  * Duplicate month hoặc month ngoài range làm toàn bộ response không hợp lệ; CMS không được âm thầm `GroupBy + Sum` hoặc hiển thị totals một phần/chưa tin cậy.
  * Khi dữ liệu Revenue ban đầu invalid/null/malformed, trang phải hiển thị unavailable/invalid thay vì doanh thu 0 hoặc biểu đồ/bảng gây hiểu nhầm; widget độc lập khác vẫn có thể hoạt động.
  * Khi đổi năm qua AJAX thất bại vì authorization, API/network/JSON, malformed hoặc vi phạm monthly contract, CMS phải giữ nguyên toàn bộ dữ liệu của năm thành công gần nhất, rollback dropdown, hiển thị lỗi và chặn response cũ ghi đè response mới.
  * Empty monthly list thành công khác API failure và được zero-fill; financial invariants không âm tuân theo `REVENUE-NEGATIVE-01` đã được duyệt bên dưới.
  * **Trạng thái:** Contract đã APPROVED. Lịch sử tại PR #64 HEAD `b161554`: targeted QA FAIL do Dashboard unavailable KPI P2. Sau fix, FE strict monthly normalization, initial unavailable interaction, recovery và AJAX rollback/stale đã **INDEPENDENT TARGETED QA PASS** tại exact HEAD `ea010e34`; real CMS↔Backend↔SQL E2E và Leader final acceptance vẫn PENDING.
* **2.5.4. REVENUE-NEGATIVE-01 — Nonnegative Revenue Contract (APPROVED 06/11/2026)**
  * Chỉ order `Paid` hợp lệ với `Order.TotalAmount > 0` được đóng góp vào Revenue; monthly Revenue và TotalOrders không được âm. Tháng hợp lệ không có order `Paid` được có Revenue 0 và TotalOrders 0.
  * Monthly Revenue hoặc TotalOrders âm là response `InvalidContract`. CMS phải reject nguyên tử, không clamp về 0 và không hiển thị số âm như một financial total hợp lệ.
  * Initial Dashboard/Reports nhận dữ liệu âm phải hiển thị unavailable/invalid thay vì chart, table, revenue/order KPI mang dáng vẻ authoritative hoặc giá trị 0 gây hiểu nhầm. AJAX invalid phải rollback dropdown và giữ toàn bộ last-good-year state.
  * Refund, reversal và negative adjustment không thuộc contract đang triển khai; mọi mô hình net revenue/refund tương lai cần quyết định Leader riêng.
  * **Trạng thái triển khai:** Contract đã APPROVED. Hardening Backend theo [Issue #71](https://github.com/Unknown4505/Library-System/issues/71) đã **IMPLEMENTED / INDEPENDENT QA PASS** tại PR #86 exact HEAD `c341077b922cdba67ebc0ed0eae7ef924dbc90a2`: positive Paid guard, atomic amount equality, reconciliation lock/replay và invalid-source Revenue detection đều PASS. PR vẫn **OPEN / NOT MERGED** nên không được mô tả đã có trên Production. FE PR #64 strict negative rejection và Dashboard unavailable KPI đã **INDEPENDENT TARGETED QA PASS** tại `ea010e34`; mốc **QA FAIL P2** tại `b161554` là lịch sử trước fix. Leader cross-layer E2E vẫn **PENDING**.

---

## 3. Hệ thống Backend API (Xử lý nghiệp vụ ngầm)

### 3.1. Tích hợp Thanh toán SePay
* **3.1.1. Nhận & Xác thực Webhook**
  * **Input:** Request HTTP POST gửi từ SePay (gồm Signature, Mã tham chiếu - ReferenceCode, Số tiền, Nội dung ck).
  * **Output:** 
    * Nếu sai Signature: Trả HTTP 401.
    * Nếu trùng `ReferenceCode` (Idempotent): Bỏ qua, trả HTTP 200.
    * Nếu khớp đơn hàng: Trừ kho `StockQuantity` và `ReservedQuantity`, đổi trạng thái đơn thành `Paid`, cộng điểm tích lũy cho member.
    * Nếu số tiền nhận không khớp đơn (khách sửa sai số tiền): Đánh dấu bất thường, không trừ kho, báo lỗi để nhân viên xử lý thủ công.

### 3.2. Background Worker
* **3.2.1. Nhả kho tự động (Timeout Cleanup)**
  * **Input:** Định kỳ mỗi 1 phút (Cron job), truy vấn các đơn hàng trạng thái `Pending` tạo trước thời điểm timeout (vd quá 4 phút).
  * **Output:** Đổi trạng thái các đơn vi phạm thành `Cancelled`, trừ đi `ReservedQuantity` để số lượng khả dụng `AvailableStock` tăng trở lại.

### 3.3. Promotion Engine
* **3.3.1. Tự động áp dụng Khuyến mãi (Kiosk)**
  * **Input:** Tổng giá trị giỏ hàng (`SubTotal`) khi khách bấm Thanh toán trên Kiosk.
  * **Output:** Tính benefit OrderDiscount/ProductDiscount hợp lệ, tự động chọn một CTKM có benefit cao nhất; đồng hạng `PromotionId ASC`.
* **3.3.2. POS chọn Promotion thủ công**
  * **Input:** `promotionId` do nhân viên chọn.
  * **Output:** Chỉ áp Promotion đó nếu hợp lệ; nếu không hợp lệ trả lỗi có message, không tự thay thế.
* **3.3.3. Receipt snapshot và legacy**
  * **Input:** Order Paid.
  * **Output:** Trả persisted totals/snapshot. Đơn legacy fallback title và points theo rule lịch sử; promotion name/type có thể nullable, không suy đoán ProductDiscount.
* **3.3.4. Voucher nhập rõ ràng**
  * **Input:** `voucherCode` từ Kiosk/POS; POS không được đồng thời gửi `promotionId`.
  * **Output:** Backend chuẩn hóa mã, xác minh quota/member/threshold dưới transaction và trả snapshot voucher; mã sai không fallback sang Promotion khác.

---

## 4. Yêu cầu target bổ sung và phạm vi

### 4.1 Nhân viên, tài khoản và vai trò — IMPLEMENTED ON INTEGRATION BRANCH

- Lưu hồ sơ `Employees` độc lập với `Members`; một Employee có tối đa một tài khoản User và User có tối đa một Employee.
- Giữ `Admin=1`, `Staff=2`, thêm `Manager=3`; vô hiệu hóa thay vì xóa lịch sử.
- Auth/User API và CMS Users đã được triển khai. Employee/Shift/Salary API và CMS HR đã có trên nhánh tích hợp, nhưng chưa merge và chưa có full E2E acceptance.

### 4.2 Sổ lương cơ bản — IMPLEMENTED ON INTEGRATION BRANCH / E2E PENDING

- Mỗi nhân viên tối đa một `SalaryPayment` cho mỗi tháng/năm, trạng thái `Draft` hoặc `Paid`.
- Lưu snapshot lương cơ bản, phụ cấp, khấu trừ, lương thực nhận, người/thời điểm chốt; tiền không âm.
- Không bao gồm thuế, bảo hiểm, payroll phức tạp hoặc chuyển tiền ngân hàng.

### 4.3 Hóa đơn Kiosk — IMPLEMENTED / MERGED / TARGETED QA VERIFIED #28/#29

- Chỉ đơn `Paid` có `CompletedAt` hợp lệ được lấy hóa đơn; dữ liệu từ `Orders`/`OrderDetails`, không có bảng `Invoices`.
- Kiosk hiển thị/in/PDF từ `ReceiptDto`; không dùng giá/tổng local cart; không lộ giá vốn hoặc PII.
- Backend #28 đã merge qua PR #35; Frontend Receipt #29 đã merge qua PR #40. Targeted API/ViewModel/PDF tests PASS; WPF visual/UI E2E vẫn **NOT RUN**.

### 4.4 Ngoài phạm vi

Không có `BookTypes` (`Categories` là loại sách), đặt hàng online/pre-order, bảng giữ chỗ khách hàng hoặc quản trị sự cố thiết bị như quy trình kinh doanh chính. `Kiosks` và `KioskIncidents` vẫn thuộc schema kỹ thuật.
