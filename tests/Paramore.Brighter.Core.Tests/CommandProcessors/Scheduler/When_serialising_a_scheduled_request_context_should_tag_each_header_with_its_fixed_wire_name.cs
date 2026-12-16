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
using System.Collections.Generic;
using System.Text.Json;
using Paramore.Brighter.Scheduler;
using Xunit;

namespace Paramore.Brighter.Core.Tests.CommandProcessors.Scheduler;

// A scheduler stores the serialised request context until the request fires, possibly in a process
// running another version of Brighter, so each header's type travels as a fixed name rather than a
// CLR type name. Renaming one would strand every request already scheduled with the old name.
public class ScheduledRequestContextWireNameTests
{
    public static TheoryData<object, string> HeaderValues => new()
    {
        { "pending", "string" },
        { 'p', "char" },
        { true, "bool" },
        { (byte)1, "byte" },
        { (sbyte)-1, "sbyte" },
        { (short)-2, "int16" },
        { (ushort)2, "uint16" },
        { -3, "int32" },
        { 3u, "uint32" },
        { -4L, "int64" },
        { 4UL, "uint64" },
        { 1.5f, "single" },
        { 2.5d, "double" },
        { 3.5m, "decimal" },
        { new Guid("8c3a7f0e-2b1d-4c5e-9f6a-0d1e2f3a4b5c"), "guid" },
        { new DateTime(2026, 12, 16, 9, 30, 0, DateTimeKind.Utc), "datetime" },
        { new DateTimeOffset(2026, 12, 16, 9, 30, 0, TimeSpan.FromHours(1)), "datetimeoffset" },
        { new byte[] { 1, 2, 3 }, "bytes" },
        { TimeSpan.FromMinutes(5), "timespan" },
        { new Uri("https://example.com/orders"), "uri" }
    };

    [Theory]
    [MemberData(nameof(HeaderValues))]
    public void When_serialising_a_scheduled_request_context_should_tag_each_header_with_its_fixed_wire_name(object value, string wireName)
    {
        //Arrange
        var context = new RequestContext();
        context.Bag[RequestContextBagNames.Headers] = new Dictionary<string, object> { ["x-header"] = value };

        //Act
        var json = ScheduledRequestContext.Serialize(context);

        //Assert
        using var document = JsonDocument.Parse(json!);
        var header = document.RootElement.GetProperty("headers").GetProperty("values").GetProperty("x-header");
        Assert.Equal(wireName, header.GetProperty("type").GetString());
    }
}
