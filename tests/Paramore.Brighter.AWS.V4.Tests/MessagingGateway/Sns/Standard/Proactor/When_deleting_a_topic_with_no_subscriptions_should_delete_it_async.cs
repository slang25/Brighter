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

using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using Amazon.SimpleNotificationService.Model;
using InMemoryAws;
using Paramore.Brighter.AWS.V4.Tests.TestDoubles;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;
using Xunit;

namespace Paramore.Brighter.AWS.V4.Tests.MessagingGateway.Sns.Standard.Proactor;

public class AwsDeleteTopicWithNoSubscriptionsTestsAsync
{
    private static readonly RegionEndpoint s_region = RegionEndpoint.EUWest1;
    private readonly InMemoryAwsCloud _cloud = new() { CurrentRegion = s_region.SystemName };
    private readonly ChannelFactory _channelFactory;

    public AwsDeleteTopicWithNoSubscriptionsTestsAsync()
    {
        var securityTokenService = new FakeSecurityTokenService(_cloud);
        var httpClientFactory = _cloud.CreateAwsSdkHttpClientFactory(config => config.RegionEndpointServiceName == "sts"
            ? new HttpClient(securityTokenService, disposeHandler: false)
            : throw new NotSupportedException($"This test does not serve '{config.RegionEndpointServiceName}'."));

        _channelFactory = new ChannelFactory(new AWSMessagingGatewayConnection(
            new BasicAWSCredentials("brighter-tests", "in-memory"), s_region,
            config => config.HttpClientFactory = httpClientFactory));
    }

    [Fact]
    public async Task When_deleting_a_topic_with_no_subscriptions_should_delete_it_async()
    {
        //Arrange
        await _channelFactory.CreateAsyncChannelAsync(new SqsSubscription<MyCommand>(
            subscriptionName: new SubscriptionName("unsubscribed-subscription"),
            channelName: new ChannelName("unsubscribed-queue"),
            channelType: ChannelType.PubSub,
            routingKey: new RoutingKey("unsubscribed-topic"),
            messagePumpType: MessagePumpType.Proactor,
            makeChannels: OnMissingChannel.Create));

        using var sns = _cloud.CreateSnsClient();
        var topicArn = Assert.Single((await sns.ListTopicsAsync()).Topics).TopicArn;
        await UnsubscribeEverythingFromAsync(sns, topicArn);

        //Act
        await _channelFactory.DeleteTopicAsync();

        //Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sns.GetTopicAttributesAsync(topicArn));
    }

    private static async Task UnsubscribeEverythingFromAsync(Amazon.SimpleNotificationService.IAmazonSimpleNotificationService sns, string topicArn)
    {
        var subscriptions = (await sns.ListSubscriptionsByTopicAsync(topicArn)).Subscriptions;
        Assert.NotEmpty(subscriptions);
        foreach (var subscriptionArn in subscriptions.Select(subscription => subscription.SubscriptionArn))
        {
            await sns.UnsubscribeAsync(subscriptionArn);
        }
    }
}
