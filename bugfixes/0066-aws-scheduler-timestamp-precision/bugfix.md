# Bugfix: AWS scheduler writes the timestamp attribute with Convert.ToString, losing sub-second precision and depending on the current culture

**Status**: Verified

## Symptom

A message scheduled with the AWS SDK v4 scheduler is delivered later by EventBridge Scheduler's universal target, either SNS `Publish` or SQS `SendMessage`. When it arrives, its header `TimeStamp` has been cut to whole seconds:

```
Assert.Equivalent() Failure: Mismatched value on member 'TimeStamp'
Expected: 2026-11-28T19:47:02.5826563+00:00
Actual:   2026-11-28T19:47:02.0000000+00:00
```

**Reproduction (observed).** Run `tests/Paramore.Brighter.AWSScheduler.V4.Tests` with `BRIGHTER_AWS_IN_MEMORY=1`. These four tests fail on `Assert.Equivalent(message.Header, messages[0].Header)`:

- `Scheduler/Messages/Sns/When_Scheduling_A_Sns_Message.cs:88`
- `Scheduler/Messages/Sns/When_Scheduling_A_Sns_Message_Async.cs:86`
- `Scheduler/Messages/Sqs/When_Scheduling_A_Sqs_Message.cs:75`
- `Scheduler/Messages/Sqs/When_Scheduling_A_Sqs_Message_Async.cs:74`

All four carry `[Trait("Fragile","CI")]` and CI skips them, so they have never passed.

The test double is not the cause. `FakeEventBridgeScheduler.cs:116` parses the target `Input`, and `:138-165` copies each attribute's `DataType` and `StringValue` through unchanged.

## Suspected Location

**Writers in the V4 scheduler: `src/Paramore.Brighter.MessageScheduler.AWS.V4/AwsScheduler.cs`**

- `ToPublishRequest` (`:372`) writes `[HeaderNames.Timestamp] = new { StringValue = Convert.ToString(message.Header.TimeStamp), ... }` at `:388`.
- `ToSendMessageRequest` (`:421`) writes the same at `:432`.
- Every scheduler path goes through these two methods:
  - **Direct to the message's own topic or queue** (`UseMessageTopicAsTarget`): `CreateTargetAsync` at `:240` for SNS and `:251` for SQS.
  - **The `FireAwsScheduler` wrapper**, for messages: built at `:257-268`, sent at `:277` for SNS and `:288` for SQS.
  - **Request scheduling**: `ScheduleCoreAsync` builds a `FireAwsScheduler` message at `:85-98` and sends it the same way.
- On the wrapper path, the user's message is serialized into the body with System.Text.Json (`:264-266`). No `DateTimeOffset` converter is registered (`JsonSerialisationOptions.cs:33-44`), so the inner timestamp probably keeps full precision. That is unverified. Only the wrapper's own `timestamp` attribute is lossy.

**V3 scheduler.** The code is the same: `src/Paramore.Brighter.MessageScheduler.AWS/AwsScheduler.cs:367` and `:411`.

**Normal gateway producers use a different format.**

- `SnsMessagePublisher.cs:102` and `SqsMessageSender.cs:118` write `message.Header.TimeStamp.ToRfc3339()`.
- They also put a CloudEvents `time` entry into `CloudEventHeaders`, with the same format (`:130` and `:148`).
- `ToRfc3339` (`src/Paramore.Brighter/Extensions/DateTimeOffsetExtensions.cs:38-39`) produces `yyyy-MM-ddTHH:mm:ss.fffZ` in UTC with the invariant culture. That keeps **milliseconds**, not ticks.
- The V3 gateway uses the same format.

**Readers.**

- `src/Paramore.Brighter.MessagingGateway.AWSSQS.V4/SqsMessageCreator.cs:294-318` (`ReadTimestamp`) tries three sources in order:
  1. `CloudEventHeaders["timestamp"]`
  2. the `time` attribute
  3. the `timestamp` attribute
