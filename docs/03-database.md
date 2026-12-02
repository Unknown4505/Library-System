# Database Schema & Data Dictionary — BookKiosk

> **Mini HR integration status (2026-12-01):** nhánh hợp nhất `feat/leader-mini-hr-final` ghép sạch source Backend PR #118 và Frontend PR #119, sau đó remediation các contract POS/ca/lương. Schema additive hiện hữu được giữ nguyên, không tạo migration mới. SQL acceptance chạy trên database disposable **11/11 PASS** và cleanup do fixture quản lý; full E2E/merge vẫn **PENDING**. [Thiết kế](13-mini-hr-shift-salary-pos-kiosk-design.md) · [Handoff](14-mini-hr-frontend-handoff.md).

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

> **Đọc trước khi tạo Entity và Migration.** 
> Đảm bảo kiểu dữ liệu và tên cột đúng chính xác như thiết kế để không bị conflict Migration giữa các thành viên.

## 1. Nguyên tắc thiết kế Data Type

- `Id` (Khóa chính): Luôn dùng `int` IDENTITY(1,1).
- Tiền tệ (Giá bán, Giá vốn, Tổng tiền): Luôn dùng `decimal(18,0)` (Do VNĐ không có số lẻ thập phân). **Tất cả giảm giá đều là số tiền VNĐ cố định — không dùng %.**
- Chuỗi ký tự chuẩn: 
  - Mã (Barcode, OrderCode): `varchar(50)`
  - Tên/Tiêu đề ngắn: `nvarchar(255)`
  - Ghi chú/Mô tả: `nvarchar(max)`
  - SĐT: `varchar(20)`
- Audit Fields (áp dụng cho 100% các bảng):
  - `CreatedAt` (`datetime2`)
  - `UpdatedAt` (`datetime2`, có thể nullable tùy bảng)
- Mọi enum trong code C# sẽ map xuống database là `int`.

---

## 2. Lược đồ các Bảng (Tables)

### 2.1 Quản lý Sách & Danh mục

**Bảng `Categories`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `CategoryId` | `int` | `int` | PK |
| `Name` | `string` | `nvarchar(255)` | Bắt buộc |
| `Description` | `string?` | `nvarchar(max)` | Nullable |
| `IsActive` | `bool` | `bit` | **FOUNDATION IMPLEMENTED:** `NOT NULL DEFAULT true`; migration `AddCatalogSoftDeleteStatus` |

**Bảng `Areas`** (Khu vực / Tủ / Kệ sách)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `AreaId` | `int` | `int` | PK |
| `Name` | `string` | `nvarchar(255)` | Bắt buộc (VD: "Kệ A1", "Tầng 2") |
| `MapCoordinates` | `string?` | `varchar(500)` | Cột legacy được giữ để tương thích; CMS không còn đọc/ghi và chưa phê duyệt drop |
| `IsActive` | `bool` | `bit` | **FOUNDATION IMPLEMENTED:** `NOT NULL DEFAULT true`; migration `AddCatalogSoftDeleteStatus` |

> **LEADER-AREA-01 — IMPLEMENTED:** nghiệp vụ quản trị khu vực/kệ chỉ dùng `AreaId` và `Name`. Dữ liệu `MapCoordinates` cũ được bảo toàn khi CMS sửa tên; không còn yêu cầu sơ đồ chỉ đường mới.

> **CMS-SOFT-DELETE-01 — FOUNDATION IMPLEMENTED / BE & FE PENDING:** migration additive `20261201111207_AddCatalogSoftDeleteStatus` đã thêm `Categories.IsActive` và `Areas.IsActive`, backfill bản ghi hiện hữu thành `true`, không xóa dữ liệu hoặc đổi PK/FK. Rollback/re-apply trên database QA disposable và apply có backup trên local `BookKiosk_Dev` đã PASS ngày 2026-12-01. Repository/service/API và CMS workflow vẫn chưa được triển khai/QA theo contract đầy đủ tại [15-cms-soft-delete-contract.md](15-cms-soft-delete-contract.md).

**Bảng `Books`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `BookId` | `int` | `int` | PK |
| `Barcode` | `string` | `varchar(50)` | UNIQUE Index. Bắt buộc |
| `Title` | `string` | `nvarchar(255)` | Bắt buộc |
| `Author` | `string` | `nvarchar(255)` | Bắt buộc |
| `Publisher`| `string?` | `nvarchar(255)` | Nullable |
| `ImageUrl` | `string?` | `nvarchar(500)` | Link ảnh bìa |
| `CostPrice` | `decimal` | `decimal(18,0)` | Giá vốn nhập kho |
| `SellingPrice`| `decimal` | `decimal(18,0)` | Giá bán Kiosk/POS |
| `StockQuantity`| `int` | `int` | Tồn kho vật lý thực tế. `Check >= 0` |
| `ReservedQuantity`| `int`| `int` | Tồn kho đang bị giữ chỗ chờ TT. `Check >= 0` |
| `CategoryId` | `int` | `int` | FK -> Categories |
| `AreaId` | `int?` | `int` | FK -> Areas (Nullable) |
| `IsActive` | `bool` | `bit` | Mặc định `true` |

*(Công thức Tồn kho khả dụng để bán = `StockQuantity - ReservedQuantity`)*

---

### 2.2 Quản lý Nhà cung cấp & Nhập kho

