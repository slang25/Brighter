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
using System.Net.Http;
using System.Threading.Tasks;
using Amazon;
using Amazon.Runtime;
using InMemoryAws;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;
using Xunit;

namespace Paramore.Brighter.AWS.V4.Tests.MessagingGateway.Sns.Standard.Proactor;

public class AwsValidateTopicByNameWithNoTopicsTestsAsync
{
    private static readonly RegionEndpoint s_region = RegionEndpoint.EUWest1;
    private readonly AWSMessagingGatewayConnection _connectionToRegionWithNoTopics;

    public AwsValidateTopicByNameWithNoTopicsTestsAsync()
    {
        var regionWithNoTopics = new InMemoryAwsCloud { CurrentRegion = s_region.SystemName };
        var httpClientFactory = regionWithNoTopics.CreateAwsSdkHttpClientFactory(config =>
            throw new NotSupportedException($"This test does not serve '{config.RegionEndpointServiceName}'."));

        _connectionToRegionWithNoTopics = new AWSMessagingGatewayConnection(
            new BasicAWSCredentials("brighter-tests", "in-memory"), s_region,
            config => config.HttpClientFactory = httpClientFactory);
    }

    [Fact]
    public async Task When_no_topics_exist_and_validating_a_topic_by_name_should_throw_async()
    {
        //Arrange
        var producer = new SnsMessageProducer(_connectionToRegionWithNoTopics,
            new SnsPublication
            {
                MakeChannels = OnMissingChannel.Validate,
                FindTopicBy = TopicFindBy.Name
            });

        //Act
        var exception = await Record.ExceptionAsync(() => producer.SendAsync(new Message(
            new MessageHeader(Id.Random(), new RoutingKey("missing-topic"), MessageType.MT_EVENT),
            new MessageBody("Test"))));

        //Assert
        Assert.IsType<BrokerUnreachableException>(exception);
    }
}
