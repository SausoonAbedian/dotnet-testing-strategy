# dotnet-testing-strategy

A small invoice and discount service built to show a deliberate test pyramid. It has:

- xUnit unit tests with theory tables written from a spec
- one mocked seam
- a seeded random sweep
- integration tests against real SQL Server in Testcontainers, with Respawn between tests
- mutation testing with Stryker.NET on the calculation library
- a named regression test for each bug actually hit while building it

The point is tests that catch real mistakes, not a coverage number. It is a portfolio project, not used in
production.

## What this proves

- **Spec first, provably.** `docs/rules.md` (23 branches at the time) and 66 unit tests were committed red
  against a stub before the calculator existed (commit `6bbd73c`), and the implementation passed them on its
  first run (`0bb4f01`). Rules R1h-R1j came later (`f30fbea`): their tests were run red before the validation
  was written, but committed together with it. The regression and gap tests came after the code, as they have to.
- **Each layer catches different mistakes.** The calculator's unit tests passed first time. Both real bugs showed
  up in the integration layer: one at the SQL Server round trip and one in the HTTP host. Neither is visible to
  a unit test.
- **Mutation testing used honestly.** The first run scored 85.71%. All 18 survivors are explained one by one,
  with gap tests only where they showed a real gap, and the re-run scored 96.03%. Both reports are kept.
- **One mock in the whole repository**, at the edge (the tax-rate provider). `git grep "Substitute.For<"`
  finds one line.

## Key decision

Real SQL Server in a container for integration tests, not an in-memory fake or SQLite. The first integration run
found bug 01: decimal scales from `decimal(5,4)` and `decimal(18,2)` columns made POST and GET show the same
invoice differently. A fake store hands back the object it was given and could not have shown it. The cost is
about 10 s per run and Docker. Full reasoning: [docs/adr-001-real-sql-vs-inmemory.md](docs/adr-001-real-sql-vs-inmemory.md).

## Run it

You need the .NET 10 SDK and **Docker Desktop running** (Linux containers). The integration tests start their own
SQL Server; the first run pulls the image, about 1.5 GB.

```powershell
dotnet test
```

That runs both test projects from a clean clone. Without Docker, run only the unit tests:

```powershell
dotnet test tests/UnitTests
```

To reproduce every number in this README (the suite twice, coverage, and Stryker, about 2 minutes):

```powershell
.\collect-evidence.ps1
```

Tested in Windows PowerShell 5.1; the script is written to run in PowerShell 7 too, but that is untested.

To try the API by hand, start SQL Server with the schema, then run the API:

```powershell
docker compose up -d --wait sql; docker compose run --rm sql-init
```

```powershell
dotnet run --project src/Api --urls http://127.0.0.1:5199
```

Then `POST /invoices/calculate` (pure, nothing stored), `POST /invoices` (calculates and stores) and
`GET /invoices/{id}`. A recorded session is in `evidence/manual-run.txt`. Stop with `docker compose down -v`.

## The pyramid, as measured

Numbers from `evidence/test-output.txt` (two runs, on my machine):

| Layer | Test cases | Run 1 wall / test time | Run 2 wall / test time | What it covers |
|---|---|---|---|---|
| Unit | 93 | 1.9 s / 113 ms | 1.4 s / 108 ms | every rule branch, rounding, validation messages, tax seam, random sweep |
| Integration | 12 | 10.1 s / 651 ms | 10.0 s / 609 ms | HTTP binding and status codes, problem details, SQL round trip, constraints |

Wall time includes the test host and, for integration tests, starting SQL Server, which is most of the 10 s.
Both runs pass, the second one run straight after the first, so the tests don't depend on what an earlier run
left behind.

**Unit tests** (`tests/UnitTests`):

- `ValidationTests`: R1 as a table of invalid requests, each expected to fail with its rule id, plus the edge
  values just inside each limit. All problems are reported together.