**Bảng `Suppliers`** (Nhà cung cấp)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `SupplierId` | `int` | `int` | PK |
| `Name` | `string` | `nvarchar(255)` | Bắt buộc |
| `ContactName` | `string?` | `nvarchar(100)` | Nullable; tên người đại diện/liên hệ, tối đa 100 ký tự |
| `PhoneNumber` | `string?` | `varchar(20)` | Nullable |
| `Email` | `string?` | `varchar(255)` | Nullable |
| `Address` | `string?` | `nvarchar(500)` | Nullable |
| `IsActive` | `bool` | `bit` | Mặc định `true` |

> **SUPPLIER-CONTACT-01 — IMPLEMENTED:** migration additive `AddSupplierContactName` thêm cột nullable, không thay đổi hoặc xóa dữ liệu Supplier hiện hữu.

> **CMS-SOFT-DELETE-01 — APPROVED / NOT IMPLEMENTED:** Supplier luôn được deactivate bằng `IsActive=false`, kể cả chưa có phiếu nhập. Không còn application path hard-delete; Supplier inactive vẫn giữ lịch sử nhưng không được chọn cho phiếu nhập mới.

**Bảng `ImportReceipts`** (Phiếu nhập hàng — ghi nhận từng lần nhập hàng từ nhà cung cấp)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `ImportReceiptId` | `int` | `int` | PK |
| `SupplierId` | `int` | `int` | FK -> Suppliers. Bắt buộc |
| `UserId` | `int` | `int` | FK -> Users (Nhân viên lập phiếu). Bắt buộc |
| `TotalAmount` | `decimal` | `decimal(18,0)` | Tổng tiền nhập = Σ(CostPrice × Quantity) |
| `Note` | `string?` | `nvarchar(max)` | Nullable |

**Bảng `ImportReceiptDetails`** (Chi tiết từng dòng sách trong phiếu nhập)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `ImportReceiptId` | `int` | `int` | PK (Composite) + FK -> ImportReceipts |
| `BookId` | `int` | `int` | PK (Composite) + FK -> Books |
| `Quantity` | `int` | `int` | Bắt buộc, `> 0` |
| `CostPrice` | `decimal` | `decimal(18,0)` | Giá vốn nhập thực tế tại thời điểm này |

> **Ghi chú thiết kế:** `ImportReceiptDetails` dùng **Composite PK = (ImportReceiptId, BookId)** — không có cột Id riêng. Biến động tồn kho được theo dõi qua ngày tạo phiếu (`ImportReceipts.CreatedAt`) và số lượng trong từng dòng chi tiết, không cần bảng log riêng.

---

### 2.3 Quản lý Khách hàng & Thành viên

**Bảng `Members`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `MemberId` | `int` | `int` | PK |
| `PhoneNumber` | `string` | `varchar(20)` | UNIQUE Index. Bắt buộc |
| `FullName` | `string` | `nvarchar(255)` | Bắt buộc |
| `Points` | `int` | `int` | Số điểm tích lũy hiện tại. Mặc định `0` |

**Bảng `PointTransactions`** (Lịch sử tích/dùng điểm — dùng để tra cứu, đối soát)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `PointTransactionId`| `int`| `int` | PK |
| `MemberId` | `int` | `int` | FK -> Members |
| `OrderId` | `int?` | `int` | FK -> Orders (Nullable) |
| `Type` | `PointTransactionType`| `int` | Enum: **Earned(1)** = tích điểm sau khi Paid, **Redeemed(2)** = dùng điểm khi thanh toán |
| `Points` | `int` | `int` | Số điểm thay đổi (luôn dương — Type xác định chiều cộng/trừ) |
| `Description` | `string?` | `nvarchar(255)` | Nullable. VD: "Tích điểm đơn ORD-20260923-0001" |

> **Business Rule điểm thưởng:**
> - **Tích:** mỗi **10.000đ** chi tiêu thực trả (sau KM, sau dùng điểm) = **1 điểm** (làm tròn xuống).
> - **Dùng:** **1 điểm = 1.000đ** giảm. Tối đa **100 điểm (= 100.000đ)** / đơn hàng. Không có ngưỡng điểm tối thiểu.
> - Vẫn tích điểm trên phần tiền thực trả kể cả khi đơn có dùng điểm.
> - **Luồng xử lý:** `Members.Points` là số điểm hiện tại (real-time). `PointTransactions` là log để trace lịch sử, không dùng để tính tổng điểm.

---

### 2.4 Quản lý Đơn hàng & Thanh toán

