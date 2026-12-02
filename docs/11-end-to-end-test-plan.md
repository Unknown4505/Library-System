# Kế hoạch kiểm thử End-to-End — BookKiosk

> **Mini HR CMS remediation evidence (c8, 01/12/2026):** tách CREATE/EDIT/READ-ONLY cho WorkShift, đổi WorkedHours thành giờ/phút, làm rõ dirty/save/finalize guards và đồng bộ giao diện ba trang CMS. Build Debug/Release PASS; `MiniHrBackendTests` **33/33 PASS**; SQL disposable `MiniHrSqlAcceptanceTests` **12/12 PASS**; toàn bộ Backend + SQL **175/175 PASS**. SQL mới chứng minh ba lần create tạo ba WorkShiftId riêng, update ca B không đổi A/C và assignment ca A còn nguyên; fixture tự cleanup database QA. Theo chỉ đạo Leader, browser/visual acceptance và screenshot **NOT RUN / LEADER TO VERIFY**; vì vậy không ghi Browser PASS, UI PASS hay full E2E PASS. Quy tắc rounding tổng quát ngoài minute granularity và production strict rollout vẫn PENDING.

> **Mini HR consolidated integration evidence (2026-12-01):** nhánh `feat/leader-mini-hr-final` hợp nhất PR #118/#119 và remediation cross-layer. Targeted Backend/CMS contract Release **36/36 PASS**; SQL disposable **11/11 PASS**; nhóm `OrdersRazorRenderTests|DashboardIntegrationTests` từng có 8 baseline failure nay **21/21 PASS** khi chạy ngoài sandbox. Full repository Release **258 PASS / 41 SKIP / 0 FAIL**; skip là các suite opt-in cần SQL/Kestrel/config riêng, trong đó SQL Mini HR đã được chạy độc lập. Đây vẫn không phải browser/WPF/physical-device E2E hoặc production acceptance. [Ma trận](13-mini-hr-shift-salary-pos-kiosk-design.md).

| Targeted test group | Evidence | Status |
|---|---|---|
| Employee normalization/null/duplicate, inactive settlement; inactive assignment history | `MiniHrBackendTests` + CMS contract tests | TARGETED PASS — thuộc tổng 36/36 |
| Overnight interval, Start=End, assignment invariants, shift-hour/overlap/Paid guards | `MiniHrBackendTests` + SQL acceptance | INDEPENDENT TARGETED PASS; early-finalize policy PENDING |
| Full-time, part-time rounding, stale Draft, Pay races | Unit + disposable SQL | INDEPENDENT TARGETED PASS; rounding POLICY APPROVAL PENDING |
| Kiosk wrong secret/exact assignment; POS strict missing/invalid assignment; receipt snapshot | Unit + disposable SQL | INDEPENDENT TARGETED PASS |
| SQL migration/apply/rollback/reapply + concurrency + cleanup | `BOOKKIOSK_QA_SQL_MASTER` → `MSI\SQLEXPRESS02` disposable database | PASS — 11/11 SQL tests; fixture cleanup |
| CMS/WPF integration and full flow | Source PR #119 đã hợp nhất; runtime browser/WPF chưa nghiệm thu | IMPLEMENTED / FULL E2E PENDING |
| Existing Backend regression khả dụng | 122 PASS, 39 SKIP khi SQL opt-in không set | PASS trong phạm vi khả dụng; upload-security source compile sau restore assets |
| Baseline CMS regression subset | `OrdersRazorRenderTests|DashboardIntegrationTests` | PASS — 21/21 trên nhánh tích hợp; không thay thế full repository run |
| Full repository Release regression | Không bật các fixture opt-in | PASS — 258 passed, 41 skipped, 0 failed; skip phải được giải thích theo từng environment gate |

## 1. Phạm vi và nguyên tắc

Tài liệu này là kế hoạch thực thi Task 12.1. Việc có test plan không đồng nghĩa đã runtime-test. Chỉ chuyển một ca sang PASS khi có log API, đối chiếu SQL Server và bằng chứng UI tương ứng.

- Môi trường: Windows, API ASP.NET Core chạy Development, Kiosk WPF cấu hình RealApi, SQL Server test riêng và SePay Test Mode/sandbox.
- Không dùng Production DB, API key, webhook secret hoặc tài khoản ngân hàng thật.
- Mỗi lần chạy dùng tiền tố dữ liệu `E2E-<run-id>`; ghi lại OrderId, OrderCode và ReferenceCode.
- Trước khi chạy: apply toàn bộ migration, xác nhận constraints tồn kho, cấu hình KioskId tồn tại và giữ backup/test database có thể xóa.
- Trạng thái ban đầu của mọi ca dưới đây là **BLOCKED** cho tới khi đủ endpoint của Issue #19/#20, PR #11 được tích hợp và môi trường runtime sẵn sàng.

## 2. Ma trận kịch bản

