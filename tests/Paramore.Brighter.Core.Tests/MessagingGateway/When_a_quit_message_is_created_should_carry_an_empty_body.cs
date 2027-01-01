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

public class QuitMessageTests
{
    [Test]
    public async Task When_a_quit_message_is_created_should_carry_an_empty_body()
    {
        //Arrange
        var routingKey = new RoutingKey("orders");

        //Act
        var quit = MessageFactory.CreateQuitMessage(routingKey);

        //Assert
        await Assert.That(quit.Header.MessageType).IsEqualTo(MessageType.MT_QUIT);
        await Assert.That(quit.Header.Topic).IsEqualTo(routingKey);
        await Assert.That(quit.Body.Value).IsEqualTo(string.Empty);
    }
}