**Bảng `Orders`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `OrderId` | `int` | `int` | PK |
| `OrderCode` | `string` | `varchar(50)` | UNIQUE. Format: `ORD-yyyyMMdd-XXXX` — trong đó `XXXX` là số thứ tự tăng dần **toàn hệ thống** (không reset theo ngày). VD: `ORD-20260923-0042`. Sinh bằng cách lấy `OrderId` padding 4 chữ số. Dùng làm nội dung chuyển khoản SePay để đối soát webhook |
| `SaleChannel` | `SaleChannel`| `int` | Enum: **Kiosk(1)** = tự phục vụ, **Counter(2)** = bán tại quầy |
| `OrderStatus` | `OrderStatus`| `int` | Enum: **Pending(1)** = chờ thanh toán, **Paid(2)** = đã thanh toán xong, **Cancelled(3)** = đã hủy |
| `PaymentMethod`| `PaymentMethod`| `int`| Enum: **Cash(1)** = tiền mặt (chỉ quầy), **QR(2)** = chuyển khoản |
| `UserId` | `int?` | `int` | FK -> Users. **Nullable** — chỉ có giá trị khi `SaleChannel = Counter` (nhân viên tạo đơn). Kiosk tự phục vụ = `null` |
| `MemberId` | `int?` | `int` | FK -> Members. **Nullable** — khách vãng lai không có |
| `PromotionId` | `int?` | `int` | FK -> Promotions. **Nullable** — **1 đơn chỉ được áp tối đa 1 chương trình KM** |
| `PromotionNameAtTime` | `string?` | `nvarchar(max)` | Snapshot tên Promotion khi tạo Pending; nullable để tương thích đơn lịch sử |
| `PromotionTypeAtTime` | `PromotionType?` | `int` | Snapshot loại KM `1/2`; nullable nếu đơn cũ không xác định chính xác |
| `SubTotal` | `decimal` | `decimal(18,0)` | **Tổng tiền hàng gốc** = Σ(`LineTotal`) của tất cả dòng `OrderDetails` |
| `DiscountAmount`| `decimal` | `decimal(18,0)` | **Tiền giảm từ KM** (VNĐ cố định). = 0 nếu không có KM |
| `PointsUsed` | `int` | `int` | Số điểm thành viên đã dùng để thanh toán. = 0 nếu không dùng |
| `PointsUsedAmountAtTime` | `decimal?` | `decimal(18,2)` | Snapshot số tiền quy đổi từ điểm; nullable cho đơn lịch sử |
| `TotalAmount` | `decimal` | `decimal(18,0)` | **Tiền thực trả** = `SubTotal - DiscountAmount - PointsUsedAmountAtTime`. ProductDiscount V1 từ chối checkout nếu kết quả `<= 0` |
| `CompletedAt` | `DateTime?` | `datetime2` | Timestamp khi đơn được xác nhận **Paid**. Null khi Pending/Cancelled |

> **Giải thích rõ các field:**
> - `OrderStatus` = **trạng thái hiện tại** của đơn. 3 trạng thái, không phức tạp hơn.
> - `CompletedAt` = **mốc thời gian** để tính doanh thu, in hóa đơn — bổ sung cho `OrderStatus`, không trùng lặp.
> - `SubTotal` = tổng tiền trước giảm giá; `TotalAmount` = tiền sau tất cả giảm — số tiền khách trả thực tế.
> - `DiscountAmount` = số tiền VNĐ được giảm — luôn là số nguyên, không bao giờ là %.
> - **Tích điểm** = insert `PointTransactions(Earned)` + cộng `Members.Points` sau khi đơn Paid.
> - **Dùng điểm** = ghi `PointsUsed` trên đơn + insert `PointTransactions(Redeemed)` + trừ `Members.Points`.

> **Tại sao cần trạng thái `Cancelled`? — Áp dụng cho cả Kiosk lẫn Quầy**
> - **Kiosk (tự động):** Background Job quét Order `Pending` quá **4 phút** (config key: `OrderTimeoutMinutes` trong `appsettings.json`) → đổi thành `Cancelled` + nhả `ReservedQuantity`. Kiosk đang poll sẽ nhận `Cancelled` → hiển thị "Hết hạn thanh toán" → về Idle.
> - **Quầy (thủ công):** Nhân viên tạo đơn nháp (Pending) để khách xem giỏ hàng. Khách từ chối → nhân viên bấm "Hủy đơn" → Backend đổi thành `Cancelled` + nhả `ReservedQuantity`.
> - **Audit Trail:** Giữ lại record để thống kê đơn bị hủy — không xóa.

**Bảng `OrderDetails`** (Chi tiết từng dòng sách trong đơn hàng)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `OrderId` | `int` | `int` | PK (Composite) + FK -> Orders |
| `BookId` | `int` | `int` | PK (Composite) + FK -> Books |
| `BookTitleAtTime` | `string?` | `nvarchar(255)` | Snapshot tên sách; nullable để giữ tương thích dữ liệu lịch sử |
| `UnitPriceAtTime`| `decimal` | `decimal(18,0)` | **Giá bán tại thời điểm mua** — snapshot để bảo toàn lịch sử khi giá sách thay đổi sau này |
| `DiscountPerUnitAtTime` | `decimal` | `decimal(18,2)` | Snapshot tiền giảm trên một cuốn; mặc định `0` |
| `Quantity` | `int` | `int` | Bắt buộc, `> 0` |
| `LineTotal` | `decimal` | `decimal(18,0)` | Tổng giá gốc = `UnitPriceAtTime × Quantity` |

> **Ghi chú thiết kế:** Dùng **Composite PK = (OrderId, BookId)** — không có cột `OrderDetailId` riêng. 1 đơn hàng không thể có 2 dòng cùng 1 cuốn sách; nếu khách thêm cùng cuốn thì cộng `Quantity` vào dòng đã có.
>
> `LineDiscountAmount = DiscountPerUnitAtTime × Quantity`; `NetLineTotal = LineTotal - LineDiscountAmount`. Hai giá trị dẫn xuất này thuộc API contract, không tạo thêm cột snapshot. Với `OrderDiscount`, mọi `DiscountPerUnitAtTime = 0`; với `ProductDiscount`, tổng line discount phải bằng `Orders.DiscountAmount`.

**Bảng `PaymentTransactions`** (Lưu lịch sử webhook thanh toán — chống gian lận & trace lỗi)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `TransactionId` | `int` | `int` | PK |
| `OrderId` | `int` | `int` | FK -> Orders |
| `ReferenceCode` | `string` | `varchar(50)` | Mã tham chiếu từ SePay. **UNIQUE Index** (Idempotent — webhook gọi lặp không insert 2 lần) |
| `Amount` | `decimal` | `decimal(18,0)` | Số tiền khách thực tế chuyển khoản |
| `Gateway` | `string` | `varchar(50)` | Cổng thanh toán, VD: "SePay" |

