using Microsoft.EntityFrameworkCore;
using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;

namespace ShopService.Infrastructure.Persistence;


internal sealed class CategoryRepository(ShopDbContext db) : ICategoryRepository
{
    public async Task<IReadOnlyList<CategoryResponse>> GetAllAsync(CancellationToken ct = default) =>
        await Project(db.Categories.AsNoTracking().OrderBy(c => c.Name)).ToListAsync(ct);

    public Task<CategoryResponse?> GetAsync(CategoryId id, CancellationToken ct = default) =>
        Project(db.Categories.AsNoTracking().Where(c => c.Id == id)).SingleOrDefaultAsync(ct);

    public Task<Category?> FindAsync(CategoryId id, CancellationToken ct = default) =>
        db.Categories.SingleOrDefaultAsync(c => c.Id == id, ct);

    public Task<bool> ExistsAsync(CategoryId id, CancellationToken ct = default) =>
        db.Categories.AnyAsync(c => c.Id == id, ct);

    public Task<bool> SlugExistsAsync(string slug, CategoryId? exceptId, CancellationToken ct = default) =>
        db.Categories.AnyAsync(c => c.Slug == slug && c.Id != exceptId, ct);

    public Task<bool> HasProductsAsync(CategoryId id, CancellationToken ct = default) =>
        db.Products.AnyAsync(p => p.CategoryId == id, ct);

    public void Add(Category category) => db.Categories.Add(category);

    public void Remove(Category category) => db.Categories.Remove(category);

    private IQueryable<CategoryResponse> Project(IQueryable<Category> query) =>
        query.Select(c => new CategoryResponse(c.Id, c.Name, c.Slug, c.Description,
            db.Products.Count(p => p.CategoryId == c.Id && p.IsActive)));
}

internal sealed class ProductRepository(ShopDbContext db, TimeProvider timeProvider) : IProductRepository
{
    public async Task<PagedResponse<ProductListItem>> SearchAsync(
        ProductSearchRequest request, bool includeInactive, CancellationToken ct = default)
    {
        var query = db.Products.AsNoTracking();
        if (!includeInactive)
        {
            query = query.Where(p => p.IsActive);
        }
        else if (request.IsActive is { } active)
        {
            query = query.Where(p => p.IsActive == active);
        }
        if (request.CategoryId is { } categoryId)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }
        query = request.Stock switch
        {
            StockFilter.InStock => query.Where(p => p.Stock > 0),
            StockFilter.Low => query.Where(p => p.Stock > 0 && p.Stock <= 15),
            StockFilter.OutOfStock => query.Where(p => p.Stock == 0),
            _ => query
        };
        if (request.HasPromotion is { } hasPromo)
        {
            query = hasPromo
                ? query.Where(p => p.PromotionType != PromotionType.None)
                : query.Where(p => p.PromotionType == PromotionType.None);
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var pattern = $"%{EscapeLike(request.Search.Trim())}%";
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern, @"\")
                                     || (p.Description != null && EF.Functions.ILike(p.Description, pattern, @"\")));
        }

        query = request.Sort switch
        {
            ProductSort.Name => query.OrderBy(p => p.Name).ThenBy(p => p.Id),
            ProductSort.PriceAsc => query.OrderBy(p => p.Price).ThenBy(p => p.Id),
            ProductSort.PriceDesc => query.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
            ProductSort.StockAsc => query.OrderBy(p => p.Stock).ThenBy(p => p.Name),
            ProductSort.StockDesc => query.OrderByDescending(p => p.Stock).ThenBy(p => p.Name),
            _ => query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
        };

        var total = await query.CountAsync(ct);
        var rows = await query
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Price,
                p.PromotionType,
                p.PromotionDiscountPercent,
                p.PromotionCode,
                p.PromotionStartsAt,
                p.PromotionEndsAt,
                p.ImageUrl,
                p.CategoryId,
                CategoryName = p.Category.Name,
                p.Stock,
                p.IsActive
            })
            .ToListAsync(ct);

