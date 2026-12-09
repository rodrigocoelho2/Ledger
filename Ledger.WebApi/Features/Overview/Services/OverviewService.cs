using Ledger.Library.Categories;
using Ledger.Library.Enums;
using Ledger.Library.Services;
using Ledger.WebApi.Extensions.Globalization;
using Ledger.WebApi.Extensions.Services;
using Ledger.WebApi.Extensions.Time;
using Ledger.WebApi.Features.Accounts.Repositories;
using Ledger.WebApi.Features.Accounts.Services;
using Ledger.WebApi.Features.Entries.Repositories;
using Ledger.WebApi.Features.Entries.Services;
using Ledger.WebApi.Features.Overview.Models.DTOs;
using Ledger.WebApi.Features.Overview.Repositories;
using Ledger.WebApi.Features.Projects.Repositories;

namespace Ledger.WebApi.Features.Overview.Services;

/// <summary>
/// The overview of a month.
/// </summary>
internal interface IOverviewService
{
    /// <summary>The overview of a month of the person's own money.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="month">The month (yyyy-MM; empty: this month).</param>
    /// <returns>The overview.</returns>
    Task<ServiceApiResponse<OverviewDTO>> GetAsync(string? userId, string? month);

    /// <summary>Sets the spending cap of a month, or removes it.</summary>
    /// <param name="item">The month and the cap.</param>
    /// <returns>The month.</returns>
    Task<ServiceApiResponse<string>> SaveCapAsync(CapSaveRequest item);

    /// <summary>Sets the monthly budget of a category, or removes it.</summary>
    /// <param name="item">The category and the budget.</param>
    /// <returns>The category key.</returns>
    Task<ServiceApiResponse<string>> SaveBudgetAsync(BudgetSaveRequest item);
}

