# Bugfix: InMemoryTransactionProvider.CommitAsync throws ArgumentOutOfRangeException ('creationOptions')

**Linked Issue**: none
**Status**: Verified

## Symptom

**Observed:** Calling `InMemoryTransactionProvider.CommitAsync()` while a transaction is open throws before anything is committed:

```
System.ArgumentOutOfRangeException : Specified argument was out of the range of valid values. (Parameter 'creationOptions')
   at System.Threading.Tasks.TaskFactory.CheckFromAsyncOptions(TaskCreationOptions creationOptions, Boolean hasBeginMethod)
   at System.Threading.Tasks.TaskFactory`1.FromAsyncImpl(...)
   at Paramore.Brighter.InMemoryTransactionProvider.CommitAsync(CancellationToken cancellationToken) in .../InMemoryTransactionProvider.cs:line 71
```

**Expected:** The open `CommittableTransaction` is committed, so `transaction.TransactionInformation.Status == TransactionStatus.Committed`. The provider should also end up in the same state as after the sync `Commit()`: no open transaction, and the ambient `Transaction.Current` set back to what it was before `GetTransaction()`.

**Reproduction** (seen on net10.0; the library targets `netstandard2.0;net8.0;net9.0;net10.0` per `src/Directory.Build.props:42`):

```csharp
var provider = new InMemoryTransactionProvider();
var transaction = provider.GetTransaction();
await provider.CommitAsync();   // throws ArgumentOutOfRangeException
Assert.Equal(TransactionStatus.Committed, transaction.TransactionInformation.Status);
```

If no transaction is open, `CommitAsync` returns `Task.CompletedTask` early (lines 69-70) and does not throw. That is why the fault only shows once `GetTransaction()`/`GetTransactionAsync()` has been called.

**Impact:**
- This is Brighter's default provider. When `TransactionProvider` is not configured, `src/Paramore.Brighter.Extensions.DependencyInjection/ServiceCollectionExtensions.cs:345` falls back to it (`busConfiguration.TransactionProvider ?? typeof(InMemoryTransactionProvider)`), and so does the deferred-resolution overload at `:505`. Both register it as `IAmABoxTransactionProvider` (`:366-367`, `:502`).
- No framework code calls `CommitAsync` on a box transaction provider. Nothing in `src/Paramore.Brighter`, `src/Paramore.Brighter.ServiceActivator` or `src/Paramore.Brighter.Extensions.DependencyInjection` does. `InMemoryOutbox` takes the provider but documents it as "not used for the In Memory Outbox" (`src/Paramore.Brighter/InMemoryOutbox.cs:128,165,185,215`).
- So the people affected are users who inject the default `IAmABoxTransactionProvider` / `IAmABoxTransactionProvider<CommittableTransaction>` into their own async handlers and follow the documented transactional-outbox pattern (`GetTransactionAsync` → `DepositPostAsync` → `CommitAsync`).
- The samples that call `_transactionProvider.CommitAsync(...)` (for example `samples/Tutorials/03-DurableOutbox/GreetingsSender/AddGreetingHandlerAsync.cs:93`, `samples/WebAPI/WebAPI_Dapper/GreetingsApp/Handlers/AddGreetingHandlerAsync.cs:73`) all use relational providers, so no sample hits this.
- No test anywhere in `tests/` references `InMemoryTransactionProvider` (or its old name `CommittableTransactionProvider`). The code path has no test coverage, which explains how the bug went unnoticed.

## Suspected Location

- `src/Paramore.Brighter/InMemoryTransactionProvider.cs:67-72`: the `CommitAsync` method. The line that throws:
  ```csharp
  return Task.Factory.FromAsync(_transaction.BeginCommit, _transaction.EndCommit, null, TaskCreationOptions.RunContinuationsAsynchronously);
  ```
  (line 71)
- `src/Paramore.Brighter/InMemoryTransactionProvider.cs:56-60`: the sync `Commit()`, which commits and then calls `Close()`. This is the behaviour `CommitAsync` should match.
- `src/Paramore.Brighter/InMemoryTransactionProvider.cs:47-51`: `Close()`, which sets `Transaction.Current = _existingTransaction` and `_transaction = null`.
- `src/Paramore.Brighter/InMemoryTransactionProvider.cs:125-129`: `RollbackAsync()`, which delegates to `Rollback()` and so does call `Close()` (lines 114-118). The async rollback is symmetric with its sync version; the async commit is not.
- `src/Paramore.Brighter/InMemoryTransactionProvider.cs:78-87` and `:104`: `GetTransaction()` stores `_existingTransaction` and sets `Transaction.Current`; `HasOpenTransaction` is just `_transaction != null`.
- `src/Paramore.Brighter/IAmABoxTransactionProvider.cs:14-24`: the contract (`Close`, `Commit`, `CommitAsync`).
- Reference implementations of the post-commit contract:
  - `src/Paramore.Brighter/RelationalDbTransactionProvider.cs:35-42` (`Commit`) and `:48-58` (`CommitAsync`). Both commit and then set `Transaction = null`, so `HasOpenTransaction` (`:116`) becomes false.
  - `src/Paramore.Brighter.PostgreSql/PostgreSqlTransactionProvider.cs:50-58`: `await transaction.CommitAsync(cancellationToken); Transaction = null;`. The MySql, Sqlite and EF Core variants have the same shape.
- DI default: `src/Paramore.Brighter.Extensions.DependencyInjection/ServiceCollectionExtensions.cs:345` and `:505`.

**Provenance (checked with `git log -S`):** The faulty `FromAsync(... RunContinuationsAsynchronously)` line was added in commit `1cdc04b60` ("Binary payloads (#2560)", 2023-11-06), when the class was still called `CommittableTransactionProvider`. PR #3754 "Transaction Provider Scope" (2025-09-11) only renamed it to `InMemoryTransactionProvider`.

## Root-Cause Hypothesis

**Primary hypothesis (the exception):** `TaskFactory.FromAsync(beginMethod, endMethod, state, creationOptions)` only accepts this subset of `TaskCreationOptions`: `AttachedToParent | DenyChildAttach | HideScheduler | PreferFairness | LongRunning`. The begin-method overloads also reject `LongRunning` and `PreferFairness`, each with its own message. Any other bit fails `TaskFactory.CheckFromAsyncOptions`'s general-validity check and throws a plain `ArgumentOutOfRangeException(creationOptions)`.

`TaskCreationOptions.RunContinuationsAsynchronously` (value 64) is outside that mask. So `InMemoryTransactionProvider.cs:71` throws every time it runs, which is whenever `_transaction` is non-null. The exception is raised during argument validation, before `BeginCommit` is called, so the transaction is never committed.

Two things support this:
- The stack trace ends at `CheckFromAsyncOptions(creationOptions, hasBeginMethod)`.
- The message is the generic one, not the specific LongRunning/PreferFairness messages, which matches the general-validity branch.

The rule is not specific to net10.0, so it should reproduce on net8.0, net9.0 and net10.0 alike. The flag looks like it was copied from `GetTransactionAsync` (`InMemoryTransactionProvider.cs:96`), where `RunContinuationsAsynchronously` is valid on a `TaskCompletionSource`.

Suggested cause ("`Task.Factory.FromAsync` rejects `TaskCreationOptions.RunContinuationsAsynchronously`"): **consistent with the code and stack trace; UNVERIFIED — to be proven or refuted in /bugfix:confirm.**

**Secondary observation (same method, separate defect, hidden behind the first):** If the `FromAsync` call did not throw, `CommitAsync` would still break the provider's contract in three ways:
1. It never calls `Close()`. Unlike `Commit()` (`:56-60`) and `RollbackAsync()` (`:125-129`), it leaves `_transaction` set, so `HasOpenTransaction` stays `true`. It also leaves `Transaction.Current` pointing at the committed transaction instead of restoring `_existingTransaction`.
2. Because of (1), a later `GetTransaction()` would return the already-committed `CommittableTransaction` instead of creating a new one, and a second `CommitAsync()` would try to commit it again.
3. It ignores `cancellationToken`. This is minor, since `BeginCommit`/`EndCommit` cannot be cancelled.

Every relational provider clears its transaction after an async commit (`RelationalDbTransactionProvider.cs:52-53`, `PostgreSqlTransactionProvider.cs:55-56`), so the contract does expect "no open transaction after commit." This is a separate defect from the exception, but it is in the same method and would surface as soon as the exception is fixed. /bugfix:confirm should decide whether it falls inside this bugfix's scope.

To check in /bugfix:confirm (unverified): whether `Transaction.Current` (thread-static unless it comes from a `TransactionScope` with async flow) is still visible across `await` boundaries between `GetTransactionAsync` and `CommitAsync`. That affects how meaningful "restoring the ambient transaction" is on the async path.

**Falsifiable predictions to check in /bugfix:confirm:**
- (a) The repro above throws `ArgumentOutOfRangeException` with `ParamName == "creationOptions"` on net8.0, net9.0 and net10.0.
- (b) The same `FromAsync` call with `TaskCreationOptions.None` does not throw, and the transaction ends up `Committed`.
- (c) After a successful `CommitAsync` with the current body (exception aside), `HasOpenTransaction` is still `true` and `Transaction.Current` has not been restored. After sync `Commit()`, `HasOpenTransaction` is `false`.

## Confirmed Root Cause

**Verdict: CONFIRMED.** Removing the bad option alone is only a PARTIAL fix (see Suggested-Fix Assessment).

At `src/Paramore.Brighter/InMemoryTransactionProvider.cs:71`, `CommitAsync` calls `Task.Factory.FromAsync(_transaction.BeginCommit, _transaction.EndCommit, null, TaskCreationOptions.RunContinuationsAsynchronously)`.

`TaskFactory.CheckFromAsyncOptions` only accepts `AttachedToParent | DenyChildAttach | HideScheduler | PreferFairness | LongRunning`. When a begin method is passed, it also rejects `LongRunning` and `PreferFairness`. `RunContinuationsAsynchronously` (0x40) is outside the accepted set, so line 71 throws `ArgumentOutOfRangeException(creationOptions)` whenever `_transaction != null`. The check is argument validation and runs before `BeginCommit`, so the `CommittableTransaction` is never committed and stays `Active`.

The rule is not tied to one runtime: it fails the same way on .NET 8, 9 and 10. The line has been there since the file was added in `1cdc04b60` (#2560, 2023-11-06). The flag looks copied from the valid `TaskCompletionSource` use at `:96`.

Hidden behind the exception is a second defect in the same method. `CommitAsync` (`:67-72`) never calls `Close()`, whereas `Commit()` (`:56-60`), `Rollback()` (`:114-118`) and `RollbackAsync()` (`:125-129`) all do. Once the exception is fixed, a successful async commit would still leave:
- `HasOpenTransaction` (`:104`) returning `true`, against the interface's "Is there a transaction open?" (`IAmABoxTransactionProvider.cs:26-29`);
- `GetTransaction()` (`:80`) handing back the already-committed transaction instead of a new one;
- `Transaction.Current` not restored to `_existingTransaction`.

## Evidence

- [x] Code-trace:
  1. `InMemoryTransactionProvider.cs:78-87`: `GetTransaction()` sets `_transaction`, saves `_existingTransaction`, and sets `Transaction.Current`.
  2. `:69-70`: the guard is skipped because `_transaction` is not null. With no open transaction the method returns `Task.CompletedTask`.
  3. `:71`: `FromAsync(..., RunContinuationsAsynchronously)` goes to `CheckFromAsyncOptions` and fails the general-validity mask. It throws AOORE with ParamName `creationOptions` and the generic message.
  4. `:67-72`: there is no `Close()` and nothing clears `_transaction`. `HasOpenTransaction` at `:104` is just `_transaction != null`.
- [x] Red repro: a scratch console program referencing this checkout's `src/Paramore.Brighter` (outside the repo) ran on .NET 8.0.31, 9.0.19 and 10.0.16, with identical results on all three:
  - (a) `GetTransaction()` then `await CommitAsync()` gives AOORE with `ParamName=creationOptions`; the transaction status stays `Active`.
  - (a') `CommitAsync()` with no open transaction completes.
  - (b) The same `FromAsync(BeginCommit, EndCommit, null, TaskCreationOptions.None)` on a fresh `CommittableTransaction` ends `Committed`. So the option is the only blocker, and `BeginCommit`/`EndCommit` work on .NET Core.
  - (c) After sync `Commit()`, `HasOpenTransaction` is `false` and `Transaction.Current` is restored. The async half (that `HasOpenTransaction` stays `true`) cannot be run today because (a) throws first, so it is proven by the code trace above.
  - (d) `Transaction.Current` set by `GetTransactionAsync()` is gone after `await Task.Delay(10)`. The ambient is thread-static and does not flow across awaits.

## Suggested-Fix Assessment

**PARTIAL.** "`FromAsync` rejects `RunContinuationsAsynchronously`" is the correct and complete cause of the exception. But removing or replacing the option alone leaves the missing `Close()` described above.

**Is "CommitAsync must Close()" an interface contract?** Not in so many words. The interface XML only says "Allows asynchronous commit of a transaction" (`IAmABoxTransactionProvider.cs:21-24`). Providers also differ: `DynamoDbUnitOfWork` keeps `_tx` until `Close()`. The samples call `Close()` in `finally` after `CommitAsync`, so a flag-only fix would work for callers who follow that pattern.

Calling `Close()` should still be part of this fix:
- This class's own `Commit()` and `RollbackAsync()` already close.
- Most providers report `HasOpenTransaction == false` after `CommitAsync`: `RelationalDbTransactionProvider.cs:48-58`, `PostgreSqlTransactionProvider.cs:50-58`, `MySqlTransactionProvider.cs:57-64`, Firestore, MongoDb, and the EF Core providers.
- This provider is the DI default, so users who never call `Close()` would otherwise get a committed transaction back from `GetTransaction()` later.

Two fix shapes are viable for `/bugfix:fix`:
1. **Mirror `RollbackAsync`:** `Commit(); return Task.CompletedTask;`, optionally checking `cancellationToken` first.
   - The behaviour matches `Commit()` exactly.
   - `Close()` runs on the caller's thread, the same thread that last saw `Transaction.Current`.
   - It matches the base `RelationalDbTransactionProvider.CommitAsync`, which commits synchronously.
   - Cost: it blocks if durable resources are enlisted.
2. **`async` with `await Task.Factory.FromAsync(BeginCommit, EndCommit, null)` and then `Close()`.**
   - It is truly asynchronous.
   - If `BeginCommit` does not complete synchronously, `Close()` runs on the completion thread. It then writes the thread-static `Transaction.Current` on a thread that was never the ambient one.

The sub-agent recommends shape 1 as the minimal, exact-parity change.

## Scope Notes

- **IN SCOPE:** `InMemoryTransactionProvider.cs:71`, the invalid `TaskCreationOptions`. This is the cause of the exception.
- **IN SCOPE:** `InMemoryTransactionProvider.cs:67-72`, the missing `Close()` after a successful commit. The regression test should assert:
  - the status is `Committed`;
  - `HasOpenTransaction` is `false`;
  - the previous ambient transaction is restored.
- **IN SCOPE (minor):** `:67` ignores `cancellationToken`. At most, check it before committing; the commit itself cannot be cancelled.
- **OUT OF SCOPE (no other instances):** `FromAsync(` appears only at `InMemoryTransactionProvider.cs:71` in `src/`. Every other `RunContinuationsAsynchronously` goes to a `TaskCompletionSource` constructor, which is valid. No other provider uses `CommittableTransaction`.
- **OUT OF SCOPE (pre-existing, separate issue):** thread-static `Transaction.Current` across awaits (`:49,82,84`, probe (d)).
  - `GetTransaction()` sets the ambient on thread T1. After any real await, `Close()` restores `_existingTransaction` on a different thread T2.
  - T1 keeps the finished transaction as its ambient, and ADO.NET connections opened later on that pool thread with auto-enlist could pick it up.
  - This already affects `RollbackAsync` and the sample `finally { Close(); }` pattern. Adding `Close()` to `CommitAsync` does not create it.
- **OUT OF SCOPE (parity gap elsewhere):** `src/Paramore.Brighter.Spanner/SpannerUnitOfWork.cs:72-78`. Its `CommitAsync` does not set `Transaction = null`, but the inherited sync `Commit()` does (`RelationalDbTransactionProvider.cs:35-42`). So `HasOpenTransaction` stays `true` after an async commit there. Worth a separate issue.
- **OUT OF SCOPE (consistent by design):** `src/Paramore.Brighter.DynamoDb/DynamoDbUnitOfWork.cs:58,65-79` keeps `_tx` until `Close()` on both the sync and async paths.
- **Not verified:** the commit-failure path (a caller's `RollbackAsync` then calling `Rollback()` on an already-aborted transaction). With shape 1 this matches today's sync `Commit()` path.

## Regression Test

Both tests are in `tests/Paramore.Brighter.InMemory.Tests/Transactions/` and were approved at the test gate:

- `When_committing_a_transaction_async_should_commit_it.cs`
  - **Pins:** with a transaction open, `CommitAsync` commits it, so its status is `Committed`.
  - **Red today:** `ArgumentOutOfRangeException (Parameter 'creationOptions')`.
- `When_committing_a_transaction_async_should_close_it_and_restore_the_previous_ambient_transaction.cs`
  - **Pins:** after `CommitAsync`, `HasOpenTransaction` is `false` and `Transaction.Current` is the previous ambient transaction again.
  - **Red today:** the same exception.

**Each test catches a different defect.** With only the `FromAsync` option removed from the source (then reverted), the first test passes and the second still fails at `Assert.False(provider.HasOpenTransaction)`, because nothing calls `Close()`.

**Fix shape this commits us to:** the check that the ambient transaction is restored only holds if `CommitAsync` restores it on the caller's thread. That means completing synchronously, as `RollbackAsync` does. This was accepted at the gate.

**Not tested:** the optional cancellation-token check.

## Fix

`src/Paramore.Brighter/InMemoryTransactionProvider.cs`: when a transaction is open, `CommitAsync` now calls `Commit()` and returns `Task.CompletedTask`, the same way `RollbackAsync` delegates to `Rollback()`. This removes the `FromAsync` call and its invalid `TaskCreationOptions`. The transaction is now committed and then closed: `HasOpenTransaction` becomes `false` and the previous ambient transaction is restored on the caller's thread.

The early return when no transaction is open is kept. `Commit()` calls `Close()` unconditionally, so without the guard, calling `CommitAsync` with nothing open would overwrite the caller's ambient transaction. Today it is a no-op.

The XML summary now says the method closes the transaction.

The optional cancellation-token check was not added: the commit itself cannot be cancelled, and no test asks for it.

Both regression tests pass on net9.0 and net10.0, and `Paramore.Brighter` builds for netstandard2.0.
