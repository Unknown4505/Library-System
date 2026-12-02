# Tiến độ Dự án & Phân công công việc — BookKiosk

> **Mini HR ownership/status (2026-12-01):** Leader `@Unknown4505` triển khai Backend PR #118; Khang `@lehuukhang` triển khai Frontend PR #119. Hai lịch sử đã được merge sạch vào nhánh hợp nhất `feat/leader-mini-hr-final`; Leader thực hiện remediation cross-layer cuối. Targeted **36/36 PASS**, SQL disposable **11/11 PASS**, nhóm CMS regression từng lỗi **21/21 PASS**. Trạng thái là **IMPLEMENTED ON INTEGRATION BRANCH / NOT MERGED / FULL E2E PENDING**; ownership module khác không đổi. [Contract](13-mini-hr-shift-salary-pos-kiosk-design.md) · [Handoff](14-mini-hr-frontend-handoff.md).

Tài liệu này quy định tiến độ thực hiện dự án (15 tuần) và phân công công việc chi tiết cho từng thành viên theo từng Module.

## 1. Bảng tiến độ 15 Tuần

| Tuần | Thời gian | Nội dung công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Kết quả mong đợi |
|:---:|---|---|:---:|:---:|:---:|---|
| **1** | Tuần 1 | Phân tích yêu cầu, chốt kiến trúc & Database | [x] | [ ] | [ ] | Hoàn thành Docs, Setup GitHub, Db Schema |
| **2** | Tuần 2 | Khởi tạo Solution, cấu hình EF Core, DI | [x] | [ ] | [ ] | Project chạy được, kết nối SQL Server |
| **3** | Tuần 3 | API: M1 (Sách/Danh mục) & M2 (Thành viên) | [x] | [ ] | [ ] | Hoàn thành API Core, Leader setup DTO |
| **4** | Tuần 4 | Kiosk WPF: M3 (Điều hướng) & M4 (Tra cứu) | [x] | [ ] | [ ] | Leader cấu hình HTTP Client gọi API |
| **5** | Tuần 5 | Kiosk WPF: M5 (Checkout API) & M6 (Cart UI) | [x] | [ ] | [ ] | Logic giữ kho, hiển thị Giỏ hàng Kiosk |
| **6** | Tuần 6 | Kiosk WPF: M6 (Cart UI - tiếp tục) | [ ] | [ ] | [ ] | Kiosk tạo đơn, binding data |
| **7** | Tuần 7 | Payment: M7 (SePay Webhook) | [x] | [ ] | [ ] | Leader làm cầu nối Polling giữa FE và BE |
| **8** | Tuần 8 | Hardware: M8 (Máy in, Quét mã, Camera) | [x] | [ ] | [ ] | Leader code Mock Hardware, Khang ráp UI |
| **9** | Tuần 9 | CMS Web: M9 (Quản lý Sách, Danh mục) | [x] | [ ] | [ ] | CMS CRUD được sản phẩm |
| **10** | Tuần 10 | CMS Web: M10 (Kho bãi, POS) & M11 (Thống kê) | [x] | [ ] | [ ] | Leader setup CORS & Tích hợp CMS với BE |
| **11** | Tuần 11 | **Kiểm thử tích hợp & Sửa lỗi (Freeze Code)** | [x] | [ ] | [ ] | Leader ghép nối toàn bộ luồng Kiosk và CMS |
| **12** | Tuần 12 | M12 (Kiểm thử, Cải thiện UX báo lỗi Kiosk) | [x] | [ ] | [ ] | Kiosk không bao giờ bị Crash |
| **13** | Tuần 13 | M12 (Viết Báo cáo, Vẽ Sơ đồ) | [x] | [ ] | [ ] | Draft báo cáo quyển Word |
| **14** | Tuần 14 | Chuẩn bị Data Demo, Setup IIS, Kịch bản Demo | [x] | [ ] | [ ] | Dữ liệu đầy đủ để thuyết trình hội đồng |
| **15** | Tuần 15 | **Review & Nộp đồ án** | [x] | [ ] | [ ] | Nộp mã nguồn và báo cáo |

---

## 2. Phân công công việc chi tiết theo 12 Module

> **Quy ước:** 
> - **Leader (@Unknown4505):** Phụ trách Kiến trúc, **Tích hợp/Ghép nối (Integration)** giữa Frontend và Backend, Setup thư viện và Mock Hardware.
> - **BE (@thien33):** Phụ trách WebAPI, xử lý logic Application, Entity Framework.
> - **FE (@lehuukhang):** Phụ trách vẽ Kiosk WPF và giao diện CMS MVC.

### MODULE 0: SETUP & DATABASE
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 0.1 | Khởi tạo Solution, 6 Projects theo kiến trúc 3 lớp | @Unknown4505 | | | `[x]` |
| 0.2 | Tạo file Markdown Docs, CODEOWNERS, `.gitignore` | @Unknown4505 | | | `[x]` |
| 0.3 | **[Leader]** Code toàn bộ Domain Entities & Enums | @Unknown4505 | | | `[x]` |
| 0.4 | **[Leader]** Setup DbContext & Fluent API Configurations | @Unknown4505 | | | `[x]` |
| 0.5 | **[Leader]** Viết DbInitializer (Seed Data) & Chạy Migration | @Unknown4505 | | | `[x]` |
| 0.6 | **[Leader]** Setup Dependency Injection (DI) & Serilog (Log lỗi) chung cho hệ thống | @Unknown4505 | | | `[x]` |
| 0.7 | **[Leader]** Scaffold additive Employees/SalaryPayments, Manager=3; sinh/verify migration trên DB QA disposable | @Unknown4505 | | | `[ ]` — model + migration scaffold/static review xong; SQL QA BLOCKED — ENV |

### MODULE 1: BACKEND API - SÁCH & DANH MỤC
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 1.1 | **[Leader]** Thiết lập `GlobalExceptionHandlerMiddleware` | @Unknown4505 | | | `[x]` |
| 1.2 | API: `GET /api/books` (Có phân trang, tìm kiếm) | | @thien33 | | `[x]` |
| 1.3 | API: `GET /api/books/barcode/{barcode}` | | @thien33 | | `[x]` |
| 1.4 | API: `GET /api/categories` và `GET /api/areas` | | @thien33 | | `[x]` |
| 1.5 | **[Leader]** Cấu hình Swagger JWT & API Key (Bảo mật) | @Unknown4505 | | | `[x]` |
| 1.6 | **[Leader]** Khai báo các Shared DTOs và Constants dùng chung cho BE và FE | @Unknown4505 | | | `[x]` |

