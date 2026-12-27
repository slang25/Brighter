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


namespace Paramore.Brighter.Core.Tests.MessagingGateway;

public class ProducerKeyEqualityTests
{
    private static readonly RoutingKey s_orders = new("orders");
    private static readonly CloudEventsType s_created = new("io.goparamore.order.created");

    [Test]
    public async Task When_comparing_producer_keys_with_the_same_topic_and_type_should_be_equal()
    {
        await Assert.That(new ProducerKey(new RoutingKey("orders"), new CloudEventsType("io.goparamore.order.created"))).IsEqualTo(new ProducerKey(s_orders, s_created));
    }

    [Test]
    public async Task When_comparing_producer_keys_for_the_same_topic_with_different_types_should_differ()
    {
        await Assert.That(new ProducerKey(s_orders, new CloudEventsType("io.goparamore.order.cancelled"))).IsNotEqualTo(new ProducerKey(s_orders, s_created));
    }

    [Test]
    public async Task When_comparing_producer_keys_for_different_topics_with_the_same_type_should_differ()
    {
        await Assert.That(new ProducerKey(new RoutingKey("invoices"), s_created)).IsNotEqualTo(new ProducerKey(s_orders, s_created));
    }
}
