# Bugfix: FindTopicAsync throws ArgumentNullException when the region has no SNS topics (SDK v4)

**Status**: Verified

## Symptom

**Observed.** With AWS SDK for .NET v4 (`AWSSDK.SimpleNotificationService` 4.0.100.16), `IAmazonSimpleNotificationService.FindTopicAsync(topicName)` throws `ArgumentNullException: Value cannot be null. (Parameter 'source')` when the account and region have no SNS topics. For an empty region, real AWS returns `<ListTopicsResult><Topics/></ListTopicsResult>`. This was checked in eu-north-1. SDK v4 leaves `ListTopicsResponse.Topics` null, and its own `FindTopicAsync` then runs a LINQ operator over that null list. InMemoryAws 2.0.0 does the same.

Effects in Brighter:

- **Scheduling to an SQS queue fails.** `AwsScheduler.ScheduleAsync` throws if no SNS topic exists, because `CreateTargetAsync` looks up a topic before it looks up the queue.
- **Topic validation by name fails with the wrong exception.** With `TopicFindBy.Name` and `OnMissingChannel.Validate` (or `Assume` on the producer), the caller gets `ArgumentNullException` instead of `BrokerUnreachableException` ("could not find topic").

**Expected.** An absent topic means null, or "not found":

- The scheduler falls through to the queue lookup.
- Validation reports `(false, null)`, and the gateway turns that into `BrokerUnreachableException`.

**Reproduction (observed).**

1. Run `tests/Paramore.Brighter.AWSScheduler.V4.Tests` with `BRIGHTER_AWS_IN_MEMORY=1`.
2. `SqsSchedulingAsyncMessageViaFireSchedulerTest.When_Scheduling_A_Sqs_Message_Via_FireScheduler_Async` fails intermittently at `AwsScheduler.GetTopicAsync -> GetTopicArnAsync` (AwsScheduler.cs:312), called from `CreateTargetAsync` (AwsScheduler.cs:268).

It fails whenever no topic exists at that moment in the shared in-memory cloud. The test creates only SQS queues, so whether it passes depends on topics other tests have left behind.

## Suspected Location

**1. Scheduler, SDK v4: `src/Paramore.Brighter.MessageScheduler.AWS.V4/AwsScheduler.cs`**

- `:312` calls `client.FindTopicAsync(topicName)` inside the local function `GetTopicArnAsync` (`:303`) of `GetTopicAsync` (`:293`). There is no try/catch.
- `:313-314` cache and return `topic?.TopicArn`, so the code expects null for "not found". When the SDK throws, nothing is cached in `s_topic` (`:34`), so every later call repeats the lookup and throws again.
- Compare `GetQueueAsync` (`:318`): its lookup has a bare `catch` (`:342-346`) that caches null and returns null. The topic lookup has no such guard.
- `CreateTargetAsync` (`:226`) calls `GetTopicAsync` at `:231` (when `UseMessageTopicAsTarget`) and at `:268`, each before the queue lookup at `:242` / `:279`.
- `ScheduleAsync` (`:452`) calls `CreateTargetAsync` at `:460` outside any try, so the exception reaches the caller unchanged.
- Aside, out of scope: `:268` looks up `GetTopicAsync(message)`, although the message built at `:260` targets `scheduler.SchedulerTopic`. Note it in Scope Notes only.

**2. Gateway validation, SDK v4: `src/Paramore.Brighter.MessagingGateway.AWSSQS.V4/ValidateTopicByName.cs`**

- `:80` calls `_snsClient.FindTopicAsync(topicName)`, and `:81` returns `(topic != null, topic?.TopicArn)`. The code expects null for "not found", and there is no catch.
- `GetTopicValidationStrategy` (`AWSMessagingGateway.cs:455-465`) chooses this strategy only for `TopicFindBy.Name`. The default is `Convention` (`SnsPublication.cs:47`).
- `ValidateTopicAsync` (`AWSMessagingGateway.cs:539-551`) has no catch, so `ArgumentNullException` escapes instead of `BrokerUnreachableException`.
- `EnsureTopicAsync` (`AWSMessagingGateway.cs:141-158`) reaches validation for `Assume` and `Validate`.
- Callers include `SnsMessageProducer.cs:120` and `EnsureSubscriptionAsync` (`AWSMessagingGateway.cs:111`, `:125`), which `ChannelFactory.cs:131` and `:241` reach.
- `ChannelFactory`'s retry policy retries only `InvalidOperationException` (`ChannelFactory.cs:58-60`).

