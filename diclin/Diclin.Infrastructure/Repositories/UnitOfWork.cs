using Diclin.Application.Interfaces.Persistence;
using Diclin.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Diclin.Infrastructure.Repositories;

/// <summary>
/// EF Core implementation of IUnitOfWork. Shares the same scoped ClinicDbContext as the repositories
/// of the current request, so one SaveChangesAsync saves everything they staged.
/// Used by: Application services (injected as IUnitOfWork).
/// Used for: Saving changes and running multi-step operations in one transaction.
/// </summary>
public class UnitOfWork(ClinicDbContext dbContext) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => dbContext.SaveChangesAsync(cancellationToken);

    public async Task ExecuteInTransactionAsync(Func<Task> operation, CancellationToken cancellationToken = default)
    {
        // Execution strategy keeps transactions safe if retry-on-failure is enabled for SQL Server later
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            await operation();
            await transaction.CommitAsync(cancellationToken);
        });
    }
}
