// MIT License
//
// Copyright (c) 2025 Ian Cooper
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
// associated documentation files (the "Software"), to deal in the Software without restriction,
// including without limitation the rights to use, copy, modify, merge, publish, distribute,
// sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING
// BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
// NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
// DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Paramore.Brighter.Test.Generator.Configuration;
using Xunit;

namespace Paramore.Brighter.Test.Generator.Tests.CanonicalTemplates;

/// <summary>
/// Pins the ConformanceDeferredPump template's counters to the instance a test creates: the dispatch
/// count, requeue count and HandledCount log live on the pump, the handlers and recording consumers it
/// builds write to it, and the FR-23 tests each own one. Tests that run at the same time then cannot clear
/// or read each other's counts, which a static store with a reset shared by every test allowed.
/// </summary>
public class DeferredPumpPerInstanceCountersTests : IDisposable
{
    private const string LEDGER_KEY = "Kafka / Classic";

    private const string FR23_TEMPLATE =
        "When_requeuing_a_message_too_many_times_should_move_to_dead_letter_queue";

    private const string INSTANCE_CLASS = "public sealed class ConformanceDeferredPump";
    private const string STATIC_CLASS = "public static class ConformanceDeferredPump";
    private const string STATIC_STORE = "static readonly ConcurrentDictionary";
    private const string RESET_METHOD = "ResetDispatchCount";

    private const string SYNC_HANDLER_OVER_PUMP = "new ConformanceDeferredCommandHandler(this)";
    private const string ASYNC_HANDLER_OVER_PUMP = "new ConformanceDeferredCommandHandlerAsync(this)";
    private const string SYNC_RECORDING_CONSUMER_OVER_PUMP = "new RecordingConsumerSync(inner, this)";
    private const string ASYNC_RECORDING_CONSUMER_OVER_PUMP = "new RecordingConsumerAsync(inner, this)";

    private const string TEST_OWNS_A_PUMP = "new ConformanceDeferredPump()";
    private const string STATIC_DISPATCH_COUNT_READ = "ConformanceDeferredPump.GetDispatchCount(";
    private const string INSTANCE_DISPATCH_COUNT_READ = "_deferredPump.GetDispatchCount(";

    private readonly string _testDirectory;
    private readonly ILogger<Generators.MessagingGatewayGenerator> _logger;

    public DeferredPumpPerInstanceCountersTests()
    {
        _testDirectory = Path.Combine(
            Path.GetTempPath(),
            $"DeferredPumpPerInstanceCountersTests_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDirectory);

        var factory = LoggerFactory.Create(builder => builder.AddConsole());
        _logger = factory.CreateLogger<Generators.MessagingGatewayGenerator>();
    }

    [Fact]
    public async Task When_generating_deferred_pump_should_emit_per_instance_counters()
    {
        // Arrange
        var generator = new Generators.MessagingGatewayGenerator(_logger, PassLedger("FR-23"));

        // Act
        await generator.GenerateAsync(BuildConfiguration());

        // Assert
        var pump = await File.ReadAllTextAsync(PumpPath());
        AssertCountersBelongToTheInstance(pump);
        AssertWhatThePumpBuildsWritesToIt(pump);

        AssertTestOwnsItsPump(await File.ReadAllTextAsync(Fr23Path("Reactor")), "Reactor FR-23", "_deferredPump.CreateReactor(");
        AssertTestOwnsItsPump(await File.ReadAllTextAsync(Fr23Path("Proactor")), "Proactor FR-23", "_deferredPump.CreateProactor(");
    }

    private static void AssertCountersBelongToTheInstance(string pump)
    {
        Assert.Contains(INSTANCE_CLASS, pump);
        Assert.DoesNotContain(STATIC_CLASS, pump);
        Assert.DoesNotContain(STATIC_STORE, pump);
        Assert.DoesNotContain(RESET_METHOD, pump);
    }

    private static void AssertWhatThePumpBuildsWritesToIt(string pump)
    {
        Assert.Contains(SYNC_HANDLER_OVER_PUMP, pump);
        Assert.Contains(ASYNC_HANDLER_OVER_PUMP, pump);
        Assert.Contains(SYNC_RECORDING_CONSUMER_OVER_PUMP, pump);
        Assert.Contains(ASYNC_RECORDING_CONSUMER_OVER_PUMP, pump);
    }

    private static void AssertTestOwnsItsPump(string test, string label, string pumpCreatedFromTheInstance)
    {
        Assert.True(test.Contains(TEST_OWNS_A_PUMP, StringComparison.Ordinal), $"{label}: the test should create its own pump");
        Assert.True(test.Contains(pumpCreatedFromTheInstance, StringComparison.Ordinal), $"{label}: the message pump should come from the test's own pump");
        Assert.True(test.Contains(INSTANCE_DISPATCH_COUNT_READ, StringComparison.Ordinal), $"{label}: the dispatch count should be read from the test's own pump");
        Assert.False(test.Contains(STATIC_DISPATCH_COUNT_READ, StringComparison.Ordinal), $"{label}: the dispatch count should not be read from a shared store");
        Assert.False(test.Contains(RESET_METHOD, StringComparison.Ordinal), $"{label}: a test that owns its pump has nothing to reset");
    }

    private static InMemoryConformanceLedger PassLedger(string frColumn) =>
        new(new Dictionary<(string, string), string>
        {
            [(LEDGER_KEY, frColumn)] = "Pass"
        });

    private TestConfiguration BuildConfiguration() =>
        new()
        {
            Namespace = "MyApp.Tests",
            DestinationFolder = _testDirectory,
            MessageBuilder = "TestMessageBuilder",
            MessageAssertion = "TestMessageAssertion",
            MessagingGateway = new MessagingGatewayConfiguration
            {
                Prefix = "Test",
                Namespace = "MyApp.Tests",
                MessageGatewayProvider = "TestProvider",
                Publication = "Publication",
                Subscription = "Subscription",
                LedgerKey = LEDGER_KEY,
            }
        };

    private string PumpPath() =>
        Path.Combine(_testDirectory, "MessagingGateway", "Test", "Generated", "ConformanceDeferredPump.cs");

    private string Fr23Path(string variant) =>
        Path.Combine(_testDirectory, "MessagingGateway", "Test", "Generated", variant, $"{FR23_TEMPLATE}.cs");

    public void Dispose()
    {
        if (Directory.Exists(_testDirectory))
        {
            Directory.Delete(_testDirectory, recursive: true);
        }
    }
}