---

### 2.5 Khuyến Mãi (Promotions)

Hệ thống hỗ trợ **3 loại khuyến mãi**. Tất cả đều giảm bằng **tiền mặt VNĐ cố định**, không dùng %.

- **Loại 1 — KM Hóa đơn (`OrderDiscount`):** Đúng ba mức, áp mức cao nhất mà tổng đơn đạt được.
- **Loại 2 — KM Sản phẩm (`ProductDiscount`):** Áp khi giỏ hàng chứa sản phẩm được KM; Backend tự động áp khi scan.
- **Loại 3 — Voucher (`VoucherDiscount`):** Chỉ áp khi Kiosk/POS gửi mã rõ ràng; không tự chọn.

**Bảng `Promotions`** (Chương trình khuyến mãi — bảng mẹ)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `PromotionId` | `int` | `int` | PK |
| `Name` | `string` | `nvarchar(255)` | VD: "Giảm 50K cho đơn từ 500K", "KM Sách Thiếu Nhi Tháng 9" |
| `Description` | `string?` | `nvarchar(max)` | Nullable |
| `PromotionType` | `PromotionType` | `int` | Enum: **OrderDiscount(1)**, **ProductDiscount(2)**, **VoucherDiscount(3)** |
| `StartDate` | `DateTime` | `datetime2` | Bắt buộc |
| `EndDate` | `DateTime` | `datetime2` | Bắt buộc |
| `IsActive` | `bool` | `bit` | Admin bật/tắt thủ công |

**Bảng `PromotionOrderDiscounts`** (Chi tiết KM hóa đơn — chỉ dùng khi `PromotionType = OrderDiscount`)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `PromotionId` | `int` | `int` | PK + FK -> Promotions (quan hệ 1-1) |
| `MinOrderValue` | `decimal` | `decimal(18,0)` | Ngưỡng `SubTotal` tối thiểu để áp dụng. VD: `500000` |
| `DiscountAmount` | `decimal` | `decimal(18,0)` | Số tiền VNĐ được giảm cố định. VD: `50000` |

**Bảng `PromotionProductDiscounts`** (Chi tiết KM sản phẩm — chỉ dùng khi `PromotionType = ProductDiscount`)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `PromotionId` | `int` | `int` | PK (Composite) + FK -> Promotions |
| `BookId` | `int` | `int` | PK (Composite) + FK -> Books |
| `DiscountAmount` | `decimal` | `decimal(18,0)` | Số tiền VNĐ giảm cho sản phẩm này. VD: `20000` |

**Bảng `PromotionOrderDiscountTiers`** (nguồn chuẩn Promotion V8 cho type 1)
| Cột | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|
| `PromotionId` | `int` | PK ghép + FK Promotions |
| `TierLevel` | `int` | PK ghép; chỉ 1, 2, 3 |
| `MinOrderValue` | `decimal(18,2)` | Số nguyên VND dương; tăng dần |
| `DiscountAmount` | `decimal(18,2)` | Số nguyên VND dương; tăng dần và nhỏ hơn ngưỡng |

**Bảng `PromotionVoucherDiscounts`** lưu mã uppercase unique, ngưỡng/tiền giảm, `UsageLimit`, `PerMemberLimit`, `MemberOnly`. **Bảng `VoucherRedemptions`** lưu một dòng duy nhất trên mỗi Order cùng trạng thái `Reserved(1)`, `Redeemed(2)`, `Released(3)` và timestamp tương ứng. Quan hệ xóa là `RESTRICT` để giữ lịch sử sử dụng.

Order V8 bổ sung snapshot nullable `PromotionTierLevelAtTime`, `PromotionMinOrderValueAtTime`, `VoucherCodeAtTime`. Chi tiết migration/backfill và lifecycle xem [Promotion V8](17-promotion-v8-contract.md).

> **Business Rule áp dụng KM:**
> - **1 đơn hàng chỉ được áp tối đa 1 chương trình KM** — nhưng có thể dùng đồng thời với đổi điểm thành viên.
> - Kiosk tính benefit thực tế của mọi Promotion hợp lệ, chọn benefit lớn nhất; đồng hạng chọn `PromotionId ASC`.
> - Quầy (POS) chỉ áp Promotion nhân viên chọn; Promotion không hợp lệ phải trả lỗi, không tự thay thế.
> - ProductDiscount giảm theo từng đơn vị: `MIN(ConfiguredDiscount, UnitPriceAtTime) × Quantity`, cộng trên các sách thuộc cùng một Promotion.
> - Không cộng nhiều Promotion; OrderDiscount và ProductDiscount không áp đồng thời. Promotion đã chọn được phép kết hợp điểm thành viên.
> - `Orders.DiscountAmount` = số tiền giảm thực tế áp cho đơn (= OrderDiscount đã cap theo SubTotal hoặc Σ `DiscountPerUnitAtTime × Quantity` của ProductDiscount).
> - Voucher quota tính `Reserved + Redeemed`; cancel/timeout giải phóng thành `Released`. Voucher không được auto-select, quảng cáo hoặc áp qua `PromotionId`.

#### Snapshot migration V7.1

