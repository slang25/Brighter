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

using System;
using System.Text.Json;
using Paramore.Brighter.JsonConverters;

namespace Paramore.Brighter.Core.Tests.MessageSerialisation;

// Brighter's value types travel in persisted headers and scheduled requests as plain JSON strings,
// which other stacks and older versions read back. Written as objects they would not round-trip there.
public class DefaultJsonOptionsValueTypeTests
{
    public static IEnumerable<(object, Type, string)> ValueTypes =>
    [
        (new RoutingKey("orders"), typeof(RoutingKey), "\"orders\""),
        (new ChannelName("orders-channel"), typeof(ChannelName), "\"orders-channel\""),
        (new PartitionKey("customer-42"), typeof(PartitionKey), "\"customer-42\""),
        (new TraceParent("00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01"), typeof(TraceParent),
            "\"00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01\""),
        (new TraceState("vendor=value"), typeof(TraceState), "\"vendor=value\"")
    ];

    [Test]
    [MethodDataSource(nameof(ValueTypes))]
    public async Task When_serialising_brighter_value_types_with_the_default_options_should_write_them_as_strings(object value, Type type, string expectedJson)
    {
        //Act
        var json = JsonSerializer.Serialize(value, type, JsonSerialisationOptions.Options);
        var readBack = JsonSerializer.Deserialize(expectedJson, type, JsonSerialisationOptions.Options);

        //Assert
        await Assert.That(json).IsEqualTo(expectedJson);
        await Assert.That(readBack).IsEqualTo(value);
    }
}
