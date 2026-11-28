using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Amazon.SimpleNotificationService.Model;
using Amazon.SQS.Model;
using InMemoryAws;
using SnsMessageAttributeValue = Amazon.SimpleNotificationService.Model.MessageAttributeValue;
using SqsMessageAttributeValue = Amazon.SQS.Model.MessageAttributeValue;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.TestDoubles;

/// <summary>
/// The EventBridge Scheduler operations Brighter uses, over the service's REST-JSON protocol, for an
/// <see cref="InMemoryAwsCloud"/>, which does not emulate the service. Schedules do not fire on their own:
/// <see cref="FireScheduleIfDueByAsync"/> runs a schedule's target if it is due by a given time, as the real service
/// would once that time came, through the cloud's SQS and SNS.
/// </summary>
/// <remarks>
/// Only one-time <c>at(...)</c> schedules whose target is the SQS <c>SendMessage</c> or SNS <c>Publish</c> universal
/// target are supported, and a schedule is deleted once it fires, which is all Brighter asks for.
/// </remarks>
internal sealed class FakeEventBridgeScheduler(InMemoryAwsCloud cloud) : HttpMessageHandler
{
    private const string DefaultGroup = "default";
    private const string SqsSendMessageTarget = "arn:aws:scheduler:::aws-sdk:sqs:sendMessage";
    private const string SnsPublishTarget = "arn:aws:scheduler:::aws-sdk:sns:publish";

    private readonly ConcurrentDictionary<string, bool> _groups = new() { [DefaultGroup] = true };
    private readonly ConcurrentDictionary<(string Group, string Name), JsonObject> _schedules = new();