### MODULE 2: BACKEND API - THÀNH VIÊN & ĐIỂM
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 2.1 | API: `GET /api/members/{phoneNumber}` (Tra SĐT) | | @thien33 | | `[x]` |
| 2.2 | API: Cập nhật, tạo mới Thành viên | | @thien33 | | `[x]` |
| 2.3 | API: `GET /api/members/{id}/point-history` | | @thien33 | | `[x]` |

### MODULE 3: KIOSK WPF - ĐIỀU HƯỚNG & TRANG CHỦ
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 3.1 | Thiết lập MVVM (BaseViewModel, RelayCommand) | | | @lehuukhang | `[x]` |
| 3.2 | Thiết lập `NavigationService` (Quản lý Frame) | | | @lehuukhang | `[x]` |
| 3.3 | Layout `IdlePage`: Màn hình chờ + Video QC | | | @lehuukhang | `[x]` |
| 3.4 | Cấu hình `IdleTimerService` (Quay về màn hình chờ) | | | @lehuukhang | `[x]` |
| 3.5 | Layout `HomePage`: (Đã gộp chung vào SearchPage) | | | @lehuukhang | `[x]` |
| 3.6 | **[Leader]** Setup HttpClientFactory / ApiClient thuần túy để FE kiểm soát hoàn toàn API | @Unknown4505 | | | `[x]` |

