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

using System.Threading.Tasks;
using System.Transactions;

namespace Paramore.Brighter.InMemory.Tests.Transactions;

public class RollingBackATransactionAsyncTests
{
    [Test]
    public async Task When_rolling_back_a_transaction_async_should_abort_it_and_restore_the_previous_ambient_transaction()
    {
        // Arrange
        var ambientBefore = Transaction.Current;
        using var previous = new CommittableTransaction();
        Transaction.Current = previous;
        var provider = new InMemoryTransactionProvider();
        var transaction = provider.GetTransaction();

        TransactionStatus status;
        Transaction? current;
        bool hasOpenTransaction;
        try
        {
            // Act
            await provider.RollbackAsync();
            status = transaction.TransactionInformation.Status;
            current = Transaction.Current;
            hasOpenTransaction = provider.HasOpenTransaction;
        }
        finally
        {
            Transaction.Current = ambientBefore;
        }

        // Assert
        await Assert.That(status).IsEqualTo(TransactionStatus.Aborted);
        await Assert.That(current).IsSameReferenceAs(previous);
        await Assert.That(hasOpenTransaction).IsFalse();
    }
}
