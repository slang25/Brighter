#region Licence
/* The MIT License (MIT)
Copyright © 2026 Stuart Lang

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE. */
#endregion

#nullable enable

using System.Globalization;
using Amazon;
using Amazon.Runtime;
using Amazon.SimpleNotificationService.Model;
using InMemoryAws;
using Paramore.Brighter.AWSScheduler.V4.Tests.TestDoubles;
using Paramore.Brighter.MessageScheduler.AWS.V4;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;
using Assert = Xunit.Assert;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.Scheduler.Messages;

public class AwsSchedulerTimestampTests
{
    private static readonly DateTimeOffset s_createdAt = new(2026, 11, 12, 19, 47, 2, 582, TimeSpan.Zero);
    private static readonly CultureInfo s_schedulingCulture = new("en-US");
    private static readonly CultureInfo s_consumingCulture = new("en-GB");

    private static readonly RegionEndpoint s_region = RegionEndpoint.EUWest1;
    private readonly InMemoryAwsCloud _cloud = new() { CurrentRegion = s_region.SystemName };
    private readonly FakeEventBridgeScheduler _eventBridgeScheduler;
    private readonly AWSMessagingGatewayConnection _connection;

    public AwsSchedulerTimestampTests()
    {
        _eventBridgeScheduler = new FakeEventBridgeScheduler(_cloud);
        var identityManagement = new FakeIdentityManagementService(_cloud);
        var securityTokenService = new FakeSecurityTokenService(_cloud);
        var httpClientFactory = _cloud.CreateAwsSdkHttpClientFactory(config =>
            new HttpClient(config.RegionEndpointServiceName switch
            {
                "scheduler" => _eventBridgeScheduler,
                "iam" => identityManagement,
                "sts" => securityTokenService,
                var service => throw new NotSupportedException($"This test does not serve '{service}'.")
            }, disposeHandler: false));

        _connection = new AWSMessagingGatewayConnection(new BasicAWSCredentials("brighter-tests", "in-memory"),
            s_region, config => config.HttpClientFactory = httpClientFactory);
    }

    [Xunit.Theory]
    [Xunit.InlineData("SQS")]
    [Xunit.InlineData("SNS")]
    public async Task When_a_scheduled_message_is_read_under_another_culture_should_keep_its_timestamp(string target)
    {
        //Arrange
        var queueName = $"scheduled-timestamps-{Guid.NewGuid():N}";
        var routingKey = await CreateTargetAsync(target, queueName);
        var message = new Message(
            new MessageHeader(Id.Random(), routingKey, MessageType.MT_COMMAND, timeStamp: s_createdAt),
            new MessageBody("scheduled"));

        //Act
        await UnderCultureAsync(s_schedulingCulture, () => ScheduleAndFireAsync(message));
        var received = await UnderCultureAsync(s_consumingCulture, () => ReceiveAsync(queueName));

        //Assert
        Assert.Equal(s_createdAt, received.Header.TimeStamp);
    }

    private async Task<RoutingKey> CreateTargetAsync(string target, string queueName)
    {
        using var sqs = _cloud.CreateSqsClient();
        var queueUrl = (await sqs.CreateQueueAsync(queueName)).QueueUrl;
        if (target == "SQS")
            return new RoutingKey(queueName);

        using var sns = _cloud.CreateSnsClient();
        var topicName = $"{queueName}-topic";
        var topicArn = (await sns.CreateTopicAsync(topicName)).TopicArn;
        var queueArn = (await sqs.GetQueueAttributesAsync(queueUrl, ["QueueArn"])).QueueARN;
        await sns.SubscribeAsync(new SubscribeRequest
        {
            TopicArn = topicArn,
            Protocol = "sqs",
            Endpoint = queueArn,
            Attributes = new Dictionary<string, string> { ["RawMessageDelivery"] = "true" }
        });
        return new RoutingKey(topicName);
    }

    private async Task ScheduleAndFireAsync(Message message)
    {
        var scheduler = (IAmAMessageSchedulerAsync)new AwsSchedulerFactory(_connection, "brighter-scheduler")
        {
            UseMessageTopicAsTarget = true,
            MakeRole = OnMissingRole.Create
        }.Create(null!);

        var scheduleId = await scheduler.ScheduleAsync(message, TimeSpan.FromMinutes(1));
        await _eventBridgeScheduler.FireScheduleIfDueByAsync(scheduleId, DateTimeOffset.UtcNow.AddMinutes(1));
    }

    private async Task<Message> ReceiveAsync(string queueName)
    {
        using var consumer = new SqsMessageConsumer(_connection, queueName);
        return Assert.Single(await consumer.ReceiveAsync());
    }

    private static async Task<T> UnderCultureAsync<T>(CultureInfo culture, Func<Task<T>> operation)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            return await operation();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static Task UnderCultureAsync(CultureInfo culture, Func<Task> operation) =>
        UnderCultureAsync(culture, async () =>
        {
            await operation();
            return true;
        });
}
