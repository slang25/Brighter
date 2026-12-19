# Bugfix: Sweeper read-cost allocation test reported 24 extra bytes once under mutato

**Linked Issue**: none
**Status**: Verified

## Symptom

`ReadCostAfterManySweepsTests.When_the_sweeper_state_is_read_after_many_sweeps_should_allocate_the_same_per_read`
(`tests/Paramore.Brighter.Core.Tests/Sweeping/When_the_sweeper_state_is_read_after_many_sweeps_should_allocate_the_same_per_read.cs`)
compares how much a read of the sweeper's state allocates after 10 sweeps and after 10,000:

1. It builds an `OutboxSweeperState` after 10 sweeps and another after 10,000.
2. It reads each one 10,000 times, after 1,000 warm-up reads, in two ways:
   - the observable gauges (`MeterListener.RecordObservableInstruments()`);
   - `OutboxSweeperInvestigateHealthCheck.CheckHealthAsync(...).GetAwaiter().GetResult()`.
3. It brackets each set of reads with `GC.GetAllocatedBytesForCurrentThread()` and asserts that the "few" and "many" totals are exactly equal (lines 67–68).

The four measurements run in a fixed order: gauge-few, gauge-many, check-few, check-many (lines 60–63).

It failed once on GitHub Actions (ubuntu-latest, 4 vCPU, .NET 10) in a mutato baseline run:

    Assert.Equal() Failure: Values differ  Expected: 9120000  Actual: 9120024

- **What the numbers mean:** "few" was exactly 912 B × 10,000. "Many" was one 24-byte unit more, which is the minimum object size on x64.
- **Which assertion failed** is not recorded. A rough per-read estimate (health check about 856 B, gauge about 392 B) points to line 68, the health check, but that is unverified.
- **Environment of that run:**
  - mutato ran the suite in-process.
  - The test and Brighter assemblies were precompiled to ReadyToRun.
  - Brighter was instrumented, with no mutant active.
  - InMemory.Tests and Extensions.Tests were in the same process.
  - Tiered compilation was on.
- **Not reproduced elsewhere:** plain `dotnet test` (net9.0 and net10.0) and other mutato runs have always passed.

**Expected:** the test passes every time, or fails only when the per-read cost really grows with the number of sweeps.

## Suspected Location

### The test harness: where the cause is suspected

- **`...should_allocate_the_same_per_read.cs:87-96` (`BytesPerRead`):**
  - Counts every managed byte the runtime attributes to the test thread across about 9 MB of allocation per window. That means many allocation-context refills and likely several gen0 GCs per window.
  - Lines 67–68 then require exact equality between windows.
- **`...:60-63` (measurement order):**
  - "Many" always runs after "few".
  - In the check path, the "many" lambda `() => RunCheck(checkAfterMany)` is a separate compiled method from the "few" lambda. It goes through its own R2R → call-counting → tier-1 transitions.
- **`...:71-82` (`StateAfter`):** drives only `SweepStarted` / `LockObtained` / `SweepEnded(Completed)` on a `FakeTimeProvider` that never advances.

### Brighter's read path: examined to rule out a dependence on sweep count

- **`src/Paramore.Brighter/Observability/OutboxSweeperState.cs`:**
  - The state is seven scalar fields plus a lock (`:36-46`). Nothing grows with the number of sweeps.
  - `SweepEnded` overwrites every field (`:86-96`).
  - `Read` returns a struct (`:113-136`).
- **`src/Paramore.Brighter/Observability/OutboxSweeperSnapshot.cs:40`:** a `readonly record struct`.
- **`src/Paramore.Brighter/Observability/SweeperMeter.cs:85-136`:** the gauge callbacks.
- **`src/Paramore.Brighter/CircuitBreaker/InMemoryOutboxCircuitBreaker.cs:100-119`:** `TrippedTopics` allocates the same LINQ chain on every read. The breaker is shared and stays empty.
- **`src/Paramore.Brighter.Outbox.Hosting/HealthChecks/OutboxSweeperInvestigateHealthCheck.cs:85-134`:** each read allocates a list, LINQ iterators, the description string and a `Task`.
- **`src/Paramore.Brighter/Observability/RemedyCheckConvention.cs:84`:** builds a new data dictionary on every read.

