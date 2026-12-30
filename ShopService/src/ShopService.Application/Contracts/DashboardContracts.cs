using ShopService.Domain;

namespace ShopService.Application.Contracts;

public sealed record LowStockProductDto(ProductId Id, string Name, string CategoryName, int Stock);

public sealed record DailySalesPoint(DateOnly Date, decimal Revenue, int OrderCount);

public sealed record CategoryStatDto(CategoryId Id, string Name, int ProductCount, int LowStockCount, decimal Revenue);

public sealed record AdminDashboardResponse(
    decimal TotalRevenue,
    int TotalOrders,
    int NewOrdersCount,
    int PaidOrdersCount,
    int ShippedOrdersCount,
    int DeliveredOrdersCount,
    int CancelledOrdersCount,
    int TotalProducts,
    int ActiveProducts,
    int TotalCategories,
    int ActiveDiscountCodesCount,
    IReadOnlyList<LowStockProductDto> LowStockProducts,
    IReadOnlyList<DailySalesPoint> DailySales,
    IReadOnlyList<CategoryStatDto> CategoryStats,
    IReadOnlyList<OrderSummary> LatestOrders);

public sealed record TrendPeriodDto(int Year, int Month, string Label);

public sealed record TrendPointDto(int Year, int Month, int UnitsSold, decimal Revenue, int OrderCount, int TrendIndex);

public sealed record ProductTrendSeriesDto(
    ProductId ProductId,
    string ProductName,
    CategoryId CategoryId,
    string CategoryName,
    int CurrentStock,
    int TotalUnits,
    decimal TotalRevenue,
    int PeakMonth,
    string PeakMonthLabel,
    int PeakUnits,
    int? SuggestedOrderMonth,
    string SuggestedOrderTiming,
    bool OrderSoon,
    int SuggestedRestockQty,
    string SeasonalityLabel,
    IReadOnlyList<TrendPointDto> Points);

public sealed record ProductSeasonalityRowDto(
    ProductId ProductId,
    string ProductName,
    CategoryId CategoryId,
    string CategoryName,
    int CurrentStock,
    int TotalUnits,
    decimal TotalRevenue,
    int PeakMonth,
    string PeakMonthLabel,
    int PeakUnits,
    int? SuggestedOrderMonth,
    string SuggestedOrderTiming,
    bool OrderSoon,
    int SuggestedRestockQty,
    string SeasonalityLabel,
    IReadOnlyList<int> MonthlyIndices,
    IReadOnlyList<int> MonthlyUnits);

public sealed record ProductOptionDto(
    ProductId Id,
    string Name,
    CategoryId CategoryId,
    string CategoryName,
    int CurrentStock);

public sealed record ProductTrendsRequest(
    int? Year,
    bool AllYears,
    CategoryId? CategoryId,
    IReadOnlyList<ProductId> ProductIds,
    int LeadTimeDays = 21);

public sealed record ProductTrendsResponse(
    string Mode,
    int? Year,
    int LeadTimeDays,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<TrendPeriodDto> Periods,
    IReadOnlyList<ProductOptionDto> AllProducts,
    IReadOnlyList<ProductTrendSeriesDto> SelectedSeries,
    IReadOnlyList<ProductSeasonalityRowDto> SeasonalityMatrix);