| ID | Kịch bản | Preconditions và test data | Các bước | Expected DB | Expected UI/API | Cleanup | Trạng thái |
|---|---|---|---|---|---|---|---|
| E2E-01 | Happy path Kiosk | Book A active, stock 3/reserved 0; KioskId hợp lệ; member không bắt buộc | Search A → add cart → checkout → quét QR sandbox → polling → receipt | Một Order Pending rồi Paid; Reserved +1 rồi về 0; Stock còn 2; một PaymentTransaction | Search/checkout wrapper hợp lệ; polling Paid; receipt khớp Order/OrderDetails | Xóa dữ liệu theo run-id hoặc restore DB test | BLOCKED BE/FE/ENV |
| E2E-02 | Promotion + 100 điểm | Member có >=100 điểm; promotion fixed amount active; Book đủ kho | Lookup member → chọn 100 → checkout → thanh toán sandbox | PointsUsed=100; DiscountAmount đúng promotion; TotalAmount = SubTotal - DiscountAmount - 100000; điểm chỉ cập nhật một lần | UI không tính trùng hai loại giảm; receipt khớp DB | Xóa order/point/payment test và reset member | BLOCKED BE/FE/ENV |
| E2E-03 | Hết kho/concurrency | Book B stock 1/reserved 0; hai Kiosk/client | Hai checkout đồng thời cùng quantity 1 | Chỉ một Order được reserve; 0 <= Reserved <= Stock | Một client nhận success; client còn lại nhận 409, không fallback mock | Cancel order thắng và xác nhận reserve về 0 | BLOCKED ISSUE #19/ENV |
| E2E-04 | Barcode không tồn tại | Barcode ngẫu nhiên không có trong DB | Quét barcode | Không thay đổi DB | 404 wrapper; UI báo không tìm thấy, cart không đổi | Không cần | BLOCKED FE/ENV |
| E2E-05 | API offline | RealApi bật; dừng API sau khi vào Home | Search/lookup/checkout khi mất mạng | Không tạo order local/DB | UI báo lỗi mạng và cho retry; tuyệt đối không tự chuyển Mock/Cancelled/Paid | Khởi động lại API | BLOCKED FE/ENV |
| E2E-06 | SePay Test Mode | Pending order, sandbox credential và webhook contract đã xác nhận | Thanh toán đúng amount/content qua test mode | Một transaction unique; Order Paid; kho/điểm đổi đúng một lần | Polling Paid và receipt hiện ra | Xóa dữ liệu sandbox/test DB | BLOCKED ISSUE #20/ENV |
| E2E-07 | Sai số tiền | Pending order; webhook test có amount khác TotalAmount | Gửi qua SePay Test Mode theo contract thật | PaymentTransaction lưu vết; Order vẫn Pending; kho vẫn reserved | API 200 theo webhook policy; Kiosk báo chờ hỗ trợ, không in receipt | Cancel/cleanup order và nhả reserve | BLOCKED ISSUE #20/ENV |
| E2E-08 | Duplicate webhook | Pending order; cùng ReferenceCode | Phát lại webhook đồng thời hai lần | Chỉ một PaymentTransaction/tác dụng thanh toán; Stock/points đổi một lần | Cả retry xử lý idempotent; trạng thái cuối Paid | Xóa dữ liệu test | BLOCKED ISSUE #19/#20/ENV |
| E2E-09 | Timeout | Pending order không thanh toán; timeout config test ngắn | Chờ cleanup worker | Order Cancelled; Reserved giảm đúng quantity; Stock không đổi | Polling nhận Cancelled, không in receipt | Xóa order test | BLOCKED ISSUE #20/ENV |
| E2E-10 | Cancel đồng thời Paid | Pending order; chuẩn bị webhook đúng | Gửi cancel và webhook gần đồng thời | Chỉ một terminal state hợp lệ; không âm/double release; nếu Paid thì stock trừ một lần, nếu Cancelled thì reserve nhả một lần | API xung đột trả rõ; UI dựa vào trạng thái server | Đối chiếu rồi xóa dữ liệu test | BLOCKED ISSUE #19/ENV |
| E2E-11 | Receipt/PDF mock | Order Paid có nhiều dòng | Gọi receipt → mở mock printer/PDF | Không thay đổi DB; dữ liệu đọc từ Order/OrderDetails | OrderCode, line, giá snapshot, giảm giá, điểm, total đúng; không lộ CostPrice/PII | Xóa file PDF test và dữ liệu DB | BLOCKED BE/FE/ENV |
| E2E-12 | Heartbeat | KioskId tồn tại, worker bật | Chờ ít nhất hai chu kỳ; sau đó gửi Error hợp lệ | LastPingAt UTC tăng; incident được tạo đúng contract | 200 wrapper; CMS/status phản ánh thiết bị khi endpoint tổng hợp có sẵn | Resolve/xóa incident test | BLOCKED FE/ENV |
| E2E-13 | CMS Reports | Có các order Paid/Cancelled nhiều tháng bằng dữ liệu test | Đăng nhập Admin → gọi revenue/top-books | Chỉ Paid được aggregate; không mutate DB | Wrapper typed DTO khớp tổng SQL; non-Admin bị từ chối | Xóa dataset report | BLOCKED AUTH/FE/ENV |

### CMS-REPORTING-01 targeted QA (2026-12-01)

| Gate | Kết quả |
|---|---|
| API/CMS Release build | PASS; chỉ còn NuGet advisory warnings có trước |
| JavaScript syntax | PASS (`node --check analytics.js`) |
| Disposable SQL targeted | PASS 9/9; DB `BookKiosk_QA_*` đã cleanup |
| Legacy reporting regression | PASS 54/54 (`RevenueIntegrityTests`, `ReportApiTests`, `DashboardControllerTests`) |
| Period/invalid/UTC+7/Paid-only/empty | PASS trong targeted scope |
| POS-Kiosk, additive year, product detail | PASS trong targeted scope |
| Browser smoke + screenshot | SKIP theo yêu cầu Leader; manual/full E2E pending |

Không diễn giải targeted PASS thành full module E2E PASS. Test matrix đầy đủ và data limitations nằm tại [Docs 16](16-cms-reporting-contract.md).
| E2E-14 | Security regression | Build Development và Release; key/token đúng/sai | Thử thiếu/sai API key, JWT role sai, F3 ở hai môi trường, maintenance dialog | Không thay đổi DB cho request bị chặn | 401 thiếu key, 403 key sai; F3 Release 404; không có password Production mặc định | Xóa secret test khỏi session, không commit | BLOCKED BE/FE/ENV |

### Kết quả thực thi gần nhất (2026-10-11)

Các kết quả dưới đây bổ sung trường Input, Actual và Owner cho từng Test ID. Component tests chạy trên `c8@8da6d4d`; HTTP smoke test chạy trên merge không commit `origin/main@fbc15a2` + `origin/Khang@d9de651` với SQL Server Express database riêng `BookKiosk_PR11_Smoke_20261011`. Database và worktree tạm đã được xóa sau khi test. Ca nào chưa chạy đủ WPF + SePay vẫn giữ BLOCKED.

| ID | Input thực tế | Actual result | Status | Owner còn lại |
|---|---|---|---|---|
| E2E-01 | HTTP checkout BookId=1, quantity 1, không member | API tạo OrderId=1/`ORD20261011164229`, Pending, QR amount=50.000; reserve 0→1; cancel trả Cancelled và reserve 1→0. Chưa có Paid/receipt/WPF | BLOCKED | Thiện receipt/payment, Khang WPF, Leader E2E Paid |
| E2E-02 | Giá 300.000, promotion 50.000, member dùng 100 điểm | SQL test trả TotalAmount 150.000 đúng một lần; chưa chạy UI/payment | BLOCKED | Leader integration, Thiện #19/#20 |
| E2E-03 | Hai checkout đồng thời, stock 1 | SQL Server PASS: đúng một order và ReservedQuantity=1 | BLOCKED | Leader chạy API/WPF smoke |
| E2E-04 | Barcode `DOES-NOT-EXIST` | HTTP API trả 404 `NOT_FOUND`; chưa chạy thao tác scanner/UI | BLOCKED | Khang/Leader WPF runtime |
| E2E-05 | RealApi khi API offline | Static verified: ApiClient trả NETWORK/TIMEOUT, không fallback Mock; chưa runtime | BLOCKED | Khang/Leader runtime |
| E2E-06 | Pending order, correct amount | Chưa có SePay Test Mode được cấu hình | BLOCKED | Thiện #20, Environment |
| E2E-07 | amountIn lệch TotalAmount | SQL Server PASS: transaction được ghi và order vẫn Pending | BLOCKED | Thiện #20, Leader API/WPF |
| E2E-08 | Hai webhook cùng ReferenceCode đồng thời | FAIL: lần xử lý thứ hai tiếp tục trừ reserve và đụng CK_Books_ReservedQuantity | FAIL | Thiện #19 |
| E2E-09 | Pending order quá timeout | Cleanup/paid race test chưa thể chạy từ branch c8 hiện tại | BLOCKED | Thiện #19/#20 |
| E2E-10 | Cancel và webhook chạy đồng thời | SQL invariant test PASS một lần; chưa chạy qua HTTP/UI | BLOCKED | Leader integration, Thiện #19 |
| E2E-11 | Receipt DTO chứa order metadata và line snapshot | Serialization/security contract PASS; HTTP receipt endpoint trả 404 và WPF vẫn dựng receipt từ cart local | BLOCKED | Thiện receipt, Khang receipt |
| E2E-12 | `kioskId=1`, status Online, API key đúng | HTTP 200; SQL xác nhận `LastPingAt=2026-10-11T09:42:28`, Status=1. PR #11 vẫn fallback KioskId=1; chưa chạy worker đủ hai chu kỳ/incident | BLOCKED | Khang FE-18, Leader WPF/incident runtime |
| E2E-13 | Revenue/top-books typed DTO | DTO serialization PASS; authorization test FAIL vì ReportsController không giới hạn Admin | FAIL | Thiện Backend, Khang CMS |
| E2E-14 | API key thiếu/sai; F3/receipt; maintenance | HTTP thiếu key trả 401, key sai trả 403; F3 và receipt trả 404; PR #11 còn password hardcode; Books POST không JWT vẫn trả 201 | FAIL | Thiện auth/#20, Khang Maintenance |

