# CMS Soft Delete / Restore Contract — CMS-SOFT-DELETE-01

Decision date: **2026-12-01**

Audit baseline: `main@4d2bcad7f3a30a55ca82c6c79d6643ffed541eb8`

Documentation sync HEAD: `fdd77f9881e25bba4c4d89566fa03f0675f00892`

Status: **FOUNDATION IMPLEMENTED / BACKEND & FRONTEND IMPLEMENTATION PENDING / FEATURE QA PENDING**

## 1. Purpose and traceability

This document is the canonical contract for soft delete/restore in CMS catalog management.

- Backend: `@thien33` — [Issue #123](https://github.com/Unknown4505/Library-System/issues/123).
- Frontend: `@lehuukhang` — [Issue #124](https://github.com/Unknown4505/Library-System/issues/124).
- Leader: `@Unknown4505` — migration approval, integration, independent QA and merge gate.
- Pagination dependencies: Backend [#121](https://github.com/Unknown4505/Library-System/issues/121) and Frontend [#122](https://github.com/Unknown4505/Library-System/issues/122).

Foundation implementation does not mean the feature is complete, merged or accepted. Backend and Frontend must agree which issue owns the management-list endpoints so #121/#123 and #122/#124 do not create duplicate or conflicting contracts.

### 1.1 Foundation implemented by Leader (2026-12-01)

- `Category` and `Area` now expose `IsActive = true`; EF configuration requires the field and supplies SQL default `true`.
- Additive migration `20261201111207_AddCatalogSoftDeleteStatus` adds only `Categories.IsActive` and `Areas.IsActive` as `bit NOT NULL DEFAULT 1`; ModelSnapshot and `docs/init.sql` are synchronized.
- Shared DTO foundation includes nullable status mutation input, management filters and existing `PaginationGuard` normalization with CMS default page size 10. Legacy DTO shapes remain source-compatible.
- Disposable SQL rollback/re-apply verified old-row backfill plus unchanged PK/FK behavior. Local `BookKiosk_Dev` was backed up and migrated successfully.
- Repository business rules, Application services, API controllers, CMS controllers/views/JavaScript and feature E2E remain pending under the existing owners.

## 2. Verified baseline versus approved target

| Resource | Verified baseline behavior | Approved target |
|---|---|---|
| Books | Has `IsActive`; legacy DELETE sets it to false, but status restore/management list and all business guards are not complete | Always soft delete; Admin can list Active/Inactive, deactivate and restore |
| Categories | Foundation now has `IsActive`; legacy DELETE/business guards are not yet replaced | Never hard-delete through application paths; block disable while active Books reference it |
| Areas | Foundation now has `IsActive`; legacy DELETE can still activate current FK behavior until BE implementation | Never hard-delete; block disable while any Book references it; never auto-clear `AreaId` |
| Suppliers | Has `IsActive`; current DELETE deactivates only when receipts exist and hard-deletes otherwise | Always soft delete, including Suppliers without receipts; inactive Suppliers cannot be selected for new receipts |

The target supersedes the old application hard-delete behavior for these four resources. Existing database FK delete behavior is historical schema and is not changed by this iteration; application mutation paths must stop invoking physical deletion.

## 3. Business contract

1. Books always use soft delete. Admin management can see active and inactive records and restore eligible records.
2. Categories gain `IsActive`. Disable returns conflict when any active Book references the Category. Inactive Book history keeps its Category FK.
3. Areas gain `IsActive`. Disable returns conflict when any Book, active or inactive, references the Area. No automatic `SET NULL` is allowed in this workflow.
4. Suppliers always use soft delete, even when no ImportReceipt exists. Historical receipts keep their Supplier reference, and an inactive Supplier cannot be used for a new ImportReceipt.
5. A Book may be disabled while physical stock remains. Inventory remains manageable, but the Book cannot be selected for a new sale.
6. A Book cannot be disabled while `ReservedQuantity > 0` or while a related Order is `Pending`. The operation must not cancel an Order automatically.
7. Restoring a Book requires its Category to be active and, when `AreaId` is present, its Area to be active.
8. Unique keys belonging to inactive records remain reserved. Create/restore/update cannot reuse or bypass Barcode, name or other existing uniqueness rules.
9. Promotions, Users, Employees and Shift Assignments keep their existing lifecycle and guards.
10. Member locking, WorkShift cancellation and deletion of Orders, ImportReceipts or SalaryPayments are outside this iteration.

Every mutation path must enforce the same rules. A caller cannot bypass them through legacy DELETE, Create/PUT fields such as `isActive`, or by changing Category/Area/Supplier foreign keys.

## 4. API contract

### 4.1 Admin management lists

Planned Admin-only endpoints:

- `GET /api/books/management`
- `GET /api/categories/management`
- `GET /api/areas/management`
- `GET /api/suppliers/management`

Common query:

- `isActive`: nullable boolean; omitted means all records.
- `page`, `pageSize`; CMS always sends `pageSize=10` under #121/#122.
- Existing resource-specific search/filter parameters remain available.

Response uses `ApiResponseDto<PaginatedResultDto<T>>`. Pagination metadata must contain `items`, `page`, `pageSize`, `totalCount`, `totalPages`, `hasNextPage` and `hasPreviousPage`. This is a planned management contract; it must not change legacy public/list response shapes.

### 4.2 Status mutation

Planned Admin-only endpoint for each resource:

```http
PATCH /api/{resource}/{id}/status
Content-Type: application/json

{ "isActive": false }
```

- `resource` is `books`, `categories`, `areas` or `suppliers`.
- The request is idempotent: requesting the current state succeeds without duplicate side effects.
- Legacy `DELETE /api/{resource}/{id}` remains compatible but delegates to the same deactivate service; it never hard-deletes.
- Restore uses the same PATCH body with `isActive=true`.
- `400`: invalid request; `401`: unauthenticated; `403`: unauthorized; `404`: resource not found; `409`: business conflict.
- Conflict responses must preserve a safe, actionable Backend message for CMS. FE must not fake state changes after failure.

### 4.3 Visibility and concurrency

- Public, Kiosk, POS and operational dropdown APIs remain active-only. Inactive records are exposed only through authorized management/history flows.
- Historical records retain names and FK relationships where the caller has permission to read them.
- Backend must protect the race between status mutation and checkout/reservation, new receipt creation, FK assignment and Book restore. Database constraints/transactions are the final guard; pre-check alone is insufficient.

## 5. Database contract

- Additive migration adds `Categories.IsActive` and `Areas.IsActive` as `bit NOT NULL DEFAULT 1` and backfills existing rows to true.
- `Books.IsActive` and `Suppliers.IsActive` remain the lifecycle fields already present.
- Do not delete data, change PK/FK columns, release unique keys or add `IsDeleted`/`DeletedAt`/audit tables.
- Do not change existing FK delete behavior in this migration. Application delete paths in scope must no longer execute physical deletes.
- Use existing logging. Migration was Leader-reviewed and validated on disposable QA before backup/apply to local Dev.

## 6. Frontend contract

- Shared filter: `Tất cả / Hoạt động / Ngừng hoạt động`.
- Shared confirmation modal and explicit `Vô hiệu hóa` / `Khôi phục` actions; no hard-delete button.
- Display Backend conflict reasons and leave local state unchanged when the API fails.
- Integrate shared pagination #122: exactly 10 items per page, retain filters while paging and reset to page 1 when filters change.
- Reload the authoritative API page after a mutation. If the current page becomes empty, move to the nearest valid page and reload.
- Active-only dropdowns must not offer inactive Category, Area or Supplier records. Historical screens must not lose referenced names.

## 7. QA acceptance plan

Status for every row below is **PENDING** until exact-HEAD runtime evidence exists.

| Area | Required acceptance |
|---|---|
| Status lifecycle | Deactivate and restore Books, Categories, Areas and Suppliers; repeat same-state request to prove idempotency |
| SQL preservation | Record IDs, FKs, inactive rows, stock and historical Order/Import data remain; no physical delete |
| Business conflicts | Category with active Book; Area with any Book; Book with Pending Order or `ReservedQuantity > 0`; Book restore with inactive Category/Area; inactive Supplier in new receipt |
| Security | Anonymous `401`, non-Admin `403`, Admin success/conflict; legacy DELETE cannot bypass guards |
| Concurrency | Status mutation races checkout/reservation, receipt creation, FK assignment and restore without invalid final state |
| Compatibility | Public/Kiosk/POS remain active-only; legacy response shapes remain compatible; historical reads retain references |
| Pagination | Active/Inactive/all filters with more than 10 records; metadata and page transitions are correct |
| Regression | Orders, Inventory, Promotions, Users, Employees, Salary and Member Points |
| Integration | Browser acceptance plus HTTP/SQL evidence on a disposable test database |

## 8. Scope and implementation gate

- Foundation schema/DTO work is implemented; it does not implement repository/service/API/CMS behavior.
- No issue may be marked implemented/merged and no QA row may be marked PASS solely because this contract exists.
- Implementation must keep the current lifecycle for resources outside the four listed here.
- Leader reviews the additive migration and independent QA evidence before merge.
