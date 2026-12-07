# Promotion V8.0 Contract

> Superseded for checkout by [Promotion V9.0](19-promotion-v9-contract.md). The V8 one-promotion-per-order rule is historical and must not be applied to new POS/Kiosk orders.

> Canonical business and integration contract for three-tier order discounts and vouchers. ProductDiscount V7.1 remains compatible. Runtime acceptance is not implied by this document.

## 1. Promotion types

| Value | Type | Rule |
|---|---|---|
| `1` | `OrderDiscount` | Exactly three tiers (`TierLevel` 1, 2, 3). Threshold and fixed VND discount increase by tier. The highest eligible tier is applied. |
| `2` | `ProductDiscount` | Existing V7.1 per-book fixed VND discount contract is unchanged. |
| `3` | `VoucherDiscount` | Applied only from an explicit normalized code; never auto-selected or advertised. |

Only one Promotion can apply to an Order. Promotion is applied before member points. A payable amount `<= 0` is rejected and all stock, points, voucher and order changes are rolled back.

## 2. Voucher contract

- Code is trimmed, uppercased and must match `^[A-Z0-9_-]{4,32}$`; comparison and uniqueness are case-insensitive through canonical uppercase storage.
- `MinOrderValue` and `DiscountAmount` are positive integer VND; discount must be less than the threshold.
- `UsageLimit` and `PerMemberLimit` are optional and, when present, at least 1. A per-member limit requires `MemberOnly=true`.
- Kiosk and POS send `voucherCode`. Voucher cannot be selected through `promotionId`.
- Kiosk without a voucher continues to auto-select the best eligible OrderDiscount/ProductDiscount (`benefit DESC, PromotionId ASC`). POS without a selection has no promotion.
- Kiosk/POS may call their `checkout-preview` POST endpoint to validate and quote without mutation. Preview never reserves stock/quota, creates an Order/QR or deducts points; Checkout revalidates atomically.

## 3. Reservation lifecycle and concurrency

`VoucherRedemptions.Status`: `Reserved=1`, `Redeemed=2`, `Released=3`.

1. Checkout validates the voucher and quota under the same serializable transaction and creates the Order plus one `Reserved` ledger row.
2. Cash confirmation, a valid SePay webhook or the development payment simulation atomically transitions `Reserved → Redeemed`.
3. Manual cancellation, timeout cleanup or checkout rollback transitions/releases the reservation without consuming quota.
4. Replayed payment/cancel operations are idempotent. A unique `OrderId` in the ledger prevents duplicate consumption.
5. Quota counts `Reserved + Redeemed`; per-member quota uses the same two states. Released rows are audit history and do not consume quota.

## 4. Persistence and snapshots

- `PromotionOrderDiscountTiers(PromotionId, TierLevel, MinOrderValue, DiscountAmount)` is the canonical tier table.
- `PromotionVoucherDiscounts` stores the canonical voucher configuration.
- `VoucherRedemptions` stores reservation/redemption/release history.
- Orders persist `PromotionTierLevelAtTime`, `PromotionMinOrderValueAtTime` and `VoucherCodeAtTime` in addition to the existing promotion name/type and total snapshots.
- Existing one-level `PromotionOrderDiscounts` rows are backfilled to tier 1 only. Levels 2/3 are never invented by migration; CMS must identify legacy configuration until an administrator explicitly saves three valid tiers.
- An existing promotion type cannot change after order/redemption history exists. A voucher code cannot change after usage history exists. A usage limit cannot be reduced below current reserved plus redeemed usage.

## 5. Presentation and reporting

- CMS create/edit exposes the three types and exactly three rows for OrderDiscount. Money fields use the shared VND input contract and submit canonical numeric values.
- Receipt, PDF and order detail render server-owned snapshots; they never recalculate from current promotion configuration or the cart.
- Advertising includes only supported automatic OrderDiscount campaigns and displays the highest configured tier. Voucher promotions are excluded.
- Analytics identifies type 3 as Voucher and uses Order snapshots for historical breakdown.

## 6. Shared CMS money input

`wwwroot/js/money-input.js` is the single formatter/parser for static and dynamically inserted CMS monetary inputs. It accepts canonical integer values and recognized grouping, renders Vietnamese grouping with a contextual suffix, and submits an unformatted numeric value. Invalid/ambiguous, negative, fractional and scientific notation inputs are rejected.

Mini HR uses it for `CurrentBaseSalary`, `HourlyRate`, `AllowanceAmount` and `DeductionAmount`. `WorkedHours` and `WorkedHoursSnapshot` are not money fields and retain decimal-hour semantics. Employment type keeps the inactive salary field nullable rather than submitting a formatted zero.

## 7. Verification status

Implementation and migration exist in the current working tree. Automated build/contract/unit/integration status must be reported from the exact tested SHA. Browser/WPF visual acceptance remains manual when explicitly waived; it must not be recorded as PASS from static inspection.

## 8. Impact matrix

| Area | Contract/change | Current verification |
|---|---|---|
| Domain/EF | Tier, voucher, redemption ledger, Order snapshot, additive migration | Source/build; disposable SQL runtime blocked until a safe instance is available |
| Promotion API/CMS | Three types, exact three tiers, voucher rules/history, shared VND input | Targeted controller tests/build; browser manual pending |
| Kiosk/POS checkout | Explicit voucher, non-stacking, server totals, reservation lifecycle | Source/build and mock contract; HTTP/SQL concurrency pending |
| Payment/cancel/timeout | `Reserved → Redeemed/Released`, idempotent replay | Source/build; real transaction/runtime pending |
| Receipt/Orders/PDF | Persisted tier/voucher snapshots | Source/build; visual/print manual pending |
| Advertising | Three OrderDiscount tiers, voucher excluded | Source/build; WPF visual/real API pending |
| Analytics | Type/tier/legacy and voucher lifecycle breakdown | Source/build; SQL/browser runtime pending |
| Demo seed/init SQL | Three-tier and voucher/redemption fixtures without production reset | Compile/static only; seed not executed |
| CMS money input/Mini HR | Shared dynamic parser/formatter; numeric submit; nullable salary semantics | JS syntax/build; manual interaction pending |
