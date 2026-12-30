using ShopService.Application.Services;
using Xunit;

namespace ShopService.UnitTests.Application;

public sealed class TrendAnalyticsTests
{
    [Fact]
    public void BuildPeriods_Rolling12_ReturnsLastTwelveMonthsEndingAtTodayMonth()
    {
        var (mode, periods) = TrendAnalytics.BuildPeriods(new DateOnly(2026, 12, 14), year: null, allYears: false);

        Assert.Equal("rolling12", mode);
        Assert.Equal(12, periods.Count);
        Assert.Equal((2026, 1, "Sty 26"), (periods[0].Year, periods[0].Month, periods[0].Label));
        Assert.Equal((2026, 12, "Gru 26"), (periods[11].Year, periods[11].Month, periods[11].Label));
    }

    [Fact]
    public void BuildPeriods_YearMode_ReturnsCalendarYearMonths()
    {
        var (mode, periods) = TrendAnalytics.BuildPeriods(new DateOnly(2026, 12, 14), year: 2025, allYears: false);

        Assert.Equal("year", mode);
        Assert.Equal(12, periods.Count);
        Assert.All(periods, p => Assert.Equal(2025, p.Year));
        Assert.Equal("Sty", periods[0].Label);
        Assert.Equal("Gru", periods[11].Label);
    }

    [Fact]
    public void BuildPeriods_AllYearsMode_UsesZeroYearAndCalendarLabels()
    {
        var (mode, periods) = TrendAnalytics.BuildPeriods(new DateOnly(2026, 12, 14), year: 2025, allYears: true);

        Assert.Equal("allYears", mode);
        Assert.Equal(12, periods.Count);
        Assert.All(periods, p => Assert.Equal(0, p.Year));
        Assert.Equal(1, periods[0].Month);
        Assert.Equal(12, periods[11].Month);
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(5, 0, 0)]
    [InlineData(10, 10, 100)]
    [InlineData(5, 10, 50)]
    [InlineData(2, 3, 67)]
    public void ComputeTrendIndex_ScalesProperly(int value, int max, int expected)
    {
        Assert.Equal(expected, TrendAnalytics.ComputeTrendIndex(value, max));
    }

    [Theory]
    [InlineData(0, 0, "Brak sprzedaży")]
    [InlineData(120, 12, "Stabilny popyt")]
    [InlineData(30, 5, "Umiarkowana sezonowość")]
    [InlineData(24, 10, "Silna sezonowość")]
    public void ClassifySeasonality_CategorizesDemandProfile(int totalUnits, int peakUnits, string expected)
    {
        Assert.Equal(expected, TrendAnalytics.ClassifySeasonality(totalUnits, peakUnits));
    }

    [Fact]
    public void ComputeOrderTiming_DetectsRampUpMonthBeforePeak()
    {
        // Szczyt w maju (10), ale już kwiecień ma 7 (>= 60% z 10), więc sezon zaczyna się 01.04
        int[] units = [1, 1, 2, 7, 10, 3, 1, 1, 1, 1, 1, 1];
        var (month, text, orderSoon) = TrendAnalytics.ComputeOrderTiming(
            peakMonth: 5,
            monthlyUnitsByCalendarMonth1To12: units,
            leadTimeDays: 21,
            today: new DateOnly(2026, 3, 1));

        // 21 dni przed 01.04.2026 to 11.03.2026
        Assert.Equal(3, month);
        Assert.Contains("11.03", text);
        Assert.Contains("kwietnia", text);
        Assert.True(orderSoon);
    }

    [Fact]
    public void ComputeOrderTiming_WrapsAcrossDecemberAndJanuaryForOrderSoon()
    {
        // Szczyt w styczniu (15), grudzień niski (2) -> sezon startuje 01.01; 21 dni przed to 11.12
        int[] units = [15, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2];
        var (month, text, orderSoon) = TrendAnalytics.ComputeOrderTiming(
            peakMonth: 1,
            monthlyUnitsByCalendarMonth1To12: units,
            leadTimeDays: 21,
            today: new DateOnly(2026, 12, 14));

        Assert.Equal(12, month);
        Assert.Contains("11.12", text);
        Assert.True(orderSoon);
    }

    [Fact]
    public void ComputeOrderTiming_ReturnsOrderSoonFalseWhenSeasonIsFarAway()
    {
        int[] units = [0, 0, 0, 0, 0, 0, 12, 5, 0, 0, 0, 0];
        var (month, _, orderSoon) = TrendAnalytics.ComputeOrderTiming(
            peakMonth: 7,
            monthlyUnitsByCalendarMonth1To12: units,
            leadTimeDays: 21,
            today: new DateOnly(2026, 12, 14));

        Assert.Equal(6, month);
        Assert.False(orderSoon);
    }
}