**3. SDK v3 counterparts (same code shape)**

- `src/Paramore.Brighter.MessageScheduler.AWS/AwsScheduler.cs:313`
- `src/Paramore.Brighter.MessagingGateway.AWSSQS/ValidateTopicByName.cs:80`

Both use `AWSSDK.SimpleNotificationService [3.7.502.61, 4)` (`Directory.Packages.props:33`).

**4. Related SDK v4 null collections**

- `AWSMessagingGateway.cs:508` already null-guards `response.Subscriptions`. This is the existing in-repo pattern.
- `ChannelFactory.cs:311` runs `foreach (var sub in response.Subscriptions)` with no null guard. It is a likely sibling of this bug: a topic with no subscriptions would throw.
- `AWSConfigs.InitializeCollections` is not set anywhere. It is mentioned only in comments, `DynamoDbOutbox.cs:651` (V4) and `:638` (v3), and those comments assume it defaults to true.

**5. Reuse candidates**

- `ValidateTopicByArnConvention` (`ValidateTopicByArnConvention.cs:38`, `:66`, `:80`) avoids `ListTopics`. It composes the ARN from STS and checks it with `ValidateTopicByArn` (`ValidateTopicByArn.cs:66-91`).
- There is no Brighter `ListTopics` paginator or `FindTopicByName` helper.

**6. Where a regression test could sit**

- `tests/Paramore.Brighter.AWSScheduler.V4.Tests/When_a_valid_relative_delay_elapses_during_scheduling_should_still_schedule.cs:38-60` builds an `AwsScheduler` over a fake HTTP client factory (`TestDoubles/InMemoryDeadlineHttpClientFactory.cs`). This deterministic, process-local style suits a scheduler regression test. A test can also use its own `InMemoryAwsCloud`.
- The shared cloud in `Helpers/AwsTestEnvironment.cs:18-30` cannot guarantee that no topics exist.
- `tests/Paramore.Brighter.AWS.V4.Tests/MessagingGateway/Sns/Standard/Proactor/When_topic_missing_verify_throws_async.cs`, and its variants, expect `BrokerUnreachableException`. They use `TopicFindBy.Convention`, so they never reach `ValidateTopicByName`.

## Root-Cause Hypothesis

**Primary.** Brighter calls the SDK v4 `FindTopicAsync` and relies on it returning null when no topic matches. In SDK v4, `ListTopicsResponse.Topics` is null for an empty account and region, because `AWSConfigs.InitializeCollections` defaults to off and Brighter never sets it. The SDK's `FindTopicAsync` then runs a LINQ operator over the null list and throws `ArgumentNullException` (`source`).

Neither Brighter call site catches it:

- `AwsScheduler.cs:312` aborts `CreateTargetAsync` before the queue fallback.
- `ValidateTopicByName.cs:80` escapes `ValidateTopicAsync` instead of producing `BrokerUnreachableException`.

The hypothesis is falsified if either of these holds:

- With an empty region, the exception comes from Brighter code rather than from inside `FindTopicAsync`.
- With at least one unrelated topic present, the same call still throws.

**Secondary (SDK v3).** SDK v3 initialises response collections to empty lists, so `FindTopicAsync` returns null for an empty region. If so, the v3 copies are not affected, even though their code is the same. This is unverified, and is falsified if 3.7.502.x also throws against an empty region.

**Suggested fix direction (UNVERIFIED — to be proven or refuted in /bugfix:confirm).** Stop relying on the SDK's `FindTopicAsync` to signal "absent". Two options:

- Use a Brighter `ListTopics` loop that null-guards `Topics`.
- Treat the exception as not-found at both v4 call sites.

Whether the v3 copies need the change depends on the secondary hypothesis.

## Confirmed Root Cause

**The cause (proven).** AWS SDK v4 changed `AWSConfigs.InitializeCollections` to default to `false`. The AWSSDK.Core 4.0.3.3 docs say: "This was changed in V4". The SNS v4 XML unmarshaller creates `ListTopicsResponse.Topics` only when it meets a `Topics/member` element, so an empty region's `<Topics/>` leaves it null. The SDK's own `FindTopicAsync` then calls `FirstOrDefault` over that null list and throws `ArgumentNullException('source')` from inside the SDK.

**Where Brighter breaks.** Brighter expects `FindTopicAsync` to return null for "not found" at both V4 call sites, and neither catches the exception:

- `AwsScheduler` always looks up a topic before a queue, so every schedule fails while the region has no SNS topics. That includes SQS-only schedules, sync or async.
- `ValidateTopicByName` lets the exception escape, so callers never get the `BrokerUnreachableException` that validation is meant to raise.

**When it happens.** Only when no topic exists. With at least one unrelated topic, `Topics` is non-null and the lookup returns null. That explains the intermittent failure in the shared in-memory cloud.

**SDK v3 is not affected.** Its default is `InitializeCollections = true`. Observed with 3.7.502.61: `Topics` is an empty list and `FindTopicAsync` returns null, against both real AWS eu-north-1 and InMemoryAws.

## Evidence

- [x] Observed against an empty real region (eu-north-1) and InMemoryAws 2.0.0:
  - **SDK v4 4.0.100.16:** `Topics` is null and `FindTopicAsync` throws `ArgumentNullException('source')`.
  - **SDK v3 3.7.502.61:** `Topics` is an empty list and `FindTopicAsync` returns null.
  - **SDK v4, a topic with no subscriptions:** `ListSubscriptionsByTopicResponse.Subscriptions` is null.
- [x] Code-trace of the scheduler (V4):
  - `AwsScheduler.cs:311-314` calls `FindTopicAsync` with no catch, and caches only after the call.
  - **Topic lookups always come first in `CreateTargetAsync`:**
    - With `UseMessageTopicAsTarget`, the topic is looked up at `:231` and the queue at `:242`, then the topic again at `:268`.
    - Otherwise the topic is looked up at `:268` and the queue at `:279`.
  - **Every schedule path reaches it:**
    - `ScheduleAsync` calls `CreateTargetAsync` at `:460`, outside the try at `:463`.
    - Message overloads reach it via `:45` and `:58`; request overloads go through `ScheduleCoreAsync` (`:99`).
    - The sync `Schedule` overloads (`:513`, `:526`, `:545`, `:564`) use `BrighterAsyncContext.Run`, which unwraps the exception (`BrighterAsyncContext.cs:277-308`).
  - **Not affected:** rescheduling (`:132-161` reuses `res.Target`) and cancelling.
  - The observed stack matches: the failing test sets `UseMessageTopicAsTarget = false` and throws from `:268`.
- [x] Code-trace of gateway validation (V4):
  - `ValidateTopicByName.cs:79-81` has no catch. The strategy is chosen only for `TopicFindBy.Name` (`AWSMessagingGateway.cs:459`).
  - `ValidateTopicAsync` (`:539-552`) has no catch, so it never reaches the `BrokerUnreachableException` at `:550`.
  - `EnsureTopicAsync` (`:152-153`) reaches validation for `Assume` and `Validate`.
  - **Producer:** `SnsMessageProducer.cs:120` gets the exception from `SendWithDelayAsync` (`:214`) and from `SnsMessageProducerFactory.cs:66`/`:98`.
  - **Consumer:** `ChannelFactory.cs:131`/`:241` run inside a retry policy that handles only `InvalidOperationException` (`:58-60`), so the exception is not retried and escapes.

## Scope Notes

**1. In scope, same cause: `ChannelFactory.cs:311`.** `UnsubscribeFromTopicAsync` does `foreach (var sub in response.Subscriptions)` with no null guard. Under SDK v4 that list is null for a topic with no subscriptions (observed). `DeleteTopicAsync` (`:194-199`) catches the `NullReferenceException`, logs "could not delete topic", and never deletes the topic, so the topic leaks silently. `AWSMessagingGateway.cs:508` already has the guard pattern to copy.

**2. Fix design.**
- Replace the SDK's `FindTopicAsync` with a Brighter-owned name lookup.
  - Page through `ListTopicsAsync` using `NextToken`, and treat `Topics ?? []` as empty.
  - Match the SDK's rule: the text after the ARN's last `:`, compared with ordinal equality.
  - Pass the `CancellationToken` through.
  - Keep the callers' names unchanged:
    - `ValidateTopicByName` already normalises with `ToValidSNSTopicName(isFifo)`.
    - The scheduler passes the raw topic.
- **Rejected options:**
  - Catching `ArgumentNullException` would hide unrelated nulls and depends on SDK internals.
  - Composing the ARN (STS plus `GetTopicAttributes`) changes the naming rules and the IAM permissions needed.
  - Setting `InitializeCollections` globally changes the host application's process.
- **Placement:** `ValidateTopicByName` is internal and there is no `InternalsVisibleTo`. Sharing a helper with the scheduler assembly means either a new public API in AWSSQS.V4 or a small duplicate in the scheduler.
- **Caching:** `s_topic` is static and keyed by name. It already caches null for a not-found name in a non-empty region, so caching null for an empty region is consistent. It must not cache on an exception.

