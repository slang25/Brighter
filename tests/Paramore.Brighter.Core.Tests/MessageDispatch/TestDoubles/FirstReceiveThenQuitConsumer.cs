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
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Paramore.Brighter.Core.Tests.MessageDispatch.TestDoubles;

/// <summary>
/// A consumer whose first receive is scripted and whose every later receive is a quit message. It notes when,
/// on its clock, each receive happened. Its broker cannot requeue.
/// </summary>
internal sealed class FirstReceiveThenQuitConsumer(TimeProvider clock, Func<Message[]> firstReceive, RoutingKey routingKey)
    : IAmAMessageConsumerSync, IAmAMessageConsumerAsync
{
    private readonly ConcurrentQueue<DateTimeOffset> _receivedAt = new();

    public DateTimeOffset[] ReceivedAt => _receivedAt.ToArray();

    public Message[] Receive(TimeSpan? timeOut = null)
    {
        _receivedAt.Enqueue(clock.GetUtcNow());
        return _receivedAt.Count == 1 ? firstReceive() : [MessageFactory.CreateQuitMessage(routingKey)];
    }

    public Task<Message[]> ReceiveAsync(TimeSpan? timeOut = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Receive(timeOut));

    public bool Requeue(Message message, TimeSpan? delay = null)
        => throw new InvalidOperationException("The broker is unavailable for requeue.");

    public Task<bool> RequeueAsync(Message message, TimeSpan? delay = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Requeue(message, delay));

    public void Acknowledge(Message message) { }

    public Task AcknowledgeAsync(Message message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public bool Reject(Message message, MessageRejectionReason? reason = null) => true;

    public Task<bool> RejectAsync(Message message, MessageRejectionReason? reason = null, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public void Nack(Message message) { }

    public Task NackAsync(Message message, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Purge() { }

    public Task PurgeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Dispose() { }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
