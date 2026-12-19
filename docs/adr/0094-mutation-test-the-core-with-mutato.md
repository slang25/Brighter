---
id: 0094-mutation-test-the-core-with-mutato
title: "Mutation Test the Core with mutato"
status: Proposed
author:
  - "Stuart Lang"
created: 2026-12-17
summary: "Mutation tests Paramore.Brighter and Paramore.Brighter.ServiceActivator with mutato in a GitHub Actions workflow (changed lines per pull request, the whole core nightly) against the Core, InMemory and Extensions suites; the suites drop real-time waits for fake clocks and signals, and no test code references the runner."
tags:
  - "testing"
  - "meta"
---

# 94. Mutation Test the Core with mutato

Date: 2026-12-17

## Status

Proposed

## Context

Brighter's core has a large unit-test suite, and code coverage says most of the core runs under it.
Coverage does not say whether a test would fail if that code were wrong. A test can execute a line
and assert nothing about what the line did. Mutation testing measures that directly: it makes small
changes to the code, called mutants, and checks whether some test fails for each one.

### Terms

- **Mutant** — one small, deliberate change to the code under test, such as `<` made into `<=`.
- **Killed** — at least one test failed with the mutant in place. **Survived** — every test passed.
- **Score** — killed mutants as a share of the mutants that some test executes.
- **Suite** — one test project that the run scores mutants against.
- **Hang** — a mutant that makes a test run until the runner's per-test deadline ends it. A hang
  counts as a kill.

### Scope

**In scope:**

- Which assemblies are mutated, and which test suites score them.
- When the mutation run happens in CI, and over how much of the code.
- What the test suites must do so that a mutation run is fast and its verdicts can be trusted.

**Out of scope:**

- A minimum score. No pull request fails on its score. The run reports, and it does not gate.
- Transports, stores and DI extensions. Their suites need brokers or databases, so a mutation run
  cannot stand them up.
- The TDD approval gate. [ADR 0071](0071-tdd-review-gear.md) owns it, and nothing here changes it.

### What a mutation run exposes in a test suite

A mutation run executes each test hundreds of times, in long-lived worker processes, beside other
workers. A suite that is green under one `dotnet test` can fail under those conditions:

| Defect in the suite | What a mutation run reports |
| --- | --- |
| A test waits on the real clock | Every mutant it covers costs that wait again. One 2 s test covered 116 mutants |
| A test counts calls in static state it never resets | A false kill for whichever mutant runs it second |
| A test races a background loop or a timer | Random kills and random survivals |
| A wait has no deadline the runner can end | A hard-killed worker, and a cold restart for the next mutant |

Each defect is also a defect under plain `dotnet test`. The mutation run makes it frequent enough to
see.

### The forces

- **A full run has to finish overnight on a hosted runner.** An `ubuntu-latest` runner has four
  cores. A run that takes hours does not get looked at.
- **A pull request run has to be cheap.** It must cost about a build and a few mutants, not a full run.
- **A verdict has to be repeatable.** A score that moves between two runs of the same commit gives
  no signal.
- **The core keeps static state.** Registries, caches and lazies run their initialisers once per
  process, so code that runs only on first touch must be scored in a fresh process.
- **Brighter logs through source-generated `[LoggerMessage]` calls.** Mutating a log call is rarely
  behaviour that a test should pin.
- **Test code must not depend on the runner it happens to run under.** A suite that calls a
  runner's API in a hundred places cannot drop that runner.

## Decision

**Mutation test `Paramore.Brighter` and `Paramore.Brighter.ServiceActivator` with mutato in a GitHub
Actions workflow: changed lines on each pull request, the whole core every night, and the test
suites kept free of real-time waits so that a full run takes about fifteen minutes.**

The run reports a score and the surviving mutants. It does not fail a build. Three suites score the
mutants, and each one runs only against the mutants that an earlier suite left alive.

### The mechanism, end to end

```mermaid
sequenceDiagram
    participant GH as Mutation workflow
    participant Cache as Actions cache
    participant M as mutato
    participant S as Test suite (x3)
    GH->>Cache: restore run history (this branch, else master)
    GH->>M: run (pull request: --since base, night: whole core)
    M->>M: build Release, generate mutants
    loop each suite, in order
        M->>S: coverage pass — which tests execute which mutant
        M->>S: recheck pass — which mutants run only on first touch
        M->>S: sweep — each live mutant, against its covering tests, last killer first
    end
    M->>GH: score, survivors, HTML report
    GH->>Cache: save run history
```