- Domain/EF target bổ sung đúng năm cột snapshot nêu trên; không tạo bảng mới và không alter các cột tiền lịch sử.
- Hai snapshot money mới dùng `decimal(18,2)` theo EF runtime. `docs/init.sql` vẫn mô tả fresh bootstrap `decimal(18,0)` cho các cột cũ và phải được đồng bộ ở một migration/bootstrap task riêng sau khi baseline hợp lệ.
- Dữ liệu cũ giữ `null` cho snapshot nullable và `0` cho `DiscountPerUnitAtTime`; không backfill hoặc sửa đơn Paid.
- Migration additive `20261021084154_AddProductDiscountV71Snapshots` đã được EF scaffold trên worktree tạm từ `origin/main`, kiểm tra Up/Down và chuyển về `c8`; không chỉnh model snapshot thủ công. Migration đã được áp dụng thành công trên database local `MSI\\SQLEXPRESS02 / BookKiosk_Dev` ngày 2026-10-21. Việc deploy sang môi trường khác vẫn phải chạy theo migration history của chính môi trường đó.

---

### 2.6 Hệ thống & Thiết bị

**Bảng `Users`** (Tài khoản Web Admin — Thủ thư và Admin)
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `UserId` | `int` | `int` | PK |
| `Username` | `string` | `varchar(100)` | UNIQUE Index |
| `PasswordHash` | `string` | `nvarchar(max)` | BCrypt |
| `FullName` | `string` | `nvarchar(255)` | Bắt buộc |
| `Role` | `UserRole`| `int` | Enum: Admin(1), Staff(2) |
| `IsActive` | `bool` | `bit` | Mặc định true |

> **Xác thực:** Dùng **JWT stateless** (Access Token 15–30 phút). Không lưu Refresh Token vào DB — khi Access Token hết hạn, nhân viên đăng nhập lại. Phù hợp với môi trường nội bộ, tập trung vào tính đơn giản.

**Bảng `Kiosks`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `KioskId` | `int` | `int` | PK |
| `KioskName` | `string` | `nvarchar(255)` | VD: "Kiosk Tầng 1" |
| `MacAddress` | `string` | `varchar(50)` | UNIQUE Index. Định danh Kiosk |
| `Status` | `KioskStatus`| `int` | Enum: Online(1), Offline(2), Error(3) |
| `LastPingAt` | `DateTime?` | `datetime2` | Backend cập nhật theo heartbeat; worker ở PR #11 đang gửi mỗi 60 giây |

`KioskId` là khóa số do database cấp. Mã hiển thị như `K-01`/`KIOSK-01` không được dùng thay cho `KioskId` trong API. Sau bước đăng ký/cấu hình thiết bị, Kiosk phải lưu ID đã được cấp; không hardcode giả định `KioskId = 1`.

**Bảng `KioskIncidents`**
| Cột | Kiểu C# | Kiểu SQL | Ràng buộc / Ghi chú |
|---|---|---|---|
| `IncidentId` | `int` | `int` | PK |
| `KioskId` | `int` | `int` | FK -> Kiosks |
| `ErrorCode` | `string` | `varchar(50)` | VD: "CAM_DISCONNECTED" |
| `Description` | `string` | `nvarchar(max)` | |
| `ResolvedAt` | `DateTime?` | `datetime2` | Nullable. Đánh dấu đã fix |

---

## 3. Quan hệ giữa các Bảng (Relationships)

> Dùng section này để vẽ **Class Diagram** và viết **init.sql** (FK constraints).

### 3.1 Bảng quan hệ đầy đủ

| # | Bảng "Nhiều" (FK bên này) | FK Column | → Bảng "Một" (PK bên kia) | Bắt buộc? | ON DELETE | Ghi chú / Nav Property |
|---|---|---|---|---|---|---|
| 1 | `Books` | `CategoryId` | `Categories` | ✅ Bắt buộc | RESTRICT | `Book.Category` / `Category.Books` |
| 2 | `Books` | `AreaId` | `Areas` | ❌ Nullable | SET NULL | `Book.Area` / `Area.Books` |
| 3 | `ImportReceipts` | `SupplierId` | `Suppliers` | ✅ Bắt buộc | RESTRICT | `ImportReceipt.Supplier` |
| 4 | `ImportReceipts` | `UserId` | `Users` | ✅ Bắt buộc | RESTRICT | `ImportReceipt.CreatedByUser` |
| 5 | `ImportReceiptDetails` | `ImportReceiptId` | `ImportReceipts` | ✅ Composite PK | CASCADE | `ImportReceiptDetail.ImportReceipt` |
| 6 | `ImportReceiptDetails` | `BookId` | `Books` | ✅ Composite PK | RESTRICT | `ImportReceiptDetail.Book` |
| 7 | `PointTransactions` | `MemberId` | `Members` | ✅ Bắt buộc | CASCADE | `PointTransaction.Member` |
| 8 | `PointTransactions` | `OrderId` | `Orders` | ❌ Nullable | SET NULL | `PointTransaction.Order` |
| 9 | `Orders` | `UserId` | `Users` | ❌ Nullable | SET NULL | `Order.CreatedByUser` — null khi Kiosk |
| 10 | `Orders` | `MemberId` | `Members` | ❌ Nullable | SET NULL | `Order.Member` — null khi khách vãng lai |
| 11 | `Orders` | `PromotionId` | `Promotions` | ❌ Nullable | SET NULL | `Order.Promotion` — null khi không có KM |
| 12 | `OrderDetails` | `OrderId` | `Orders` | ✅ Composite PK | CASCADE | `OrderDetail.Order` |
| 13 | `OrderDetails` | `BookId` | `Books` | ✅ Composite PK | RESTRICT | `OrderDetail.Book` |
| 14 | `PaymentTransactions` | `OrderId` | `Orders` | ✅ Bắt buộc | CASCADE | `PaymentTransaction.Order` |
| 15 | `PromotionOrderDiscounts` | `PromotionId` | `Promotions` | ✅ PK (1-1) | CASCADE | `PromotionOrderDiscount.Promotion` |
| 16 | `PromotionProductDiscounts` | `PromotionId` | `Promotions` | ✅ Composite PK | CASCADE | `PromotionProductDiscount.Promotion` |
| 17 | `PromotionProductDiscounts` | `BookId` | `Books` | ✅ Composite PK | RESTRICT | `PromotionProductDiscount.Book` |
| 18 | `KioskIncidents` | `KioskId` | `Kiosks` | ✅ Bắt buộc | CASCADE | `KioskIncident.Kiosk` |