### MODULE 4: KIOSK WPF - TÌM KIẾM & CHI TIẾT
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 4.1 | Layout `SearchPage`: Lưới sách + Load More | | | @lehuukhang | `[x]` |
| 4.2 | Logic Filter theo Danh mục, Tác giả | | | @lehuukhang | `[x]` |
| 4.3 | Layout `BookDetailPage`: Chi tiết + Vị trí kệ | | | @lehuukhang | `[x]` |
| 4.4 | Kiểm tra Tồn kho trước khi cho thêm vào giỏ | | | @lehuukhang | `[x]` |
| 4.5 | **[Leader]** Ghép nối: Đổi từ Mock Data Data giả sang gọi API thật (Phần Search & Detail) | @Unknown4505 | | | `[ ]` — implementation đã có nhưng WPF/real-API E2E chưa nghiệm thu; audit baseline `9bfe52d` xác nhận chỉ public GET detail theo ID lộ sách inactive ([#94](https://github.com/Unknown4505/Library-System/issues/94)), barcode đã được `BookService` chặn và phải giữ regression |

### MODULE 5: BACKEND API - CHECKOUT & GIỮ KHO
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 5.1 | API: `POST /api/orders/kiosk/checkout` | | @thien33 | | `[x]` |
| 5.2 | Logic: Tự động quét và áp dụng Promotion (KM) | | @thien33 | | `[x]` |
| 5.3 | Logic: Trừ tiền điểm (Points), tính TotalAmount | | @thien33 | | `[x]` |
| 5.4 | Logic: Cập nhật `ReservedQuantity` & Lưu Order | | @thien33 | | `[x]` |
| 5.5 | **[Leader]** Viết test kịch bản tính điểm và áp KM, fix bug Concurrency | @Unknown4505 | | | `[ ]` |
| 5.6 | API: `GET /api/orders/kiosk/{orderId}/receipt` — dữ liệu hóa đơn chính thức từ Orders/OrderDetails ([Issue #28](https://github.com/Unknown4505/Library-System/issues/28)) | <br> | @thien33 | <br> | `[x]` — Backend merged; receipt status/auth/snapshot/legacy/read-only targeted QA PASS |

### MODULE 6: KIOSK WPF - GIỎ HÀNG & THANH TOÁN
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 6.1 | Layout `CartPage`: Hiển thị sách, Tăng giảm SL | | | @lehuukhang | `[x]` |
| 6.2 | Bàn phím ảo (Numpad) nhập SĐT quy đổi điểm | | | @lehuukhang | `[x]` |
| 6.3 | Khang gọi API Checkout, nhận OrderCode sang Payment | | | @lehuukhang | `[x]` |
| 6.4 | `PaymentPage`: Hiện bảng tóm tắt tiền + Đếm ngược | | | @lehuukhang | `[x]` |

### MODULE 7: PAYMENT - SEPAY & WEBHOOK
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 7.1 | API: Sinh link/ảnh QR VietQR theo chuẩn SePay | | @thien33 | | `[x]` |
| 7.2 | API: `POST /api/payments/sepay-webhook` | | @thien33 | | `[x]` |
| 7.3 | Logic: Xác thực HMAC Signature bảo mật | | @thien33 | | `[ ]` |
| 7.4 | Logic: Cập nhật Paid, trừ kho vật lý (StockQuantity)| | @thien33 | | `[x]` |
| 7.5 | Kiosk `PaymentPage`: Polling API Status mỗi 3s | | | @lehuukhang | `[x]` |
| 7.6 | **[Leader]** Ghép nối: Viết logic Polling cho FE để tự động chuyển trang khi BE nhận được tiền (SignalR hoặc Timer) | @Unknown4505 | | | `[x]` — implementation Timer polling 3s, Paid → Receipt, cancel/reconcile và cleanup đã có; SePay Paid/Receipt full-flow E2E vẫn pending |

### MODULE 8: KIOSK WPF - THIẾT BỊ PHẦN CỨNG
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 8.1 | Kiosk: Gắn UI xử lý dữ liệu từ Camera/Máy quét ([Issue #61](https://github.com/Unknown4505/Library-System/issues/61)) | | | @lehuukhang | `[ ]` — camera/scanner UI và mock/runtime isolation đã có implementation; Issue OPEN, physical camera/WPF visual acceptance và real Backend Search E2E chưa PASS |
| 8.2 | Kiosk: Sinh file PDF Hóa đơn với QuestPDF | | | @lehuukhang | `[ ]` |
| 8.2.1 | Tích hợp Receipt API vào màn hình hóa đơn, Mock Printer và PDF; dùng ReceiptDto từ Backend ([Issue #29](https://github.com/Unknown4505/Library-System/issues/29), phụ thuộc #28) | <br> | <br> | @lehuukhang | `[ ]` |
| 8.3 | Kiosk: `MaintenancePage` Báo lỗi thiết bị, khóa Kiosk | | | @lehuukhang | `[ ]` — **OUT OF SCOPE / NOT IMPLEMENTED THIS ITERATION** theo quyết định Leader 08/11/2026; không thuộc phạm vi cần hoàn thiện của dự án lần này |
| 8.4 | **[Leader]** Khởi tạo Interface phần cứng (`IBarcodeScanner`, `IReceiptPrinter`) và Class Mock | @Unknown4505 | | | `[x]` |
| 8.4.1 | **[Ghi chú Kiosk]** FE bắt buộc dùng interface `BookKiosk.Kiosk.Services.Hardware.IBarcodeScanner` đã được Leader mock sẵn, KHÔNG tự tạo service quét mã mới. | | | @lehuukhang | `[x]` |
| 8.4.2 | Tự định nghĩa dữ liệu Mock (Mock Data) cho Bill in ra màn hình để nắm rõ cấu trúc dữ liệu | | | @lehuukhang | `[ ]` |
| 8.5 | **[Leader]** Triển khai gọi Driver ESC/POS in nhiệt thật | @Unknown4505 | | | `[ ]` |
| 8.6 | HeartbeatService phía Kiosk gọi `POST /api/kiosk/heartbeat` | | | @lehuukhang | `[ ]` — Backend POST đã có; FE worker/runtime chưa nghiệm thu |

### MODULE 9: CMS WEB - QUẢN LÝ SẢN PHẨM
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 9.1 | **[Leader]** Admin API: CRUD Sách, Danh mục, Khu vực | @Unknown4505 | | | `[ ]` — BOOKS-RBAC-01 đã chốt Admin-only và implementation merge qua PR #90; [#93](https://github.com/Unknown4505/Library-System/issues/93), [#94](https://github.com/Unknown4505/Library-System/issues/94), [#95](https://github.com/Unknown4505/Library-System/issues/95) vẫn OPEN, HTTP/production acceptance chưa hoàn tất |
| 9.2 | **[Leader]** Layout Dashboard (SB Admin / Bootstrap) | @Unknown4505 | | | `[x]` |
| 9.3 | **[Leader]** Trang Quản lý Sách (DataTables / Grid) | @Unknown4505 | | | `[x]` |
| 9.4 | **[Leader]** Form Thêm/Sửa sách (Upload ảnh) | @Unknown4505 | | | `[ ]` — multipart size/extension/MIME/UUID đã merge qua PR #90; [#93](https://github.com/Unknown4505/Library-System/issues/93) còn yêu cầu magic-byte validation và HTTP upload-security evidence |
| 9.5 | **[Leader]** Cấu hình CORS Policy để Web Admin có thể gọi được Backend API | @Unknown4505 | | | `[x]` |
| 9.6 | CMS Soft Delete/Restore Backend — Books, Categories, Areas, Suppliers | | @thien33 | | `[ ]` — **FOUNDATION IMPLEMENTED / BE BUSINESS IMPLEMENTATION PENDING / QA PENDING**; entity/config/migration/shared DTO đã có, repository/service/API vẫn thuộc [#123](https://github.com/Unknown4505/Library-System/issues/123); dependency [#121](https://github.com/Unknown4505/Library-System/issues/121) |
| 9.7 | CMS Soft Delete/Restore UI dùng chung, filter và pagination | | | @lehuukhang | `[ ]` — **APPROVED / NOT IMPLEMENTED / QA PENDING**, [#124](https://github.com/Unknown4505/Library-System/issues/124); dependency [#122](https://github.com/Unknown4505/Library-System/issues/122) |

**LEADER-AREA-01 — IMPLEMENTED / TARGETED QA PASS:** CMS Area chỉ quản lý `AreaId` và `Name`; đã bỏ toàn bộ field/cột/search/JavaScript `MapCoordinates`. Backend giữ contract/cột legacy và PUT bỏ qua `MapCoordinates` khi client không gửi để không làm mất dữ liệu cũ. Bộ test ngoài repository `D:\BookKiosk_Tests` đạt 4/4 PASS trong đó có preservation test; CRUD tên, duplicate/FK behavior, hiển thị `AreaName` và full CMS/Kiosk E2E vẫn cần nghiệm thu runtime riêng.

**CMS-SOFT-DELETE-01 (2026-12-01):** foundation đã thêm `IsActive` cho Category/Area, EF migration, DTO/filter dùng chung và pagination mặc định 10; migration QA disposable và local Dev có backup đã PASS. Repository/service/API business guards của Thiện và CMS UI/controller/JavaScript của Khang vẫn pending theo [docs/15](15-cms-soft-delete-contract.md). Không đánh dấu 9.6/9.7 DONE từ foundation này.

### MODULE 10: CMS WEB - TỒN KHO, KM & POS
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 10.1 | Admin API: CRUD Khuyến mãi, Nhập kho | | @thien33 | | `[x]` |
| 10.2 | Trang Nhập kho (Inventory) | | | @lehuukhang | `[x]` — **IMPLEMENTED / INDEPENDENT TARGETED QA ACCEPTED — PR #77 HEAD `7920663e`**; `FE-INVENTORY-EMPTY-01` và `INV-KPI-UNAVAILABLE-01` đã PASS, Inventory controller/Razor + service đạt 24 PASS / 0 FAIL; 3 HTTP/SQL tests vẫn SKIP do thiếu disposable SQL Server và không được tính là full Backend/SQL E2E PASS; PR merge pending |
| 10.3 | Trang Quản lý Khuyến mãi | | | @lehuukhang | `[x]` — PR #58 targeted QA PASS; merge pending |
| 10.4 | Trang POS Bán tại quầy (Áp mã thủ công) | | | @lehuukhang | `[x]` — PR #58 targeted QA PASS; merge pending |

**SUPPLIER-CONTACT-01 — IMPLEMENTED / TARGETED QA PASS:** Supplier entity, EF configuration, service mapping và migration additive đã bổ sung `ContactName` nullable `nvarchar(100)`. Targeted persistence/GET/update/null/validation tests nằm trong bộ test ngoài repository `D:\BookKiosk_Tests` và tổng suite đạt 4/4 PASS. CMS form/list/edit contract hiện hữu tiếp tục dùng field này; full CMS↔API↔SQL E2E vẫn pending.

### MODULE 11: THỐNG KÊ DOANH THU
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 11.1 | API: `GET /api/reports/revenue` (Group by Tháng) | | @thien33 | | `[x]` |
| 11.2 | API: `GET /api/reports/top-books` | | @thien33 | | `[x]` |
| 11.3 | CMS: Vẽ Biểu đồ Bar Chart Doanh thu | | | @lehuukhang | `[x]` — **IMPLEMENTED / MERGED VIA PR #64**; strict monthly/negative validation, unavailable KPI, recovery, Top Books independence và AJAX rollback đã targeted PASS; runtime E2E pending |
| 11.4 | CMS: Biểu đồ Pie Chart Trạng thái Kiosk | | | @lehuukhang | `[ ]` — **OUT OF SCOPE / NOT REQUIRED**; Issue [#65](https://github.com/Unknown4505/Library-System/issues/65) CLOSED — NOT PLANNED |
| 11.5 | **[Leader]** Ghép nối data thống kê giữa BE & FE | @Unknown4505 | | | `[x]` — implementation đã merge qua PR #86; real CMS↔Backend↔SQL/Kiosk E2E chưa nghiệm thu; không bao gồm CMS Kiosk Monitoring |

**Leader decision — CMS-DASHBOARD-COUNT-01 (updated 14/11/2026):** Low Stock KPI dùng toàn bộ response Backend; preview tối đa 10 và sắp xếp `AvailableStock ASC, BookId ASC`; ngưỡng giữ nguyên `AvailableStock <= 5`. PR #100 exact HEAD `22915901264a0fdb0c4b1dfe588621ef530bd3ce` đã merge qua `322a9f5e`; targeted QA xác nhận nhãn **“Xem sách tồn thấp”**, route `/Inventory/Stock?lowOnly=true`, checkbox/filter API và luồng mặc định `lowOnly=false`. Ca dữ liệu 5 items `CMS-LOWSTOCK-05` vẫn **RETEST REQUIRED**; trạng thái đóng Issue [#92](https://github.com/Unknown4505/Library-System/issues/92) được xử lý riêng, không suy ra từ merge.

**PR #64 Reports note — MERGED:** Backend Revenue không thiếu: `GET /api/reports/revenue` và `GET /api/reports/top-books` **IMPLEMENTED**. PR #64 merge commit `3253d64` chứa FE validation/normalization, recovery, Top Books independence và AJAX rollback; Task 11.3 implementation hoàn thành. Real CMS↔Backend↔SQL E2E vẫn phải chạy riêng.

**CMS-REPORTING-01 — IMPLEMENTED / FINAL E2E PENDING (Leader):** mở rộng ReportService/Repository và CMS thành analytics tháng/quý/năm cho Sales, Product, Inventory, Member, Promotion và HR; Dashboard/Reports dùng chung module config-driven. Legacy revenue/top-books vẫn giữ. Release build và targeted disposable-SQL 9/9 PASS; browser visual QA được Leader yêu cầu SKIP nên không được ghi full E2E PASS. Contract/evidence: [Docs 16](16-cms-reporting-contract.md).

**REVENUE-NEGATIVE-01 + POLICY-REV-01 — APPROVED / MERGED VIA PR #86 (updated 13/11/2026):** Paid Order hợp lệ phải có `TotalAmount > 0`; monthly Revenue/TotalOrders không âm. Leader đã APPROVE snapshot-authoritative mismatch classification: initial snapshot phân loại reconciliation, còn current persisted amount đã khóa guard nhánh Paid. PR #86 exact HEAD `c341077b922cdba67ebc0ed0eae7ef924dbc90a2` đã merge qua `a971bc0`, giữ Users và Revenue/POLICY behavior. Full CMS/Kiosk E2E chưa chạy, không có migration/constraint mới; merge và targeted QA không thay thế E2E.

### MODULE 12: KIỂM THỬ, BÁO CÁO & ĐÓNG GÓI
| # | Công việc | Leader | BE (@thien33) | FE (@lehuukhang) | Trạng thái |
|---|---|:---:|:---:|:---:|:---:|
| 12.1 | **[Leader]** Kịch bản Test End-to-End toàn luồng | @Unknown4505 | | | `[ ]` |
| 12.1.1 | Kiểm thử E2E Checkout → Paid → Receipt API → Kiosk hiển thị và xuất PDF (Issues #28, #29) | @Unknown4505 | <br> | <br> | `[ ]` |
| 12.2 | **[Leader]** Vẽ Sơ đồ Context Diagram, BFD, DFD | @Unknown4505 | | | `[ ]` |
| 12.2.1 | **[Leader]** Đồng bộ BFD/DFD/ERD/Class Diagram current/target và sửa DG-01…DG-08; PNG sẽ được Leader vẽ/xuất lại sau | @Unknown4505 | | | `[ ]` |
| 12.3 | **[Leader]** Vẽ ERD Database | @Unknown4505 | | | `[x]` |
| 12.4 | Viết Báo cáo Word Đồ án cuối kỳ | @Unknown4505 | @thien33 | @lehuukhang | `[ ]` |

---

## 3. Tổng hợp khối lượng công việc

| Thành viên | Số đầu việc chính | Chức năng (Modules) phụ trách |
|---|---|---|
| **@Unknown4505** | ~27 | Base Config (Entities, DbContext, Migrations, Middleware, Swagger), CMS Sách |
| **@thien33** | ~22 | Code Controller/Service (Logic), Điểm thưởng, Thanh toán SePay, Webhook |
| **@lehuukhang** | ~29 | Thiết kế UI Kiosk, Xử lý giao diện CMS Quản lý tồn kho & Doanh thu |

### Ghi chú nghiệm thu cập nhật 2026-10-11

### Handoff Receipt cập nhật 2026-10-16

- **Task 5.6 / Issue #28 — @thien33:** **[x] MERGED / BACKEND QA PASS** — Receipt API ban đầu merge qua PR #35; snapshot/legacy mapping được hoàn thiện trong PR #52. Targeted QA đã xác nhận 200/404/409, privacy, snapshot/idempotent GET và legacy compatibility.
- **Task 8.2.1 / Issue #29 — @lehuukhang:** **[x] MERGED / TARGETED QA PASS — PR #40** — Receipt UI, Mock Printer và QuestPDF dùng cùng `ReceiptDto`; network/404/409, lifecycle và PDF retry đã được targeted QA. WPF visual/UI E2E vẫn **NOT RUN**.
- **Task 12.1.1 — @Unknown4505:** E2E trên SQL QA disposable và SePay test mode. Nếu thiếu SQL/SePay/endpoint thì ghi `BLOCKED — ENV`, không mô phỏng rồi tự báo PASS.
- #19/#20 đã closed/completed và PR #26 đã merge; không mở lại. Chi tiết file ownership, acceptance và draft comment ở `12-workflow-handoff-and-scope.md`.
- **Handoff cập nhật 12/11/2026:** [Issue #60](https://github.com/Unknown4505/Library-System/issues/60) BE-01 của `@thien33` đã **MERGED / INDEPENDENT QA PASS** qua PR #83; BE-02 đã **MERGED / INDEPENDENT TARGETED QA PASS** qua PR #84. PR #68 là evidence lịch sử và đã **CLOSED WITHOUT MERGE**, không phải accepted source. Issue #60 vẫn OPEN do FE/Kiosk và final E2E acceptance chưa hoàn tất. #66 Backend đã merge qua PR #85 exact HEAD `49ce68f3c274b0f5092be76016c1652bc988576c`, merge commit `3503737d52245378cbeafab6c7f3cd1aff179126`; `USER-MGMT-BE02-01` vẫn là quyết định riêng cho Users và CMS E2E còn pending. [#61](https://github.com/Unknown4505/Library-System/issues/61) giữ các acceptance FE/Kiosk còn lại; [#65](https://github.com/Unknown4505/Library-System/issues/65) **CLOSED — NOT PLANNED**.
- **Salary APPROVED DESIGN (HR-DEC-01/02/03):** PayYear 2000..2100; Admin xem all và pay; Manager/Staff chỉ xem own Paid qua JWT→Employee; Backend enforce công thức NetSalary, confirmation revision, CAS atomic Paid và immutable Paid. BE+FE **INTEGRATED / NOT MERGED**; targeted/SQL PASS, full E2E còn pending; migration giữ nguyên.

### Mini HR Backend — Leader implementation status

| Task | Owner | Backend status | QA / remaining dependency |
|---|---|---|---|
| Employee CRUD/status | `@Unknown4505` | **IMPLEMENTED IN BRANCH** | Admin-only; duplicate/validation targeted tests PASS; HTTP/SQL acceptance pending |
| WorkShift/Assignments/finalize | BE `@Unknown4505`; FE `@lehuukhang`; remediation Leader | **INTEGRATED / NOT MERGED** | Atomic replacement/finalize; inactive historical row được giữ read-only; timezone/early-finalize policy approval remains |
| Salary Draft/Paid/own Paid | BE `@Unknown4505`; FE `@lehuukhang`; remediation Leader | **INTEGRATED / NOT MERGED** | Server snapshots, confirmation revision, CAS atomic Pay; targeted/SQL concurrency PASS; full E2E pending |
| POS assignment + Order snapshot | BE `@Unknown4505`; FE `@lehuukhang`; remediation Leader | **INTEGRATED / NOT MERGED** | Policy endpoint phân biệt legacy/strict; Backend vẫn validate missing/invalid assignment; strict rollout pending |
| Kiosk identity + responsibility | `@Unknown4505` | **IMPLEMENTED IN BRANCH / GATED** | Per-device config secret; production credential lifecycle and strict rollout pending Leader approval |
| Receipt employee fields | `@Unknown4505` | **IMPLEMENTED IN BRANCH** | Nullable legacy-safe contract; Khang must remove CashierName override and render server snapshot |
| Employee/Shift/Salary/POS/Kiosk UI | `@lehuukhang`; remediation Leader | **IMPLEMENTED ON INTEGRATION BRANCH / E2E PENDING** | CMS Employees/Shifts/Salary/POS và WPF identity/receipt đã có source; Kiosk không có dropdown nhân viên |

### Handoff Kiosk Advertising & Navigation — flow và Contract V1 đã duyệt (2026-10-21)

Chỉ dùng Issue #37 cho Backend Advertising và #38 cho Frontend Advertising/Navigation; #29 tiếp tục giữ riêng Receipt UI/PDF. Backend #37 đã merge; FE #38 tại PR #54 HEAD `9431b33` đã **IMPLEMENTED / TARGETED QA VERIFIED**. Final WPF visual/real-API integration smoke vẫn **BLOCKED — INTEGRATION EVIDENCE INCOMPLETE**.

| Nhãn dự kiến | Phân loại | Owner | Dependency | Acceptance chính | Trạng thái |
|---|---|---|---|---|---|
| FE — Kiosk Idle Advertising ([#38](https://github.com/Unknown4505/Library-System/issues/38)) | NEW FEATURE | `@lehuukhang` | Backend #37 đã merge; FE phải dùng API thật | Startup vào Idle Ads; DTO/message/null/empty/partial xử lý theo docs 04; touch sang `SearchPage`; inactivity 60s chỉ tại Search; slideshow 8s configurable; cache/retry/timer cleanup; không gián đoạn giao dịch | **IMPLEMENTED / TARGETED QA PASS — PR #54 HEAD `9431b33`; FINAL UI/E2E BLOCKED** |
| FE — Receipt Navigation UX Change ([#38](https://github.com/Unknown4505/Library-System/issues/38)) | UX CHANGE, không phải regression so với thiết kế cũ | `@lehuukhang` | Receipt UI/PDF #29 đã merge; tránh regression | Chỉ sau `Paid` và hoàn tất Receipt; giữ mốc 5s hiện hành; clear session/cart; về `SearchPage`; không cancel Paid; sau 60s Search inactivity mới về Idle Ads | **IMPLEMENTED / TARGETED QA PASS — PR #54 HEAD `9431b33`; PAID E2E BLOCKED** |
| BE Advertising API ([#37](https://github.com/Unknown4505/Library-System/issues/37)) | IMPLEMENTED | `@thien33` | Contract V1 đã được Leader duyệt; phối hợp #38 | Endpoint/wrapper/auth/DTO đúng contract; new arrivals/best sellers đúng rule; message/error/empty/partial/503; không thêm schema `Advertisements` | **[x] MERGED / BACKEND TARGETED QA PASS — PR #52, merge `e537971`** |

Rule QA: chỉ đánh dấu `[x]` khi toàn bộ scope tương ứng có evidence PASS, acceptance hoàn thành và dependencies đã thỏa mãn. Nếu chỉ một subtask PASS thì cập nhật subtask, không đánh dấu toàn feature. #37 chỉ sửa Backend; #38 chỉ sửa Kiosk FE; #29 giữ riêng Receipt UI/PDF và phải phối hợp file ownership với #38.

- [x] **PR #54 implementation + targeted QA:** initialization/binding, cache/empty response, retry, Search-only inactivity eligibility, promotion expiry, rotation/double-advance, timer cleanup/re-entry và Receipt → Search cleanup đã PASS tại HEAD `9431b33` (final delta 7/7 PASS; Debug/Release PASS).
- [x] **Real Advertising API connectivity:** Backend `main` có #37; smoke read-only trả HTTP 200 `SUCCESS` với key hợp lệ và 401/403 khi thiếu/sai key. Test data tại thời điểm smoke chỉ có một OrderDiscount, chưa đủ evidence UI ba nhóm.
- [ ] **Final WPF visual/real-API integration:** BLOCKED do Computer Use bị dừng trước khi thu screenshot/timeline; chưa nghiệm thu slideshow thật, Search inactivity 60 giây và stability loop.
- [ ] **Paid → Receipt/PDF → Search E2E:** BLOCKED do chưa có payment sandbox/real Paid evidence; không dùng targeted mock để đánh dấu E2E PASS.

- **4.5 giữ chưa hoàn thành:** Baseline `9bfe52d` có list lọc `IsActive`; barcode được `BookService.GetBookByBarcodeAsync()` chặn khi inactive; chỉ GET detail theo ID chưa chặn. PR #90 đã thêm controller guard nhưng Issue #94 vẫn OPEN, chưa có targeted HTTP regression/WPF E2E; không mô tả barcode là bug chưa sửa.
- **5.5 giữ chưa hoàn thành:** Đã chạy bộ test trên SQL Server Express local bằng database cô lập. Constraints, rollback, concurrent last-copy, cancel và promotion+100 điểm PASS; duplicate webhook, 4 validation điểm và OrderCode uniqueness FAIL. Checkout idempotency/cleanup race vẫn BLOCKED bởi Issue #19/#20.
- **7.3 giữ chưa hoàn thành:** Contract xác thực SePay phải được đối chiếu chính xác với cấu hình/tài liệu gateway và regression theo Issue #20; static code review không phải runtime evidence.
- **7.6 implementation hoàn thành, E2E pending:** Timer polling 3s đã tự chuyển Paid → Receipt và có cancel/reconcile/cleanup; chưa có SePay Test Mode/Paid/Receipt full-flow E2E.
- **9.1 giữ chưa hoàn thành:** BOOKS-RBAC-01 đã chốt Admin-only và PR #90 đã merge code bảo vệ Books writes, upload guards, inactive-ID guard, `#if DEBUG` cho `test-error`. #93 còn magic-byte + HTTP RBAC/upload QA; #94 còn active/inactive Admin/Kiosk regression; #95 yêu cầu xóa route hẳn và Release verification.
- **11.5 implementation hoàn thành, E2E pending:** Revenue/Top Books Backend và CMS integration đã merge; `REVENUE-MONTHLY-01`, `REVENUE-NEGATIVE-01`, `POLICY-REV-01` đã duyệt. Leader-owned runtime CMS↔BE↔DB/Kiosk chưa chạy; CMS Kiosk Monitoring OUT OF SCOPE.
- **12.1 giữ chưa hoàn thành:** Kế hoạch và kết quả component SQL đã cập nhật tại docs/11-end-to-end-test-plan.md; chưa chạy E2E đầy đủ với Kiosk WPF và SePay Test Mode.
- **12.2 giữ chưa hoàn thành:** Artifact BFD/DFD 0/1/2 tồn tại trong `diagram/`; BFD và DFD Level 1 cùng bảy nhóm chức năng, DFD Level 2 khớp luồng checkout/payment. DFD Level 1 còn thiếu data store/luồng xác thực `Users` và bộ sơ đồ chưa phân biệt rõ chức năng đã triển khai với phần Planned/BLOCKED.
- **12.3 giữ trạng thái hoàn thành:** ERD đã được đối chiếu có đúng 17 entity, không thêm bảng ngoài model và có quan hệ nullable `Kiosks.AreaId -> Areas.AreaId` đúng cấu hình `SET NULL`.

### Backend Dependencies — đồng bộ 2026-11-11

| Feature | BE Owner | Issue | Backend status | FE dependency |
|---|---|---|---|---|
| #60 BE-01 Extended Search | `@thien33` | [#60](https://github.com/Unknown4505/Library-System/issues/60) | **[x] MERGED / INDEPENDENT QA PASS — PR #83, merge `eeb5ceed`, 8/8 PASS** | Backend dependency đã có trên `main`; Kiosk Search trong [#61](https://github.com/Unknown4505/Library-System/issues/61) vẫn còn physical camera/WPF/real integration acceptance |
| #60 BE-02 Controlled Barcode Modification | `@thien33` | [#60](https://github.com/Unknown4505/Library-System/issues/60) | **[x] MERGED / INDEPENDENT TARGETED QA PASS — PR #84, merge `7edf343`** — `BOOK-BARCODE-BE02-01` | Direct cutover qua `POST /api/books/{id}/change-barcode`; Admin-only; giữ BookId; không alias/schema; Backend dependency đã có trên `main`, FE/Kiosk acceptance còn riêng |
| #65 Monitoring | — | [#65](https://github.com/Unknown4505/Library-System/issues/65) | **OUT OF SCOPE / CLOSED — NOT PLANNED**; không yêu cầu GET list/summary | Không phải FE/BE dependency bắt buộc; phần Monitoring trong PR [#64](https://github.com/Unknown4505/Library-System/pull/64) cần loại/tách khỏi scope chính |
| #66 BE-01 Users Read | `@thien33` | [#66](https://github.com/Unknown4505/Library-System/issues/66) | **[x] MERGED — PR #85, merge `3503737`**; PR #68 historical QA evidence đã CLOSED WITHOUT MERGE | CMS E2E chưa nghiệm thu; Backend merge không thay thế cross-layer acceptance |
| #66 BE-03 Auth/Security | `@thien33` | [#66](https://github.com/Unknown4505/Library-System/issues/66) | **[x] TARGETED QA PASS** — Admin auth, JWT 401/403, DTO secrecy, read-only GET, login/inactive-login regression | Không suy rộng thành full security regression PASS |
| #66 BE-02 Users CRUD | `@thien33` | [#66](https://github.com/Unknown4505/Library-System/issues/66) | **[x] IMPLEMENTED / MERGED — PR #85, merge `3503737`** | Admin-only Create, Update FullName/Role, Activate/Deactivate, Reset Password; giữ nguyên `USER-MGMT-BE02-01`; không suy ra CMS E2E PASS |
| Revenue Reports | `@thien33` | Existing implementation; [#71](https://github.com/Unknown4505/Library-System/issues/71) hardening | **PR #86 MERGED — `a971bc0`; POLICY-REV-01 APPROVED** | FE monthly/negative/unavailable đã merge qua PR #64; Leader full E2E chưa nghiệm thu |
| CMS pagination Backend | `@thien33` | [#121](https://github.com/Unknown4505/Library-System/issues/121) | **OPEN / NOT IMPLEMENTED** — contract 10 items/trang | Dependency của management lists #123; thống nhất owner endpoint để không làm trùng |
| CMS pagination Frontend | `@lehuukhang` | [#122](https://github.com/Unknown4505/Library-System/issues/122) | **OPEN / NOT IMPLEMENTED** | Shared component/filter/page state cho #124 |
| CMS Soft Delete Backend | `@thien33` | [#123](https://github.com/Unknown4505/Library-System/issues/123) | **FOUNDATION IMPLEMENTED / BUSINESS LOGIC & API PENDING / QA PENDING** | Foundation entity/config/migration/shared DTO đã có; Thiện cung cấp management list + status/legacy guards cho FE #124 |
| CMS Soft Delete Frontend | `@lehuukhang` | [#124](https://github.com/Unknown4505/Library-System/issues/124) | **APPROVED / NOT IMPLEMENTED / QA PENDING** | Phụ thuộc #123 và shared pagination #122; không tự sửa BE/SQL |

### Corrective findings — audit baseline `main@9bfe52d`, synchronized after PR #100

| Finding | Owner / priority | Issue | Verified status | Acceptance gate |
|---|---|---|---|---|
| CMS Users real API integration | `@lehuukhang` / P0 | [#91](https://github.com/Unknown4505/Library-System/issues/91) | **[x] IMPLEMENTED / MERGED — PR #100, merge `322a9f5e`; targeted QA 28/28 PASS** | Backend/SQL integration smoke và full CMS E2E chưa chạy; không giao lại Backend, không suy ra E2E PASS và không tự động đóng issue |
| Dashboard Low Stock link | `@lehuukhang` / P1 | [#92](https://github.com/Unknown4505/Library-System/issues/92) | **[x] IMPLEMENTED / MERGED — PR #100, merge `322a9f5e`; label/route/filter targeted PASS** | `CMS-LOWSTOCK-05` còn RETEST REQUIRED; KPI toàn bộ, preview tối đa 10 và ngưỡng `AvailableStock <= 5` giữ nguyên |
| Books RBAC + upload hardening | `@thien33` / P0 | [#93](https://github.com/Unknown4505/Library-System/issues/93) | **BOOKS-RBAC-01 APPROVED — Admin-only**; PR #90 có authorization + size/extension/MIME/UUID guards | **OPEN / MAGIC-BYTE + HTTP QA REQUIRED**; Admin 2xx, Staff/Manager 403, anonymous 401 |
| Inactive GET detail by ID | `@thien33` / P1 | [#94](https://github.com/Unknown4505/Library-System/issues/94) | Baseline leak chỉ ở detail ID; barcode service đã chặn; PR #90 thêm controller guard | **OPEN / TARGETED REGRESSION REQUIRED** cho ID và bảo toàn barcode |
| Production `test-error` endpoint | `@thien33` / P1 | [#95](https://github.com/Unknown4505/Library-System/issues/95) | Baseline public; PR #90 mới bọc `#if DEBUG` | **OPEN / REMOVE ROUTE + RELEASE HTTP VERIFY REQUIRED**; chuyển middleware check sang automated test |

**Scope boundary:** Issue #61 chỉ bao gồm Kiosk WPF. CMS Reports/User Management trong PR #64 không tự trở thành scope #61 và cần tách hoặc có Leader approval; CMS Kiosk Monitoring đã OUT OF SCOPE / NOT REQUIRED và không được dùng làm Backend blocker. `@lehuukhang` không tự sửa Backend/SQL để unblock FE; `@thien33` chỉ handoff route/DTO/evidence còn hiệu lực qua #60/#66 trước khi claim cross-layer PASS.

**Leader decision — USER-MGMT-BE02-01 (2026-11-04):** Duyệt `@thien33` triển khai BE-02 trong PR riêng, Admin-only: tạo User; sửa `fullName`/`role`; activate/deactivate; reset password. Không đổi username, không hard-delete, không thêm `Email`/`CreatedAt`/migration. Cấm self-deactivate và khóa Admin active cuối cùng; username unique case-insensitive/concurrency-safe; password tối thiểu 8 ký tự có hoa/thường/số, phải hash và không được trả/log. Backend implementation đã merge qua PR #85 và Issue #66 CLOSED; CMS integration/acceptance được theo dõi riêng tại #91, không suy rộng Backend merge thành CMS E2E PASS.

**Leader decision — BOOK-BARCODE-BE02-01 (2026-11-08):** Duyệt `@thien33` triển khai Issue #60 BE-02 trong PR riêng theo **direct cutover có kiểm soát**. Endpoint `POST /api/books/{id}/change-barcode` nhận `newBarcode` và `reason`, chỉ Admin; giữ nguyên `BookId`, không Barcode Alias/PreviousBarcode và không migration/schema. Bắt buộc trim/validate mã `1..50`, uniqueness do application check + DB unique index, chặn khi `ReservedQuantity > 0`, conditional atomic update chống race, safe `400/404/409`, structured audit actor/old/new/reason/time/correlation và `requiresLabelReprint=true`. Order/Payment/Inventory/ProductDiscount tiếp tục tham chiếu BookId; mã cũ không còn resolve sau cutover. Rollback dùng cùng endpoint và vẫn chịu mọi conflict rule. PR #84 đã independent targeted QA PASS và **MERGED** vào `main` ngày 2026-11-11 qua `7edf343f6456091ec326c8646869f6ad5ab8a08b`. Không sửa `UpdateBookDto`, Kiosk/CMS UI, lịch sử giao dịch hoặc historical PR #68 trong scope này; merge Backend không thay thế FE/Kiosk/full E2E.

---

### Handoff ProductDiscount V7.1 — BACKEND MERGED / QA PASS

| Workstream | Owner | Scope | Acceptance | Trạng thái |
|---|---|---|---|---|
| Leader domain/schema/shared DTO/docs | Leader | Snapshot properties, EF mapping, CRUD/Checkout/Receipt DTO contract, stacking rules, migration gate và QA contract | Build + serialization/schema consistency; không sửa runtime calculation | **READY FOR REVIEW / MIGRATION READY** |
| BE-01 Promotion CRUD | `@thien33` | Persist OrderDiscount/ProductDiscount, validation, PUT replace-all, auth/message | Transactional replace, no duplicate BookId, type/detail consistency | **[x] MERGED / QA PASS — PR #52** |
| BE-02 Promotion calculation & Checkout | `@thien33` | Kiosk best benefit/tie-break, POS manual, points, zero-payable rollback, snapshot persistence | SQL/contract tests cho totals, stock, points và QR amount | **[x] MERGED / QA PASS — PR #52** |
| BE-03 Receipt API | `@thien33` | Snapshot-first mapping và legacy fallback | Paid-only receipt, không recalculate, regression #28 | **[x] MERGED / QA PASS — PR #52** |
| FE-01 CMS Promotion Management | `@lehuukhang` | Chọn type, OrderDiscount, nhiều ProductDiscount book rows | Backend-authoritative validation/message; không hardcode | **[x] IMPLEMENTED / TARGETED QA PASS — PR #58 HEAD `054d5f1`; MERGE PENDING; BROWSER UI NOT RUN** |
| FE-02 Kiosk/POS Promotion Display | `@lehuukhang` | Hiển thị promotion/totals/item breakdown từ Backend | Không tự tính final price; xử lý loading/empty/error | **[x] IMPLEMENTED / TARGETED QA PASS — PR #58 HEAD `054d5f1`; MERGE PENDING; CROSS-LAYER E2E #48 NOT RUN** |
| FE-03 Receipt/PDF | `@lehuukhang` | Promotion metadata và line discount từ Receipt API | Không dùng cart local; regression #29 | **[x] MERGED / TARGETED QA PASS — PR #40; UI E2E NOT RUN** |
| Integration QA | Leader | Contract, SQL, E2E, legacy, cancel/stock/points/payment regression | Evidence thật trước khi mở quảng cáo ProductDiscount | **[x] BACKEND TARGETED QA PASS — HEAD `f7634a0`, merged `e537971`** |

Dependencies: BE-01 → BE-02 → BE-03; FE-01 phụ thuộc BE-01; FE-02 phụ thuộc BE-02; FE-03 phụ thuộc BE-03/#28/#29. Advertising #37/#38 chỉ được mở ProductDiscount sau Checkout E2E PASS.

**PR #58 final targeted retest (28/10/2026):** 9/9 executions PASS tại HEAD `054d5f151f96da611de046cb16f1e5c954a2fe2c`. Đã xác nhận nested OrderDiscount/ProductDiscount qua `CmsPosApi`, POS không gợi ý ProductDiscount chỉ từ subtotal, Kiosk chặn payable `<= 0`, và checkout dương giữ nguyên totals/item breakdown từ Backend. CMS/Kiosk Debug và Kiosk Release build PASS; `git diff --check` PASS. Đây không phải browser UI PASS hoặc cross-layer E2E #48; PR #58 vẫn chờ merge.

## 4. Lưu ý Phụ thuộc & Trình tự thực hiện (Dependencies)

Để đảm bảo dự án diễn ra đúng tiến độ, tránh việc thành viên này "ngồi chơi" chờ thành viên khác, toàn bộ team phải tuân thủ nghiêm ngặt **Luồng tuần tự (Sequential)** và **Luồng song song (Parallel)** dưới đây:

### 4.1 Luồng tuần tự (Bắt buộc phải đợi nhau)

Luồng nghiệp vụ lõi phải được xây dựng theo đúng thứ tự (Module trước làm nền tảng cho Module sau):

```text
[M0] Setup & Database (Leader)
      │
      ├──> [M1, M2] Core API Sách & User (BE) 
      │           │
      │           └──> [M5] API Checkout & Giữ kho (BE)
      │                       │
      │                       └──> [M7] Webhook Thanh toán (BE)
      │
      └──> [M3, M4] Kiosk UI Điều hướng & Tra cứu (FE)
                  │
                  └──> [M6] Kiosk Checkout UI & Polling (FE)
                              │
                              └──> [M8] Tích hợp phần cứng Kiosk (FE)
```
*Ghi chú: [M9, M10, M11] CMS Web có thể bắt đầu làm bất cứ lúc nào sau khi [M0] hoàn thành.*

### 4.2 Luồng song song (Quy tắc Vàng - KHÔNG ĐỢI NHAU)

- **Frontend (@lehuukhang)** KHÔNG CẦN CHỜ **Backend (@thien33)** viết xong API. 
- Ngay khi `M0` chốt xong Database và API Contract (ở file `04-api-reference.md`), FE phải lập tức thiết kế WPF và CMS MVC bằng **Dữ liệu giả (Mock Data/Fake JSON)**. 
- BE (@thien33) cứ code API và tự test độc lập bằng Postman.
- **[QUAN TRỌNG] Tích hợp:** Sau khi BE xong API và FE xong UI, **Leader (@Unknown4505)** sẽ là người hỗ trợ "Ráp" hai mảnh này lại với nhau (gọi HttpClient, map DTO, test URL, fix CORS).

---

### 5. QUY TẮC LƯU TRỮ VÀ XỬ LÝ ĐƯỜNG DẪN ẢNH (Image URL)
Để tránh tình trạng lỗi đường dẫn (Conflict 404) khi các thành viên (nhất là FE Khang và BE Thiện) pull code của nhau về máy tính cá nhân:
1. **Lưu database (Entity `Book.ImageUrl`):**
   - **Tối kỵ:** KHÔNG ĐƯỢC lưu đường dẫn tuyệt đối (VD: `C:/images/demen.jpg` hay `https://localhost:7111/uploads/...`).
   - **Bắt buộc:** Chỉ lưu đường dẫn tương đối, luôn bắt đầu bằng `/uploads/`. VD: `/uploads/books/demen.jpg`.
2. **Thư mục chứa ảnh vật lý (wwwroot):**
   - Đã cấu hình `app.UseStaticFiles()` trong API.
   - Thư mục vật lý nằm tại: `BookKiosk.API/wwwroot/uploads/books/`. (Đã tạo sẵn file `.gitkeep` để ae clone về tự có folder này).
3. **Khi FE hiển thị ảnh:**
   - Kiosk UI hoặc CMS chỉ cần ghép Base URL của API với đường dẫn trong DB. 
   - VD: `<img src="https://localhost:7111" + book.ImageUrl />`