- Every attempt uses `DateTimeOffset.TryParse(string)`, which parses with the **current culture**.
- If every attempt fails, it returns `DateTimeOffset.UtcNow` without saying so (`:317`).
- `SqsInlineMessageCreator.cs:293-314` follows the same order and the same fallback.
- The scheduler writes no `CloudEventHeaders` and no `time` attribute. So a scheduled message always reaches the third branch and parses the `Convert.ToString` text.

**Places a regression test could sit, running in CI:**

- `tests/Paramore.Brighter.AWSScheduler.V4.Tests/When_a_valid_relative_delay_elapses_during_scheduling_should_still_schedule.cs` captures the `CreateSchedule` request and parses `Target.Input` at `:101`.
- `tests/Paramore.Brighter.AWSScheduler.V4.Tests/Scheduler/Messages/Sqs/When_no_sns_topics_exist_should_schedule_a_message_to_its_queue.cs` runs on its own cloud with the `FakeEventBridgeScheduler`, fires the schedule and receives the message, end to end.

The gateway's own round-trip assertions compare `TimeStamp` only to the second (`tests/Paramore.Brighter.AWS.V4.Tests/DefaultMessageAssertion.cs:57`, `AwsMessageAssertion.cs:56`).

## Root-Cause Hypothesis

**1. Lost precision.** `Convert.ToString(DateTimeOffset)` formats with the current culture's default pattern ("G" plus offset), which has no fractional seconds. For example, the invariant culture gives `11/28/2026 19:47:02 +00:00`. `ReadTimestamp` parses that back at whole-second precision.

This applies to both targets, to message and request scheduling, and to the wrapper's attribute. It is falsifiable: capture `Target.Input` and check whether the `timestamp` `StringValue` has a fractional part.

**2. Culture risk (hypothesis, possibly the more serious facet).** The writer and the reader each use their own process's current culture.

- In one process with one culture, the value round-trips, apart from the lost precision.
- Across processes with different cultures it can go wrong:
  - en-US writes `11/12/2026` (12 November). en-GB reads that as 11 December.
  - de-DE writes `28.11.2026 ...`, which may fail to parse under en-US. The reader then falls back to `UtcNow` without saying so.
  - A culture with a non-Gregorian calendar (th-TH) shifts the year.

**3. Caveat on the expected behaviour.** The gateway's own format keeps only milliseconds. If the scheduler is made to match the gateway, the four tests above still fail on sub-millisecond digits: `.5826563` would become `.582`. Those tests demand more precision than any Brighter AWS producer gives.

**Suggested direction (UNVERIFIED — to be proven or refuted in /bugfix:confirm).** Write the scheduler's timestamp the way the gateway does, with `ToRfc3339()`, which is invariant and UTC. Decide separately what precision the scheduler tests should assert.

## Confirmed Root Cause

`AwsScheduler.ToPublishRequest` (`AwsScheduler.cs:388`) and `ToSendMessageRequest` (`:432`) write the `timestamp` attribute with `Convert.ToString(message.Header.TimeStamp)`.

- There is no `DateTimeOffset` overload, and `DateTimeOffset` is not `IConvertible`, so the call becomes `IFormattable.ToString(null, null)`.
- That is the **current culture's** short-date and long-time pattern plus the offset, with no fractional seconds.

The scheduler writes no `cloudeventheaders` and no `time` attribute. So `SqsMessageCreator.ReadTimestamp` always lands on its third branch and parses that text with `DateTimeOffset.TryParse(string)`, again under the current culture. That gives two defects:

1. **Lost precision.** Even in a single process, the timestamp comes back cut to whole seconds. This is what the four tests show.
2. **Wrong dates across cultures.** When the scheduling process and the consuming process run under different cultures, the timestamp can come back as the wrong date, or as `UtcNow` without any error. This was observed; see Evidence.

