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
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Paramore.Brighter.Core.Tests.MessageDispatch.TestDoubles;
using Paramore.Brighter.ServiceActivator;
using Xunit;

namespace Paramore.Brighter.Core.Tests.MessageDispatch.Proactor;

public class ProactorPumpTimeProviderWaitTestsAsync
{
    private static readonly TimeSpan s_wait = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_giveUpAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_step = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_realTimePerStep = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan s_realTimeout = TimeSpan.FromSeconds(10);
    private readonly RoutingKey _routingKey = new("pump-waits");

    [Theory]
    [InlineData(PumpWaitScenario.EmptyChannel)]
    [InlineData(PumpWaitScenario.ChannelFailure)]
    [InlineData(PumpWaitScenario.BrokenCircuit)]
    [InlineData(PumpWaitScenario.DontAckCommand)]
    [InlineData(PumpWaitScenario.DontAckEvent)]
    [InlineData(PumpWaitScenario.RequeueFailure)]
    public async Task When_a_proactor_waits_should_wait_on_its_pump_time_provider(string waitingAfter)
    {
        //Arrange
        var clock = new FakeTimeProvider();
        var scenario = PumpWaitScenario.Named(waitingAfter, _routingKey);
        var consumer = new FirstReceiveThenQuitConsumer(clock, scenario.FirstReceive, _routingKey);
        var channel = new ChannelAsync(new ChannelName("pump-waits"), _routingKey, consumer);
        var pump = new ServiceActivator.Proactor(scenario.CommandProcessor, PumpWaitScenario.RequestType,
            scenario.MessageMappers, new EmptyMessageTransformerFactoryAsync(), new InMemoryRequestContextFactory(),
            channel, timeProvider: clock)
        {
            Channel = channel,
            RequeueCount = -1,
            EmptyChannelDelay = s_wait,
            ChannelFailureDelay = s_wait,
            DontAckDelay = s_wait
        };

        //Act
        var pumping = Task.Factory.StartNew(() => pump.Run(), TaskCreationOptions.LongRunning);
        await LetTimePassUntilReceivedTwiceAsync(clock, consumer);

        //Assert
        var receivedAt = consumer.ReceivedAt;
        Assert.True(receivedAt.Length == 2,
            $"The pump should have received again once {s_wait} passed on its clock, but after {s_giveUpAfter} it had received {receivedAt.Length} time(s).");
        Assert.True(receivedAt[1] - receivedAt[0] >= s_wait,
            $"The pump should have waited {s_wait} on its clock, but received again after {receivedAt[1] - receivedAt[0]}.");
        await pumping.WaitAsync(s_realTimeout);
        Assert.Equal(MessagePumpStatus.MP_STOPPED, pump.Status);
    }

    private static async Task LetTimePassUntilReceivedTwiceAsync(FakeTimeProvider clock, FirstReceiveThenQuitConsumer consumer)
    {
        var realGiveUpAt = DateTime.UtcNow + s_realTimeout;
        while (consumer.ReceivedAt.Length == 0 && DateTime.UtcNow < realGiveUpAt)
            await Task.Delay(s_realTimePerStep);

        var giveUpAt = clock.GetUtcNow() + s_giveUpAfter;
        while (consumer.ReceivedAt.Length < 2 && clock.GetUtcNow() < giveUpAt)
        {
            clock.Advance(s_step);
            await Task.Delay(s_realTimePerStep);
        }
    }
}
