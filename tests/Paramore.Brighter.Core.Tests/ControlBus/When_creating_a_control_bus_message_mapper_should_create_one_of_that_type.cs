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
using Paramore.Brighter.ServiceActivator;
using Paramore.Brighter.ServiceActivator.Ports;
using Paramore.Brighter.ServiceActivator.Ports.Mappers;

namespace Paramore.Brighter.Core.Tests.ControlBus;

public class ControlBusMessageMapperFactoryCreateTests
{
    [Test]
    [Arguments(typeof(ConfigurationCommandMessageMapper))]
    [Arguments(typeof(HeartbeatRequestCommandMessageMapper))]
    [Arguments(typeof(HeartbeatReplyCommandMessageMapper))]
    public async Task When_creating_a_control_bus_message_mapper_should_create_one_of_that_type(Type mapperType)
    {
        // Arrange
        var factory = new ControlBusMessageMapperFactory();

        // Act
        var lease = factory.Create(mapperType);

        // Assert
        await Assert.That(lease).IsNotNull();
        await Assert.That(lease!.Instance.GetType()).IsEqualTo(mapperType);
    }
}