Three invariants come from that sequence:

- **A suite only sees the mutants still alive.** Core.Tests runs first, then InMemory.Tests, then
  Extensions.Tests. A mutant killed by an earlier suite is not run again.
- **A mutant runs only the tests that execute it.** The coverage pass records the mapping. The sweep
  never runs a whole suite for one mutant, except for a mutant that runs only on first touch.
- **The run history orders tests, and decides nothing.** Each verdict is observed in this run. The
  history only puts the test that killed a mutant last time first, so a kill costs one test.

### Where the pieces live

```mermaid
flowchart LR
    subgraph repo["Repository root"]
        wf[".github/workflows/mutation.yml"]
        cfg[".mutato/config.jsonc"]
        tool[".config/dotnet-tools.json — mutato"]
    end
    subgraph src["Mutated assemblies (unchanged)"]
        core["Paramore.Brighter"]
        sa["Paramore.Brighter.ServiceActivator"]
    end
    subgraph tests["Test suites"]
        ct["Core.Tests"]
        it["InMemory.Tests"]
        et["Extensions.Tests"]
    end
    wf --> tool
    tool --> cfg
    cfg --> src
    cfg --> tests
```

No assembly references mutato, production or test. mutato reaches the suites only by running them,
so the suites run under a plain `dotnet test` exactly as they did before.

### Key Components

#### The roles, and what each is responsible for

| Role | Type | Responsibilities | Responsibility classifier | Collaborators |
| --- | --- | --- | --- | --- |
| Decides when to mutate, and how much | `mutation.yml` workflow | Runs changed lines on a pull request and the whole core at night. Restores and saves the run history | **deciding** | mutato, Actions cache |
| Knows what to mutate | `.mutato/config.jsonc` | Names the assemblies, the suites, the excluded files and the ignored methods | **knowing** | mutato |
| Mutates and scores | mutato (dotnet tool) | Generates mutants, maps tests to mutants, runs the sweeps, writes the report | **doing** | the suites |
| Makes time pass without waiting | the suites' fake clocks | Runs timers and delays on a controlled clock, so a test does not wait on the real one | **doing** | `FakeTimeProvider` |

The split that matters is between the workflow, which decides, and the suites, which know nothing of
mutation testing. A suite that is fast and deterministic under `dotnet test` is fast and deterministic
under mutato.

#### Where each type is touched

| Assembly | Type | Change |
| --- | --- | --- |
| Repository root | `mutation.yml`, `config.jsonc`, `dotnet-tools.json` | New |
| `Core.Tests`, `InMemory.Tests`, `Extensions.Tests` | Waits and fake clocks | Real-time waits replaced by fake clocks and signals |

Unchanged: every assembly under `src/`, `Directory.Packages.props`, the main CI workflow, and every
test project outside the three suites.

### Technology Choices

#### Why mutate only the two core assemblies?

Their suites need no infrastructure. A transport or store suite needs a live broker or database, and
a mutation run starts thousands of test processes. The relational outbox and inbox base classes in
the core are excluded for the same reason. No core test reaches them, so their mutants could only be
reported as not covered. The obsolete `TimeoutPolicyHandler` is excluded too: its tests have been
skipped since 2020, pending a move to Polly's timeout, so its mutants would also only be not covered.

#### Why three suites, in that order?

Core.Tests kills most mutants. InMemory.Tests and Extensions.Tests pin core behaviour that Core.Tests
does not, such as the in-memory scheduler, outbox and inbox, and the handler and mapper factories.
The two suites added about five points to the score. Running them after Core.Tests means each one
runs only against what Core.Tests left alive.

#### Why ignore the `Log.*` calls?

The source-generated log calls made 244 mutants, and 157 of them survived. That was nearly a fifth of
all survivors. A test that asserts a log line still runs. Only the mutants of the log call itself
are left out.

#### Why turn verdict reuse off, but keep the history?

A reused verdict is a claim from an earlier commit. Each night's run observes every verdict again,
so the score describes the commit that it ran on. The history still orders tests, which is where its
saving comes from.

#### Why six workers on a four-core runner?

The suites mostly wait, so one worker keeps less than one core busy. Six workers fill the idle cores.
At eight workers, timing-sensitive tests start to fail under contention.

