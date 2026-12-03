# CMS Advanced Search & Shared Filter System

Decision ID: `CMS-ADVANCED-SEARCH-01`  
Baseline: `main@32ba36c72a4f2939b460cc1f9bc7143a2e4b5122`  
Status: **IMPLEMENTATION IN PROGRESS — LOCAL, NOT ACCEPTED**

## 1. Decision

CMS list pages use server-side, SQL-first search. The canonical order is authorization/data scope, base query, keyword and advanced predicates, `CountAsync`, allowlisted stable ordering, `Skip/Take`, and DTO projection. CMS must not load every page and filter it again in memory.

Default CMS page size is 10; the public Kiosk/POS catalog remains 12. Empty keyword means no keyword predicate. Keywords are trimmed and limited to 200 characters. SQL Server collation remains authoritative; this decision does not change database-wide collation or introduce full-text search.

## 2. Shared implementation

- `CmsSearchFilter` is the small common contract for keyword, page, page size, sort and direction. Each module owns its business-specific filter DTO.
- `CmsSearchService` normalizes pagination through `PaginationGuard` and validates ranges before repository execution.
- `ICmsSearchRepository` and `CmsSearchRepository` provide management projections with `AsNoTracking`.
- `/api/management/search/*` is an authenticated management surface. Admin management routes are Admin-only. Own-salary search is actor-scoped and never accepts another employee identity from the client.
- `SearchQueryString` serializes nullable values using invariant formats.
- `advanced-search.js` owns panel toggle, page reset, range validation, debounce, cancellation and stale-response protection. It does not own module business rules.
- `advanced-search.css` supplies responsive shared layout only; it does not redesign CMS.

## 3. Contracts

| Endpoint | Main query fields | Authorization | Response |
|---|---|---|---|
| `GET /api/management/search/books` | keyword, category/area, publisher, price/cost, active, stock, sort, page | Admin | paginated `BookDto` |
| `GET /api/management/search/members` | keyword, points, registration dates, transaction presence | Admin | paginated minimal member management DTO |
| `GET /api/management/search/receipts` | keyword, supplier/user, dates, total amount/quantity | Admin | paginated receipt DTO |
| `GET /api/management/search/stock` | keyword, category/area, active, stock ranges/status | Admin | paginated stock DTO |
| `GET /api/management/search/promotions` | keyword, type, runtime status, effective dates, quota, member-only | Admin | paginated promotion projection |
| `GET /api/management/search/promotions/{id}/redemptions` | keyword, ledger status, member/guest, lifecycle dates | Admin | promotion-scoped ledger page |
| `GET /api/management/search/members/{id}/points` | keyword, type, dates, point range | Admin | member-scoped page plus earned/redeemed aggregates |
| `GET /api/management/search/categories` | keyword, active, has books, book count | Admin | paginated catalog projection |
| `GET /api/management/search/areas` | keyword, active, has books, book count | Admin | paginated catalog projection |
| `GET /api/management/search/suppliers` | keyword, active, receipt presence/count/last date | Admin | paginated supplier projection |
| `GET /api/management/search/work-shifts` | keyword, dates, status, employee, kiosk | Admin | paginated shift DTO |
| `GET /api/management/search/salary` | keyword, employee/type/month/year/status/net/paid dates | Admin | paginated salary DTO |
| `GET /api/management/search/salary/me` | own-safe fields only | Manager/Staff | actor-scoped paid salary page |

The public `GET /api/books` contract additionally accepts `areaId`, selling-price range and `availableOnly`; it remains active-only. Exact barcode endpoints remain exact and are not converted to fuzzy search.

## 4. Date, money and sort rules

- Business-date ranges use Vietnam time (UTC+7), inclusive start and exclusive end after conversion to UTC.
- VND range values must be nullable, non-negative integers. Fractional, malformed and `min > max` values are rejected server-side. CMS continues to use `money-input.js`/`BookKioskMoneyInput`.
- Sort fields are allowlisted per repository query and always include a unique tie-breaker.
- Low stock continues to mean `AvailableStock <= 5`. `AvailableStock = StockQuantity - ReservedQuantity`.

