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
using System.Text.Json;
using Paramore.Brighter.Core.Tests.CommandProcessors.TestDoubles;
using Paramore.Brighter.JsonConverters;
using Paramore.Brighter.Testing;
using Polly.CircuitBreaker;

namespace Paramore.Brighter.Core.Tests.MessageDispatch.TestDoubles;

/// <summary>
/// Something a pump's first receive runs into that makes it wait before it receives again, together with the
/// command processor that produces it.
/// </summary>
internal sealed class PumpWaitScenario
{
    public const string EmptyChannel = nameof(EmptyChannel);
    public const string ChannelFailure = nameof(ChannelFailure);
    public const string BrokenCircuit = nameof(BrokenCircuit);
    public const string DontAckCommand = nameof(DontAckCommand);
    public const string DontAckEvent = nameof(DontAckEvent);
    public const string RequeueFailure = nameof(RequeueFailure);

    private PumpWaitScenario(Func<Message[]> firstReceive, IAmACommandProcessor commandProcessor)
    {
        FirstReceive = firstReceive;
        CommandProcessor = commandProcessor;
        MessageMappers = new MessageMapperRegistry(
            new SimpleMessageMapperFactory(type => type == typeof(MyEventMessageMapper)
                ? new MyEventMessageMapper()
                : new MyCommandMessageMapper()),
            new SimpleMessageMapperFactoryAsync(type => type == typeof(MyEventMessageMapperAsync)
                ? new MyEventMessageMapperAsync()
                : new MyCommandMessageMapperAsync()));
        MessageMappers.Register<MyCommand, MyCommandMessageMapper>();
        MessageMappers.Register<MyEvent, MyEventMessageMapper>();
        MessageMappers.RegisterAsync<MyCommand, MyCommandMessageMapperAsync>();
        MessageMappers.RegisterAsync<MyEvent, MyEventMessageMapperAsync>();
    }

    public Func<Message[]> FirstReceive { get; }

    public IAmACommandProcessor CommandProcessor { get; }

    public MessageMapperRegistry MessageMappers { get; }

    public static PumpWaitScenario Named(string name, RoutingKey routingKey) => name switch
    {
        EmptyChannel => new(() => [MessageFactory.CreateEmptyMessage(routingKey)], new SpyCommandProcessor()),
        ChannelFailure => new(() => throw new ChannelFailureException("The channel is unavailable.",
            new InvalidOperationException("The broker is down.")), new SpyCommandProcessor()),
        BrokenCircuit => new(() => throw new ChannelFailureException("The channel circuit is open.",
            new BrokenCircuitException("The circuit is open.")), new SpyCommandProcessor()),
        DontAckCommand => new(() => [RequestMessage(new MyCommand(), MessageType.MT_COMMAND, routingKey)],
            new SpyDontAckCommandProcessor()),
        DontAckEvent => new(() => [RequestMessage(new MyEvent(), MessageType.MT_EVENT, routingKey)],
            new SpyDontAckCommandProcessor()),
        RequeueFailure => new(() => [RequestMessage(new MyCommand(), MessageType.MT_COMMAND, routingKey)],
            new SpyRequeueCommandProcessor()),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "There is no such pump wait scenario.")
    };

    public static Type RequestType(Message message) =>
        message.Header.MessageType == MessageType.MT_EVENT ? typeof(MyEvent) : typeof(MyCommand);

    private static Message RequestMessage<TRequest>(TRequest request, MessageType messageType, RoutingKey routingKey)
        where TRequest : IRequest =>
        new(new MessageHeader(request.Id, routingKey, messageType),
            new MessageBody(JsonSerializer.Serialize(request, JsonSerialisationOptions.Options)));
}
