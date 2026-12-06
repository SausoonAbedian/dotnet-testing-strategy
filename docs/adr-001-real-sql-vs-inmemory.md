# ADR 001: integration tests run against real SQL Server in a container

Date: 2026-12-07. Status: accepted.

## Context

`POST /invoices` stores an invoice with Dapper in SQL Server. Its tests could use:

1. **A fake store in memory**, an `IInvoiceStore` stub or EF Core's in-memory provider. Fast, with no Docker.
2. **SQLite**, in memory or in a file. A real SQL engine, but a different one.
3. **The real engine**, SQL Server 2022 started by Testcontainers. Same dialect, types and constraints as
   production, at the cost of Docker and a few seconds of start-up.

## What was observed in this repository

- **The first integration run found a bug the unit tests could not see (bug 01, `docs/bugs-found.md`).** SQL
  Server returns `decimal(5,4)` and `decimal(18,2)` values with scales 4 and 2. The calculator returned
  whatever scale the arithmetic produced, so POST and GET showed the same invoice as `0.20` and `0.2000`.
  A fake store hands back the same .NET object it was given, so it could not show this. I did not try SQLite,
  so I make no claim about what it would have shown.
- **Constraints are enforced, not assumed.** The schema checks `net = gross - discount` and
  `total = net + tax` and limits quantity to 1-10,000. Every stored invoice in the tests passes through those
  checks.
- **Column limits shaped the spec.** Reading `char(2)`, `nvarchar(50)` and `decimal(18,2)` led to rules
  R1h-R1j. The test with the largest allowed invoice (10^12) proves it fits the real column. The Unicode SKU
  test proves `nvarchar` keeps `Kaffee-Ü-é-☕` intact.
- **Cost:** the integration layer takes about 10 s wall time per run, mostly starting the container (12 tests,
  about 0.6 s of test time). The unit layer takes about 1.5 s for 93 tests. Docker Desktop is required, and the
  image is about 1.5 GB on first pull.

## Decision

- Integration tests use **real SQL Server via Testcontainers**: one container per test run (an xUnit collection
  fixture), the real `sql/schema.sql`, and Respawn to empty the tables before each test. Respawn is the only
  isolation method; there are no transactions rolled back behind the API's back and no per-test databases.
- **Only one thing is mocked in the whole repository**: `ITaxRateProvider`, in `TaxTests`. That is where the
  calculator meets the outside world, and those tests are about the conversation (asked or not asked, missing
  rate). Everything else uses real classes, so refactoring the inside doesn't break tests that only check
  results.
- The pure calculation is covered by unit tests and mutation testing, not by integration tests. The integration
  tests cover what only the real host and database can show: binding, status codes, problem details, the
  round trip and constraints.

## Consequences

- Every developer and CI agent needs Docker. If Docker is not running, the integration tests fail at start-up
  with a clear Testcontainers error; the unit tests still run on their own (`dotnet test tests/UnitTests`).
- About 10 s per run, worth it for a layer that found a real bug on its first run.
- The image tag is pinned (`mcr.microsoft.com/mssql/server:2022-latest`, the one used across this portfolio), so
  the tests don't pull a different image the day a default changes. The tag still moves with SQL Server 2022
  updates; pin a digest if exact reproducibility matters more than patches.