#### Why `recheck`?

The core suite's coverage pass takes more than 60 seconds, so mutato would skip its second unmutated
pass by default. That pass finds the mutants that run only on first touch, so that they are scored in
a fresh process and not reported as false survivors.

### Implementation Approach

1. Fix the defects that a mutation run exposed in the suites: unreset static counters, races with
   background loops and timers, and real Polly retry delays.
2. Add tests that kill the surviving mutants that cost most to run.
3. Add the tool, `.mutato/config.jsonc` and `.github/workflows/mutation.yml`.
4. Replace the suites' fixed real-time waits with fake clocks and signals.
5. Move the suites' Polly registries onto a clock that skips delays.

## Consequences

### Positive

- The core gets a measured score, about 72% today, and a list of surviving mutants to work from.
- A pull request that changes core code sees the survivors on its own changed lines.
- The work to make mutation testing fast also made the plain suites faster and less flaky.

### Negative

- A full run costs about fifteen minutes of runner time each night. Hosted runners vary a lot: one
  commit has taken from twelve to nineteen minutes on different days, so only runs started together
  can be compared.
- A mutant that leaves a test's wait blocked forever ends in a hard kill and a worker restart, about
  200 of them in a full run. Alternative 6 records why that cost is accepted.
- The repository depends on a pre-1.0 tool. A breaking change in mutato means changing the workflow
  and the config.
- A pull request that touches the core or the three suites runs one more workflow.

### Risks and Mitigations

| Risk | Mitigation |
| --- | --- |
| A new test waits on the real clock, and every run gets slower | mutato reports the costliest test classes in each run's log |
| A hosted runner is slow, and the job runs out of time | The job has a 30-minute timeout, about twice a normal run |
| The score moves between runs of the same commit | Verdict reuse is off. Kills that hung beside other workers are read again alone before they count |
| mutato is abandoned | Only the workflow, the config and the tool manifest reference it. Removing them leaves the suites unchanged |

## Alternatives Considered

**1. Do nothing.** Keep code coverage as the only measure of the suites. **Rejected because**
coverage cannot find a test that runs code and asserts nothing about it.

**2. Stryker.NET.** The established .NET mutation tester. **Not chosen because** this suite's
problem is timing: tests that wait, race and hang. mutato ends a hung test at a per-test deadline,
reads kills that hung beside other workers again alone, and scores first-touch mutants in a fresh
process. Stryker.NET was not run against this codebase, so this ADR records no measured comparison.
mutato writes the Stryker JSON report schema, so Stryker's dashboards and viewers still work.

**3. A declared map from test namespaces to code namespaces.** Each suite would run only against the
code that it is declared to cover. **Rejected because** it saved no measurable time. Scoping
InMemory.Tests to the `InMemory*.cs` files cut its sweep by two to three minutes, but the score fell,
and the Core.Tests sweep varies by more than the saving between two runs of the same commit.

**4. Mutate on every push to `master`.** **Rejected because** a full run on every push costs more
runner time than the signal is worth. A nightly run reports the same survivors at most a day later.

**5. Make the message pumps wait out a channel failure on an injectable clock.** The pumps' channel
failure delay would then pass instantly under test. **Rejected because** it changes production code
to save test time, and two runs with it were no faster than two without it.

**6. Cooperative hooks from `Mutato.Testing` in the test code.** The package gives a test the
runner's per-test deadline as a cancellation token, and lets a fake clock declare each wait so that
a mutant asking for a far longer one fails at once. The suites would pass the token to about 290
waits. **Rejected because** the hooks did not make a run measurably faster. Twelve full runs tried
the token and the declared waits on and off in each combination. Every combination finished within
the variation between runners. The token ended about 100 more hung mutants in-process per run, so a
run made about 90 fewer worker restarts. A restart costs too little for that saving to show. The
declared waits changed nothing measurable. The hooks would put a test-only package and a runner's
API into about 290 places in the suites for no measured saving.

## References

- Related ADRs:
  - [ADR 0071: Shiftable Review Gear for the TDD Approval Gate](0071-tdd-review-gear.md) — the TDD
    process that tests added for surviving mutants follow
- External references:
  - [mutato](https://mutato.dev)
  - [Stryker mutation testing report schema](https://github.com/stryker-mutator/mutation-testing-elements/tree/master/packages/report-schema)
