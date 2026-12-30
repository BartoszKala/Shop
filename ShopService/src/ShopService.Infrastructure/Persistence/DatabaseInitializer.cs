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
            await SeedSeasonalHistoryAsync(db, ct);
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

    private static async Task SeedSeasonalHistoryAsync(ShopDbContext db, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (await db.Orders.AnyAsync(o => o.CreatedAt < now.AddDays(-20), ct))
        {
            return;
        }

        var products = await db.Products
            .Where(p => p.IsActive)
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

        if (products.Count == 0)
        {
            return;
        }

        Product? ByNumber(int number)
        {
            var expected = ProductId.From(Guid.Parse($"019a5a10-0000-7000-9000-{number:D12}"));
            return products.FirstOrDefault(p => p.Id == expected);
        }

        // Mapowanie miesięcznej sezonowości (miesiąc 1..12 -> liczba sztuk w zamówieniach historycznych)
        var profiles = new Dictionary<int, int[]>
        {
            // Słuchawki bezprzewodowe — skok jesienią / święta
            [1] = [2, 1, 2, 2, 1, 2, 1, 2, 4, 3, 7, 10],
            // Smartfon 128 GB — wrzesień i Black Friday / grudzień
            [2] = [1, 1, 1, 1, 2, 1, 1, 2, 4, 2, 6, 8],
            // Ładowarka USB-C 65 W — dość stabilna przez cały rok z lekkim pikiem jesiennym
            [3] = [3, 2, 3, 3, 2, 3, 3, 3, 4, 4, 5, 6],
            // Wiedźmin — jesień / zima
            [4] = [2, 2, 1, 1, 1, 2, 2, 1, 3, 4, 6, 9],
            // Czysty kod — początek roku (nowe postanowienia) i październik (studia)
            [5] = [5, 3, 2, 1, 1, 1, 1, 2, 4, 7, 4, 3],
            // Pan Tadeusz — wrzesień (szkoła)
            [6] = [1, 1, 1, 1, 0, 0, 0, 2, 9, 4, 1, 2],
            // Ekspres przelewowy — jesień / zima / prezenty
            [7] = [3, 2, 1, 1, 1, 1, 1, 1, 2, 4, 6, 8],
            // Zestaw narzędzi ogrodowych — silny sezon wiosenny (Mar-Cze)
            [8] = [0, 1, 6, 11, 14, 9, 4, 3, 2, 1, 0, 0],
            // Mata do jogi — styczeń i wiosna/lato
            [10] = [9, 5, 4, 5, 6, 5, 3, 3, 4, 2, 2, 3],
            // Hantle — styczeń (noworoczny szczyt)
            [11] = [10, 6, 3, 2, 2, 2, 1, 2, 3, 2, 2, 4],
            // Bidon 750 ml — sezon letni (Maj-Sie)
            [12] = [2, 2, 4, 7, 11, 15, 16, 12, 5, 2, 1, 1]
        };

        var currentMonthStart = new DateOnly(now.Year, now.Month, 1);
        var customers = new (string Email, ShippingAddress Address)[]
        {
            ("user@shop.local", new ShippingAddress("Jan Kowalski", "ul. Marszałkowska 10/4", "00-590", "Warszawa", "+48 500 100 200")),
            ("anna.nowak@example.com", new ShippingAddress("Anna Nowak", "ul. Floriańska 25/2", "31-019", "Kraków", "+48 600 200 300")),
            ("piotr.zielinski@example.com", new ShippingAddress("Piotr Zieliński", "ul. Półwiejska 14", "61-888", "Poznań", "+48 601 300 400"))
        };

        for (var monthsBack = 11; monthsBack >= 1; monthsBack--)
        {
            var monthDate = currentMonthStart.AddMonths(-monthsBack);
            var monthIndex = monthDate.Month - 1;

            var lines = new List<OrderLine>();
            foreach (var (productNumber, weights) in profiles)
            {
                var qty = Math.Min(Order.MaxQuantityPerLine, weights[monthIndex]);
                if (qty <= 0)
                {
                    continue;
                }

                var product = ByNumber(productNumber);
                if (product is null)
                {
                    continue;
                }

                lines.Add(new OrderLine(product, qty));
            }

            if (lines.Count == 0)
            {
                continue;
            }

            // Rozbijamy miesiąc na 2 zamówienia (ok. 7 i 20 dnia miesiąca), żeby ruch w trendach był naturalny
            var firstHalf = lines.Where((_, idx) => idx % 2 == 0).ToList();
            var secondHalf = lines.Where((_, idx) => idx % 2 == 1).ToList();

            var batches = new List<(int Day, List<OrderLine> Batch, int CustomerIdx)>();
            if (firstHalf.Count > 0)
            {
                batches.Add((8, firstHalf, monthsBack % customers.Length));
            }
            if (secondHalf.Count > 0)
            {
                batches.Add((19, secondHalf, (monthsBack + 1) % customers.Length));
            }

            foreach (var (day, batch, custIdx) in batches)
            {
                var orderTime = new DateTimeOffset(monthDate.Year, monthDate.Month, day, 11, 30, 0, TimeSpan.Zero);
                foreach (var (product, qty) in batch)
                {
                    product.AdjustStock(qty, orderTime);
                }

                var customer = customers[custIdx];
                var placed = Order.Place(
                    UserId.From(Guid.CreateVersion7()),
                    customer.Email,
                    customer.Address,
                    batch,
                    idempotencyKey: null,
                    orderTime);

                if (placed.IsSuccess)
                {
                    placed.Value.MarkAsPaid(orderTime.AddHours(2));
                    placed.Value.Ship(orderTime.AddDays(1));
                    placed.Value.MarkAsDelivered(orderTime.AddDays(3));
                    placed.Value.ClearDomainEvents();
                    db.Orders.Add(placed.Value);
                }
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