/// <summary>
/// Overview business logic: reads the entries around a month once and adds them up.
/// </summary>
/// <param name="entryRepository">The entries.</param>
/// <param name="accountRepository">The accounts.</param>
/// <param name="projectRepository">The projects.</param>
/// <param name="capRepository">The spending caps.</param>
/// <param name="budgetRepository">The category budgets.</param>
/// <param name="monthService">Where the months begin.</param>
/// <param name="clock">The clock, in the app's time zone.</param>
/// <param name="globalizationHelper">Translations.</param>
internal sealed class OverviewService(
    IEntryRepository entryRepository,
    IAccountRepository accountRepository,
    IProjectRepository projectRepository,
    ICapRepository capRepository,
    IBudgetRepository budgetRepository,
    IMonthService monthService,
    IAppClock clock,
    IGlobalizationHelper globalizationHelper) : LedgerServiceBase(globalizationHelper), IOverviewService
{
    /// <summary>How many entries the overview lists.</summary>
    public const int LatestEntries = 9;

    private const string FieldAmount = "Amount";
    private const string FieldCategory = "Category";

    private readonly IEntryRepository _entryRepository = entryRepository;
    private readonly IAccountRepository _accountRepository = accountRepository;
    private readonly IProjectRepository _projectRepository = projectRepository;
    private readonly ICapRepository _capRepository = capRepository;
    private readonly IBudgetRepository _budgetRepository = budgetRepository;
    private readonly IMonthService _monthService = monthService;
    private readonly IAppClock _clock = clock;

    /// <inheritdoc />
    public async Task<ServiceApiResponse<OverviewDTO>> GetAsync(string? userId, string? month)
    {
        if (!TryUser(userId, out var id))
        {
            return await MissingAsync<OverviewDTO>(userId);
        }

        // A month follows the calendar or the salary (Settings), and is named by its first calendar day: "start" is
        // the name, "from" and "end" the days it covers. The plan reaches over the whole strip, whichever month is asked.
        var today = _clock.Today;
        var asked = Months.Parse(month, today);
        var thisMonth = Months.Start(today);
        var plan = await _monthService.PlanAsync(
            id,
            (asked < thisMonth ? asked : thisMonth).AddMonths(-(OverviewMath.StripMonths + 1)),
            Months.End(asked > thisMonth ? asked : thisMonth).AddMonths(3));
        var current = plan.Of(today);
        var start = Months.Parse(month, current);
        var from = plan.Start(start);
        var end = plan.End(start);
        var previous = start.AddMonths(-1);
        var strip = OverviewMath.Strip(start, current);

        // One read covers the strip, the month before and the month itself; every scope, because an account's month
        // is moved by rental and project entries too.
        var first = plan.Start(strip[0] < previous ? strip[0] : previous);
        var last = plan.End(strip[^1] > start ? strip[^1] : start);
        var everything = await _entryRepository.ListAsync(id, first, last);
        var personal = everything.Where(static entry => entry.Scope == (byte)EntryScope.Personal).ToList();

        var ofMonth = personal.Where(entry => entry.Day >= from && entry.Day <= end).ToList();
        var (incoming, outgoing) = OverviewMath.Totals(ofMonth);
        var previousFrom = plan.Start(previous);
        var ofPrevious = personal.Where(entry => entry.Day >= previousFrom && entry.Day < from && entry.Kind != (byte)EntryKind.Transfer).ToList();
        var (previousIn, previousOut) = OverviewMath.Totals(ofPrevious);

        var (oneOffIn, oneOffOut) = OverviewMath.OneOffs(ofMonth);

        // An account's change this month counts only what has happened: instalments still to come wait for their day.
        var accounts = await _accountRepository.ListAsync(id);
        var monthOfEveryScope = everything.Where(entry => entry.Day >= from && entry.Day <= end && entry.Day <= today).ToList();
        var ahead = await _entryRepository.ListAsync(id, today.AddDays(1), null);
        var plans = OverviewMath.Plans(ahead, accounts.ToDictionary(static account => account.AccountUniqueID, static account => account.Name));
        var values = accounts.Any(static account => account.ValueSource is not null) ? await _accountRepository.ValuesAsync(id, from) : [];
        var caps = await _capRepository.ListAsync(id);
        decimal? cap = caps.TryGetValue(start, out var amount) ? amount : null;
        var targets = OverviewMath.Parts(ofMonth, EntryKind.Outflow);
        var budgets = Budgets(await _budgetRepository.ListAsync(id), targets, start == current ? today : (DateOnly?)null, from, end);
        var mapper = new EntryMapper(accounts, await _projectRepository.ListAsync(id));

        return ServiceApiResponse<OverviewDTO>.Success(new OverviewDTO
        {
            Month = Months.Text(start),
            From = from,
            To = end,
            PreviousMonth = Months.Text(previous),
            NextMonth = Months.Text(start.AddMonths(1)),
            IsCurrentMonth = start == current,
            In = incoming,
            Out = outgoing,
            Net = incoming - outgoing,
            SavingsRate = OverviewMath.SavingsRate(incoming - oneOffIn, outgoing - oneOffOut),
            PreviousNet = ofPrevious.Count == 0 ? null : previousIn - previousOut,
            NetWorth = accounts.Sum(static account => account.Balance),
            Cap = cap,
            CapUsed = cap is { } limit && limit > 0 ? decimal.Round(outgoing / limit, 4, MidpointRounding.AwayFromZero) : null,
            Months = OverviewMath.Nets(strip, personal, current, plan),
            Sources = OverviewMath.Parts(ofMonth, EntryKind.Inflow),
            Targets = targets,
            Budgets = budgets,
            Accounts = accounts.Select(account =>
            {
                var dto = AccountService.ToDTO(account);
                dto.MonthChange = account.ValueSource is null
                    ? Balances.Movement(account.AccountUniqueID, monthOfEveryScope)
                    : OverviewMath.ValueChange(values.Where(value => value.AccountUniqueID == account.AccountUniqueID), from, end);
                return dto;
            }).ToList(),
            Entries = mapper.Map(ofMonth.Take(LatestEntries)),
            EntryCount = ofMonth.Count,
            OneOffIn = oneOffIn,
            OneOffOut = oneOffOut,
            Plans = plans,
            PlansLeft = plans.Sum(static plan => plan.LeftAmount),
        });
    }

    /// <inheritdoc />
    public async Task<ServiceApiResponse<string>> SaveCapAsync(CapSaveRequest item)
    {
        if (!TryUser(item.UserId, out var id))
        {
            return await MissingAsync<string>(item.UserId);
        }

        var start = Months.Parse(item.Month, _clock.Today);
        var amount = item.Amount is { } value ? decimal.Round(value, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        if (amount is < 0m or > MaxAmount)
        {
            return await InvalidAsync<string>([await ErrorAsync(FieldAmount, nameof(TranslationKeys.OutOfRange), 0, MaxAmount)]);
        }

        await _capRepository.SaveAsync(id, start, amount is null or 0m ? null : amount);
        return ServiceApiResponse<string>.Success(Months.Text(start));
    }

    /// <inheritdoc />
    public async Task<ServiceApiResponse<string>> SaveBudgetAsync(BudgetSaveRequest item)
    {
        if (!TryUser(item.UserId, out var id))
        {
            return await MissingAsync<string>(item.UserId);
        }

        // Only what the overview adds up can have a budget: personal outflows, not the one-offs (vehicles).
        var category = Categories.Find(item.Category?.Trim());
        if (category is null || category.Kind != EntryKind.Outflow || !category.In(EntryScope.Personal) || category.OneOff)
        {
            return await InvalidAsync<string>([await ErrorAsync(FieldCategory, nameof(TranslationKeys.CategoryUnknown))]);
        }

        var amount = item.Amount is { } value ? decimal.Round(value, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        if (amount is < 0m or > MaxAmount)
        {
            return await InvalidAsync<string>([await ErrorAsync(FieldAmount, nameof(TranslationKeys.OutOfRange), 0, MaxAmount)]);
        }

        await _budgetRepository.SaveAsync(id, category.Key, amount is null or 0m ? null : amount);
        return ServiceApiResponse<string>.Success(category.Key);
    }

    /// <summary>
    /// Each budget against what went out in its category, the most used first. For the month in progress it also says
    /// where the category would end if spending kept the pace of the days gone so far.
    /// </summary>
    /// <param name="budgets">The budgets, by category key.</param>
    /// <param name="targets">What went out this month, by category.</param>
    /// <param name="today">Today when the month is in progress, else null.</param>
    /// <param name="from">The first day of the month.</param>
    /// <param name="end">The last day of the month.</param>
    /// <returns>The budgets with their progress.</returns>
    public static List<BudgetDTO> Budgets(IReadOnlyDictionary<string, decimal> budgets, IReadOnlyList<FlowPartDTO> targets, DateOnly? today, DateOnly from, DateOnly end)
    {
        var spentBy = targets.ToDictionary(static part => part.Key, static part => part.Amount, StringComparer.Ordinal);
        var days = end.DayNumber - from.DayNumber + 1;
        var elapsed = today is { } day && day >= from && day <= end ? day.DayNumber - from.DayNumber + 1 : 0;

        return budgets
            .Where(static budget => budget.Value > 0)
            .Select(budget =>
            {
                var spent = spentBy.TryGetValue(budget.Key, out var sum) ? sum : 0m;
                return new BudgetDTO
                {
                    Key = budget.Key,
                    Amount = budget.Value,
                    Spent = spent,
                    Used = decimal.Round(spent / budget.Value, 4, MidpointRounding.AwayFromZero),
                    Projected = elapsed > 0 && elapsed < days && spent > 0
                        ? decimal.Round(spent * days / elapsed, 2, MidpointRounding.AwayFromZero)
                        : null,
                };
            })
            .OrderByDescending(static budget => budget.Used)
            .ThenBy(static budget => budget.Key, StringComparer.Ordinal)
            .ToList();
    }
}
