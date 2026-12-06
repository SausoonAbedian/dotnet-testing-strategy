# Invoice rules (the spec)

Written before the code. The unit-test tables in `tests/UnitTests` are built from this file, one table per rule,
and each rule names its branches so a test can point at one. Money is `decimal` throughout.

## Input

An invoice request has:

- `Lines`: each with `Sku` (text), `UnitPrice` (money) and `Quantity` (whole number).
- `Tier`: the customer tier, `Standard`, `Silver` or `Gold`.
- `CouponCode`: optional.
- `Country`: two-letter code, used for the tax rate.
- `TaxExempt`: true for customers who pay no tax.

## R1 Validation (request rejected, nothing calculated)

- R1a: no lines → rejected.
- R1b: more than 100 lines → rejected.
- R1c: a quantity below 1 (zero or negative) → rejected.
- R1d: a quantity above 10,000 → rejected.
- R1e: a negative unit price → rejected. A unit price of 0 is allowed (a free item).
- R1f: a unit price that is not a whole number of cents → rejected (1.005 is rejected; 1.500 is accepted,
  because it is 1.50 written with a trailing zero, which is how JSON can deliver it).
- R1g: an unknown coupon code → rejected (a typo must not silently give no discount).
  Codes are matched ignoring case and surrounding spaces: ` tenoff ` is `TENOFF`. An empty or blank code means
  no coupon.

- R1h: the country is not two letters A-Z → rejected (case is ignored: `de` is `DE`).
- R1i: a SKU that is empty or longer than 50 characters → rejected.
- R1j: a unit price above 1,000,000.00 → rejected.

R1h to R1j were added when writing `sql/schema.sql`: the columns (`char(2)`, `nvarchar(50)`, `decimal(18,2)`) have
limits the first version of this spec did not state. Without them, an exempt customer with a three-letter country
(accepted by R8b) or a long SKU would pass the calculator and fail at the INSERT with a server error, and a huge
price could overflow `decimal(18,2)`. With R1j the largest possible gross is 100 lines x 10,000 x 1,000,000.00 =
10^12, well inside the column.

All problems in a request are reported together, not just the first one.

## R2 Gross

Line amount = unit price × quantity, exact (no rounding: prices have at most 2 decimals and quantities are whole,
so it is already exact to the cent). Gross = sum of line amounts.

## R3 Volume discount (per line, by quantity; boundaries inclusive)

- R3a: quantity 100 or more → 10% of that line.
- R3b: 50 to 99 → 5%.
- R3c: 10 to 49 → 2%.
- R3d: below 10 → none.

## R4 Tier discount (on gross minus volume discount)

- R4a: Gold → 5%.
- R4b: Silver → 3%.
- R4c: Standard → none.

## R5 Coupon (on what is left after volume and tier discounts)

- R5a: `TENOFF` → 10.00 off, only if what is left is at least 30.00. Below that, the coupon gives nothing
  (it is not an error; the invoice says the minimum was not met). That flag can only be set for `TENOFF`.
- R5b: `SPRING20` → 20% off.
- R5c: no coupon → none.

## R6 Discount cap

The total discount (volume + tier + coupon) is at most 30% of gross. If the sum is higher, the discount is set
to exactly 30% of gross and the invoice says it was capped. Two ways to reach it: `TENOFF` on a small order
(10.00 off 30.00 is 33%), or large quantities + Gold + `SPRING20` (10% + 4.5% + 17.1% = 31.6%).

## R7 Rounding

Amounts are rounded to 2 decimal places, midpoint away from zero (2.345 → 2.35), **once**, at the invoice level:
the discount after the cap, then the tax. Line-level discounts are not rounded on their own (that would let
rounding errors add up across lines).

## R8 Tax

- R8a: tax = net × the rate for the country, rounded (R7). The rate comes from a tax-rate provider.
- R8b: tax-exempt customer → tax 0, and the provider is not asked. So an exempt customer from a country the
  provider does not know is accepted: there is no rate to look up.
- R8c: the provider has no rate for the country → rejected.

## R9 Totals

Net = gross − discount. Total = net + tax. Net and total are never negative (follows from R1e and R6; the random
sweep checks it).

## Output

Gross, discount (after the cap, rounded), capped (yes/no), coupon minimum not met (yes/no), net, tax rate, tax,
total. The volume, tier and coupon parts are not returned separately: rounded one by one they would not always
add up to the discount, and an invoice whose lines don't add up is a support ticket. All money values have at most 2 decimal places, so
they fit `decimal(18,2)` without the database rounding them again.

Branch count: R1 10, R3 4, R4 3, R5 3, R6 2, R8 3, plus R7 midpoint: 26 branches.
