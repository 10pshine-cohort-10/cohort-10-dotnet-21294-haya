using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>
/// Simulates a lost commit acknowledgement: the transaction really commits, then a transient error is raised,
/// as when the connection drops before SQL Server's reply arrives. The execution strategy treats
/// <see cref="TimeoutException"/> as transient, so it either verifies the commit or retries the work.
/// </summary>
public sealed class CommitFailureInjector : DbTransactionInterceptor
{
    private int _armed;

    /// <summary>True while the next commit is still going to fail.</summary>
    public bool IsArmed => Volatile.Read(ref _armed) == 1;

    public void FailNextCommit() => Interlocked.Exchange(ref _armed, 1);

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _armed, 0) == 1)
        {
            throw new TimeoutException("Simulated lost commit acknowledgement.");
        }

        return Task.CompletedTask;
    }
}