### Related

- **`tests/Paramore.Brighter.Core.Tests/Observability/SweeperState/When_the_sweeper_state_is_driven_through_ten_thousand_sweeps_should_allocate_nothing.cs`:** measures the record itself as 0 bytes. Its window has no refills or GCs.
- **Spec AC-48 (`specs/0038-add-sweeper-health-check/requirements.md:391`, task T10.22):** asks that a read "does not allocate more as sweeps accumulate". The test makes that stricter: exact byte equality.

## Root-Cause Hypothesis

**Key observation:** when read, the "few" and "many" states are identical field by field.
- Each loop ends with `SweepEnded(Completed)` after `LockObtained`.
- The sweep count is stored nowhere.
- The clock is not read when no sweep is in progress.
- The breaker is the same empty instance.

So both windows take the same code paths and allocate the same objects per read. They differ only in timing and order ("many" runs second), in object identity, and, for the check path, in the lambda method. A deterministic one-object difference cannot come from Brighter's state.

**Ranked:**

1. **(a) Most likely: the measurement is sensitive to the runtime, not to Brighter's code (a test-design problem).** Exact equality of `GetAllocatedBytesForCurrentThread` over about 9 MB of allocation can be broken by a single one-off runtime event that depends on timing:
   - a lazy fixup or first run of newly tiered code allocating a small managed object once (a static box, a stub, a thread-static slot) inside one window but not the other;
   - the allocation-context accounting at a refill or GC boundary moving the reported total by one minimum object.

   Where tier-up lands depends on timing and on other activity in the process, which mutato's environment changes.
2. **(c) Plausible contributor: conditions specific to mutato.** ReadyToRun code, instrumented Brighter methods, extra assemblies and test projects in the process, and 6 workers on 4 vCPU all change when tiering and GCs happen. These make (a) more likely, but are unlikely to cause the failure on their own.
3. **(b) Least likely: a real allocation in Brighter that depends on state size.** Code inspection finds no data that depends on sweep count. Uncontended locks allocate nothing, as the sibling zero-allocation test confirms.

**What would disprove (a):** a deterministic outlier, the same 24 bytes at the same read index in every failing run, that persists with `DOTNET_TieredCompilation=0` and `DOTNET_ReadyToRun=0`.

**Checks for /bugfix:confirm:**

1. Use a diagnostic copy of the test that records the delta for every read and `GC.CollectionCount(0)` around each one. Report which assertion failed and at which read the 24 bytes appeared (a GC boundary, just after a tier-up, or a fixed index).
2. Interleave a control read with a deterministic cost of about 912 B (for example `new byte[888]`). If the control also deviates by ±24, the problem is the measurement.
3. Run 200+ iterations per setting, switching runtime factors one at a time:
   - `DOTNET_TieredCompilation=0`
   - `DOTNET_ReadyToRun=0`
   - `DOTNET_TieredPGO=0`
   - `DOTNET_TC_CallCountingDelayMs` set to 0 or set large
   - a small `DOTNET_GCgen0size`
4. Reproduce mutato's conditions without mutato: publish Core.Tests ReadyToRun (`-p:PublishReadyToRun=true -r linux-x64`), then loop it on pinned cores with CPU contention. Then loop mutato's `--baseline-only` with and without the extra test projects to isolate (c).

## Confirmed Root Cause

