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

using Amazon;
using Amazon.Runtime;
using InMemoryAws;
using Paramore.Brighter.AWSScheduler.V4.Tests.TestDoubles;
using Paramore.Brighter.MessageScheduler.AWS.V4;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;
using Assert = Xunit.Assert;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.Scheduler.Messages.Sqs;

public class AwsSchedulerWithNoTopicsTests
{
    private static readonly RegionEndpoint s_region = RegionEndpoint.EUWest1;
    private readonly InMemoryAwsCloud _regionWithNoTopics = new() { CurrentRegion = s_region.SystemName };
    private readonly FakeEventBridgeScheduler _eventBridgeScheduler;
    private readonly AWSMessagingGatewayConnection _connection;

    public AwsSchedulerWithNoTopicsTests()
    {
        _eventBridgeScheduler = new FakeEventBridgeScheduler(_regionWithNoTopics);
        var identityManagement = new FakeIdentityManagementService(_regionWithNoTopics);
        var securityTokenService = new FakeSecurityTokenService(_regionWithNoTopics);
        var httpClientFactory = _regionWithNoTopics.CreateAwsSdkHttpClientFactory(config =>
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

    [Xunit.Fact]
    public async Task When_no_sns_topics_exist_should_schedule_a_message_to_its_queue()
    {
        //Arrange
        using var sqs = _regionWithNoTopics.CreateSqsClient();
        var queueName = $"scheduled-messages-{Guid.NewGuid():N}";
        var queueUrl = (await sqs.CreateQueueAsync(queueName)).QueueUrl;

        var scheduler = (IAmAMessageSchedulerAsync)new AwsSchedulerFactory(_connection, "brighter-scheduler")
        {
            UseMessageTopicAsTarget = true,
            MakeRole = OnMissingRole.Create
        }.Create(null!);

        var message = new Message(
            new MessageHeader(Id.Random(), new RoutingKey(queueName), MessageType.MT_COMMAND),
            new MessageBody("scheduled to a queue"));

        //Act
        var scheduleId = await scheduler.ScheduleAsync(message, TimeSpan.FromMinutes(1));
        await _eventBridgeScheduler.FireScheduleIfDueByAsync(scheduleId, DateTimeOffset.UtcNow.AddMinutes(1));

        //Assert
        var received = await sqs.ReceiveMessageAsync(queueUrl);
        Assert.Equal("scheduled to a queue", Assert.Single(received.Messages ?? []).Body);
    }
}
