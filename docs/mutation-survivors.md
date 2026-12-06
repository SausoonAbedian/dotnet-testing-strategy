# Mutation testing: every survivor and why

Stryker.NET 5.2.0 on `src/Calculations`, using **only the unit tests**. The integration tests are left out on
purpose: each mutant would cost a test host and SQL Server round trips (the full suite takes about 10 s), so 126
mutants would take tens of minutes instead of under one, for a library the unit tests are meant to pin down.
Run with `.\collect-evidence.ps1`, from `tests/UnitTests` (see the comment in the script for why).

| Run | Mutants tested | Killed | Survived | Score | Report |
|---|---|---|---|---|---|
| First run (80 unit tests) | 126 | 108 | 18 | **85.71%** | `evidence/mutation-report-first-run.html` |
| Re-run after the gap tests (93 unit tests) | 126 | 121 | 5 | **96.03%** | `evidence/mutation-report-rerun.html` |

In both runs, 4 more mutants did not compile and 4 were skipped by Stryker's block filter. They are not counted.

## First run: 18 survivors

**Equivalent mutants (2): no test can kill them.**

- `DiscountRules.cs:32`: `RoundMoney` ends in `+ 0.00m` (to fix the scale at 2), mutated to `- 0.00m`.
  Subtracting zero gives the same value and the same scale.
- `DiscountRules.cs:35`: the same for `NormalizeRate` (`+ 0.0000m` to `- 0.0000m`).

**Missing tests (2): a real gap, fixed with gap tests.**

- `InvoiceCalculator.cs:30`: `left * Spring20Rate` mutated to `left / Spring20Rate` (5 times the discount).
- `InvoiceCalculator.cs:25`: `gross - volume - tier` mutated to `gross + volume - tier`.

  Both survived for one reason. Every SPRING20 test either hit the 30% cap, where the coupon amount no longer
  matters, or only checked the coupon-minimum flag. A wrong 20% would have shipped. Gap test:
  `GapTests.SPRING20_takes_20_percent_of_what_is_left_after_volume_and_tier`, with one case with no volume
  discount and one with a volume discount, both under the cap.

**Weak tests (11): a real gap, fixed with gap tests.**

- `InvoiceCalculator.cs:47, 62, 63, 70, 72, 73, 74, 76, 80, 82`: every error message replaced with an empty
  string survived. So did `InvoiceCalculator.cs:72` with `i + 1` mutated to `i - 1` (the line number in the R1i
  message).

  The validation tests check the rule id (`R1c`) and only one test read a message. An API answering 400 with
  empty or wrong messages would have passed, and those messages are what a client developer sees. Gap tests:
  `GapTests.Error_message_says_what_was_wrong`, with one case per rule checking that the message names the
  offending value or line, and `GapTests.R8c_message_names_the_country`. They check a key fact in each message,
  not its exact wording, so rewording a message does not break them.

**Accepted (3): left on purpose.**

- `Model.cs:29`, three string mutants in the text of `InvoiceValidationException.Message`. The API never shows it:
  it returns `Errors`, which the tests check. The message only appears if the exception is logged. Testing it
  would test a log line.

## Re-run: 5 survivors

The 2 equivalent mutants and the 3 accepted ones above, nothing else. The 13 gap-test survivors are all killed.

## Gap tests are not bugs

The code was right in all these cases; the tests would just not have noticed if it were wrong. That is why
they are in `tests/UnitTests/GapTests.cs` and listed here, not in `docs/bugs-found.md`.