> **Correction, under re-confirmation.** mutato 0.9.7 starts its test hosts with `DOTNET_TieredPGO=0` (`Mutato.Cli/Sweep/TestHostEnv.cs:119-126`). Re-run with that setting, the paused, swapped and plain diagnostics show **no** shift on either path. The same holds with `DOTNET_TieredCompilation=0`.
>
> So the per-read shifts below (check +24 B/read, gauge −32 B/read) are **PGO tier-ups**. They show the exact-equality assertion is fragile under plain `dotnet test`, where PGO is on, but they **do not explain the CI failure under mutato**.
>
> **ReadyToRun result.** Core.Tests (with Brighter) was published ReadyToRun and the diagnostic re-run:
>
> | Configuration | Runs | Result |
> |---|---|---|
> | PGO off, plain | 5 | exact |
> | PGO off, 1.5 s pause | 3 | exact |
> | PGO off, pause, order swapped | 3 | exact |
> | PGO on, pause | 3 | check-many is 936 B/read again |
>
> mutato starts every test host through `TestHostEnv.Scrub` (`WorkerPool.cs:563`, `ColdSweep.cs:223`), so its baseline runs with PGO off. Under its settings, tiering does **not** shift the read cost.
>
> **Verdict revised to PARTIAL:**
> - (b) Brighter is still ruled out (identical state; no dependence on sweep count).
> - The exact-equality assertion is shown to be fragile under PGO, which is the default for `dotnet test`.
> - The specific one-off +24 seen in the mutato CI run (9,120,024: one object, not one per read) is **not reproduced and not attributed**.
>
> **Candidates for the +24:**
> - An in-process event specific to mutato. For example, a coverage-epoch or generation change mid-window would send a hit down `MutantContext.Hit`'s slow path (`lock` + `Record`), which can allocate.
> - A one-off runtime allocation.
>
> Neither has been shown.


**Hypothesis (a) holds: the problem is the test's design.** The quantity asserted by lines 67–68, exact equality of `GetAllocatedBytesForCurrentThread` totals between two windows, depends on **when** each window runs relative to tiered JIT. It does not depend on sweep count.

**Both read paths allocate a different amount per read once the methods on them tier up, while the state stays the same:**
- **Health check:** **912 → 936 B per read.** That is +24, exactly the size of the CI discrepancy.
- **Gauges:** **400 → 368 B per read.** Tier-1 code with PGO stack-allocates an enumerator, `ObservableInstrument<T>.Observe`'s `foreach`.

**Why "many" catches it.** Tier-up happens on a timer: call counting starts after a 100 ms delay and compiles on a background thread. The 1,000 warm-up reads take about 1 ms, so they cannot settle it. "Many" always runs later than "few", so it is the window where a transition lands.

**The CI failure.** "Few" was 912 × 10,000 and "many" was 9,120,024. That fits the check path changing to its 936 B/read form at the very end of the "many" window. The trace could not pin down the exact read, but the 24-byte step is now reproduced.

**Brighter is ruled out (b).**
- The "few" and "many" states are identical in every field that is read (see Evidence).
- No code on either read path depends on sweep count.
- The swapped-order run below moves the +24 to whichever window runs second.

**Refuted from triage.** "Allocation-context accounting at a refill or GC boundary" does not hold. The .NET 10 GC nets the unused tail exactly (`gc.cpp` `adjust_limit_clr`), and the control window allocated exactly 912 B per read in every run, including runs whose window contained a GC.

**mutato's part (c) is about timing only.** Its instrumentation (`MutantContext.Hit`) allocates only on the first hit, and that happens during `StateAfter` and warm-up. Its in-process setup, with R2R code, larger methods and other assemblies loaded, moves where tier-ups land.

## Evidence

- [x] **Red repro (a diagnostic copy of the test, since removed):**
  - It records the delta of every read and the gen0 GC count, and brackets the windows with a control `new byte[888]` window (912 B/read).
  - Saved at `~/.cache/brighter-mutato/lmcheck/ZzDiagReadCostProbe.cs`.

  | Run | control | gauge few / many | check few / many |
  |---|---|---|---|
  | No pause, as the test runs today (2 runs) | 9,120,000 exact | 4,000,000 / 4,000,000 | 9,120,000 / 9,120,000 (passes) |
  | 1.5 s pause between windows (2 runs) | 9,120,000 exact | 4,000,000 / **3,979,040** and **3,987,104** (drops to 368 B/read from read 9,345 / 9,597) | 9,120,000 / **9,360,000** (936 B/read throughout) |
  | Pause, and the **10,000-sweep state read first** (2 runs) | 9,120,000 exact | 4,000,000 / 4,000,000 | 9,120,000 / **9,360,000**: the +24 lands in the second window, which now holds the **10-sweep** state |

  - Every control window was exact, including those containing 1–2 gen0 GCs.
  - So the measurement mechanism is sound, and the read cost depends on tier state, not on the number of sweeps.