### 2.1 Backend targeted acceptance — Extended Books Search BE-01

PR #83 (`b13874677e0e8db61cb2478da208909edcc54d88`) đã merge vào `main` ngày 2026-11-10 qua `eeb5ceedeb9326efec9e92196725f5e6e2263738`. Đây là **BACKEND TARGETED QA PASS**, không phải bằng chứng Kiosk WPF, real camera hoặc full E2E PASS.

| ID | Acceptance | Trạng thái |
|---|---|---|
| SEARCH-BE01-01 | Keyword OR trên Title, Author, Barcode, Publisher, Category.Name và Area.Name; trim và case-insensitive theo SQL behavior | PASS — PR #83 independent HTTP/SQL QA |
| SEARCH-BE01-02 | Giữ active-book filter và kết hợp `categoryId`; no-match trả rỗng | PASS — PR #83 independent HTTP/SQL QA |
| SEARCH-BE01-03 | Keyword dài hơn 500 ký tự trả empty result, `TotalCount=0` | PASS — PR #83 independent HTTP/SQL QA |
| SEARCH-BE01-04 | Pagination ổn định `Title ASC, BookId ASC`, extreme page không overflow, không duplicate do joins | PASS — PR #83 independent HTTP/SQL QA |
| SEARCH-BE01-05 | Release build, 7 developer SQL acceptance, 8/8 independent acceptance và disposable SQL cleanup | PASS — zero QA database leftovers |
| SEARCH-FE-01 | Kiosk WPF/real camera/real Backend integration | **PENDING / NOT PROVEN BY BACKEND TARGETED QA** |

Các trạng thái E2E-01 đến E2E-14 ở trên được giữ nguyên; PR #83 không tự hoàn thành Task 4.5 hoặc Issue #61.

### 2.2 Targeted acceptance — REVENUE-MONTHLY-01

Các ca dưới đây là acceptance requirements theo quyết định Leader ngày 2026-11-06. Evidence lịch sử của E2E-13 phía trên được giữ nguyên. Các trạng thái FE PASS được cập nhật từ independent QA tại exact PR #64 HEAD `ea010e34`; chúng không thay thế real CMS↔Backend↔SQL E2E.

| ID | Input | Expected | Trạng thái |
|---|---|---|---|
| REV-MONTH-01 | 12 tháng duy nhất, hợp lệ | Render đúng 12 tháng theo `month ASC` | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-02 | Thiếu Month 4 | Zero-fill Month 4; các tháng còn lại không đổi | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-03 | Hai row Month 3 | Reject toàn bộ response; không `GroupBy + Sum` | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-04 | Month 0 hoặc 13 | Reject toàn bộ response | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-05 | Empty monthly list thành công | Chuẩn hóa thành 12 tháng bằng 0 | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-06 | Payload null/malformed | Hiển thị unavailable/invalid, không coi là doanh thu 0 | PARTIAL — null/unavailable PASS; malformed transport payload chưa có ánh xạ độc lập riêng |
| REV-MONTH-07 | Initial Dashboard nhận dữ liệu invalid | Không hiển thị chart/table/KPI gây hiểu nhầm; widget độc lập vẫn an toàn | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-08 | Initial Reports nhận dữ liệu invalid | Không hiển thị totals chưa tin cậy | NOT RUN / SEPARATE TARGETED EVIDENCE PENDING |
| REV-MONTH-09 | AJAX invalid sau một năm hợp lệ | Rollback dropdown và giữ nguyên toàn bộ dữ liệu năm gần nhất thành công | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-10 | HTTP 401/403 hoặc network error | Giữ last-good year, dữ liệu/labels đồng bộ và hiển thị lỗi | PARTIAL — HTTP 401 và network PASS @ `ea010e34`; 403 chưa ánh xạ riêng |
| REV-MONTH-11 | Success → failure → success | Chart/table/KPI/dropdown/labels luôn cùng năm được chấp nhận | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-12 | Response AJAX cũ về muộn | Không ghi đè kết quả mới nhất đã được chấp nhận | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-13 | Revenue data hợp lệ | Chart/table/KPI và annual totals khớp cùng normalized dataset | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-MONTH-14 | Admin và non-Admin | Giữ authorization hiện hữu: Admin được phép, non-Admin bị từ chối | NOT RUN / SEPARATE AUTH EVIDENCE PENDING |

Evidence independent tại `ea010e34`: 44/44 Leader-owned Dashboard baseline tests, 28 browser/localhost assertions, 8/8 production Revenue-normalizer cases, CMS Debug/Release 0 errors và clean diff/worktree. `DASHBOARD-REVENUE-UNAVAILABLE-01` đã chuyển từ **FAIL P2** tại HEAD cũ `b161554` sang **PASS**; `DASHBOARD-INITIAL-UNAVAILABLE-INTERACTION-01` chuyển từ **NOT RUN** sang **PASS**, gồm Top Books independence và Revenue recovery. Final E2E còn phải đối chiếu API thật với SQL QA disposable để xác nhận Paid-only aggregation; targeted browser/contract evidence không thay thế bước này.

#### REVENUE-NEGATIVE-01 — targeted acceptance

Các ca sau thuộc contract Leader đã duyệt ngày 2026-11-06. Trạng thái tách riêng evidence checkout lịch sử khỏi hardening mới; không suy diễn static review thành runtime PASS.

