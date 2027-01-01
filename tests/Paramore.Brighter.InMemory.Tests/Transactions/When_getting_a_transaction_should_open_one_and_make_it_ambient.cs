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

using System.Transactions;

namespace Paramore.Brighter.InMemory.Tests.Transactions;

public class GettingATransactionTests
{
    [Test]
    public async Task When_getting_a_transaction_should_open_one_and_make_it_ambient()
    {
        // Arrange
        var ambientBefore = Transaction.Current;
        var provider = new InMemoryTransactionProvider();

        CommittableTransaction transaction;
        Transaction? current;
        bool hasOpenTransaction;
        CommittableTransaction secondCall;
        try
        {
            // Act
            transaction = provider.GetTransaction();
            current = Transaction.Current;
            hasOpenTransaction = provider.HasOpenTransaction;
            secondCall = provider.GetTransaction();
        }
        finally
        {
            provider.Rollback();
            Transaction.Current = ambientBefore;
        }

        // Assert
        await Assert.That(transaction).IsNotNull();
        await Assert.That(current).IsSameReferenceAs(transaction);
        await Assert.That(hasOpenTransaction).IsTrue();
        await Assert.That(secondCall).IsSameReferenceAs(transaction);
    }
}
