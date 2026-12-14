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
