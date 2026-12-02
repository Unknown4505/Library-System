# CMS-REPORTING-01 — Dashboard & Analytics contract

## 1. Trạng thái và phạm vi

Contract này mở rộng reporting legacy thành analytics dùng chung cho Dashboard và Reports. Hai endpoint `GET /api/reports/revenue` và `GET /api/reports/top-books` vẫn được bảo toàn tương thích; Kiosk Advertising Best Sellers rolling 30 ngày không bị thay đổi.

Trạng thái tại worktree triển khai: **BE/FE IMPLEMENTED — TARGETED BE/SQL QA PASS — BROWSER VISUAL QA SKIPPED BY LEADER — FULL E2E PENDING**.

Toàn bộ API reports là Admin-only. Không có migration/schema mới vì dữ liệu hiện hữu đáp ứng contract.

## 2. Period contract

Query chung:

| Trường | Hợp lệ |
|---|---|
| `period` | `month`, `quarter`, `year` |
| `year` | `2000..2100` |
| `month` | `1..12`, bắt buộc và chỉ dùng với `month` |
| `quarter` | `1..4`, bắt buộc và chỉ dùng với `quarter` |
| `groupBy` | `month` hoặc `quarter`, chỉ dùng với `year` |
| `page` / `pageSize` | `page >= 1`, `pageSize = 10` |

Múi giờ nghiệp vụ là `Asia/Ho_Chi_Minh` (UTC+7). Backend đổi ranh giới local thành khoảng UTC nửa mở `[fromUtc, toUtcExclusive)`. Tháng được zero-fill đủ số ngày thực tế; quý có 3 tháng; năm có 12 tháng hoặc 4 quý. Tổ hợp invalid trả HTTP 400, không âm thầm sửa bộ lọc.

Kỳ đang diễn ra so tăng trưởng với cùng phần thời gian đã trôi qua của kỳ liền trước. Kỳ trước bằng 0 trả `null`/N/A, không trả phần trăm vô hạn.

## 3. API

| Endpoint | Phạm vi |
|---|---|
| `GET /api/reports/overview` | KPI Dashboard, trend, Top 5 sách, kênh bán và tồn hiện tại |
| `GET /api/reports/sales` | doanh thu, gross, giảm giá, điểm, đơn/sách, kênh và payment |
| `GET /api/reports/products` | toàn bộ/tra cứu sách, kể cả inactive; bán, nhập, discount, order, POS/Kiosk |
| `GET /api/reports/products/{bookId}` | cùng contract products nhưng cố định một BookId |
| `GET /api/reports/inventory` | nhập kho theo kỳ và snapshot tồn hiện tại |
| `GET /api/reports/members` | thành viên mới/có giao dịch, revenue/order, points và Top 5 không PII |
| `GET /api/reports/promotions` | usage, discount, revenue, rate và snapshot chương trình |
| `GET /api/reports/hr` | nhân viên mới, ca/giờ, lương theo kỳ công, thực chi, revenue/order nhân viên |

Response thống nhất nằm trong `ApiResponseDto<AnalyticsReportDto>`:

- `period`: ranh giới UTC, timezone, group, generated time và trạng thái kỳ đang diễn ra.
- `summary`: KPI typed theo stable metric key.
- `series`: bucket thời gian đã zero-fill.
- `breakdowns`: channel/payment/category/current inventory hoặc chiều phân tích tương ứng.
- `rankings`: Top 5 toàn kỳ, sort metric DESC rồi ID ASC.
- `details`: bảng đối chiếu 10 items/trang; tổng hợp không phụ thuộc trang.

Filter bổ sung tùy nhóm: `bookId`, `categoryId`, `supplierId`, `saleChannel` (`1=Kiosk`, `2=Counter`), `paymentMethod` (`1=Cash`, `2=QR`), `employeeId`, `keyword`, `metric`.

## 4. Nguồn số liệu và metric

