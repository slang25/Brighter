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

using System.Linq;
using Xunit;

namespace Paramore.Brighter.Core.Tests.Encryption;

public class InMemoryKeyStoreRandomDataKeyTests
{
    [Fact]
    public void When_the_in_memory_key_store_generates_data_keys_should_make_each_one_random()
    {
        //Arrange
        var keyStore = new InMemoryKeyStore();

        //Act
        var first = keyStore.GenerateDataKey("orders", 32);
        var second = keyStore.GenerateDataKey("orders", 32);

        //Assert - a data key is fresh key material, never a fixed or zeroed one
        Assert.Equal(32, first.PlaintextKey.Length);
        Assert.NotEqual(first.PlaintextKey, second.PlaintextKey);
        Assert.Contains(first.PlaintextKey, b => b != 0);
    }
}
