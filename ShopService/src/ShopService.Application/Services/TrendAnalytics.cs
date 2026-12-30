using System.Globalization;
using ShopService.Application.Contracts;

namespace ShopService.Application.Services;

public static class TrendAnalytics
{
    private static readonly string[] ShortMonthNames =
    [
        "Sty", "Lut", "Mar", "Kwi", "Maj", "Cze",
        "Lip", "Sie", "Wrz", "Paź", "Lis", "Gru"
    ];

    private static readonly string[] GenitiveMonthNames =
    [
        "stycznia", "lutego", "marca", "kwietnia", "maja", "czerwca",
        "lipca", "sierpnia", "września", "października", "listopada", "grudnia"
    ];

    public static string ShortMonth(int month) =>
        month is >= 1 and <= 12 ? ShortMonthNames[month - 1] : string.Empty;

    public static string GenitiveMonth(int month) =>
        month is >= 1 and <= 12 ? GenitiveMonthNames[month - 1] : string.Empty;

    public static (string Mode, IReadOnlyList<TrendPeriodDto> Periods) BuildPeriods(DateOnly today, int? year, bool allYears)
    {
        if (allYears)
        {
            var allPeriods = Enumerable.Range(1, 12)
                .Select(m => new TrendPeriodDto(0, m, ShortMonth(m)))
                .ToList();
            return ("allYears", allPeriods);
        }

        if (year is { } targetYear)
        {
            var yearPeriods = Enumerable.Range(1, 12)
                .Select(m => new TrendPeriodDto(targetYear, m, ShortMonth(m)))
                .ToList();
            return ("year", yearPeriods);
        }

        var currentMonthStart = new DateOnly(today.Year, today.Month, 1);
        var rollingStart = currentMonthStart.AddMonths(-11);
        var rollingPeriods = Enumerable.Range(0, 12)
            .Select(offset =>
            {
                var d = rollingStart.AddMonths(offset);
                return new TrendPeriodDto(d.Year, d.Month, $"{ShortMonth(d.Month)} {d.Year % 100:D2}");
            })
            .ToList();
        return ("rolling12", rollingPeriods);
    }

    public static int ComputeTrendIndex(int value, int max) =>
        max > 0 && value > 0 ? (int)Math.Round(value * 100.0 / max, MidpointRounding.AwayFromZero) : 0;

    public static string ClassifySeasonality(int totalUnits, int peakUnits)
    {
        if (totalUnits <= 0 || peakUnits <= 0)
        {
            return "Brak sprzedaży";
        }

        var avg = totalUnits / 12.0;
        var ratio = peakUnits / avg;
        if (peakUnits >= 3 && ratio >= 2.2)
        {
            return "Silna sezonowość";
        }
        if (peakUnits >= 2 && ratio >= 1.5)
        {
            return "Umiarkowana sezonowość";
        }

        return "Stabilny popyt";
    }

    public static (int? SuggestedOrderMonth, string TimingText, bool OrderSoon) ComputeOrderTiming(
        int peakMonth,
        IReadOnlyList<int> monthlyUnitsByCalendarMonth1To12,
        int leadTimeDays,
        DateOnly today)
    {
        if (monthlyUnitsByCalendarMonth1To12.Count != 12 || peakMonth is < 1 or > 12)
        {
            return (null, "Brak danych", false);
        }

        var peakUnits = monthlyUnitsByCalendarMonth1To12[peakMonth - 1];
        if (peakUnits <= 0)
        {
            return (null, "Brak danych", false);
        }

        var clampedLead = Math.Clamp(leadTimeDays, 1, 90);
        var prevMonth = peakMonth == 1 ? 12 : peakMonth - 1;
        var prevUnits = monthlyUnitsByCalendarMonth1To12[prevMonth - 1];
        var seasonStartMonth = prevUnits >= peakUnits * 0.60 ? prevMonth : peakMonth;

        var referenceSeasonStart = new DateOnly(today.Year, seasonStartMonth, 1);
        if (referenceSeasonStart < today)
        {
            referenceSeasonStart = referenceSeasonStart.AddYears(1);
        }

        var orderDate = referenceSeasonStart.AddDays(-clampedLead);
        var timingText = string.Create(
            CultureInfo.InvariantCulture,
            $"~{orderDate:dd.MM} ({ShortMonth(orderDate.Month)} — {clampedLead} dni przed {GenitiveMonth(seasonStartMonth)})");

        var windowStart = today.AddDays(-14);
        var windowEnd = today.AddDays(45);
        var orderSoon = false;
        for (var y = today.Year - 1; y <= today.Year + 1; y++)
        {
            var candidateOrderDate = new DateOnly(y, seasonStartMonth, 1).AddDays(-clampedLead);
            if (candidateOrderDate >= windowStart && candidateOrderDate <= windowEnd)
            {
                orderSoon = true;
                break;
            }
        }

        return (orderDate.Month, timingText, orderSoon);
    }
}