**3. SDK v3 copies are out of scope.** `MessageScheduler.AWS/AwsScheduler.cs:313`, `MessagingGateway.AWSSQS/ValidateTopicByName.cs:80` and `AWSSQS/ChannelFactory.cs:311` are safe under the v3 default (observed).

**4. Noted, not part of this fix (separate issues if wanted):**
- `s_queueUrl`'s bare `catch` (`AwsScheduler.cs:342-346`) caches null on any error, including throttling or network faults, and that poisons the cache for the life of the process.
- `AwsScheduler.cs:268`/`:279` look up `message`, not `schedulerMessage`, which targets `scheduler.SchedulerTopic` (`:260`).
- `DynamoDbTableBuilder.cs:124` calls `ListTablesAsync` without `ExclusiveStartTableName`, so with more than one page of tables it may loop forever.
- `DynamoDbOutbox.cs:651` (V4) has a comment saying the SDK default is `InitializeCollections = true`, which is wrong for v4. The code there is null-guarded.
- Some DynamoDB V4 collections are unguarded (`DynamoDbOutbox.cs:324` `UnprocessedItems`, `:716` `Items`, `DynamoDbTableBuilder.cs:126` `TableNames`). DynamoDB uses the JSON protocol, so empty collections are probably empty rather than null. That is inferred, not verified.

## Regression Test

Each test builds its own `InMemoryAwsCloud`, so it controls exactly what exists in the region. These tests always run in memory, so they also run in CI.

- `tests/Paramore.Brighter.AWSScheduler.V4.Tests/Scheduler/Messages/Sqs/When_no_sns_topics_exist_should_schedule_a_message_to_its_queue.cs` (`AwsSchedulerWithNoTopicsTests`)
  - **Scenario:** a region with no SNS topics. The test schedules a message to an SQS queue and fires the schedule.
  - **Expected:** the message arrives on the queue.
  - **RED:** `ArgumentNullException` from inside `FindTopicAsync`, reached through `AwsScheduler.cs:312` from `CreateTargetAsync`.
- `tests/Paramore.Brighter.AWS.V4.Tests/MessagingGateway/Sns/Standard/Proactor/When_no_topics_exist_and_validating_a_topic_by_name_should_throw_async.cs` (`AwsValidateTopicByNameWithNoTopicsTestsAsync`)
  - **Scenario:** a region with no SNS topics. An `SnsMessageProducer` with `Validate` and `TopicFindBy.Name` sends.
  - **Expected:** `BrokerUnreachableException`.
  - **RED:** the actual exception is `ArgumentNullException`.
- `tests/Paramore.Brighter.AWS.V4.Tests/MessagingGateway/Sns/Standard/Proactor/When_deleting_a_topic_with_no_subscriptions_should_delete_it_async.cs` (`AwsDeleteTopicWithNoSubscriptionsTestsAsync`)
  - **Scenario:** a topic created through `ChannelFactory`, then left with no subscriptions. The test calls `DeleteTopicAsync`.
  - **Expected:** the topic is deleted.
  - **RED:** the topic remains, because the `NullReferenceException` is swallowed. A temporary null guard on `response.Subscriptions` (`ChannelFactory.cs:311`) turned the test green; it has been reverted.

## Fix

Both V4 sites now look topics up by name themselves, and no longer call the SDK's `FindTopicAsync`. `ChannelFactory` treats a null subscription list as empty.

- `src/Paramore.Brighter.MessagingGateway.AWSSQS.V4/ValidateTopicByName.cs`: a private `FindTopicArnAsync`.
  - It pages through `ListTopicsAsync` by `NextToken`.
  - It treats a null `Topics` list as empty.
  - It matches names as the SDK does: the text after the ARN's last `:`, compared ordinally.
  - It passes the caller's `CancellationToken` through.
- `src/Paramore.Brighter.MessageScheduler.AWS.V4/AwsScheduler.cs`: the same lookup, used by `GetTopicAsync`. A not-found name is still cached as null, as it already was for a region that has topics.
- `src/Paramore.Brighter.MessagingGateway.AWSSQS.V4/ChannelFactory.cs`: `UnsubscribeFromTopicAsync` iterates `response.Subscriptions ?? []`.

The lookup is duplicated in the two assemblies rather than shared. `ValidateTopicByName` is internal, and sharing the lookup would mean adding a public API to the gateway package.