        var now = timeProvider.GetUtcNow();
        var items = rows.Select(p => new ProductListItem(
            p.Id,
            p.Name,
            p.Price.Amount,
            ComputeEffectivePrice(p.Price, p.PromotionType, p.PromotionDiscountPercent, p.PromotionStartsAt, p.PromotionEndsAt, now),
            p.PromotionType,
            p.PromotionDiscountPercent,
            p.PromotionCode,
            p.PromotionStartsAt,
            p.PromotionEndsAt,
            p.ImageUrl,
            p.CategoryId,
            p.CategoryName,
            p.Stock,
            p.IsActive)).ToList();

        return new PagedResponse<ProductListItem>(items, request.Page, request.PageSize, total);
    }

    public async Task<ProductResponse?> GetAsync(ProductId id, bool includeInactive, CancellationToken ct = default)
    {
        var row = await db.Products.AsNoTracking()
            .Where(p => p.Id == id && (includeInactive || p.IsActive))
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                p.PromotionType,
                p.PromotionDiscountPercent,
                p.PromotionCode,
                p.PromotionStartsAt,
                p.PromotionEndsAt,
                p.Stock,
                p.ImageUrl,
                p.IsActive,
                p.CategoryId,
                CategoryName = p.Category.Name,
                p.CreatedAt,
                p.UpdatedAt
            })
            .SingleOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return new ProductResponse(
            row.Id,
            row.Name,
            row.Description,
            row.Price.Amount,
            ComputeEffectivePrice(row.Price, row.PromotionType, row.PromotionDiscountPercent, row.PromotionStartsAt, row.PromotionEndsAt, now),
            row.PromotionType,
            row.PromotionDiscountPercent,
            row.PromotionCode,
            row.PromotionStartsAt,
            row.PromotionEndsAt,
            row.Stock,
            row.ImageUrl,
            row.IsActive,
            row.CategoryId,
            row.CategoryName,
            row.CreatedAt,
            row.UpdatedAt);
    }

    private static decimal ComputeEffectivePrice(
        Money price,
        PromotionType type,
        int? discountPercent,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        DateTimeOffset now)
    {
        if (type == PromotionType.TimeLimited
            && discountPercent is >= Product.MinDiscountPercent and <= Product.MaxDiscountPercent
            && startsAt.HasValue
            && endsAt.HasValue
            && now >= startsAt.Value
            && now <= endsAt.Value)
        {
            return price.ApplyDiscountPercent(discountPercent.Value).Amount;
        }

        return price.Amount;
    }

    public Task<Product?> FindAsync(ProductId id, CancellationToken ct = default) =>
        db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<Product>> FindManyAsync(IReadOnlyCollection<ProductId> ids, CancellationToken ct = default) =>
        await db.Products.Where(p => ids.Contains(p.Id)).ToListAsync(ct);

    public Task<bool> IsUsedInOrdersAsync(ProductId id, CancellationToken ct = default) =>
        db.OrderItems.AnyAsync(i => i.ProductId == id, ct);

    public void Add(Product product) => db.Products.Add(product);

    public void Remove(Product product) => db.Products.Remove(product);

    internal static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}

