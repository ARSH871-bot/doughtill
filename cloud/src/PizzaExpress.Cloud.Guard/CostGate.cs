using System.Globalization;

namespace PizzaExpress.Cloud.Guard;

/// <summary>One line of Azure's public Retail Prices list, already converted to NZD.</summary>
public sealed record PriceLine(string MeterId, string Sku, string Unit, decimal UnitPriceNzd);

/// <summary>
/// The estimated cost of a lab for its hours. <paramref name="Missing"/> names every part of the lab that has no
/// price in the price list; an estimate with anything missing is never trusted.
/// </summary>
public sealed record LabCostEstimate(decimal TotalNzd, IReadOnlyList<string> Missing);

public enum CostOutcome
{
    Allowed,
    RefusedOverAllowance,
    RefusedMissingPrice,

    /// <summary>The estimate itself is not usable (no missing-price list, or a negative total): refused, never guessed.</summary>
    RefusedInvalidEstimate,
}

public sealed record CostDecision(CostOutcome Outcome, string Message)
{
    public bool IsAllowed => Outcome == CostOutcome.Allowed;
}

/// <summary>Decides, before a lab starts, whether its estimated cost fits the lab allowance and the monthly budget.</summary>
public static class CostGate
{
    /// <summary>
    /// Refuses (fails closed) when the estimate is unusable (no missing-price list, negative total), when any price is
    /// missing, when this month's lab spend plus the estimate would pass the lab allowance (NZ$5.00), or when this
    /// month's total spend plus the estimate would pass the budget (NZ$10.00). Landing exactly on a limit is allowed.
    /// The month's total is never taken as less than what labs alone have spent (lagging data cannot under-count).
    /// </summary>
    public static CostDecision Check(LabCostEstimate estimate, decimal monthToDateNzd, decimal labSpentThisMonthNzd)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentOutOfRangeException.ThrowIfNegative(monthToDateNzd);
        ArgumentOutOfRangeException.ThrowIfNegative(labSpentThisMonthNzd);

        if (estimate.Missing is null)
        {
            return new CostDecision(
                CostOutcome.RefusedInvalidEstimate,
                "Lab refused: the cost estimate has no list of missing prices, so it cannot be trusted.");
        }

        if (estimate.TotalNzd < 0)
        {
            return new CostDecision(
                CostOutcome.RefusedInvalidEstimate,
                $"Lab refused: the cost estimate is negative ({Nzd(estimate.TotalNzd)}), so it cannot be trusted.");
        }

        if (estimate.Missing.Count > 0)
        {
            return new CostDecision(
                CostOutcome.RefusedMissingPrice,
                "Lab refused: no price found for " + string.Join(", ", estimate.Missing)
                + ". A lab is never started on a guess.");
        }

        var labTotal = labSpentThisMonthNzd + estimate.TotalNzd;
        if (labTotal > GuardSettings.LabAllowanceNzd)
        {
            return new CostDecision(
                CostOutcome.RefusedOverAllowance,
                $"Lab refused: estimated {Nzd(estimate.TotalNzd)} plus {Nzd(labSpentThisMonthNzd)} already spent on labs this month "
                + $"is {Nzd(labTotal)}, over the {Nzd(GuardSettings.LabAllowanceNzd)} monthly lab allowance.");
        }

        var monthSoFar = Math.Max(monthToDateNzd, labSpentThisMonthNzd);
        var monthTotal = monthSoFar + estimate.TotalNzd;
        if (monthTotal > GuardSettings.MonthlyBudgetNzd)
        {
            return new CostDecision(
                CostOutcome.RefusedOverAllowance,
                $"Lab refused: estimated {Nzd(estimate.TotalNzd)} plus {Nzd(monthSoFar)} spent so far this month "
                + $"is {Nzd(monthTotal)}, over the {Nzd(GuardSettings.MonthlyBudgetNzd)} monthly budget.");
        }

        return new CostDecision(
            CostOutcome.Allowed,
            $"Lab allowed: estimated {Nzd(estimate.TotalNzd)}; labs would total {Nzd(labTotal)} of {Nzd(GuardSettings.LabAllowanceNzd)} "
            + $"and the month {Nzd(monthTotal)} of {Nzd(GuardSettings.MonthlyBudgetNzd)}.");
    }

    internal static string Nzd(decimal value) => "NZ$" + value.ToString("0.00", CultureInfo.InvariantCulture);
}
