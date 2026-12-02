#region Licence

/* The MIT License (MIT)
Copyright © 2026 Ian Cooper <ian_hammond_cooper@yahoo.co.uk>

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
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using RabbitMQ.Client;

namespace Paramore.Brighter.RMQ.Async.Tests.TestDoubles;

// Forward everything to the real channel, but hold each publish until a second send is publishing too
// (or the gate times out). A send reads its delivery tag and records it as pending before it publishes,
// so two concurrent sends have both read, and both recorded, the same tag before either reaches the
// broker, however late the thread pool runs either of them.
public class GatedPublishRmqChannel : DispatchProxy
{
    private static readonly TimeSpan s_gateTimeout = TimeSpan.FromSeconds(2);

    private IChannel _channel = null!;
    private readonly TaskCompletionSource _bothArePublishing = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _publishes;

    public static GatedPublishRmqChannel Wrap(IChannel channel)
    {
        var proxy = Create<IChannel, GatedPublishRmqChannel>();
        var gated = (GatedPublishRmqChannel)proxy;
        gated._channel = channel;
        return gated;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var method = targetMethod!;
        return method.Name == nameof(IChannel.BasicPublishAsync)
            ? PublishOnceBothArePublishing(method, args)
            : Forward(method, args);
    }

    private async ValueTask PublishOnceBothArePublishing(MethodInfo publish, object?[]? args)
    {
        if (Interlocked.Increment(ref _publishes) >= 2) _bothArePublishing.TrySetResult();
        await Task.WhenAny(_bothArePublishing.Task, Task.Delay(s_gateTimeout));

        await (ValueTask)Forward(publish, args)!;
    }

    private object? Forward(MethodInfo method, object?[]? args)
    {
        try
        {
            return method.Invoke(_channel, args);
        }
        catch (TargetInvocationException error) when (error.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }
}
