# Promotion V9.0 — Conditional stacking

Promotion V9.0 supersedes the V8 checkout rule that limited an order to one promotion. POS and Kiosk use the same Application evaluator for preview and checkout.

## Canonical calculation

- `SubTotal` is authoritative selling price × quantity.
- Select at most one ProductDiscount and one OrderDiscount campaign: greatest valid benefit, then smallest PromotionId. The highest eligible order tier and all thresholds use original SubTotal.
- ProductDiscount and OrderDiscount always stack.
- An explicitly entered voucher additionally stacks only when `AutomaticDiscountAmount * 10 <= SubTotal`; its minimum-order rule also uses original SubTotal. Invalid/blocked vouchers retain automatic discounts and never reserve quota.
- Points apply last at 1,000 VND each. `MaxPointsAllowed = max(0, min(100, balance, ceiling(RemainingBeforePoints / 1000) - 1))`.
- Explicit points are never silently reduced. Member, balance, limit and `TotalAmount > 0` are mandatory.

## Preview and checkout

Preview is read-only and returns component amounts, applied promotions, exact automatic rate, voucher validation, line discounts, point limits, eligibility messages and a deterministic quote token. Checkout reruns the same evaluator inside the serializable transaction and requires that token. Any changed price, selection, tier, quota, balance or payable amount rolls back and requires explicit reconfirmation.

## Persistence and history

New orders store one immutable `OrderAppliedPromotions` snapshot per promotion type, protected by unique `(OrderId, PromotionTypeAtTime)`. Order totals and OrderDetail product-discount snapshots remain canonical aggregates. Legacy scalar promotion fields are populated only when a new order has exactly one promotion; stacked orders leave them null. Migration backfill uses only stored name/type/amount snapshots and never current campaign configuration.

## Lifecycle, receipt and reporting

Only an applied voucher creates a Reserved redemption. Payment changes it to Redeemed; cancellation/timeout changes it to Released and restores stock/points through the existing transaction lifecycle.

Receipts and PDFs show each persisted promotion and points separately; product line discounts are not subtracted twice. Kiosk prepares the PDF but opens it only after an explicit click, with no forced five-second exit.

Reports aggregate order revenue/count/quantity once per order and each promotion snapshot once. Points remain separate from promotion discounts. Existing dedicated CSV/Excel/PDF export paths and UI page size remain unchanged.
