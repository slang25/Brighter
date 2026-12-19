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

using System.Collections.Generic;
using Paramore.Brighter.Core.Tests.CommandProcessors.TestDoubles;

namespace Paramore.Brighter.Core.Tests.CommandProcessors.PublicationFinder;

public class DestinationSharedByProducersTests
{
    [Test]
    public async Task When_the_context_names_a_destination_shared_by_several_producers_should_find_the_one_with_its_type()
    {
        // Arrange
        var bus = new InternalBus();
        var created = new Publication
        {
            Topic = new RoutingKey("orders"), Type = new CloudEventsType("order.created"), RequestType = typeof(MyEvent)
        };
        var cancelled = new Publication { Topic = new RoutingKey("orders"), Type = new CloudEventsType("order.cancelled") };
        var registry = new ProducerRegistry(new Dictionary<ProducerKey, IAmAMessageProducer>
        {
            { new ProducerKey(created.Topic!, created.Type), new InMemoryMessageProducer(bus, created) },
            { new ProducerKey(cancelled.Topic!, cancelled.Type), new InMemoryMessageProducer(bus, cancelled) }
        });
        var context = new RequestContext
        {
            Destination = new ProducerKey(new RoutingKey("orders"), new CloudEventsType("order.cancelled"))
        };

        // Act
        var found = new FindPublicationByPublicationTopicOrRequestType().Find<MyEvent>(registry, context);

        // Assert
        await Assert.That(found).IsSameReferenceAs(cancelled);
    }
}
