using System;
using System.Net.Http;
using System.Threading.Tasks;
using InMemoryAws;
using Microsoft.Extensions.Time.Testing;
using Paramore.Brighter.AWS.V4.Tests.TestDoubles;
using Paramore.Brighter.MessagingGateway.AWSSQS.V4;

namespace Paramore.Brighter.AWS.V4.Tests.Helpers;

/// <summary>
/// AWS for a test whose behaviour plays out over time: visibility timeouts lapsing, redeliveries, a pump
/// running for a while. Against AWS, time passes as it always does. In memory, the test gets its own
/// <see cref="InMemoryAwsCloud"/> on its own <see cref="FakeTimeProvider"/>, and time passes only when the
/// test lets it, as fast as the pump and the cloud can keep up.
/// </summary>
/// <remarks>
/// Give the clock to every pump the test runs (<c>pump.PumpTimeProvider = aws.TimeProvider</c>), and wrap
/// every wait in <see cref="ElapseAsync"/> or <see cref="WhileTimePassesAsync{T}"/>: in memory, a long poll
/// or a pump's sleep finishes only when the clock moves.
/// </remarks>
internal sealed class TimeControlledAws
{
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan s_realTimePerStep = TimeSpan.FromMilliseconds(2);
    private static readonly TimeSpan s_longestWait = TimeSpan.FromMinutes(10);

    private readonly FakeTimeProvider? _clock;

    private TimeControlledAws(FakeTimeProvider? clock, AWSMessagingGatewayConnection connection)
    {
        _clock = clock;
        Connection = connection;
    }

    public AWSMessagingGatewayConnection Connection { get; }

    public TimeProvider TimeProvider => (TimeProvider?)_clock ?? TimeProvider.System;

    public static TimeControlledAws Create()
    {
        if (!AwsTestEnvironment.IsInMemory)
        {
            return new TimeControlledAws(null, GatewayFactory.CreateFactory());
        }

        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var cloud = new InMemoryAwsCloud { TimeProvider = clock, CurrentRegion = AwsTestEnvironment.Cloud.CurrentRegion };
        var securityTokenService = new FakeSecurityTokenService(cloud);
        var httpClientFactory = cloud.CreateAwsSdkHttpClientFactory(config => config.RegionEndpointServiceName == "sts"
            ? new HttpClient(securityTokenService, disposeHandler: false)
            : throw new NotSupportedException($"The in-memory AWS tests do not serve '{config.RegionEndpointServiceName}'."));

        var (credentials, region) = AwsTestEnvironment.GetAwsCredentials();
        var connection = new AWSMessagingGatewayConnection(credentials, region, config => config.HttpClientFactory = httpClientFactory);
        return new TimeControlledAws(clock, connection);
    }

    /// <summary>Lets <paramref name="time"/> pass.</summary>
    public Task ElapseAsync(TimeSpan time) => _clock is null ? Task.Delay(time) : AdvanceAsync(_clock, time);

    /// <summary>Runs <paramref name="operation"/>, letting time pass until it returns.</summary>
    public Task<T> WhileTimePassesAsync<T>(Func<T> operation) =>
        WhileTimePassesAsync(Task.Factory.StartNew(operation, TaskCreationOptions.LongRunning));

    /// <summary>Lets time pass until <paramref name="running"/> completes.</summary>
    public async Task<T> WhileTimePassesAsync<T>(Task<T> running)
    {
        await WhileTimePassesAsync((Task)running);
        return await running;
    }

    /// <inheritdoc cref="WhileTimePassesAsync{T}(Task{T})"/>
    public async Task WhileTimePassesAsync(Task running)
    {
        if (_clock is not null)
        {
            var giveUpAt = _clock.GetUtcNow() + s_longestWait;
            while (!running.IsCompleted)
            {
                if (_clock.GetUtcNow() >= giveUpAt)
                {
                    throw new TimeoutException($"Still waiting after {s_longestWait} of fake time.");
                }

                _clock.Advance(s_step);
                await Task.WhenAny(running, Task.Delay(s_realTimePerStep));
            }
        }

        await running;
    }

    private static async Task AdvanceAsync(FakeTimeProvider clock, TimeSpan time)
    {
        var end = clock.GetUtcNow() + time;
        while (clock.GetUtcNow() < end)
        {
            var remaining = end - clock.GetUtcNow();
            clock.Advance(remaining < s_step ? remaining : s_step);
            await Task.Delay(s_realTimePerStep);
        }
    }
}
