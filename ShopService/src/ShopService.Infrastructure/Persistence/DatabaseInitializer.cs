using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopService.Domain;
using ShopService.Domain.Entities;

namespace ShopService.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>Stosuje migracje – razem z nimi trafiają dane przykładowe (kategorie i produkty z <see cref="SeedData"/>).</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<ShopDbContext>();
        await db.Database.MigrateAsync(ct);

        var configuration = provider.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool>("Database:SeedSampleOrders"))
        {
            await SeedSampleOrdersAsync(db, ct);
            await SeedSampleDiscountCodesAsync(db, ct);
        }
    }

    private static async Task SeedSampleOrdersAsync(ShopDbContext db, CancellationToken ct)
    {
        if (await db.Orders.AnyAsync(ct))
        {
            return;
        }

        var products = await db.Products
            .Where(p => p.IsActive && p.Stock >= 2)
            .OrderBy(p => p.Id)
            .Take(4)
            .ToListAsync(ct);

        if (products.Count < 4)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;

        var order1 = Order.Place(
            UserId.From(Guid.CreateVersion7()),
            "user@shop.local",
            new ShippingAddress("Jan Kowalski", "ul. Marszałkowska 10/4", "00-590", "Warszawa", "+48 500 100 200"),
            [new OrderLine(products[0], 1), new OrderLine(products[1], 1)],
            idempotencyKey: null,
            now.AddHours(-2));

        var order2 = Order.Place(
            UserId.From(Guid.CreateVersion7()),
            "anna.nowak@example.com",
            new ShippingAddress("Anna Nowak", "ul. Floriańska 25/2", "31-019", "Kraków", "+48 600 200 300"),
            [new OrderLine(products[2], 2)],
            idempotencyKey: null,
            now.AddDays(-1));

        if (order2.IsSuccess)
        {
            order2.Value.MarkAsPaid(now.AddHours(-20));
        }

        var order3 = Order.Place(
            UserId.From(Guid.CreateVersion7()),
            "user@shop.local",
            new ShippingAddress("Jan Kowalski", "ul. Marszałkowska 10/4", "00-590", "Warszawa", "+48 500 100 200"),
            [new OrderLine(products[3], 1)],
            idempotencyKey: null,
            now.AddDays(-3));

        if (order3.IsSuccess)
        {
            order3.Value.MarkAsPaid(now.AddDays(-2));
            order3.Value.Ship(now.AddDays(-1));
        }

        foreach (var created in new[] { order1, order2, order3 })
        {
            if (created.IsSuccess)
            {
                created.Value.ClearDomainEvents();
                db.Orders.Add(created.Value);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedSampleDiscountCodesAsync(ShopDbContext db, CancellationToken ct)
    {
        if (await db.DiscountCodes.AnyAsync(ct))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var welcome = DiscountCode.Create(
            "WITAMY10",
            DiscountValueType.Percentage,
            10m,
            maxUses: null,
            assignedEmail: null,
            startsAt: null,
            endsAt: null,
            isActive: true,
            note: "Stały kod powitalny -10%",
            now);

        var vipOneTime = DiscountCode.Create(
            "VIP-JAN2026",
            DiscountValueType.FixedAmount,
            50m,
            maxUses: 1,
            assignedEmail: "user@shop.local",
            startsAt: null,
            endsAt: now.AddMonths(3),
            isActive: true,
            note: "Kupon papierowy dołączony do zamówienia",
            now);

        foreach (var created in new[] { welcome, vipOneTime })
        {
            if (created.IsSuccess)
            {
                db.DiscountCodes.Add(created.Value);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
