using BHMS_Backend.Domain.Invoices;

namespace BHMS_Backend.Domain.Billing;

/// <summary>One prepaid amount of a month: the rent (no service) or a prepaid fixed fee.</summary>
public sealed record PrepaidCharge(
    Guid? ServiceId,
    Guid? SeriesId,
    Guid? VersionId,
    CalculationMethod? Method,
    long Quantity,
    long UnitAmount,
    long Amount,
    InvoiceLineBreakdown Breakdown
);

public sealed record PrepaidFees(
    IReadOnlyList<PrepaidCharge> Charges,
    IReadOnlyList<Guid> MissingPrice
);

/// <summary>
/// Computes what a Contract owes ahead for one calendar month: the rent and the prepaid fixed
/// fees. Pure, and built on the same days and rounding as the arrears charges of a period.
/// </summary>
public static class PrepaidCalculator
{
    /// <summary>The rent of the month, or null when the Contract has no chargeable day in it.</summary>
    public static PrepaidCharge? Rent(DateOnly month, ChargeContract contract, long monthlyRent)
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (Window(month, contract) is not { } window)
        {
            return null;
        }
        var days = window.End.DayNumber - window.Start.DayNumber;
        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        return new(
            null,
            null,
            null,
            null,
            1,
            monthlyRent,
            ChargeCalculator.Prorate(monthlyRent, days, daysInMonth),
            new(days, daysInMonth, 0)
        );
    }

    /// <summary>
    /// The prepaid fixed fees of the month. A service whose series has no active version for
    /// the month is reported in <see cref="PrepaidFees.MissingPrice"/>. A per-person fee is
    /// billed ahead of the stay, so it counts <paramref name="occupants"/> (the active and
    /// planned Occupants when the invoice is made) for every chargeable day.
    /// </summary>
    public static PrepaidFees Fees(
        DateOnly month,
        ChargeContract contract,
        IReadOnlyList<ChargePolicy> policies,
        int occupants
    )
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(policies);
        var charges = new List<PrepaidCharge>();
        var missing = new List<Guid>();
        var window = Window(month, contract);
        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        foreach (var policy in policies.Where(policy => !policy.NotApplicable))
        {
            if (policy.Version is not { } version || policy.SeriesId is not { } seriesId)
            {
                missing.Add(policy.ServiceId);
                continue;
            }
            if (window is not { } span)
            {
                continue;
            }
            var days = span.End.DayNumber - span.Start.DayNumber;
            switch (version.Method)
            {
                case CalculationMethod.FixedPerRoom:
                    charges.Add(
                        Fee(
                            policy,
                            seriesId,
                            version,
                            1,
                            ChargeCalculator.Prorate(version.FixedAmount!.Value, days, daysInMonth),
                            new(days, daysInMonth, 0)
                        )
                    );
                    break;
                case CalculationMethod.FixedPerPerson:
                    var occupantDays = (long)occupants * days;
                    if (occupantDays > 0)
                    {
                        charges.Add(
                            Fee(
                                policy,
                                seriesId,
                                version,
                                occupantDays,
                                ChargeCalculator.Prorate(
                                    version.FixedAmount!.Value,
                                    occupantDays,
                                    daysInMonth
                                ),
                                new(days, daysInMonth, (int)occupantDays)
                            )
                        );
                    }
                    break;
            }
        }
        return new(charges, missing);
    }

    private static PrepaidCharge Fee(
        ChargePolicy policy,
        Guid seriesId,
        ServicePolicyVersion version,
        long quantity,
        long amount,
        InvoiceLineBreakdown breakdown
    ) =>
        new(
            policy.ServiceId,
            seriesId,
            version.Id,
            version.Method,
            quantity,
            version.FixedAmount!.Value,
            amount,
            breakdown
        );

    private static (DateOnly Start, DateOnly End)? Window(
        DateOnly month,
        ChargeContract contract
    ) => ChargeCalculator.ChargeableWindow(month, month.AddMonths(1), contract);
}