internal sealed class OrderRepository(ShopDbContext db) : IOrderRepository
{
    public Task<Order?> FindAsync(OrderId id, CancellationToken ct = default) =>
        db.Orders.Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == id, ct);

    public Task<Order?> FindByIdempotencyKeyAsync(UserId userId, string idempotencyKey, CancellationToken ct = default) =>
        db.Orders.AsNoTracking().Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.UserId == userId && o.IdempotencyKey == idempotencyKey, ct);

    public async Task<PagedResponse<OrderSummary>> SearchAsync(
        UserId? userId, OrderStatus? status, PageRequest page, string? search = null, OrderSort sort = OrderSort.Newest, CancellationToken ct = default)
    {
        var query = db.Orders.AsNoTracking();
        if (userId is { } user)
        {
            query = query.Where(o => o.UserId == user);
        }
        if (status is { } s)
        {
            query = query.Where(o => o.Status == s);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            var pattern = $"%{ProductRepository.EscapeLike(trimmed)}%";
            var clean = trimmed.TrimStart('#');

            if (Guid.TryParse(clean, out var fullGuid))
            {
                var exactId = OrderId.From(fullGuid);
                query = query.Where(o =>
                    o.Id == exactId
                    || EF.Functions.ILike(o.CustomerEmail, pattern, @"\")
                    || EF.Functions.ILike(o.ShippingAddress.Recipient, pattern, @"\")
                    || (o.AppliedPromoCode != null && EF.Functions.ILike(o.AppliedPromoCode, pattern, @"\")));
            }
            else if (clean.Length is >= 4 and <= 8 && clean.All(Uri.IsHexDigit))
            {
                var allIds = await db.Orders.AsNoTracking().Select(o => o.Id).ToListAsync(ct);
                var matchingIds = allIds
                    .Where(id => id.Value.ToString("N").EndsWith(clean, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                query = query.Where(o =>
                    matchingIds.Contains(o.Id)
                    || EF.Functions.ILike(o.CustomerEmail, pattern, @"\")
                    || EF.Functions.ILike(o.ShippingAddress.Recipient, pattern, @"\")
                    || (o.AppliedPromoCode != null && EF.Functions.ILike(o.AppliedPromoCode, pattern, @"\")));
            }
            else
            {
                query = query.Where(o =>
                    EF.Functions.ILike(o.CustomerEmail, pattern, @"\")
                    || EF.Functions.ILike(o.ShippingAddress.Recipient, pattern, @"\")
                    || (o.AppliedPromoCode != null && EF.Functions.ILike(o.AppliedPromoCode, pattern, @"\")));
            }
        }

        query = sort switch
        {
            OrderSort.Oldest => query.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id),
            OrderSort.TotalDesc => query.OrderByDescending(o => o.Total).ThenByDescending(o => o.CreatedAt),
            OrderSort.TotalAsc => query.OrderBy(o => o.Total).ThenByDescending(o => o.CreatedAt),
            _ => query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
        };

        var total = await query.CountAsync(ct);
        var items = await query
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(o => new OrderSummary(o.Id, o.UserId, o.CustomerEmail, o.ShippingAddress.Recipient, o.Status, o.Total.Amount,
                o.Items.Sum(i => i.Quantity), o.CreatedAt, o.UpdatedAt))
            .ToListAsync(ct);

        return new PagedResponse<OrderSummary>(items, page.Page, page.PageSize, total);
    }

    public void Add(Order order) => db.Orders.Add(order);
}

internal sealed class DiscountCodeRepository(ShopDbContext db) : IDiscountCodeRepository
{
    public async Task<IReadOnlyList<DiscountCodeResponse>> GetAllAsync(CancellationToken ct = default)
    {
        var entities = await db.DiscountCodes.AsNoTracking()
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);

        return entities.Select(DiscountCodeResponse.From).ToList();
    }

    public async Task<DiscountCodeResponse?> GetAsync(DiscountCodeId id, CancellationToken ct = default)
    {
        var entity = await db.DiscountCodes.AsNoTracking()
            .SingleOrDefaultAsync(d => d.Id == id, ct);

        return entity is null ? null : DiscountCodeResponse.From(entity);
    }

    public Task<DiscountCode?> FindAsync(DiscountCodeId id, CancellationToken ct = default) =>
        db.DiscountCodes.SingleOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<DiscountCode>> FindByCodesAsync(IReadOnlyCollection<string> normalizedCodes, CancellationToken ct = default)
    {
        if (normalizedCodes.Count == 0)
        {
            return [];
        }

        return await db.DiscountCodes
            .Where(d => normalizedCodes.Contains(d.Code))
            .ToListAsync(ct);
    }

    public Task<bool> CodeExistsAsync(string code, DiscountCodeId? exceptId, CancellationToken ct = default) =>
        db.DiscountCodes.AnyAsync(d => d.Code == code && d.Id != exceptId, ct);

    public void Add(DiscountCode discountCode) => db.DiscountCodes.Add(discountCode);

    public void Remove(DiscountCode discountCode) => db.DiscountCodes.Remove(discountCode);
}

internal sealed class DashboardQueries(ShopDbContext db, TimeProvider timeProvider) : IDashboardQueries
{
    private const int LowStockThreshold = 15;

    public async Task<AdminDashboardResponse> GetAdminDashboardAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();

        var categories = await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(ct);

        var products = await db.Products.AsNoTracking()
            .Select(p => new { p.Id, p.Name, p.CategoryId, CategoryName = p.Category.Name, p.Stock, p.IsActive })
            .ToListAsync(ct);

        var orders = await db.Orders.AsNoTracking()
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.UserId,
                o.CustomerEmail,
                o.ShippingAddress.Recipient,
                o.Status,
                o.Total,
                o.CreatedAt,
                o.UpdatedAt,
                Items = o.Items.Select(i => new { i.ProductId, i.Quantity, i.UnitPrice }).ToList()
            })
            .ToListAsync(ct);

        var discountCodes = await db.DiscountCodes.AsNoTracking()
            .Select(d => new { d.IsActive, d.MaxUses, d.UsedCount, d.StartsAt, d.EndsAt })
            .ToListAsync(ct);

        var activeDiscountCodesCount = discountCodes.Count(d =>
            d.IsActive
            && (d.MaxUses is null || d.UsedCount < d.MaxUses.Value)
            && (!d.StartsAt.HasValue || now >= d.StartsAt.Value)
            && (!d.EndsAt.HasValue || now <= d.EndsAt.Value));

        var lowStockProducts = products
            .Where(p => p.IsActive && p.Stock <= LowStockThreshold)
            .OrderBy(p => p.Stock)
            .ThenBy(p => p.Name)
            .Select(p => new LowStockProductDto(p.Id, p.Name, p.CategoryName, p.Stock))
            .ToList();

        var nonCancelledOrders = orders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
        var totalRevenue = nonCancelledOrders.Sum(o => o.Total.Amount);

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var startDay = today.AddDays(-13);
        var dailyGroups = orders
            .GroupBy(o => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(o.CreatedAt, timeZone).DateTime))
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Revenue = g.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => o.Total.Amount),
                    Count = g.Count()
                });

        var dailySales = Enumerable.Range(0, 14)
            .Select(offset =>
            {
                var date = startDay.AddDays(offset);
                return dailyGroups.TryGetValue(date, out var stat)
                    ? new DailySalesPoint(date, stat.Revenue, stat.Count)
                    : new DailySalesPoint(date, 0m, 0);
            })
            .ToList();

        var productCategoryMap = products.ToDictionary(p => p.Id, p => p.CategoryId);
        var revenueByCategory = new Dictionary<CategoryId, decimal>();
        foreach (var order in nonCancelledOrders)
        {
            foreach (var item in order.Items)
            {
                if (productCategoryMap.TryGetValue(item.ProductId, out var catId))
                {
                    revenueByCategory[catId] = revenueByCategory.GetValueOrDefault(catId) + item.UnitPrice.Amount * item.Quantity;
                }
            }
        }

        var categoryStats = categories.Select(c =>
        {
            var catProducts = products.Where(p => p.CategoryId == c.Id).ToList();
            return new CategoryStatDto(
                c.Id,
                c.Name,
                catProducts.Count,
                catProducts.Count(p => p.IsActive && p.Stock <= LowStockThreshold),
                revenueByCategory.GetValueOrDefault(c.Id));
        }).ToList();

        var latestOrders = orders
            .Take(6)
            .Select(o => new OrderSummary(
                o.Id,
                o.UserId,
                o.CustomerEmail,
                o.Recipient,
                o.Status,
                o.Total.Amount,
                o.Items.Sum(i => i.Quantity),
                o.CreatedAt,
                o.UpdatedAt))
            .ToList();

        return new AdminDashboardResponse(
            totalRevenue,
            orders.Count,
            orders.Count(o => o.Status == OrderStatus.New),
            orders.Count(o => o.Status == OrderStatus.Paid),
            orders.Count(o => o.Status == OrderStatus.Shipped),
            orders.Count(o => o.Status == OrderStatus.Delivered),
            orders.Count(o => o.Status == OrderStatus.Cancelled),
            products.Count,
            products.Count(p => p.IsActive),
            categories.Count,
            activeDiscountCodesCount,
            lowStockProducts,
            dailySales,
            categoryStats,
            latestOrders);
    }
}
