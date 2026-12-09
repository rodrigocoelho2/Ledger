using Ledger.WebApi.Extensions.Data;
using Ledger.WebApi.Features.Overview.Models.Entities;

namespace Ledger.WebApi.Features.Overview.Repositories;

/// <summary>
/// The monthly budgets of a user's categories (dbo.CategoryBudget). The same budget repeats every month.
/// </summary>
internal interface IBudgetRepository
{
    /// <summary>Lists every category with a budget.</summary>
    /// <param name="userId">The user.</param>
    /// <returns>The budgets, by category key.</returns>
    Task<Dictionary<string, decimal>> ListAsync(Guid userId);

    /// <summary>Sets the budget of a category, or removes it.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="category">The category key.</param>
    /// <param name="amount">The budget, or null for none.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(Guid userId, string category, decimal? amount);
}

/// <summary>
/// The budgets in SQL Server (stored procedures in Ledger.Database/StoredProcedures/Budgets).
/// </summary>
/// <param name="connectionFactory">Opens connections.</param>
internal sealed class BudgetRepository(ISqlConnectionFactory connectionFactory) : RepositoryBase(connectionFactory), IBudgetRepository
{
    /// <inheritdoc />
    public async Task<Dictionary<string, decimal>> ListAsync(Guid userId) =>
        (await QueryAsync<BudgetRow>("[dbo].[BudgetList]", new { UserUniqueID = userId }))
            .ToDictionary(static row => row.Category, static row => row.Amount, StringComparer.Ordinal);

    /// <inheritdoc />
    public Task SaveAsync(Guid userId, string category, decimal? amount) =>
        ExecuteAsync("[dbo].[BudgetSave]", new { UserUniqueID = userId, Category = category, Amount = amount });
}

/// <summary>
/// The budgets in memory (demo mode).
/// </summary>
/// <param name="store">The memory tables.</param>
internal sealed class MemoryBudgetRepository(MemoryStore store) : IBudgetRepository
{
    /// <inheritdoc />
    public Task<Dictionary<string, decimal>> ListAsync(Guid userId)
    {
        lock (store.Gate)
        {
            return Task.FromResult(new Dictionary<string, decimal>(store.For(userId).Budgets, StringComparer.Ordinal));
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(Guid userId, string category, decimal? amount)
    {
        lock (store.Gate)
        {
            var budgets = store.For(userId).Budgets;
            if (amount is { } value)
            {
                budgets[category] = value;
            }
            else
            {
                budgets.Remove(category);
            }
        }

        return Task.CompletedTask;
    }
}
