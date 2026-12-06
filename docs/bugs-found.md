# Bugs found while building

Real mistakes in the implementation, logged when they happened. Each has a named regression test that failed
before the fix. Nothing here was planted or relabelled. Spec gaps (R1h-R1j, found by reading the schema) and tests
added for mutation survivors are not bugs and are listed elsewhere (`docs/rules.md`, `docs/mutation-survivors.md`).

The calculator itself passed all its spec-first unit tests on the first run. Both bugs showed up at the edges the
unit tests could not see: the database round trip and the HTTP host.

## Bug 01: the same invoice had different decimal scales from POST and from GET

- **Found by:** integration test `Get_returns_what_post_returned`, the first time the integration tests ran against
  SQL Server. The fix was committed first (`f3e94ec`); the integration tests that found it went into the next
  commit (`dd5fc79`) together with the API, which is why that commit comes after the fix. POST returned `"taxRate":0.20`, GET returned `"taxRate":0.2000`.
- **Cause:** .NET `decimal` keeps a scale, and the calculator returned whatever scale the arithmetic produced:
  `1.500 x 2 = 3.000`, a rate of `0.19`. SQL Server gives back `decimal(18,2)` and `decimal(5,4)` values with
  scales 2 and 4. Equal as numbers, different as JSON, so a client comparing or displaying values sees two
  different invoices.
- **Fix:** `DiscountRules.RoundMoney` returns a scale of exactly 2, and the tax rate is normalized to a scale of
  4, matching the columns.
- **Regression tests:** `RegressionTests.Bug01_money_has_exactly_two_decimals_and_the_rate_four` (unit, 4 cases)
  and `InvoiceApiTests.Get_returns_what_post_returned` (integration).

## Bug 02: an unreadable request body gave 500 in Development and an empty 400 in Production

- **Found by:** integration test for an unknown tier (`"tier": "Platinum"`), which expected 400 and got 500.
  Reproduced against the real app with curl: Development 500, Production 400 with an empty body.
- **Cause:** when minimal APIs cannot bind the JSON body they throw `BadHttpRequestException` in Development
  (`RouteHandlerOptions.ThrowOnBadRequest` defaults to true there) and the exception handler turned it into a 500.
  In Production they return a bare 400, so the client is never told what was wrong.
- **Fix:** always throw on bad requests, and give the exception handler a `StatusCodeSelector` that uses the
  exception's own status code. Every environment now returns 400 with problem details.
- **Regression test:** `InvoiceApiTests.Bug02_unreadable_body_is_a_400_with_problem_details_in_every_environment`
  (both environments). With the fix reverted it fails in both: 500 in Development, a 400 without a body in Production.

## Count

2 bugs, 2 named regression tests (plus the integration test that found bug 01).
