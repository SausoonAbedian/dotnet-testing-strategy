# Bugs found while building

Real mistakes in the implementation, logged when they happened. Each has a named regression test that failed
before the fix. Nothing here was planted or relabelled. Spec gaps (R1h-R1j, found by reading the schema) and tests
added for mutation survivors are not bugs and are listed elsewhere (`docs/rules.md`, `docs/mutation-survivors.md`).

The calculator itself passed all its spec-first unit tests on the first run. Both bugs showed up at the edges the
unit tests could not see: the database round trip and the HTTP host.

## Bug 01: the same invoice had different decimal scales from POST and from GET

- **Found by:** integration test `Get_returns_what_post_returned`, the first time the integration tests ran against
  SQL Server. POST returned `"taxRate":0.20`, GET returned `"taxRate":0.2000`.
- **Cause:** .NET `decimal` keeps a scale, and the calculator returned whatever scale the arithmetic produced:
  `1.500 x 2 = 3.000`, a rate of `0.19`. SQL Server gives back `decimal(18,2)` and `decimal(5,4)` values with
  scales 2 and 4. Equal as numbers, different as JSON, so a client comparing or displaying values sees two
  different invoices.
- **Fix:** `DiscountRules.RoundMoney` returns a scale of exactly 2, and the tax rate is normalized to a scale of
  4, matching the columns.
- **Regression tests:** `RegressionTests.Bug01_money_has_exactly_two_decimals_and_the_rate_four` (unit, 4 cases)
  and `InvoiceApiTests.Get_returns_what_post_returned` (integration).