- `DiscountRuleTests`: the volume and tier rate tables at their boundaries (9/10, 49/50, 99/100) and midpoint
  rounding (`2.345` → `2.35`, `0.045` → `0.05`, where banker's rounding would give `0.04`).
- `InvoiceCalculatorTests`: seven whole invoices whose expected values I worked out from the spec (and checked
  with a separate Decimal script), not by running the code. Also the cases between rules: the coupon minimum
  checked after discounts, the cap boundary, line discounts rounded once rather than per line.
- `TaxTests`: the one mock. The provider is asked for the right country, it is not asked for exempt customers or
  for invalid requests, and a missing rate is rejected.
- `RandomSweepTests`: 5,000 random valid invoices from a fixed, printed seed, weighted toward the quantity
  boundaries. It checks that totals and discounts are never negative, the discount stays under the cap,
  net = gross − discount, every amount has 2 decimals, and the coupon flag only appears for TENOFF. Seeds
  20261207 and 4242 both pass (501 and 499 invoices hit the cap). Replay any run with `SWEEP_SEED`.
- `RegressionTests`: bug 01 (see below).
- `GapTests`: the tests added for mutation survivors.

**Integration tests** (`tests/IntegrationTests`): `WebApplicationFactory<Program>` hosts the API in memory against
SQL Server 2022 from Testcontainers. One container per run (collection fixture), the real `sql/schema.sql`, and
Respawn empties the tables before every test. A test that expects the first invoice to have id 1 checks that the
reset (with reseed) happened, so no test depends on what an earlier one left behind. xUnit does not randomize
test order, so this shows independence, not every possible order. The round-trip test compares every stored column with the API response.

## Bugs found while building: 2

Both are logged in [docs/bugs-found.md](docs/bugs-found.md), each named in a commit message and with a named
regression test that failed before the fix:

1. **The same invoice had different decimal scales from POST and GET** (`0.20` against `0.2000`). Found by the
   first integration run. Regression test: `Bug01_money_has_exactly_two_decimals_and_the_rate_four`.
2. **An unreadable request body gave 500 in Development and an empty 400 in Production.** Found by the
   unknown-tier test and reproduced with curl in both environments. Regression test:
   `Bug02_unreadable_body_is_a_400_with_problem_details_in_every_environment`. With the fix reverted it fails in
   both environments.

Not counted as bugs: rules R1h-R1j (country code, SKU length, maximum price), which were spec gaps found by
reading the column types, and the gap tests from mutation testing.

## Coverage, and what it does not show

From `evidence/coverage-summary.txt` (Coverlet, measured per test project):

| Test project | Code | Line | Branch |
|---|---|---|---|
| UnitTests | Calculations | 95.8% | 98.2% |
| IntegrationTests | Api | 100.0% | 78.6% |
| IntegrationTests | Calculations | 92.7% | 76.8% |

- The 4 "uncovered" lines in Calculations are the `const decimal` declarations in `DiscountRules`. C# turns them
  into fields set by a static constructor that never runs, because every use is inlined. They can't be covered
  and are not missing tests.
- The missing unit branch is a `null` country, which the API turns into `""` before it reaches the calculator.
- Coverage says a line ran, not that a test would fail if it were wrong. The first mutation run proves the
  point: with 98% branch coverage, a SPRING20 discount computed five times too big (hidden by the 30% cap in
  every test that used it) and empty error messages would both have passed. Mutation testing found those; coverage did not.

## Mutation testing

Stryker.NET 5.2.0 runs on .NET 10 (checked with a trial run before writing any code). It runs on
`src/Calculations` with **unit tests only**: each mutant runs the whole selected suite, and with the integration
tests that means a test host and SQL Server for every one of 126 mutants.

| Run | Killed | Survived | Score |
|---|---|---|---|
| First (80 unit tests) | 108 | 18 | 85.71% |
| Re-run (93 unit tests) | 121 | 5 | 96.03% |

Every survivor is explained in [docs/mutation-survivors.md](docs/mutation-survivors.md):

- 2 equivalent mutants (`+ 0.00m` mutated to `- 0.00m`)
- 3 accepted (the text of an exception message that only reaches logs)
- 13 real gaps, fixed by gap tests: no SPRING20 test checked the amount below the cap, and no test read most
  error messages

Reports: `evidence/mutation-report-first-run.html` and `evidence/mutation-report-rerun.html` (open in a browser).
The first-run report comes from the commits before `GapTests.cs` existed, so it cannot be reproduced from the
latest commit. `collect-evidence.ps1` writes new reports as `mutation-report-latest.html` and leaves both alone.

## Trade-off

**Real SQL Server against in-memory or SQLite.** A fake hides dialect, types, collation and constraints. Here it
would have hidden bug 01, the `char(2)`/`nvarchar(50)`/`decimal(18,2)` limits and the CHECK constraints. Real SQL
Server costs about 10 s per run and Docker on every machine. I did not try SQLite, so I don't claim what it
would have caught.

**How much to mock.** Only `ITaxRateProvider`, the calculator's one dependency on the outside world, and only in
the tests about how the calculator uses it. Mocking more (the store, the calculator inside the API) would have
made the integration tests pass without SQL Server, and bug 01 would still be there.

## For project 02

[dotnet-ci-cd-pipeline](https://github.com/SausoonAbedian/dotnet-ci-cd-pipeline) has its own, simpler
`InvoiceCalculator` behind the same `POST /invoices/calculate` route (the tax rate comes in the request). The
calculator and endpoint here have no data-access types, so project 02 could switch to them by copying; that has
not been done.

## Where to look

- `docs/rules.md`: the spec, R1 to R9, with branch ids the tests refer to.
- `src/Calculations/`: `InvoiceCalculator` (validation and the calculation in rule order), `DiscountRules` (rate
  tables, rounding), `TaxRates.cs` (the seam and a static rate table), `Model.cs` (request, result, errors).
- `src/Api/`: `Program.cs` (setup, including the bug 02 fix), `InvoiceEndpoints.cs` (the three endpoints),
  `InvoiceStore.cs` (Dapper insert in a transaction, and read).
- `sql/schema.sql`: the two tables with money as `decimal(18,2)` and CHECK constraints.
- `tests/UnitTests/`: one file per rule group, plus `RegressionTests`, `GapTests` and `Builders` (test data
  helpers).
- `tests/IntegrationTests/`: `SqlServerFixture` (Testcontainers, schema, Respawn, `WebApplicationFactory`) and
  `InvoiceApiTests`.
- `stryker-config.json`, `collect-evidence.ps1`: the mutation and evidence runs.
- `docker-compose.yml`: SQL Server for trying the API by hand (the tests don't use it).
- `docs/bugs-found.md`, `docs/mutation-survivors.md`, `docs/adr-001-real-sql-vs-inmemory.md`.
- `evidence/`: test runs, coverage files and summary, both mutation reports, the manual API session.

## What is deliberately not here

- FsCheck or other property-testing libraries. A seeded loop shows the idea and replays exactly.
- An in-memory or SQLite variant of the integration tests (see the trade-off).
- Mutation testing of the API project. Its behaviour is HTTP and SQL, and the integration tests own it.
- A coverage gate in the build. The number is reported next to what it misses instead.
- Planted bugs. The bug count is what actually happened.

## Done checklist

- [x] `dotnet test` runs unit and integration tests from a clean clone (Docker Desktop required, stated)
- [x] Test counts and runtime per layer in the README
- [x] Stryker mutation score 96.03% on the library (85.71% on the first run), survivors explained
- [x] Every real bug found while building has a named regression test; the count is recorded as observed in
  `docs/bugs-found.md`: 2 bugs, 2 regression tests. Tests added for mutation survivors are listed separately as
  gap tests.
- [x] I can explain every file without looking at it

## Versions used

Windows 11, Docker Desktop (Docker 29.9.2), .NET 10 (`net10.0`, built with SDK 11.0.100), xUnit 2.9.3,
NSubstitute 6.2.0, Testcontainers.MsSql 4.17.0, Respawn 7.0.0, Microsoft.AspNetCore.Mvc.Testing 10.0.15, Coverlet
collector 10.1.1, Stryker.NET 5.2.0 (local tool), Dapper 2.1.100, Microsoft.Data.SqlClient 8.0.0, SQL Server 2022
Developer (`mcr.microsoft.com/mssql/server:2022-latest`). Tested on Windows 11 with Docker Desktop only; macOS and
Linux are untested. SQL Server images are x86-64 only, so the integration tests do not run natively on ARM
machines (the unit tests do).

## Troubleshooting

- **Integration tests fail at start-up:** Docker Desktop is not running, or it has too little memory for SQL
  Server (it needs about 2 GB).
- **`dotnet stryker` not found:** run `dotnet tool restore`.
- **Stryker runs for many minutes:** it was started from the repository root and picked up the integration
  tests. `collect-evidence.ps1` runs it from `tests/UnitTests` for that reason.

## License

MIT, see [LICENSE](LICENSE).