### 3.2 Giải thích ON DELETE

| Hành vi | Ý nghĩa | Khi nào dùng |
|---|---|---|
| **CASCADE** | Xóa bảng cha → tự xóa luôn các dòng con | Bảng detail phụ thuộc hoàn toàn vào cha (VD: `OrderDetails` mất nghĩa khi không có `Order`) |
| **RESTRICT** | Không cho xóa bảng cha nếu còn dòng con tham chiếu | Bảng cha là master data cần bảo toàn (VD: không xóa `Books` khi còn đơn hàng) |
| **SET NULL** | Xóa bảng cha → set FK = null ở bảng con | Quan hệ optional — bản ghi con vẫn có nghĩa khi cha bị xóa |

**CMS-SOFT-DELETE-01 scope note:** bảng quan hệ trên mô tả FK/delete behavior hiện hữu và migration này không tự thay đổi chúng. Với Books, Categories, Areas và Suppliers, mọi application delete path thuộc scope phải chuyển sang soft delete nên không được kích hoạt `RESTRICT`/`SET NULL` bằng xóa vật lý. Đặc biệt, disable Area không được tự đặt `Books.AreaId = null`; disable Category/Area/Supplier phải giữ nguyên lịch sử và FK. Unique key của bản ghi inactive không được tái sử dụng.

### 3.3 Composite PK — lưu ý khi dùng EF Core

3 bảng dùng **Composite PK** (không có cột `Id` riêng):

| Bảng | Composite PK | Cách config trong EF Core |
|---|---|---|
| `ImportReceiptDetails` | `(ImportReceiptId, BookId)` | `modelBuilder.Entity<ImportReceiptDetail>().HasKey(x => new { x.ImportReceiptId, x.BookId })` |
| `OrderDetails` | `(OrderId, BookId)` | `modelBuilder.Entity<OrderDetail>().HasKey(x => new { x.OrderId, x.BookId })` |
| `PromotionProductDiscounts` | `(PromotionId, BookId)` | `modelBuilder.Entity<PromotionProductDiscount>().HasKey(x => new { x.PromotionId, x.BookId })` |

`PromotionOrderDiscounts` dùng `PromotionId` làm **PK đơn** (quan hệ 1-1 với `Promotions`):
```csharp
modelBuilder.Entity<PromotionOrderDiscount>().HasKey(x => x.PromotionId);
modelBuilder.Entity<PromotionOrderDiscount>()
    .HasOne(x => x.Promotion)
    .WithOne(x => x.OrderDiscount)
    .HasForeignKey<PromotionOrderDiscount>(x => x.PromotionId);
```

### 3.4 ERD dạng sơ đồ

```
[Categories] ──────────────────────────────── [Books] ──── [Areas]
                                                 │ │
              [Suppliers] ── [ImportReceipts] ───┘ │
                               │                   │
                            [Users] ────────── [ImportReceiptDetails]

[Members] ──────────────────── [Orders] ──────────── [OrderDetails]
    │                           │  │  │                    │
[PointTransactions]    [Promotions] │ [PaymentTransactions] └── [Books]
                           │        └────── [Users] (nullable, Counter only)
              [PromotionOrderDiscounts]
              [PromotionProductDiscounts] ──── [Books]

[Kiosks] ──── [KioskIncidents]
```

---

## 4. Các Index và Constraints Bắt Buộc

1. **Unique Indexes:**
   - `IX_Books_Barcode` (UNIQUE)
   - `IX_Members_PhoneNumber` (UNIQUE)
   - `IX_Orders_OrderCode` (UNIQUE)
   - `IX_PaymentTransactions_ReferenceCode` (UNIQUE)
   - `IX_Kiosks_MacAddress` (UNIQUE)
   - `IX_Users_Username` (UNIQUE)

2. **Check Constraints Tồn Kho:**
   - Tồn kho không thể âm: `ALTER TABLE Books ADD CONSTRAINT CK_Books_StockQuantity CHECK (StockQuantity >= 0)`
   - Tồn kho giữ chỗ không thể âm và không được lớn hơn tổng tồn: `CHECK (ReservedQuantity >= 0 AND ReservedQuantity <= StockQuantity)`
   - EF configuration và migration `20261011085640_AddBookInventoryCheckConstraints` là nguồn triển khai cho database tạo/nâng cấp bằng EF. Migration kiểm tra dữ liệu vi phạm trước và `THROW` thay vì tự sửa/xóa; đồng thời kiểm tra `sys.check_constraints` để không tạo trùng database đã khởi tạo bằng `docs/init.sql`.
   - Trước khi deploy, chạy truy vấn: `SELECT BookId, StockQuantity, ReservedQuantity FROM Books WHERE StockQuantity < 0 OR ReservedQuantity < 0 OR ReservedQuantity > StockQuantity;`. Phải xử lý thủ công mọi dòng trả về rồi mới chạy migration.

