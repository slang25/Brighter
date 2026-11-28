using Amazon;
using Amazon.Runtime;
using InMemoryAws;
using Paramore.Brighter.AWSScheduler.V4.Tests.TestDoubles;

namespace Paramore.Brighter.AWSScheduler.V4.Tests.Helpers;

/// <summary>
/// Where the scheduler tests send their requests. By default that is a real AWS account; with
/// <c>BRIGHTER_AWS_IN_MEMORY=true</c> it is one <see cref="InMemoryAwsCloud"/> shared by the whole test run, so no
/// request leaves the process.
/// </summary>
/// <remarks>
/// The cloud serves SQS and SNS. EventBridge Scheduler, IAM and STS, which it does not emulate, are answered by
/// <see cref="FakeEventBridgeScheduler"/>, <see cref="FakeIdentityManagementService"/> and
/// <see cref="FakeSecurityTokenService"/>.
/// </remarks>
internal static class AwsTestEnvironment
{
    private static readonly RegionEndpoint s_inMemoryRegion = RegionEndpoint.EUWest1;

    public static bool IsInMemory { get; } = IsSet(Environment.GetEnvironmentVariable("BRIGHTER_AWS_IN_MEMORY"));

    public static InMemoryAwsCloud Cloud { get; } = new() { CurrentRegion = s_inMemoryRegion.SystemName };

    private static readonly FakeEventBridgeScheduler s_scheduler = new(Cloud);
    private static readonly HttpMessageHandler s_identityManagement = new FakeIdentityManagementService(Cloud);
    private static readonly HttpMessageHandler s_securityTokenService = new FakeSecurityTokenService(Cloud);

    private static readonly HttpClientFactory s_sdkHttpClientFactory = Cloud.CreateAwsSdkHttpClientFactory(
        config => new HttpClient(HandlerForUnemulatedService(config.RegionEndpointServiceName), disposeHandler: false));

    public static (AWSCredentials Credentials, RegionEndpoint Region) GetAwsCredentials() =>
        IsInMemory
            ? (new BasicAWSCredentials("brighter-tests", "in-memory"), s_inMemoryRegion)
            : CredentialsChain.GetAwsCredentials();

    /// <returns><see langword="true"/> when the config now talks to the in-memory cloud.</returns>
    public static bool UseInMemoryCloud(ClientConfig config)
    {
        if (!IsInMemory)
        {
            return false;
        }

        config.HttpClientFactory ??= s_sdkHttpClientFactory;
        return true;
    }

    /// <summary>
    /// Lets <paramref name="delay"/> pass for the schedule <paramref name="scheduleId"/>. Against AWS that means
    /// waiting for it; in memory the schedule fires at once if it is due by then. Other tests' schedules are left
    /// alone, so that a test running alongside does not see its schedule fire early.
    /// </summary>
    public static Task WaitForSchedulerAsync(string scheduleId, TimeSpan delay) =>
        IsInMemory
            ? s_scheduler.FireScheduleIfDueByAsync(scheduleId, DateTimeOffset.UtcNow.Add(delay))
            : Task.Delay(delay);

    /// <inheritdoc cref="WaitForSchedulerAsync"/>
    public static void WaitForScheduler(string scheduleId, TimeSpan delay) =>
        WaitForSchedulerAsync(scheduleId, delay).GetAwaiter().GetResult();

    private static HttpMessageHandler HandlerForUnemulatedService(string serviceName) => serviceName switch
    {
        "scheduler" => s_scheduler,
        "iam" => s_identityManagement,
        "sts" => s_securityTokenService,
        _ => throw new NotSupportedException($"The in-memory AWS tests do not serve '{serviceName}'.")
    };

    private static bool IsSet(string? value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1";
}