The V3 scheduler has identical code (`src/Paramore.Brighter.MessageScheduler.AWS/AwsScheduler.cs:367`, `:411`).

## Evidence

- [x] **Observed: culture probe.** The same instant, 2026-11-12 19:47:02.5826563 +00:00, was written with `Convert.ToString` under one culture and read back with `DateTimeOffset.TryParse` under another:
  - Written invariant or en-US (`11/12/2026 …`), read en-GB, de-DE or ar-SA: **2026-12-11**, a different month and day.
  - Written en-GB or de-DE, read invariant or en-US: **2026-12-11**.
  - Written th-TH (`12/11/2569 …`, Buddhist calendar), read anywhere else: the year becomes **2569**. Text written elsewhere and read under th-TH gets the year **1483**.
  - Written ar-SA: **fails to parse** under every other culture tested, so the reader returns `DateTimeOffset.UtcNow` without saying so.
  - The fraction is always lost. This box's culture is en-GB, and same-culture round trips are exact only to the second.
- [x] **Observed: the gateway format reads back everywhere.** `2026-11-12T19:47:02.582Z`, the `ToRfc3339()` output, parses back as the exact UTC instant to the millisecond under all eight cultures tried: invariant, en-US, en-GB, de-DE, th-TH, ar-SA, fa-IR and ja-JP. The readers therefore need no change.
- [x] **Code trace.**
  - **The tests' messages.** All four build their message without a `timeStamp`, so `MessageHeader.cs:439` gives `UtcNow` at full tick precision.
  - **The scheduler path.** All four set `UseMessageTopicAsTarget = true`:
    - The SNS tests go through `CreateTargetAsync` `:236-240` → `ToPublishRequest` `:388`.
    - The SQS tests go through `:245-251` → `ToSendMessageRequest` `:432`.
    - None uses the `FireAwsScheduler` wrapper.
  - **The fake scheduler.** `FakeEventBridgeScheduler.cs:116`, `:138-169` copies attributes through unchanged.
  - **The reader.** Raw delivery is on by default (`SqsAttributes.cs:34`, `AWSMessagingGateway.cs:480-483`, `SqsMessageConsumer.cs:84`), so `SqsMessageCreatorFactory.cs:30-32` picks `SqsMessageCreator`. `ReadTimestamp` (`SqsMessageCreator.cs:294-318`) gets no hit on branch 1 (`cloudeventheaders["timestamp"]`) or branch 2 (`time`), and parses the `timestamp` attribute on branch 3 (`:310-315`).
  - **The observed failure matches.** The actual value is the same second as the expected value with zero ticks. The `UtcNow` fallback would have given a later value that still had a fraction.
- [x] **What "match the gateway" means.**
  - `SnsMessagePublisher.cs:102` and `SqsMessageSender.cs:118` write `TimeStamp.ToRfc3339()` (`DateTimeOffsetExtensions.cs:38-39`: UTC, invariant culture, `yyyy-MM-ddTHH:mm:ss.fffZ`, truncated to milliseconds).
  - Their `cloudeventheaders` `time` entry is never read, because branch 1 looks for `"timestamp"`. So gateway messages also land on branch 3.
  - Writing the `timestamp` attribute with `ToRfc3339()` therefore matches the gateway exactly.

## Scope Notes

**In scope**

- **V4 scheduler:** `src/Paramore.Brighter.MessageScheduler.AWS.V4/AwsScheduler.cs:388`, `:432`. Use `ToRfc3339()`.
- **V3 scheduler, for parity:** `src/Paramore.Brighter.MessageScheduler.AWS/AwsScheduler.cs:367`, `:411`. Identical code, same fix.
- **The four Fragile scheduler tests** (`Scheduler/Messages/{Sns,Sqs}/When_Scheduling_A_{Sns,Sqs}_Message{,_Async}.cs`) must expect gateway precision: `TimeStamp` in UTC, truncated to milliseconds.
  - Once `TimeStamp` matches, the members compared after it all match: `TraceParent`, `TraceState`, `Type` and `WorkflowId`.
  - The received `Bag` has an extra `ReceiptHandle`, which a non-strict `Equivalent` allows.
  - So these tests should then pass whole.