- Sales/promotion chỉ tính `OrderStatus=Paid` theo `CompletedAt`.
- `revenue.net = SUM(Order.TotalAmount)`; `sales.gross = SUM(Order.SubTotal)`.
- Giá trị điểm dùng `PointsUsedAmountAtTime`; legacy thiếu snapshot được tính 0/unknown, không suy diễn theo tỷ lệ hiện tại.
- Product gross dùng `OrderDetail.LineTotal`; direct discount dùng `DiscountPerUnitAtTime × Quantity`. Product gross không được gọi là thực thu vì chưa phân bổ giảm cấp hóa đơn/điểm.
- Import dùng `ImportReceipt.CreatedAt`; giá trị chi tiết dùng `Quantity × CostPrice`.
- Category breakdown dùng category hiện tại nên không phải historical category snapshot.
- Inventory metrics là snapshot hiện tại, không giả lập tồn lịch sử. Cảnh báo low-stock chỉ tính sách active; bảng quản lý tồn vẫn gồm inactive.
- Member mới theo `CreatedAt`; point theo `PointTransaction.CreatedAt` và loại/dấu nghiệp vụ hiện hữu.
- HR: hire theo `HireDate`; ca/giờ chỉ lấy assignment hợp lệ của ca `Finalized`; thực chi chỉ `Paid` theo `PaidAt`; kỳ công theo `PayMonth/PayYear`. Order thiếu employee snapshot nằm trong `Chưa xác định`.

Metric registry FE dùng stable keys (không dùng label làm contract), gồm các nhóm `revenue.*`, `sales.*`, `orders.*`, `books.*`, `product.*`, `inventory.*`, `members.*`, `points.*`, `promotions.*`, `hr.*`.

## 5. Frontend contract

- Dashboard tối đa 4 KPI, chart chính 8/12, Top 5 4/12, breakdown kênh/tồn; báo cáo chuyên sâu nằm ở Reports.
- Reports có 6 tab: Tổng quan, Sản phẩm, Kho hàng, Thành viên, Khuyến mãi, Nhân sự.
- Module `wwwroot/js/analytics.js` dùng chung, config-driven; Chart.js được load local.
- Filter được giữ trên URL; request cũ bị hủy/loại bằng sequence guard. Lỗi giữ last-good dataset theo đúng filter hoặc hiển thị unavailable nếu chưa từng thành công.
- Product selector tìm theo title/barcode, phân trang 10, gồm inactive. Trang Quản lý sách có link mở trực tiếp `tab=products&bookId=...`.
- CSV tải toàn bộ các trang detail của filter hiện tại, không chỉ trang đang nhìn.

## 6. QA evidence và giới hạn

Targeted QA harness tạm chạy trên disposable SQL `BookKiosk_QA_*`, không dùng `BookKiosk_Dev`: **9/9 PASS**. Phạm vi đã chạy gồm strict resolver, invalid combinations/dimensions, leap year, UTC+7 boundary, Paid-only, POS/Kiosk, additive year total, product detail, empty period, execution của đủ 7 report sections và Admin-only metadata. Harness tạm không được giữ trong repository theo quy ước test ngoài project.

Release build API và CMS PASS; static JavaScript syntax PASS. Browser visual/screenshot QA được Leader yêu cầu bỏ qua, vì vậy Dashboard, 6 tabs, responsive và CSV vẫn cần manual/full E2E trước nghiệm thu cuối.

Known limitations: legacy point snapshot có thể thiếu; category/supplier/book names không phải mọi trường đều có historical snapshot; inventory là current snapshot; employee legacy có thể vào nhóm chưa xác định. Không được suy diễn lợi nhuận từ cost hiện tại.

## 7. Promotion V8.0 reporting extension — RETEST REQUIRED

- Breakdown theo type bổ sung `VoucherDiscount=3` và không gộp voucher vào OrderDiscount/ProductDiscount.
- OrderDiscount có breakdown theo tier snapshot; dữ liệu legacy thiếu tier phải nằm trong nhóm legacy/unknown, không tự suy đoán tier 2/3 từ cấu hình hiện tại.
- Voucher lifecycle báo cáo riêng `Reserved`, `Redeemed`, `Released` theo timestamp trạng thái tương ứng. Doanh thu/discount promotion vẫn chỉ lấy Order `Paid` theo `CompletedAt`.
- Detail dùng `PromotionTierLevelAtTime`, `PromotionMinOrderValueAtTime`, `VoucherCodeAtTime` của Order; không join cấu hình hiện tại để viết lại lịch sử.

Source extension đã có trong working tree; SQL/runtime analytics và browser presentation chưa được chạy nên trạng thái là **RETEST REQUIRED**, không phải full reporting PASS.