## 5. State and compatibility

- MVC list filters live in the query string; submitting a new filter resets page to 1, while pagination preserves all filter fields.
- AJAX search must cancel or version previous requests so stale results cannot overwrite newer results.
- Search must not clear POS cart/member/voucher, an inventory receipt draft, selected promotion books, shift assignments or salary form data.
- Soft-deleted catalog entities remain visible only on authorized management/historical surfaces. Public selling lookup remains active-only.
- Promotion V8 tiers, product discounts, voucher quotas and redemption lifecycle are unchanged.

## 6. RBAC and privacy

Admin-only management endpoints may include management fields such as cost price. Public/POS/Kiosk endpoints must not expose cost price or inactive books. Member management returns only fields needed by the list. Salary `/me` is enforced by the authenticated actor on the server and excludes Draft records.

## 7. Database decision

No schema migration or index is introduced by this decision. Existing parameterized EF Core queries and indexes are used. An index may only be added later with an observed execution plan and repeatable SQL evidence; speculative bulk indexing is not approved.

## 8. Integration dependencies

Open PRs `#128`, `#130` and `#131` were not merged or cherry-picked during this implementation. The local implementation targets the approved pagination, soft-delete and cover URL contracts without copying pending code blindly. Issues `#121`–`#124` remain owned by their existing assignees and are not closed by this decision.

## 9. QA acceptance

Required acceptance remains SEARCH-01 through SEARCH-14 from the Leader task: SQL-backed keyword/combined filters, 35-row pagination, query-state preservation, stale-response runtime behavior, RBAC, actual HTTP money/date binding, historical records, POS state, Inventory Create, Promotion V8, performance evidence and focused regression.

Browser/manual visual acceptance is waived by current QA policy, but HTTP/MVC, SQL integration and production JavaScript behavior are not waived. Tests must use disposable `BookKiosk_QA_<GUID>` databases and must not mutate `BookKiosk_Dev`.

## 10. Known limitations before acceptance

- Local implementation is not a merge or QA approval.
- Performance/index decisions still require disposable-SQL execution evidence.
- Pending member PR contracts must be reconciled during integration without changing public lookup semantics.
- Any screen or secondary selector not connected through SQL/API/HTTP must remain reported as pending rather than marked complete.

## 11. Local QA evidence (2026-12-03)

- `CmsAdvancedSearch` targeted suite: **16/16 passed**, including eight disposable SQL/HTTP acceptance tests and eight contract/validation tests.
- SQL fixture created and dropped only `BookKiosk_QA_<GUID>` databases on `SQLEXPRESS02`; it did not connect to `BookKiosk_Dev`.
- Real HTTP coverage verifies JWT authentication, database-current role enforcement, malformed/fractional/reversed VND ranges, inclusive business-date binding, and actor-scoped paid salary history.
- All 13 management repository query shapes execute successfully against SQL Server. The book page performance probe records exactly one `COUNT` command and one bounded `OFFSET/FETCH` page command.
- Stable 35-row paging remains `10/10/10/5` with no duplicate identifiers.
- Anonymous public catalog and barcode responses omit `costPrice`; the Admin management endpoint retains it.
- A real authenticated inventory-receipt HTTP submit persists its receipt/detail ledger and atomically updates book stock and cost in disposable SQL.
- Promotion controller regression: **25/25 passed**. Non-Revenue regression run: **257 passed, 49 SQL-only tests skipped** when their opt-in environment was absent.
- Release solution build: **0 errors** (86 pre-existing Kiosk nullability warnings).
- JavaScript syntax checks pass for shared search, POS, Promotion V8 and Mini HR. The shared stale-response runtime probe confirms abort plus version protection.
- `git diff --check` passes; reported messages are line-ending conversion warnings only.

The unfiltered legacy suite still has six `RevenueIntegrityTests` failures caused by its mock expecting the parameterless transaction overload while the implementation invokes `BeginTransactionAsync(IsolationLevel.Serializable)`. Those files are outside this decision diff and are recorded rather than changed here.