**Not in scope (noted)**

- **The wrapper path's inner message is not lossy.** System.Text.Json's default writes ISO 8601 with 7 fraction digits. When the schedule fires, it is re-sent through the gateway, which applies the gateway's millisecond precision.
- **Readers use `TryParse` without a culture**: V4 `SqsMessageCreator.cs:297,305,312` and `SqsInlineMessageCreator.cs:296,302,308`, plus the V3 equivalents. They parse ISO text exactly under every culture probed, so this is not a defect once the writers are fixed.
- **Branch 1 of `ReadTimestamp`** looks for `cloudeventheaders["timestamp"]`, but producers write `"time"`, so the CloudEvents time is never read.
- **The scheduler writes no `cloudeventheaders` at all.** On a direct schedule, non-default `Source`, `Type`, `SpecVersion`, `DataSchema`, `TraceParent`, `TraceState` and `Baggage` are lost. On the direct SNS path with raw delivery, `Subject` is lost too.
- **On the wrapper path, `CreateTargetAsync` resolves the target from `message`, not `schedulerMessage`** (V4 `:270`, `:281`; V3 `:268`, `:280`). The Via_FireScheduler tests hide this, because they set `SchedulerTopicOrQueue` to the message's own topic.
- **Inner header `JobId` and `WorkflowId`** are get-only, so deserialisation does not restore them.
- **`MessageHeader.cs:396`** says the timestamp "will be rounded to seconds". Nothing does that.

## Regression Test

Both tests stamp the message `2026-11-12T19:47:02.582Z`, schedule it under en-US, and read it back under en-GB. Neither is `Fragile`, so CI runs them.

- `tests/Paramore.Brighter.AWSScheduler.V4.Tests/Scheduler/Messages/When_a_scheduled_message_is_read_under_another_culture_should_keep_its_timestamp.cs` (`AwsSchedulerTimestampTests`)
  - Covers both writers: a theory over the SQS and SNS targets.
  - Runs end to end on the test's own `InMemoryAwsCloud`: schedule, fire through `FakeEventBridgeScheduler`, then receive with `SqsMessageConsumer`.
  - Asserts the received `TimeStamp` equals the stamped value.
  - RED: `Actual: 2026-12-11T19:47:02.0000000+00:00`.
- `tests/Paramore.Brighter.AWSScheduler.Tests/When_a_scheduled_message_is_read_under_another_culture_should_keep_its_timestamp.cs` (`AwsSchedulerTimestampTests`, V3)
  - Covers the V3 publish writer only. V3 has no in-memory cloud, so reaching the SQS writer would need a real SQS lookup.
  - Captures the `CreateSchedule` request and parses its `timestamp` attribute under en-GB.
  - RED: same Expected and Actual as the V4 test.

## Fix

Both schedulers now write the `timestamp` attribute with `message.Header.TimeStamp.ToRfc3339()`, which is what the gateway's producers write: UTC, invariant culture, milliseconds.

- `src/Paramore.Brighter.MessageScheduler.AWS.V4/AwsScheduler.cs`: in `ToPublishRequest` and `ToSendMessageRequest`.
- `src/Paramore.Brighter.MessageScheduler.AWS/AwsScheduler.cs`: in `ToPublishRequest` and `ToSendMessageRequest` (V3 parity).
- The 4 Fragile tests (`tests/Paramore.Brighter.AWSScheduler.V4.Tests/Scheduler/Messages/{Sns,Sqs}/When_Scheduling_A_{Sns,Sqs}_Message{,_Async}.cs`) now stamp their message with a UTC timestamp truncated to the millisecond. `Assert.Equivalent` on the header therefore expects the precision the transport carries, and the tests pass.