3. **Tính nhất quán kiểu tiền:** Contract nghiệp vụ dùng VNĐ nguyên (`decimal(18,0)`), nhưng các migration lịch sử hiện còn một số cột `decimal(18,2)`. Migration constraint tồn kho không thay đổi precision để tránh chuyển đổi dữ liệu hàng loạt chưa có kiểm kê. Việc chuẩn hóa tiền cần migration riêng, backup và kiểm tra giá trị có phần lẻ trước khi được duyệt.

4. **Snapshot hóa đơn:** `OrderDetails` hiện snapshot `UnitPriceAtTime`, `Quantity`, `LineTotal`, nhưng chưa có `BookTitleAtTime`. Receipt có thể bảo toàn số tiền lịch sử; tiêu đề sách khi in lại hiện đọc từ `Books` và có thể thay đổi nếu catalog đổi tên. Không thêm cột rỗng khi `OrderService` chưa ghi snapshot; thay đổi tương lai phải bổ sung cột/migration và ghi tiêu đề trong cùng checkout transaction.

---

## 5. Giải thích cơ chế: Giữ chỗ kho (Reserved)

Để chống Race Condition (nhiều Kiosk cùng thanh toán 1 cuốn sách cuối cùng).
Khi Kiosk bấm "Thanh toán" (hoặc Nhân viên tạo đơn nháp tại quầy):
1. Tìm sách. Check `(StockQuantity - ReservedQuantity) >= Quantity Yêu cầu`
2. Đủ kho -> `ReservedQuantity += Quantity Yêu cầu`. Lưu Order (Pending).
3. **Kiosk:** Đếm ngược **4 phút** cho thanh toán SePay (config: `OrderTimeoutMinutes`).
   - Trạng thái 1 (Thành công): SePay webhook gọi về. `StockQuantity -= Yêu cầu`, `ReservedQuantity -= Yêu cầu`.
   - Trạng thái 2 (Hết giờ): Background job quét Order `Pending` > `OrderTimeoutMinutes`. Đổi thành `Cancelled`, `ReservedQuantity -= Yêu cầu`.
4. **Quầy:** Nhân viên xác nhận thu tiền → Backend đổi thành `Paid`, trừ kho ngay. Hoặc nhân viên hủy → `Cancelled`, nhả kho.

Cơ chế này đảm bảo không bao giờ bị bán lố sách (overselling) và không bị khóa cứng tồn kho. Mọi người code cần chú ý không sửa trực tiếp cột `StockQuantity` lúc đang checkout.

### LƯU Ý KHI CODE ĐỂ CHỐNG DEADLOCK & RACE CONDITION:

1. **Tránh Deadlock (Khóa chéo):** 
   Khi khách mua nhiều sách cùng lúc, nguyên tắc kinh điển là **LUÔN SORT (Sắp xếp) BookId** trước khi thực hiện Transaction giữ chỗ. Việc khóa dòng (lock row) trong Database theo thứ tự đồng nhất (từ nhỏ đến lớn) sẽ triệt tiêu hoàn toàn 100% nguy cơ Deadlock.
   ```csharp
   var sortedBookIds = cart.Items.OrderBy(x => x.BookId).ToList();
   // Bắt đầu Transaction và loop qua sortedBookIds để xử lý
   ```

2. **Chống Race Condition bằng Atomic Update:**
   **Tuyệt đối không** code theo pattern `Select` sách -> kiểm tra if đủ kho -> gán giá trị biến -> `SaveChanges()`. Tại vì ở môi trường đa luồng, từ lúc bạn Select đến lúc Save, số liệu có thể đã bị thread khác đổi mất.
   Thay vào đó, phải dùng **Update trực tiếp (Atomic)** bằng `ExecuteUpdate` trong EF Core (hoặc Raw SQL). Cách này đẩy trách nhiệm phân luồng Locking cho SQL Server xử lý an toàn tuyệt đối:
   ```csharp
   int rowsAffected = dbContext.Books
       .Where(b => b.BookId == id && (b.StockQuantity - b.ReservedQuantity) >= requestedQty)
       .ExecuteUpdate(b => b.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity + requestedQty));
   
   if (rowsAffected == 0) {
       throw new Exception("Hết sách hoặc bị người khác mua mất!");
   }
   ```

---

## 6. Baseline schema, drift và HR target (2026-10-16)

| Lớp xác minh | Trạng thái | Kết luận |
|---|---|---|
| `origin/main@efcd388a` trước thay đổi HR | CURRENT BASELINE | 17 bảng. 11 cột tiền lịch sử còn `decimal(18,2)`; snapshot có 2 check constraint của `Books` và không biểu diễn 23 SQL default trong bootstrap. |
| Migration `20261016071312_AddEmployeeSalaryLedger` + snapshot working tree | TARGET SOURCE | Chỉ thêm `Employees`, `SalaryPayments`, các index/check/FK HR và `Manager=3`; tổng 19 bảng. Static review không thấy thay đổi bảng cũ. |
| `docs/init.sql` | FRESH-BOOTSTRAP DESIRED | 19 bảng; giữ contract tiền lịch sử `decimal(18,0)`, 23 `DEFAULT` và 10 `CHECK`; không phải mirror chính xác EF migration chain. |
| Database đang chạy | RUNTIME UNKNOWN | Chưa kết nối hoặc chạy migration trên SQL Server QA disposable; không tuyên bố deployed. |

11 cột EF current `decimal(18,2)` là `ImportReceipts.TotalAmount`, `ImportReceiptDetails.CostPrice`, `Orders.SubTotal`, `Orders.DiscountAmount`, `Orders.TotalAmount`, `OrderDetails.UnitPriceAtTime`, `OrderDetails.LineTotal`, `PaymentTransactions.Amount`, `PromotionOrderDiscounts.MinOrderValue`, `PromotionOrderDiscounts.DiscountAmount`, `PromotionProductDiscounts.DiscountAmount`. Migration HR không chuẩn hóa hoặc alter các cột này. Database runtime chưa được kiểm tra nên trạng thái deploy vẫn **NOT RUNTIME TESTED**.

