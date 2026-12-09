namespace Ledger.WebApi.Features.Overview.Models.Entities;

/// <summary>
/// The monthly budget of a category (dbo.CategoryBudget).
/// </summary>
public sealed class BudgetRow
{
    /// <summary>Gets or sets the category key.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Gets or sets the most the person wants to spend in it each month.</summary>
    public decimal Amount { get; set; }
}