    public async Task FireScheduleIfDueByAsync(string name, DateTimeOffset time)
    {
        foreach (var (key, schedule) in _schedules)
        {
            if (key.Name == name && AtOf(schedule) <= time && _schedules.TryRemove(key, out _))
            {
                await RunTargetAsync(schedule["Target"]!.AsObject());
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var segments = uri.AbsolutePath.Trim('/').Split('/');
        var name = Uri.UnescapeDataString(segments[1]);
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var json = string.IsNullOrEmpty(body) ? new JsonObject() : JsonNode.Parse(body)!.AsObject();

        return (segments[0], request.Method.Method) switch
        {
            ("schedule-groups", "GET") => GetScheduleGroup(name),
            ("schedule-groups", "POST") => CreateScheduleGroup(name),
            ("schedules", "POST") => CreateSchedule(name, json),
            ("schedules", "PUT") => UpdateSchedule(name, json),
            ("schedules", "GET") => GetSchedule(name, GroupFromQuery(uri)),
            ("schedules", "DELETE") => DeleteSchedule(name, GroupFromQuery(uri)),
            _ => throw new NotSupportedException($"The fake scheduler does not serve {request.Method} {uri.AbsolutePath}.")
        };
    }

    private HttpResponseMessage GetScheduleGroup(string name) =>
        _groups.ContainsKey(name)
            ? Ok(new JsonObject { ["Arn"] = GroupArn(name), ["Name"] = name, ["State"] = "ACTIVE" })
            : Error(HttpStatusCode.NotFound, "ResourceNotFoundException", $"Schedule group {name} does not exist.");

    private HttpResponseMessage CreateScheduleGroup(string name) =>
        _groups.TryAdd(name, true)
            ? Ok(new JsonObject { ["ScheduleGroupArn"] = GroupArn(name) })
            : Error(HttpStatusCode.Conflict, "ConflictException", $"Schedule group {name} already exists.");

    private HttpResponseMessage CreateSchedule(string name, JsonObject request)
    {
        var group = GroupOf(request);
        return _schedules.TryAdd((group, name), request)
            ? Ok(new JsonObject { ["ScheduleArn"] = ScheduleArn(group, name) })
            : Error(HttpStatusCode.Conflict, "ConflictException", $"Schedule {name} already exists.");
    }

    private HttpResponseMessage UpdateSchedule(string name, JsonObject request)
    {
        var group = GroupOf(request);
        if (!_schedules.ContainsKey((group, name)))
        {
            return ScheduleNotFound(name);
        }

        _schedules[(group, name)] = request;
        return Ok(new JsonObject { ["ScheduleArn"] = ScheduleArn(group, name) });
    }

    private HttpResponseMessage GetSchedule(string name, string group)
    {
        if (!_schedules.TryGetValue((group, name), out var request))
        {
            return ScheduleNotFound(name);
        }

        var schedule = request.DeepClone().AsObject();
        schedule.Remove("ClientToken");
        schedule["Arn"] = ScheduleArn(group, name);
        schedule["Name"] = name;
        schedule["GroupName"] = group;
        return Ok(schedule);
    }

    private HttpResponseMessage DeleteSchedule(string name, string group) =>
        _schedules.TryRemove((group, name), out _) ? Ok(new JsonObject()) : ScheduleNotFound(name);

    private async Task RunTargetAsync(JsonObject target)
    {
        var input = JsonNode.Parse(target["Input"]!.GetValue<string>())!.AsObject();
        switch (target["Arn"]!.GetValue<string>())
        {
            case SqsSendMessageTarget:
                using (var sqs = cloud.CreateSqsClient())
                {
                    await sqs.SendMessageAsync(ToSendMessageRequest(input));
                }

                break;
            case SnsPublishTarget:
                using (var sns = cloud.CreateSnsClient())
                {
                    await sns.PublishAsync(ToPublishRequest(input));
                }

                break;
            default:
                throw new NotSupportedException($"The fake scheduler cannot run target '{target["Arn"]}'.");
        }
    }

    private static SendMessageRequest ToSendMessageRequest(JsonObject input) => new()
    {
        QueueUrl = StringOf(input, "QueueUrl"),
        MessageBody = StringOf(input, "MessageBody"),
        MessageGroupId = StringOf(input, "MessageGroupId"),
        MessageDeduplicationId = StringOf(input, "MessageDeduplicationId"),
        MessageAttributes = AttributesOf(input).ToDictionary(
            attribute => attribute.Name,
            attribute => new SqsMessageAttributeValue { DataType = attribute.DataType, StringValue = attribute.StringValue })
    };

    private static PublishRequest ToPublishRequest(JsonObject input) => new()
    {
        TopicArn = StringOf(input, "TopicArn"),
        Subject = string.IsNullOrEmpty(StringOf(input, "Subject")) ? null : StringOf(input, "Subject"),
        Message = StringOf(input, "Message"),
        MessageGroupId = StringOf(input, "MessageGroupId"),
        MessageDeduplicationId = StringOf(input, "MessageDeduplicationId"),
        MessageAttributes = AttributesOf(input).ToDictionary(
            attribute => attribute.Name,
            attribute => new SnsMessageAttributeValue { DataType = attribute.DataType, StringValue = attribute.StringValue })
    };

    private static IEnumerable<(string Name, string? DataType, string? StringValue)> AttributesOf(JsonObject input) =>
        input["MessageAttributes"] is JsonObject attributes
            ? attributes.Select(attribute => (attribute.Key,
                StringOf(attribute.Value!.AsObject(), "DataType"),
                StringOf(attribute.Value!.AsObject(), "StringValue")))
            : [];

    private static string? StringOf(JsonObject json, string property) =>
        json[property] is JsonValue value ? value.ToString() : null;

    /// <summary>The time of a one-time schedule's <c>at(yyyy-MM-ddTHH:mm:ss)</c> expression, which Brighter writes in UTC.</summary>
    private static DateTimeOffset AtOf(JsonObject schedule)
    {
        var expression = schedule["ScheduleExpression"]!.GetValue<string>();
        if (!expression.StartsWith("at(", StringComparison.Ordinal) || !expression.EndsWith(')'))
        {
            throw new NotSupportedException($"The fake scheduler supports only one-time schedules, not '{expression}'.");
        }

        return DateTimeOffset.ParseExact(expression[3..^1], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal);
    }

    private static string GroupOf(JsonObject request) => StringOf(request, "GroupName") ?? DefaultGroup;

    private static string GroupFromQuery(Uri uri) => HttpUtility.ParseQueryString(uri.Query)["groupName"] ?? DefaultGroup;

    private string GroupArn(string group) =>
        $"arn:aws:scheduler:{cloud.CurrentRegion}:{cloud.CurrentAccountId}:schedule-group/{group}";

    private string ScheduleArn(string group, string name) =>
        $"arn:aws:scheduler:{cloud.CurrentRegion}:{cloud.CurrentAccountId}:schedule/{group}/{name}";

    private static HttpResponseMessage ScheduleNotFound(string name) =>
        Error(HttpStatusCode.NotFound, "ResourceNotFoundException", $"Schedule {name} does not exist.");

    private static HttpResponseMessage Ok(JsonObject body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Error(HttpStatusCode status, string errorType, string message)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { Message = message }), Encoding.UTF8, "application/json")
        };
        response.Headers.Add("x-amzn-ErrorType", errorType);
        return response;
    }
}
