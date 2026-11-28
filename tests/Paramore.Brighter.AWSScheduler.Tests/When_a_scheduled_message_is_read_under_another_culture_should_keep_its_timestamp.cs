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
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Paramore.Brighter.AWSScheduler.Tests.TestDoubles;
using Paramore.Brighter.MessageScheduler.AWS;
using Paramore.Brighter.MessagingGateway.AWSSQS;
using Paramore.Brighter.Scheduler;
using Assert = Xunit.Assert;

namespace Paramore.Brighter.AWSScheduler.Tests;

public class AwsSchedulerTimestampTests
{
    private static readonly DateTimeOffset s_createdAt = new(2026, 11, 12, 19, 47, 2, 582, TimeSpan.Zero);
    private static readonly CultureInfo s_schedulingCulture = new("en-US");
    private static readonly CultureInfo s_consumingCulture = new("en-GB");

    private readonly InMemoryDeadlineHttpClientFactory _http = new();
    private readonly AwsScheduler _scheduler;

    public AwsSchedulerTimestampTests()
    {
        var factory = new AWSClientFactory(new BasicAWSCredentials("test-access-key", "test-secret-key"),
            RegionEndpoint.USEast1, config => config.HttpClientFactory = _http);
        _scheduler = new AwsScheduler(factory, TimeProvider.System, _ => "timestamp-id", _ => "timestamp-id",
            new Paramore.Brighter.MessageScheduler.AWS.Scheduler
            {
                RoleArn = "arn:aws:iam::123456789012:role/timestamp",
                UseMessageTopicAsTarget = true
            },
            new SchedulerGroup { MakeSchedulerGroup = OnMissingSchedulerGroup.Assume });
    }

    [Xunit.Fact]
    public async Task When_a_scheduled_message_is_read_under_another_culture_should_keep_its_timestamp()
    {
        //Arrange
        var message = new Message(
            new MessageHeader(Id.Random(), new RoutingKey("arn:aws:sns:us-east-1:123456789012:timestamps"),
                MessageType.MT_COMMAND, timeStamp: s_createdAt),
            new MessageBody("scheduled"));

        //Act
        await UnderCultureAsync(s_schedulingCulture, () => _scheduler.ScheduleAsync(message, TimeSpan.FromMinutes(1)));

        //Assert
        var written = ScheduledTimestampAttribute();
        DateTimeOffset? read = null;
        await UnderCultureAsync(s_consumingCulture, () =>
        {
            read = DateTimeOffset.TryParse(written, out var timestamp) ? timestamp : null;
            return Task.FromResult(true);
        });
        Assert.Equal(s_createdAt, read);
    }

    private string? ScheduledTimestampAttribute()
    {
        var created = Assert.Single(_http.Handler.Requests, request => request.Method == HttpMethod.Post);
        using var schedule = JsonDocument.Parse(created.Body);
        using var input = JsonDocument.Parse(schedule.RootElement.GetProperty("Target").GetProperty("Input").GetString()!);
        return input.RootElement.GetProperty("MessageAttributes").GetProperty(HeaderNames.Timestamp)
            .GetProperty("StringValue").GetString();
    }

    private static async Task UnderCultureAsync<T>(CultureInfo culture, Func<Task<T>> operation)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            await operation();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
