using Ledger.Library.Services;
using Ledger.WebApi.Features.Overview.Models.DTOs;
using Ledger.WebApi.Features.Overview.Services;

namespace Ledger.UnitTest.Overview;

public sealed class BudgetTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly End = new(2026, 12, 31);

    [Fact]
    public void Budgets_AreTheMostUsedFirstAndProjectTheMonthInProgress()
    {
        var targets = new List<FlowPartDTO>
        {
            new() { Key = "groceries", Amount = 182m },
            new() { Key = "eating-out", Amount = 96m },
        };
        var budgets = new Dictionary<string, decimal> { ["groceries"] = 250m, ["eating-out"] = 110m, ["gym"] = 40m };

        var result = OverviewService.Budgets(budgets, targets, new DateOnly(2026, 12, 9), From, End);

        Assert.Equal(["eating-out", "groceries", "gym"], result.Select(static budget => budget.Key));
        Assert.Equal(96m, result[0].Spent);
        Assert.Equal(0.8727m, result[0].Used);
        Assert.Equal(330.67m, result[0].Projected);
        Assert.Equal(0m, result[2].Spent);
        Assert.Null(result[2].Projected);
    }

    [Fact]
    public void Budgets_OfAMonthThatIsOver_HaveNoProjection()
    {
        var targets = new List<FlowPartDTO> { new() { Key = "groceries", Amount = 300m } };
        var budgets = new Dictionary<string, decimal> { ["groceries"] = 250m };

        var result = OverviewService.Budgets(budgets, targets, null, From, End);

        Assert.Equal(1.2m, result.Single().Used);
        Assert.Null(result.Single().Projected);
    }

    [Fact]
    public async Task SaveBudget_KeepsAPersonalOutflowAndTheOverviewShowsIt()
    {
        var harness = new Harness();
        var user = await harness.StarterAsync();

        var saved = await harness.OverviewService.SaveBudgetAsync(new BudgetSaveRequest { UserId = user, Category = "groceries", Amount = 250m });
        Assert.True(saved.IsSuccess);

        var overview = (await harness.OverviewService.GetAsync(user, null)).Result!;
        var budget = Assert.Single(overview.Budgets);
        Assert.Equal("groceries", budget.Key);
        Assert.Equal(250m, budget.Amount);

        // Empty removes it.
        await harness.OverviewService.SaveBudgetAsync(new BudgetSaveRequest { UserId = user, Category = "groceries", Amount = null });
        Assert.Empty((await harness.OverviewService.GetAsync(user, null)).Result!.Budgets);
    }

    [Theory]
    [InlineData("salary")]
    [InlineData("vehicle")]
    [InlineData("nope")]
    [InlineData(null)]
    public async Task SaveBudget_RejectsWhatIsNotAPersonalOutflow(string? category)
    {
        var harness = new Harness();
        var user = await harness.StarterAsync();

        var result = await harness.OverviewService.SaveBudgetAsync(new BudgetSaveRequest { UserId = user, Category = category, Amount = 100m });

        Assert.Equal(ServiceApiResponseStatus.ValidationProblems, result.Status);
    }
}