| ID | Scenario | Expected | Trạng thái |
|---|---|---|---|
| REV-NEG-01 | Valid Paid Order with positive amount | Accepted; đóng góp đúng vào Revenue | NOT RUN / LEADER E2E PENDING |
| REV-NEG-02 | Valid year with no Paid Orders | Monthly Revenue 0, count 0; vẫn là response thành công | NOT RUN / LEADER E2E PENDING |
| REV-NEG-03 | Backend monthly Revenue negative | `InvalidContract`; toàn bộ Revenue UI unavailable/invalid, không clamp | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-NEG-04 | Backend TotalOrders negative | `InvalidContract`; không render totals chưa tin cậy | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-NEG-05 | Initial Dashboard receives negative Revenue | Không hiển thị revenue/order KPI gây hiểu nhầm; trạng thái unavailable | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34`; lịch sử FAIL P2 tại `b161554` |
| REV-NEG-06 | AJAX negative response after valid year | Reject nguyên tử; rollback dropdown và giữ last-good year | PASS — INDEPENDENT FE TARGETED QA @ `ea010e34` |
| REV-NEG-07 | Kiosk/POS payable 0 or negative | Checkout bị từ chối và rollback; không Pending/QR hoặc mutation một phần | PASS — historical Backend targeted QA; xem PD-E2E-10 |
| REV-NEG-08 | Preexisting Order amount `<= 0` attempts Pending → Paid | Transition bị từ chối; không partial mutation | PASS — PR #86 INDEPENDENT SQL @ `c341077b`, amount 0/-100 |
| REV-NEG-09 | Negative Paid Order masked by positive monthly sum | Backend phát hiện invalid source data, không chỉ kiểm aggregate tháng | PASS — PR #86 INDEPENDENT SQL @ `c341077b` |
| REV-NEG-10 | Normal valid Paid orders | Revenue không đổi sau hardening | PASS — PR #86 DEVELOPER + INDEPENDENT SQL @ `c341077b` |

#### POLICY-REV-01 — snapshot-authoritative targeted acceptance

Leader đã APPROVE policy ngày 2026-11-11. Các PASS dưới đây đã được retest trên Backend PR #86 exact HEAD `c341077b922cdba67ebc0ed0eae7ef924dbc90a2`, trực tiếp chứa `main@3503737d52245378cbeafab6c7f3cd1aff179126` sau merge PR #85; không thay thế WPF UI, SePay sandbox hoặc full E2E.

| ID | Scenario | Expected | Trạng thái |
|---|---|---|---|
| REV-POL-01 | Webhook 1000; persisted amount drift 1000 → 1500 | Reject Paid; Pending, ledger 0, không đổi stock/reserved/points | PASS — INDEPENDENT SQL |
| REV-POL-02 | Webhook 1000; persisted amount drift 1000 → 500 | Reject Paid; không ledger hoặc mutation | PASS — DEVELOPER + INDEPENDENT SQL |
| REV-POL-03 | Initial 1000; webhook 1500; persisted đổi thành 1500 | Giữ mismatch classification; đúng một reconciliation ledger; Pending; không mutation | PASS — INDEPENDENT SQL; approved expected behavior |
| REV-POL-04 | Persisted amount đổi thành 0 hoặc -100 trước write | Reject; không Paid/ledger/stock/reserved/points mutation | PASS — INDEPENDENT SQL |
| REV-POL-05 | Dev simulation và POS Cash positive upward/downward drift | Atomic expected/current amount guard từ chối; transaction sạch và reusable | PASS — INDEPENDENT SQL |
| REV-POL-06 | Reconciliation lock commit/rollback | Concurrent amount update bị block; lock được nhả sau commit/rollback | PASS — INDEPENDENT SQL |
| REV-POL-07 | Duplicate/replay cùng ReferenceCode | Không tạo duplicate ledger hoặc lặp stock/points mutation | PASS — DEVELOPER + INDEPENDENT SQL |

Exact-head evidence ngày 2026-11-12: clean Release build **PASS — 0 errors, 99 warnings**; full Backend/CMS developer **212/212 PASS**; independent Revenue SQL **18/18 PASS** và cleanup **1/1 PASS**; Users **5/5**, Barcode **8/8**, HTTP validation **4/4**, Checkout/Order/Payment/Inventory **10/10**. Tổng independent unique **46/46 PASS**, không mandatory SKIP; cleanup xác nhận còn **0** database `BookKiosk_QA_*`. PR #86 `OPEN / MERGEABLE / NOT MERGED`, Issue #71 vẫn OPEN; full CMS/Kiosk E2E vẫn PENDING.

Tối ưu test: mở rộng các suite checkout/payment/report và CMS normalizer hiện có; chỉ bổ sung fixture dữ liệu âm tối thiểu cho transition và aggregation. Không tạo harness mới hoặc chạy full regression ngoài dependency bị thay đổi.

## 3. Đối chiếu bắt buộc sau mỗi order

Ghi lại và so sánh trực tiếp các trường: `OrderId`, `OrderCode`, `SubTotal`, `DiscountAmount`, `PointsUsed`, `TotalAmount`, `OrderStatus`, `CompletedAt`, `StockQuantity`, `ReservedQuantity`, `PaymentTransactions.ReferenceCode` và số dư điểm thành viên. Với race test, chụp trạng thái trước/sau trong cùng database test và giữ log timestamp UTC.

## 4. Lệnh và bằng chứng

- Contract/unit suite: `dotnet test tests/BookKiosk.LeaderTests/BookKiosk.LeaderTests.csproj -p:NuGetAudit=false -m:1 -nr:false`.
- SQL suite chỉ chạy khi `BOOKKIOSK_TEST_SQLSERVER` trỏ tới SQL Server test không phải Production. Bộ test tự tạo database tên ngẫu nhiên và xóa sau khi hoàn tất.
- Lưu bằng chứng gồm test result, API log đã che secret, ảnh UI, truy vấn DB trước/sau và phiên bản commit của Backend/Frontend.
- Cleanup thất bại phải đánh FAIL/BLOCKED và ghi database còn sót; không chạy lệnh xóa rộng trên database dùng chung.

## 5. Điều kiện nghiệm thu Task 12.1

Task chỉ được chuyển sang hoàn thành khi toàn bộ kịch bản bắt buộc đã chạy hoặc blocker được Leader chấp nhận bằng văn bản, không có lỗi P0/P1 mở, và có ma trận kết quả Actual/PASS-FAIL gắn với một bộ SHA cụ thể. Tại thời điểm tạo tài liệu này, Task 12.1 vẫn chưa hoàn thành.

## 6. Delta verification cho HR và Receipt (2026-10-16; Receipt sync 2026-10-24)

Các dòng kết quả 2026-10-11 ở trên là evidence lịch sử. #19/#20 hiện closed/completed và PR #26 đã merge; không mở lại. Trạng thái mới phải gắn SHA mới, không suy diễn từ log cũ.

| Test | Mức | Expected | Trạng thái hiện tại |
|---|---|---|---|
| HR-MODEL-01 | Build/model | `Admin=1`, `Staff=2`, `Manager=3`; Employee/User filtered unique; salary unique/check/RESTRICT | PASS — 2/2 automated model-contract tests |
| HR-SQL-01 | SQL integration | Migration additive tạo 19 bảng, giữ dữ liệu/precision cũ, rollback sạch trên DB QA disposable | PASS 2026-12-01 — apply/rollback/reapply + cleanup trên `BookKiosk_QA_<GUID>` |
| RECEIPT-DTO | Contract/serialization | Shared `ReceiptDto` có đủ field server-owned và không serialize dữ liệu nhạy cảm | PASS — 2/2 contract tests |
| RECEIPT-200 | HTTP contract | Paid + CompletedAt → 200 `ApiResponseDto<ReceiptDto>` từ persisted rows, GET không side effect | PASS — BACKEND TARGETED QA; PR #35/#52 MERGED |
| RECEIPT-404 | HTTP contract | order không tồn tại → 404 | PASS — BACKEND TARGETED QA |
| RECEIPT-409 | HTTP contract | Pending/Cancelled → 409, không trả receipt | PASS — BACKEND TARGETED QA |
| RECEIPT-PRIVACY | Contract/security | Không có CostPrice, phone/member PII | PASS — BACKEND TARGETED QA |
| RECEIPT-UI-PDF | WPF/targeted | Paid polling → API → UI/mock printer/PDF cùng DTO | PASS — TARGETED QA; PR #40 MERGED; UI E2E NOT RUN |
| SALARY-RBAC | HTTP/security | Admin/Manager/Staff đúng policy và row authorization, không lộ lương người khác | PASS targeted SQL/HTTP — stale Admin JWT 403; own Paid 200; other Paid 403 |

Không chạy API để thử migration vì startup auto-migrate. EF CLI scaffold qua design-time factory không khởi chạy API. SQL chỉ được chạy khi `BOOKKIOSK_TEST_SQLSERVER` đã được xác minh trỏ tới database `BookKiosk_QA_<run-id>` disposable.

### Evidence lượt 2026-10-16 — `origin/main@efcd388a` + `codex/leader-workflow-integration`

> Bảng dưới đây là evidence lịch sử của lượt 2026-10-16. Các trạng thái `BLOCKED — ENV`/`NOT RUNTIME TESTED` trong bảng không ghi đè kết quả Mini HR remediation ngày 2026-12-01 ở đầu tài liệu.

| Kiểm tra | Kết quả | Evidence / giới hạn |
|---|---|---|
| `dotnet build BookKiosk.slnx -c Release -m:1` | PASS | Release build V6: PASS, 0 errors, 123 warnings. Warning delta so với baseline Release: NOT VERIFIED. `NU1902`/`NU1903` được theo dõi riêng như security follow-up; không nâng package trong V6.2. |
| `dotnet test ... --filter FullyQualifiedName~BookKiosk.Tests.Contracts.Hr` | PASS | 2/2: enum role/status và EF design-time model (nullability, decimal(18,0), filtered unique, unique kỳ lương, check, RESTRICT). Không kết nối DB. |
| `dotnet test ... --filter FullyQualifiedName~BookKiosk.Tests.Contracts.Receipts` | PASS | 2/2 DTO contract/serialization. Không chứng minh endpoint #28 vì endpoint chưa implement. |
| Test harness main compatibility | PASS sau sửa tối thiểu | Bổ sung 4 delegation `GetOrderByCodeNoTrackingAsync` vào fake repositories và 1 file HR test dưới 100 dòng trong test repo độc lập; production không đổi để chiều test. |
| Migration `20261016071312_AddEmployeeSalaryLedger` | PASS static / NOT RUNTIME TESTED | EF CLI log dùng design-time factory; `Up()` chỉ 2 CreateTable + 4 CreateIndex, không alter/drop bảng cũ. Không chạy `database update`. |
| SQL apply/rollback | BLOCKED — ENV | `BOOKKIOSK_TEST_SQLSERVER` absent; không có database `BookKiosk_QA_<run-id>` disposable được xác minh. |
| `.drawio` XML/ID/references | PASS structural | 6 file parse được, trang 1/3/1/1/1/3, 0 duplicate ID, 0 missing parent/source/target ref. Visual và PNG NOT RUNTIME TESTED theo quyết định Leader. |

Security follow-up riêng từ restore metadata của targeted tests: `NU1903` cho `AutoMapper 13.0.1`; `NU1902` và `NU1903` cho transitive `System.Security.Cryptography.Pkcs 9.0.11` qua `Microsoft.Data.SqlClient 6.1.6`. V6.2 không nâng package; cần dependency review/regression riêng. `NU1900` chỉ cho biết vulnerability feed không truy vấn được tại một số lượt restore, không chứng minh package an toàn hoặc có lỗ hổng mới.

### Salary contract tests — historical plan; Backend implemented in PR #118

Các ca dưới đây được tạo khi Salary Service/API chưa tồn tại. Trạng thái chi tiết lịch sử được giữ để truy vết; evidence mới ngày 2026-12-01 xác minh targeted salary calculation, stale Draft, current-role/ownership, inactive settlement và SQL concurrency, nhưng chưa tự động biến mọi dòng historical plan thành full E2E PASS.

| ID | Test tối thiểu | Expected | Trạng thái |
|---|---|---|---|
| SAL-01 | Tạo/cập nhật Draft với PayYear `1999`, `2000`, `2100`, `2101` | 2000/2100 hợp lệ; 1999/2101 trả validation error chuẩn | PLANNED / NOT RUN |
| SAL-02 | PayMonth `0`, `1`, `12`, `13` | 1/12 hợp lệ; 0/13 bị từ chối | PLANNED / NOT RUN |
| SAL-03 | Gửi các khoản tiền hợp lệ và NetSalary đúng/sai công thức | Server enforce `Base + Allowance - Deduction`; từ chối sai công thức hoặc kết quả âm | PLANNED / NOT RUN |
| SAL-04 | Tạo Draft | `PaidByUserId=null`, `PaidAt=null` | PLANNED / NOT RUN |
| SAL-05 | Admin xác nhận Paid | Actor lấy từ JWT Admin; `PaidAt` là UTC server; status/actor/time commit cùng transaction | PLANNED / NOT RUN |
| SAL-06 | Manager xem phiếu Paid của chính Employee | ALLOW khi JWT UserId map đúng `Employees.UserId` | PLANNED / NOT RUN |
| SAL-07 | Staff xem phiếu Paid của chính Employee | ALLOW khi JWT UserId map đúng `Employees.UserId` | PLANNED / NOT RUN |
| SAL-08 | Manager/Staff đổi ID để xem phiếu người khác | DENY; không dùng UserId/EmployeeId client làm ownership | PLANNED / NOT RUN |
| SAL-09 | Manager/Staff xem Draft của chính mình hoặc người khác | DENY | PLANNED / NOT RUN |
| SAL-10 | JWT User không có Employee liên kết | DENY quyền xem lương cá nhân | PLANNED / NOT RUN |
| SAL-11 | Manager xác nhận Paid | DENY; chỉ Admin được pay | PLANNED / NOT RUN |
| SAL-12 | Hai request đồng thời xác nhận cùng Draft | Chỉ một request chuyển sang Paid; không ghi actor/time hai lần | PLANNED / NOT RUN |
| SAL-13 | Sửa hoặc xóa phiếu Paid qua API thường | DENY; ledger Paid immutable | PLANNED / NOT RUN |

## 7. Acceptance — Kiosk Idle Advertising & Navigation

Backend Advertising #37 đã merge qua PR #52 và có targeted runtime evidence. Frontend Advertising/Navigation #38 tại PR #54 HEAD `9431b33` đã **IMPLEMENTED / TARGETED QA VERIFIED**; các ca có evidence test-double/contract được ghi rõ bên dưới, còn WPF visual/real-time/E2E vẫn **BLOCKED** và không được suy thành full E2E PASS.

| ID | Kịch bản | Expected | Trạng thái |
|---|---|---|---|
| ADS-01 | Khởi động Kiosk | Vào `IdlePage`, slideshow quảng cáo bắt đầu; không yêu cầu login | IMPLEMENTED / TARGETED QA PASS; WPF VISUAL BLOCKED |
| ADS-02 | Không tương tác 60 giây tại `SearchPage` | Chuyển về Idle Advertising đúng một lần | TARGETED CONTRACT PASS; REAL 60S UI BLOCKED |
| ADS-03 | Chạm màn hình quảng cáo | Dừng/dispose slideshow timer và vào `SearchPage` có search + danh sách sách | TARGETED QA PASS; WPF VISUAL BLOCKED |
| ADS-04 | Backend trả đủ ba nhóm | Promotion/new arrivals/best sellers map đúng field và ảnh; không dùng dữ liệu local giả | BACKEND/TARGETED FE PASS; REAL THREE-GROUP UI BLOCKED — test data chỉ có Promotion |
| ADS-05 | Không có promotion active | Bỏ slide promotion; các nhóm hợp lệ khác vẫn chạy | PASS — TARGETED QA; UI E2E NOT RUN |
| ADS-06 | Promotion inactive/chưa tới ngày/hết hạn | Không hiển thị | PASS — TARGETED QA, gồm expiry boundary/double-advance tại `9431b33` |
| ADS-07 | API advertising lỗi/timeout | Không crash; hiện fallback “Chạm để bắt đầu”; touch vẫn hoạt động khi Search API khả dụng | PASS — TARGETED QA; NEGATIVE WPF SMOKE NOT RUN |
| ADS-08 | Rời/quay lại `IdlePage` nhiều lần | Không còn timer cũ, không nhân đôi timer/request; slide interval cấu hình mặc định 8s | PASS — TARGETED QA; STABILITY UI LOOP BLOCKED |
| ADS-09 | Đang Member/chọn điểm/checkout/Pending/đang tải hoặc xem Receipt | Inactivity không đưa về Idle; payment polling/timeout/cancel hiện hữu không bị thay đổi | TARGETED CONTRACT PASS; PAYMENT E2E BLOCKED |
| ADS-10 | Đang ở `BookDetailPage` đủ 60 giây | Không kích hoạt Search inactivity và không tự điều hướng về Idle; timer chỉ eligible tại `SearchPage` | PASS — TARGETED/STATIC CONTRACT; REAL 60S UI BLOCKED |
| NAV-01 | Polling trả `Paid` | Vào Receipt; không gọi cancel và không bỏ qua hiển thị/in | PASS — RECEIPT TARGETED QA; UI E2E NOT RUN |
| NAV-02 | Receipt hoàn tất/hết 5s hợp lệ | Giữ dữ liệu UI/PDF/in an toàn, clear cart/session rồi về `SearchPage`, không về Idle ngay | PASS — TARGETED QA; REAL PAID E2E BLOCKED |
| NAV-03 | Search sau Receipt | Không còn item, điểm dùng, OrderId hoặc state giao dịch cũ | PASS — TARGETED QA; REAL PAID E2E BLOCKED |
| NAV-04 | Sau Receipt về Search rồi không tương tác 60s | Chuyển sang Idle Advertising | IMPLEMENTED / COMPONENT TARGETED PASS; COMBINED E2E BLOCKED |
| NAV-05 | Receipt API/PDF lỗi hoặc in chưa hoàn tất | Retry/error state; không dựng receipt giả và timer không cắt ngang thao tác | PASS — RECEIPT TARGETED QA; UI E2E NOT RUN |

### Advertising API Contract V1 — targeted acceptance

Các rule 30 ngày/limit 10 và partial success đã có Backend implementation trong PR #52 (merge `e537971`) cùng targeted runtime evidence. Cache/retry/timer/navigation thuộc Frontend #38 đã PASS targeted implementation QA tại PR #54 HEAD `9431b33`; các ca yêu cầu WPF visual/real-time/real Paid vẫn giữ `BLOCKED` hoặc `NOT RUN`.

| ID | Kịch bản | Expected | Trạng thái |
|---|---|---|---|
| ADS-API-01 | GET đúng route với API key hợp lệ | HTTP 200, wrapper/message không rỗng, `data` không null và bốn arrays luôn tồn tại | PASS — BACKEND TARGETED QA |
| ADS-API-02 | Thiếu key / key sai | 401 `UNAUTHORIZED` / 403 `FORBIDDEN`, `data=null`, message không lộ key/config/nội bộ | PASS — BACKEND TARGETED QA |
| ADS-API-03 | Promotion type 1 | `promotionType=1`, `orderDiscount` có decimal numeric, `productDiscounts=[]` | PASS — BACKEND TARGETED QA |
| ADS-API-04 | Promotion type 2 có nhiều sách | `promotionType=2`, `orderDiscount=null`, mỗi product có book/mức giảm riêng | PLANNED / NOT RUN |
| ADS-API-05 | Enum serialization | JSON trả number `1/2`, không trả string hoặc giá trị ngoài enum | PLANNED / NOT RUN |
| ADS-API-06 | `imageUrl=null` hoặc ảnh tải lỗi | Contract giữ field null; FE dùng placeholder, không crash | PLANNED / NOT RUN |
| ADS-API-07 | Không có dữ liệu phù hợp | HTTP 200 `SUCCESS`, message empty-state, ba content arrays và `unavailableSections` đều `[]` | PLANNED / NOT RUN |
| ADS-API-08 | Một hoặc nhiều data section lỗi | HTTP 200, `success=true`, `PARTIAL_SUCCESS`; nhóm lỗi `[]`, nhóm tốt giữ data, `unavailableSections` đúng allow-list | PASS — BACKEND TARGETED QA |
| ADS-API-09 | Cả ba data source lỗi hoặc lỗi hệ thống ngoài dự kiến | Toàn bộ nguồn lỗi → 503 `SERVICE_UNAVAILABLE`; lỗi ngoài dự kiến → 500 `INTERNAL_ERROR`; wrapper/message an toàn | PASS — BACKEND TARGETED QA |
| ADS-API-10 | New arrivals | Rolling 30 ngày UTC theo lần nhập gần nhất, distinct book, active/còn hàng, tối đa 10, sort time DESC rồi BookId ASC | PASS — BACKEND TARGETED QA |
| ADS-API-11 | Best sellers | Rolling 30 ngày UTC; chỉ Paid/CompletedAt; sum Quantity; loại Pending/Cancelled; active/còn hàng; tối đa 10; sort totalSold DESC rồi BookId ASC | PASS — BACKEND TARGETED QA |
| ADS-API-12 | Cache hết 5 phút hoặc promotion hết hạn sớm | Reload đúng lúc, không dùng promotion hết hạn và không request theo slide | PASS — FE TARGETED QA; REAL UI CACHE TTL NOT RUN |
| ADS-API-13 | Message mọi nhánh | Success/empty/partial/error đều message tiếng Việt không rỗng; FE không hiển thị lỗi kỹ thuật thô | PASS — TARGETED CONTRACT; WPF VISUAL NOT RUN |
| ADS-API-14 | Background refresh/timer | Không có toast trùng khi slide đổi, inactivity chạy, refresh hoặc retry nền | PASS — TARGETED QA; UI STABILITY BLOCKED |
| ADS-NAV-REG-01 | Paid → Receipt → Search → 60s Idle Ads | Không regression receipt/PDF/cart cleanup/payment; chỉ Idle sau 60s Search inactivity | COMPONENT TARGETED PASS; REAL PAID + 60S E2E BLOCKED |
| ADS-PROMO-01 | Promotion enum/branch | JSON number `1/2`; order/product branch đúng nullability; collections không null | PLANNED / NOT RUN |
| ADS-PROMO-02 | ProductDiscount chưa được Advertising V1 công bố | Advertising không đưa type 2 vào nội dung Kiosk; Checkout ProductDiscount được triển khai và QA riêng trong cùng PR #52 | PASS — BACKEND TARGETED QA |
| ADS-RETRY-01 | Advertising API lỗi trong một lượt Idle | Tối đa một retry sau ít nhất 30 giây; retry lỗi thì fallback/cooldown; không request storm | PASS — FE TARGETED QA; REAL OFFLINE WPF SMOKE NOT RUN |

Acceptance cần evidence UI/timer lifecycle, request log, trạng thái cart/session và regression payment/Receipt API/PDF. Không đánh dấu PASS chỉ từ docs hoặc mock.

## 8. Acceptance — CMS Low Stock KPI và Preview

Các ca dưới đây là acceptance contract theo quyết định Leader ngày 21/10/2026. PR #40 đã merge vào `main` tại `9a55b09760ad59aa2e7712e8ffbbc9016d235664`; trạng thái PASS dựa trên targeted QA tại HEAD `5a24dc136d4779dca4731715888405b44887df53`, lưu tại `D:\BookKiosk_QA\PR40_5a24dc1`, không phải full E2E.

| Test ID | Backend low-stock | Expected KPI | Expected preview | Trạng thái |
|---|---:|---:|---:|---|
| CMS-LOWSTOCK-00 | 0 | 0 | 0 | PASS — TARGETED QA |
| CMS-LOWSTOCK-05 | 5 | 5 | 5 | PLANNED / RETEST REQUIRED |
| CMS-LOWSTOCK-10 | 10 | 10 | 10 | PASS — TARGETED QA |
| CMS-LOWSTOCK-18 | 18 | 18 | 10 | PASS — TARGETED QA |
| CMS-LOWSTOCK-25 | 25 | 25 | 10 | PASS — TARGETED QA |
| CMS-LOWSTOCK-ERR | API lỗi/không khả dụng | Không hiển thị số giả | Trạng thái không khả dụng | PASS — TARGETED QA |

Acceptance bắt buộc:

- KPI đếm toàn bộ đầu sách cảnh báo Backend trả về và không bị cap bởi `.Take(10)`.
- Preview không vượt quá 10 mục và ưu tiên `AvailableStock` thấp nhất theo thứ tự tăng dần.
- Mỗi đầu sách chỉ được tính một lần trong KPI và preview.
- Empty response hợp lệ được hiển thị là KPI 0; lỗi tải dữ liệu phải là trạng thái không khả dụng, không kết luận KPI 0.
- Dashboard phải dẫn tới `/Inventory/Stock?lowOnly=true` để xem danh sách cảnh báo đầy đủ và nút phải có nhãn **“Xem sách tồn thấp”**; đây là acceptance bắt buộc, không phải UX tùy chọn. PR #100 exact HEAD `22915901264a0fdb0c4b1dfe588621ef530bd3ce` đã merge qua `322a9f5e`; targeted QA xác nhận route, nhãn, checkbox/filter API và đường dẫn mặc định không ép `lowOnly`.
- Chỉ chuyển từng ca sang PASS sau khi chạy targeted tests trên SHA chứa fix. Link điều hướng đã **PASS — PR #100 TARGETED QA**; ca `CMS-LOWSTOCK-05` vẫn **RETEST REQUIRED**. Không đổi ngưỡng `AvailableStock <= 5`, KPI phải đếm toàn bộ response và preview vẫn tối đa 10; không suy rộng kết quả này thành full E2E hoặc tự động đóng Issue [#92](https://github.com/Unknown4505/Library-System/issues/92).

## 9. ProductDiscount V7.1 — targeted matrix

| ID | Kịch bản | Expected | Trạng thái |
|---|---|---|---|
| PD-E2E-01 | OrderDiscount only | Chọn đúng promotion đủ `MinOrderValue`; line discount đều 0; order discount đúng snapshot | PASS — BACKEND TARGETED QA |
| PD-E2E-02 | ProductDiscount only | Giảm đúng từng đơn vị, tổng line discount bằng `Orders.DiscountAmount` | PASS — BACKEND TARGETED QA |
| PD-E2E-03 | Promotion + points | Promotion áp trước, points áp sau; tổng dương và snapshot đúng | PASS — BACKEND TARGETED QA |
| PD-E2E-04 | Nhiều promotion | Chọn benefit lớn nhất, không stacking | PASS — BACKEND TARGETED QA |
| PD-E2E-05 | Benefit đồng hạng | Chọn `PromotionId ASC` | PASS — BACKEND TARGETED QA |
| PD-E2E-06 | ProductDiscount nhiều sách | Chỉ sách trong cùng Promotion được giảm, mỗi sách giữ mức riêng | PASS — BACKEND TARGETED QA |
| PD-E2E-07 | Quantity > 1 | `lineDiscountAmount = discountPerUnit × quantity` | PASS — BACKEND TARGETED QA |
| PD-E2E-08 | Promotion invalid/expired | Kiosk loại khỏi candidates; POS trả lỗi và không tự thay promotion | PASS — BACKEND TARGETED QA |
| PD-E2E-09 | POS manual/no selection | Chọn đúng requested promotion; không chọn thì discount 0 | PASS — BACKEND TARGETED QA |
| PD-E2E-10 | Zero/negative payable | HTTP 400 `BAD_REQUEST`, không Pending/QR, kho và điểm rollback | PASS — BACKEND TARGETED QA |
| PD-E2E-11 | Pending → Paid | Promotion/totals không bị tính lại | PASS — BACKEND TARGETED QA |
| PD-E2E-12 | Receipt snapshot | Receipt/PDF khớp snapshot promotion, points và từng line | BACKEND RECEIPT PASS / FE TARGETED QA PASS; WPF UI E2E NOT RUN |
| PD-E2E-13 | Legacy order | Fallback title/points an toàn; không sửa Paid cũ, không suy đoán ProductDiscount | PASS — BACKEND TARGETED QA |
| PD-E2E-14 | Cancel/stock/points regression | Hủy nhả reserve; lỗi rollback điểm/kho đúng một lần | PASS — BACKEND TARGETED QA |
| PD-E2E-15 | QR amount | QR amount bằng persisted `TotalAmount`, là số nguyên VNĐ và > 0 | PASS — BACKEND TARGETED QA |

Backend targeted QA đã kiểm tra JSON/enum/collection/legacy/item breakdown trên SQL QA disposable và PASS ở PR #52. FE ProductDiscount implementation tại PR #58 HEAD `054d5f1` đã vượt final targeted retest 9/9: nested POS DTO, selection/server-authoritative totals, payable `<= 0`, positive checkout breakdown và BAD_REQUEST. PR #58 vẫn chờ merge; browser/WPF UI và cross-layer E2E #48 chưa chạy, nên không gọi full feature E2E PASS.

## 9.1 Promotion V8.0 — acceptance matrix

Tất cả ca dưới đây là **RETEST REQUIRED / NOT RUN** cho đến khi chạy trên exact SHA chứa V8; không kế thừa PASS V7.1.

| ID | Kịch bản | Expected | Trạng thái |
|---|---|---|---|
| PV8-TIER-01 | Tạo/sửa type 1 với 0/1/2/4 mức, mức trùng hoặc không tăng | Reject nguyên tử; chỉ đúng mức 1/2/3 tăng dần được lưu | RETEST REQUIRED |
| PV8-TIER-02 | SubTotal dưới M1, tại biên M1/M2/M3 và trên M3 | Không giảm dưới M1; áp đúng mức cao nhất tại mỗi biên | RETEST REQUIRED |
| PV8-VOUCHER-01 | Mã thường/space, sai format, expired/inactive, thiếu member | Chuẩn hóa uppercase; invalid reject, không fallback | RETEST REQUIRED |
| PV8-VOUCHER-02 | Hai checkout tranh lượt cuối | Chỉ một Reserved thành công; không oversubscribe | RETEST REQUIRED |
| PV8-LIFE-01 | Pending→Paid, cancel, timeout, webhook replay | Reserved→Redeemed/Released đúng một lần | RETEST REQUIRED |
| PV8-SNAPSHOT-01 | Sửa promotion sau Paid rồi đọc receipt/order/PDF | Hiển thị snapshot tier/code/totals cũ, không tính lại | RETEST REQUIRED |
| PV8-COMPAT-01 | ProductDiscount V7.1 và legacy one-level | V7.1 không regression; legacy chỉ backfill tier 1 | RETEST REQUIRED |
| PV8-ADS-01 | Type 1 ba mức và type 3 | Ads hiển thị top tier type 1; loại voucher | RETEST REQUIRED |
| MONEY-01 | Static/dynamic CMS money fields và Mini HR nullable | Format VND đúng, submit numeric; giờ làm không bị format | RETEST REQUIRED |

## 10. CMS-SOFT-DELETE-01 — acceptance plan

Canonical contract: [docs/15](15-cms-soft-delete-contract.md). Backend [#123](https://github.com/Unknown4505/Library-System/issues/123), Frontend [#124](https://github.com/Unknown4505/Library-System/issues/124), pagination dependencies [#121](https://github.com/Unknown4505/Library-System/issues/121)/[#122](https://github.com/Unknown4505/Library-System/issues/122). Tất cả ca dưới đây là **PENDING — NOT RUN**; docs approval không phải test evidence.

| ID | Kịch bản | Expected HTTP/API | Expected SQL/UI | Trạng thái |
|---|---|---|---|---|
| SD-01 | Admin deactivate/restore Book, lặp request cùng trạng thái | 2xx idempotent; management list phản ánh đúng | Cùng `BookId`, không mất row/FK/stock | PENDING |
| SD-02 | Disable Book còn stock nhưng không reserve/Pending | Success | Không bán mới; vẫn quản lý tồn kho | PENDING |
| SD-03 | Disable Book có `ReservedQuantity > 0` hoặc Pending Order | `409`, không tự cancel | Book/Order/reserve giữ nguyên | PENDING |
| SD-04 | Restore Book khi Category hoặc Area inactive | `409` với message rõ | Không đổi Book; restore khi dependency active mới thành công | PENDING |
| SD-05 | Disable/restore Category | `409` khi còn Book active; idempotent | Row/FK/history giữ nguyên | PENDING |
| SD-06 | Disable/restore Area | `409` khi còn bất kỳ Book; idempotent | Không xóa Area, không `SET NULL` Book | PENDING |
| SD-07 | Disable/restore Supplier có/không có receipt | Success; inactive bị chặn ở receipt mới | Supplier/receipt lịch sử giữ nguyên | PENDING |
| SD-08 | Legacy DELETE và Create/PUT bypass attempt | Cùng deactivate/guard; không bypass `isActive`/FK | Không physical delete hoặc invalid FK state | PENDING |
| SD-09 | RBAC | Anonymous `401`; non-Admin `403`; Admin theo contract | Request bị chặn không mutate DB | PENDING |
| SD-10 | Race disable/restore với checkout, receipt, FK assignment | Một final state hợp lệ; conflict an toàn | Không bán/nhập/gán vào entity inactive, không âm reserve | PENDING |
| SD-11 | Filter all/active/inactive với >10 records | Metadata đủ, `pageSize=10`, không trùng/mất | UI giữ filter, xử lý trang rỗng sau mutation | PENDING |
| SD-12 | Legacy/public/Kiosk/POS/history regression | Public operational list active-only; legacy shape tương thích | Historical names/FKs còn đọc được theo quyền | PENDING |

SQL acceptance phải xác minh PK/FK, unique key và lịch sử không bị xóa. Browser acceptance phải xác minh modal dùng chung, conflict message, reload authoritative data và không có hard-delete button. Chạy trên database disposable; không apply migration lên production/shared DB khi chưa có Leader approval.