### 6.1 Target `Employees`

- `EmployeeId` PK; `EmployeeCode` unique.
- `UserId` nullable FK → `Users`, unique có filter `[UserId] IS NOT NULL`, quan hệ 0..1 ↔ 0..1, delete `NO ACTION/RESTRICT`.
- `FullName`, `PhoneNumber?`, `Email?`, `Position`, `HireDate?`, `CurrentBaseSalary? decimal(18,0)`, `IsActive`, timestamps.
- `CurrentBaseSalary` nullable để cho phép hồ sơ chưa chốt lương; nếu có phải không âm.

### 6.2 Target `SalaryPayments`

- Một dòng sổ lương cho một nhân viên/tháng: unique `(EmployeeId, PayYear, PayMonth)`.
- `BaseSalarySnapshot`, `AllowanceAmount`, `DeductionAmount`, `NetSalary` là `decimal(18,0)` và không âm; `PayMonth` từ 1 đến 12.
- `Status`: `Draft=1`, `Paid=2`; `PaidByUserId?` → `Users`; `EmployeeId` và `PaidByUserId` đều `NO ACTION/RESTRICT` để giữ lịch sử.
- Không seed dữ liệu lương. Trạng thái Paid sẽ là immutable ở service tương lai; service/API chưa được triển khai.

#### Enforcement contract cho Backend Salary — PLANNED

| Quy tắc | Enforcement | Trạng thái / ghi chú |
|---|---|---|
| Một phiếu cho `(EmployeeId, PayYear, PayMonth)` | **DB ENFORCED** | Unique index trong migration. |
| `PayMonth` thuộc 1..12; bốn khoản tiền không âm; status chỉ 1/2 | **DB ENFORCED** | Check constraints trong migration. |
| `CurrentBaseSalary` nullable nhưng nếu có thì không âm | **DB ENFORCED** | Check constraint; nullable cho hồ sơ chưa chốt lương. |
| `PayYear` hợp lệ | **APPLICATION REQUIRED — APPROVED DESIGN (HR-DEC-01)** | Backend validate `2000 <= PayYear <= 2100` khi tạo/cập nhật Draft; migration không có check và V6.3 không bổ sung SQL CHECK. |
| Khi tạo Draft phải có `BaseSalarySnapshot` hợp lệ | **APPLICATION REQUIRED** | Không tự đổi `CurrentBaseSalary = null` thành 0 nếu chưa có quy tắc được duyệt. |
| `NetSalary = BaseSalarySnapshot + AllowanceAmount - DeductionAmount` và không âm | **APPLICATION REQUIRED — APPROVED DESIGN (HR-DEC-03)** | DB hiện chỉ kiểm từng khoản và `NetSalary >= 0`, chưa bảo vệ công thức. Leader chốt không thêm SQL CHECK trong V6.3. |
| Draft chưa có `PaidByUserId`/`PaidAt` | **APPLICATION REQUIRED** | DB cho phép null nhưng chưa kiểm cặp field theo status. |
| Chỉ `Draft → Paid`, Admin thực hiện, actor/time UTC được ghi atomically | **APPLICATION REQUIRED** | Cập nhật status, `PaidByUserId`, `PaidAt` trong một transaction; không xác nhận Paid hai lần. |
| Phiếu Paid không sửa/xóa qua API thông thường | **APPLICATION REQUIRED** | Giữ immutable ledger và audit trail. |
| Cặp field Paid/status | **APPLICATION REQUIRED — APPROVED DESIGN (HR-DEC-03)** | Backend enforce Draft có actor/time null và Paid có Admin actor + UTC trong transaction. Leader chốt giữ nguyên migration, không thêm SQL CHECK trong V6.3. |

**APPROVED DESIGN (HR-DEC-02):** Admin xem mọi Draft/Paid. Manager và Staff chỉ xem phiếu Paid của chính Employee có `Employees.UserId` khớp UserId JWT; không xem Draft hoặc phiếu người khác, và không có Employee liên kết thì deny. Manager không được xác nhận Paid. `HireDate` tiếp tục nullable. SalaryPayments chỉ là sổ ghi nhận thanh toán lương, không triển khai giao dịch chuyển tiền ngân hàng. API/Service **IMPLEMENTED IN BRANCH**; chưa MERGED, chưa SQL/full E2E PASS.

DDL HR đã được đưa vào fresh-bootstrap `init.sql` theo migration `20261016071312_AddEmployeeSalaryLedger`, với guard tạo bảng/index và không có seed HR. Đây không phải bằng chứng database runtime đã migrate; điều kiện kiểm thử SQL QA nằm tại `12-workflow-handoff-and-scope.md`.

# CMS-REPORTING-01 database note

Analytics tái sử dụng schema hiện hữu (`Orders`, `OrderDetails`, `ImportReceipts`, `ImportReceiptDetails`, `Books`, `Members`, `PointTransactions`, `Employees`, `WorkShifts`, `EmployeeShiftAssignments`, `SalaryPayments`). Không thêm migration/schema. Aggregation thực hiện tại SQL qua EF Core projection/GroupBy; không tải toàn bộ giao dịch về memory và không tạo historical inventory giả.

Các giới hạn snapshot lịch sử (point/category/employee) được ghi tại [Docs 16](16-cms-reporting-contract.md).
