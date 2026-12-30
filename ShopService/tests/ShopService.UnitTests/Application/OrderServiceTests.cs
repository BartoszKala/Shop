using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Application.Services;
using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;

namespace ShopService.UnitTests.Application;

public sealed class OrderServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ShippingAddress Address = new("Jan Kowalski", "Długa 1", "00-001", "Warszawa", "+48 600 000 000");

    [Fact]
    public async Task CancelMineAsync_cancels_own_new_order_and_saves()
    {
        var userId = UserId.From(Guid.NewGuid());
        var product = Product.Create(CategoryId.New(), "Kubek", null, Money.From(25m), 5, null, true, Now).Value;
        var order = Order.Place(userId, "jan@shop.local", Address, [new OrderLine(product, 2)], null, Now).Value;
        var repo = new FakeOrderRepository(order);
        var uow = new FakeUnitOfWork();
        var service = CreateService(userId, "jan@shop.local", repo, uow: uow);

        var result = await service.CancelMineAsync(order.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Cancelled, result.Value.Status);
        Assert.Equal(1, uow.SaveCalls);
    }

    [Fact]
    public async Task CancelMineAsync_rejects_other_users_order_and_paid_order()
    {
        var owner = UserId.From(Guid.NewGuid());
        var other = UserId.From(Guid.NewGuid());
        var product = Product.Create(CategoryId.New(), "Kubek", null, Money.From(25m), 5, null, true, Now).Value;

        var ownPaid = Order.Place(owner, "jan@shop.local", Address, [new OrderLine(product, 1)], null, Now).Value;
        ownPaid.MarkAsPaid(Now);

        var uow = new FakeUnitOfWork();
        var serviceAsOther = CreateService(other, "other@shop.local", new FakeOrderRepository(ownPaid), uow: uow);
        var notMine = await serviceAsOther.CancelMineAsync(ownPaid.Id, CancellationToken.None);
        Assert.Equal(OrderErrors.NotFound.Code, notMine.Error!.Code);

        var serviceAsOwner = CreateService(owner, "jan@shop.local", new FakeOrderRepository(ownPaid), uow: uow);
        var paidErr = await serviceAsOwner.CancelMineAsync(ownPaid.Id, CancellationToken.None);
        Assert.Equal("order.cancel_not_allowed", paidErr.Error!.Code);
        Assert.Equal(0, uow.SaveCalls);
    }

    [Fact]
    public async Task PreviewAsync_returns_quote_without_saving()
    {
        var userId = UserId.From(Guid.NewGuid());
        var product = Product.Create(CategoryId.New(), "Kubek", null, Money.From(40m), 10, null, true, Now).Value;
        var voucher = DiscountCode.Create("SAVE10", DiscountValueType.Percentage, 10m, 5, null, null, null, true, null, Now).Value;
        var uow = new FakeUnitOfWork();
        var service = CreateService(
            userId,
            "jan@shop.local",
            new FakeOrderRepository(),
            new FakeProductRepository(product),
            new FakeDiscountCodeRepository(voucher),
            uow);

        var preview = await service.PreviewAsync(new OrderPreviewRequest
        {
            Items = [new OrderLineRequest { ProductId = product.Id, Quantity = 2 }],
            PromoCodes = ["save10"]
        }, CancellationToken.None);

        Assert.True(preview.IsSuccess);
        Assert.Equal(80m, preview.Value.Subtotal);
        Assert.Equal(8m, preview.Value.PromoDiscount);
        Assert.Equal(72m, preview.Value.Total);
        Assert.Equal(10, product.Stock);
        Assert.Equal(0, voucher.UsedCount);
        Assert.Equal(0, uow.SaveCalls);
    }

    private static OrderService CreateService(
        UserId userId,
        string email,
        IOrderRepository orders,
        IProductRepository? products = null,
        IDiscountCodeRepository? discounts = null,
        FakeUnitOfWork? uow = null) =>
        new(orders,
            products ?? new FakeProductRepository(),
            discounts ?? new FakeDiscountCodeRepository(),
            new FakeCurrentUser(userId, email),
            uow ?? new FakeUnitOfWork(),
            new FakeTimeProvider(Now));

    private sealed class FakeCurrentUser(UserId userId, string email) : ICurrentUser
    {
        public UserId UserId { get; } = userId;
        public string Email { get; } = email;
    }

    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCalls { get; private set; }

        public Task<Result> SaveChangesAsync(CancellationToken ct = default)
        {
            SaveCalls++;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FakeOrderRepository(params Order[] initial) : IOrderRepository
    {
        private readonly Dictionary<OrderId, Order> _orders = initial.ToDictionary(o => o.Id);

        public Task<Order?> FindAsync(OrderId id, CancellationToken ct = default) =>
            Task.FromResult(_orders.GetValueOrDefault(id));

        public Task<Order?> FindByIdempotencyKeyAsync(UserId userId, string idempotencyKey, CancellationToken ct = default) =>
            Task.FromResult<Order?>(null);

        public Task<PagedResponse<OrderSummary>> SearchAsync(
            UserId? userId, OrderStatus? status, PageRequest page, string? search = null, OrderSort sort = OrderSort.Newest, CancellationToken ct = default) =>
            Task.FromResult(new PagedResponse<OrderSummary>([], page.Page, page.PageSize, 0));

        public void Add(Order order) => _orders[order.Id] = order;
    }

    private sealed class FakeProductRepository(params Product[] initial) : IProductRepository
    {
        private readonly Dictionary<ProductId, Product> _products = initial.ToDictionary(p => p.Id);

        public Task<PagedResponse<ProductListItem>> SearchAsync(ProductSearchRequest request, bool includeInactive, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<ProductResponse?> GetAsync(ProductId id, bool includeInactive, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<Product?> FindAsync(ProductId id, CancellationToken ct = default) =>
            Task.FromResult(_products.GetValueOrDefault(id));

        public Task<IReadOnlyList<Product>> FindManyAsync(IReadOnlyCollection<ProductId> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Product>>(ids.Select(id => _products.GetValueOrDefault(id)).OfType<Product>().ToList());

        public Task<bool> IsUsedInOrdersAsync(ProductId id, CancellationToken ct = default) =>
            Task.FromResult(false);

        public void Add(Product product) => _products[product.Id] = product;
        public void Remove(Product product) => _products.Remove(product.Id);
    }

    private sealed class FakeDiscountCodeRepository(params DiscountCode[] initial) : IDiscountCodeRepository
    {
        private readonly List<DiscountCode> _codes = [.. initial];

        public Task<IReadOnlyList<DiscountCodeResponse>> GetAllAsync(CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<DiscountCodeResponse?> GetAsync(DiscountCodeId id, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<DiscountCode?> FindAsync(DiscountCodeId id, CancellationToken ct = default) =>
            Task.FromResult(_codes.FirstOrDefault(c => c.Id == id));

        public Task<IReadOnlyList<DiscountCode>> FindByCodesAsync(IReadOnlyCollection<string> normalizedCodes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DiscountCode>>(
                _codes.Where(c => normalizedCodes.Contains(c.Code, StringComparer.OrdinalIgnoreCase)).ToList());

        public Task<bool> CodeExistsAsync(string code, DiscountCodeId? exceptId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public void Add(DiscountCode discountCode) => _codes.Add(discountCode);
        public void Remove(DiscountCode discountCode) => _codes.Remove(discountCode);
    }
}