- [x] **Code trace** (sub-agent, opus):
  - **The state is identical at read time** (`OutboxSweeperState.cs`):
    - every loop in `StateAfter` ends in `SweepEnded(Completed)` after `LockObtained`, which sets every field it reads (`:86-96`);
    - nothing counts sweeps;
    - the clock is never read when no sweep is in progress (`:132`);
    - uncontended locks leave no managed state.
  - **Gauge path:** `MeterListener.RecordObservableInstruments` → `SweeperMeter.cs:110-136` → the empty `InMemoryOutboxCircuitBreaker.TrippedTopics` (`:100-119`). The breaker is shared and never tripped.
  - **Check path:** `OutboxSweeperInvestigateHealthCheck.cs:85-134` → `RemedyCheckConvention.cs:84-88`. It completes synchronously (`Task.FromResult`).
  - "Few" and "many" take the same branches.
  - `GetAllocatedBytesForCurrentThread` is per thread, and both paths run entirely on the test thread.

## Scope Notes

- **Fix the test, not Brighter.**
  - Keep AC-48's intent: a read "does not allocate more as sweeps accumulate", measured "per observation and per check run".
  - Drop the exact-equality claim, which the runtime does not guarantee.
- **Fix options assessed:**
  - **Remove the timing confound.** Read **one** state instance after 10 sweeps, then drive the *same* instance to 10,000 sweeps and read it again, using the same check, gauge reader and lambda.
    - T10.22 (`specs/0038-add-sweeper-health-check/tasks.md:1118`) and AC-48 (`requirements.md:391`, "that same tracker instance") describe exactly this. The current test uses two instances.
    - Even this cannot stop tier-up between the windows. The swapped run shows the second window can be +24 B/read whatever the state.
  - **Weaker assertion:** per-read growth bounded by a small tolerance, e.g. `manyPerRead <= fewPerRead + 24` (one minimum object). A real defect that grows with sweep count would still exceed it. The T10.22 red mutation adds at least 8 B per read, so it could slip under the bound and needs rechecking when the test is written.
  - **Other ways to cancel timing:** interleave several few/many windows and compare the minimum per-read cost of each, or measure in both orders.
  - The exact design is for `/bugfix:test`.
- **Rejected:** a longer warm-up, a sleep, `AggressiveOptimization`, or `NoGCRegion`. Tiering is driven by a timer, and the GC-accounting mechanism is refuted.
- **Related tests with lower exposure:**
  - `Observability/SweeperState/When_the_sweeper_state_is_driven_through_ten_thousand_sweeps_should_allocate_nothing.cs:21-26` asserts exactly 0. Its path allocates nothing at any tier.
  - `Sweeping/When_ten_thousand_sweeps_run_should_not_grow_the_per_sweep_allocation.cs`, together with `TestDoubles/AllocationReadingSweeperMeter.cs:35,43`:
    - It uses a one-sided `lastMean <= earlierMean`, which is safe against tier-ups that lower cost.
    - It has no slack against a tier transition that *raises* cost by +24, like the one seen here.
    - Worth reviewing, but it has not been seen failing.
- No other uses of `GetAllocatedBytesForCurrentThread` in the repo.

## Regression Test

The defect is in the test itself, so the rewritten test is both the regression test and the fix. It was written as a characterisation test.

- **File:** `tests/Paramore.Brighter.Core.Tests/Sweeping/When_the_sweeper_state_is_read_after_many_sweeps_should_allocate_the_same_per_read.cs`. The names are unchanged.
- **Green on arrival:** net9.0 and net10.0.
- **RED under T10.22's named mutation** (the record keeps an outcome history and `Read` copies it): the gauge assertion fails with `Values are not within tolerance 1, Expected: 528, Actual: 80448`. The mutation was reverted.
- **Robustness:** with a temporary 1.5 s pause half-way through the interleaved loop and PGO on, the check path tiered up mid-run. Both buckets read 924/924 B/read in 3 of 3 runs, so the test passed; the old design failed under the same condition. The pause was removed.

## Fix

- **File:** the same test file; no production change.
- **Change:** the test interleaves few and many reads, measures each read into its own bucket, and compares the per-read averages within one byte instead of requiring exact window totals.
- **Why it is robust:** a tier-up or any one-off runtime allocation lands in both buckets at the same moment, or shifts one average by far less than a byte. A cost that grows with sweep count still separates them.
