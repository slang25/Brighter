#region Licence

/* The MIT License (MIT)
Copyright © 2026 Irakli Gabisonia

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

using Xunit;

namespace Paramore.Brighter.RMQ.Sync.Tests.MessagingGateway;

/// <summary>
/// Runs the tests that reset, close or count the references of the pooled RabbitMQ connection, or
/// can make the broker close it, on their own after every other test has finished.
/// </summary>
/// <remarks>
/// <see cref="Paramore.Brighter.MessagingGateway.RMQ.Sync.RmqMessageGatewayConnectionPool"/> is
/// static and keys a connection by its credentials, host, port and virtual host, so every test that
/// connects the same way shares one connection. Resetting or closing it would break any test using it
/// at the time, and a reference count or connection name read from it would include those tests'.
/// A consumer disposed with messages still in its buffer nacks them as its channel closes; a nack
/// that reaches the broker after the close is a connection error, and the broker closes the shared
/// connection. The requeue delay test times its requeue, which waits on the pool while it is busy.
/// </remarks>
[CollectionDefinition("RMQ connection pool", DisableParallelization = true)]
public class RabbitMQConnectionPoolTestCollection
{
}
