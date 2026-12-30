using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;
using ShopService.Domain.Events;

namespace ShopService.UnitTests.Domain;

public sealed class SlugTests
{
    [Theory]
    [InlineData("Dom i ogród", "dom-i-ogrod")]
    [InlineData("  Łóżka & Żyrandole!  ", "lozka-zyrandole")]
    [InlineData("USB-C 65 W", "usb-c-65-w")]
    public void From_builds_ascii_slug(string text, string expected)
    {
        Assert.Equal(expected, Slug.From(text));
    }

    [Theory]
    [InlineData("ksiazki", true)]
    [InlineData("dom-i-ogrod", true)]
    [InlineData("Ksiazki", false)]
    [InlineData("dom--ogrod", false)]
    [InlineData("-sport", false)]
    [InlineData("", false)]
    public void IsValid_accepts_only_normalized_slugs(string slug, bool expected)
    {
        Assert.Equal(expected, Slug.IsValid(slug));
    }
}

public sealed class CategoryTests
{
    [Fact]
    public void Create_generates_slug_from_name_when_missing()
    {
        var result = Category.Create(" Dom i ogród ", null, "  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Dom i ogród", result.Value.Name);
        Assert.Equal("dom-i-ogrod", result.Value.Slug);
        Assert.Null(result.Value.Description);
    }

    [Fact]
    public void Create_rejects_invalid_slug()
    {
        var result = Category.Create("Sport", "Sport Zimowy", null);

        Assert.False(result.IsSuccess);
        Assert.True(result.Error!.Details!.ContainsKey(nameof(Category.Slug)));
    }
}

public sealed class MoneyTests
{
    [Theory]
    [InlineData(-0.01)]
    [InlineData(10.005)]
    public void Create_rejects_negative_or_sub_grosz_amounts(decimal amount)
    {
        var result = Money.Create(amount, "Price");

        Assert.False(result.IsSuccess);
        Assert.True(result.Error!.Details!.ContainsKey("Price"));
    }

    [Fact]
    public void Arithmetic_and_sum_keep_exact_amounts()
    {
        var total = new[] { Money.From(59.90m) * 2, Money.From(19.99m) * 3 }.Sum();

        Assert.Equal(Money.From(179.77m), total);
        Assert.True(total > Money.Zero);
        Assert.Equal("179.77 PLN", total.ToString());
    }

    [Fact]
    public void From_throws_for_invalid_trusted_value()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Money.From(-1m));
    }
}

public sealed class ProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_000.01)]
    public void Create_rejects_price_out_of_range(decimal price)
    {
        var result = Product.Create(CategoryId.New(), "Bidon", null, Money.From(price), 1, null, true, Now);

        Assert.False(result.IsSuccess);
        Assert.True(result.Error!.Details!.ContainsKey(nameof(Product.Price)));
    }

    [Fact]
    public void RemoveFromStock_fails_when_not_enough_items()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(19.99m), 2, null, true, Now).Value;

        var result = product.RemoveFromStock(3, Now);

        Assert.Equal("product.insufficient_stock", result.Error!.Code);
        Assert.Equal(2, product.Stock);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Product.MaxStock + 1)]
    public void Create_rejects_initial_stock_out_of_range(int stock)
    {
        var result = Product.Create(CategoryId.New(), "Bidon", null, Money.From(10m), stock, null, true, Now);

        Assert.True(result.Error!.Details!.ContainsKey(nameof(Product.Stock)));
    }

    [Fact]
    public void Editing_catalog_data_keeps_stock_sold_in_the_meantime()
    {
        // Admin otwiera formularz przy stanie 10, w tym czasie klient kupuje 3 sztuki, admin zapisuje zmiany
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(19.99m), 10, null, true, Now).Value;
        product.RemoveFromStock(3, Now);

        product.UpdateDetails("Bidon 750 ml", "Stal nierdzewna", null, Now.AddMinutes(1));
        product.ChangePrice(Money.From(24.99m), Now.AddMinutes(1));
        product.Deactivate(Now.AddMinutes(1));

        Assert.Equal(7, product.Stock);
        Assert.Equal("Bidon 750 ml", product.Name);
        Assert.Equal(Money.From(24.99m), product.Price);
        Assert.False(product.IsActive);
        Assert.Equal(Now.AddMinutes(1), product.UpdatedAt);
    }

    [Theory]
    [InlineData(5, 15)]
    [InlineData(-4, 6)]
    [InlineData(-10, 0)]
    public void AdjustStock_changes_stock_by_delta(int delta, int expected)
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(19.99m), 10, null, true, Now).Value;

        var result = product.AdjustStock(delta, Now.AddHours(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, product.Stock);
        Assert.Equal(Now.AddHours(1), product.UpdatedAt);
    }

    [Fact]
    public void AdjustStock_below_zero_is_a_conflict_and_changes_nothing()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(19.99m), 2, null, true, Now).Value;

        var result = product.AdjustStock(-3, Now.AddHours(1));

        Assert.Equal("product.stock_below_zero", result.Error!.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Equal(2, product.Stock);
        Assert.Equal(Now, product.UpdatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Product.MaxStock)]
    public void AdjustStock_rejects_zero_and_exceeding_max(int delta)
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(19.99m), 1, null, true, Now).Value;

        var result = product.AdjustStock(delta, Now);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Equal(1, product.Stock);
    }

    [Fact]
    public void SetPromotion_time_limited_applies_discount_only_within_window()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(100m), 5, null, true, Now).Value;

        var set = product.SetPromotion(PromotionType.TimeLimited, 20, null, Now.AddHours(1), Now.AddHours(5), Now);

        Assert.True(set.IsSuccess);
        Assert.Equal(Money.From(100m), product.GetEffectivePrice(Now));
        Assert.Equal(Money.From(80m), product.GetEffectivePrice(Now.AddHours(2)));
        Assert.Equal(Money.From(100m), product.GetEffectivePrice(Now.AddHours(6)));
    }

    [Fact]
    public void SetPromotion_promo_code_normalizes_and_matches_case_insensitively()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(100m), 5, null, true, Now).Value;

        var set = product.SetPromotion(PromotionType.PromoCode, 25, " lato20 ", null, null, Now);

        Assert.True(set.IsSuccess);
        Assert.Equal("LATO20", product.PromotionCode);
        Assert.Equal(Money.From(100m), product.GetEffectivePrice(Now));
        Assert.Equal(Money.From(75m), product.GetEffectivePrice(Now, "LATO20"));
        Assert.Equal(Money.From(75m), product.GetEffectivePrice(Now, "lato20"));

        var cleared = product.SetPromotion(PromotionType.None, null, null, null, null, Now.AddMinutes(1));
        Assert.True(cleared.IsSuccess);
        Assert.Equal(PromotionType.None, product.PromotionType);
        Assert.Null(product.PromotionCode);
        Assert.Null(product.PromotionDiscountPercent);
    }

    [Fact]
    public void SetPromotion_rejects_invalid_promo_code_or_missing_dates()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(100m), 5, null, true, Now).Value;

        var badTime = product.SetPromotion(PromotionType.TimeLimited, 20, null, Now, null, Now);
        Assert.True(badTime.Error!.Details!.ContainsKey(nameof(Product.PromotionEndsAt)));

        var badCode = product.SetPromotion(PromotionType.PromoCode, 20, "AB", null, null, Now);
        Assert.True(badCode.Error!.Details!.ContainsKey(nameof(Product.PromotionCode)));
    }

    [Fact]
    public void UpdateDetails_normalizes_deduplicates_and_syncs_primary_image()
    {
        var product = Product.Create(
            CategoryId.New(), "Bidon", null, Money.From(100m), 5, "/images/a.jpg", true, Now,
            [" /images/first.jpg ", "/images/second.jpg", "/images/first.jpg", ""]).Value;

        Assert.Equal("/images/first.jpg", product.ImageUrl);
        Assert.Equal(["/images/first.jpg", "/images/second.jpg"], product.ImageUrls);

        var cleared = product.UpdateDetails("Bidon", null, null, Now.AddMinutes(1), []);
        Assert.True(cleared.IsSuccess);
        Assert.Null(product.ImageUrl);
        Assert.Empty(product.ImageUrls);
    }

    [Fact]
    public void UpdateDetails_rejects_more_than_max_images()
    {
        var product = Product.Create(CategoryId.New(), "Bidon", null, Money.From(100m), 5, null, true, Now).Value;
        var tooMany = Enumerable.Range(1, Product.MaxImages + 1).Select(i => $"/images/p{i}.jpg").ToList();

        var result = product.UpdateDetails("Bidon", null, null, Now.AddMinutes(1), tooMany);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.True(result.Error.Details!.ContainsKey(nameof(Product.ImageUrls)));
    }
}

public sealed class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ShippingAddress Address = new("Jan Kowalski", "Długa 1", "00-001", "Warszawa", "+48 600 000 000");
    private static readonly UserId Customer = UserId.From(Guid.NewGuid());

    private static Product NewProduct(decimal price, int stock, bool isActive = true) =>
        Product.Create(CategoryId.New(), "Produkt", null, Money.From(price), stock, null, isActive, Now).Value;

    private static Result<Order> Place(IReadOnlyList<OrderLine> lines, string? idempotencyKey = null) =>
        Order.Place(Customer, "jan@shop.local", Address, lines, idempotencyKey, Now);

    private static Order NewOrder()
    {
        var order = Place([new OrderLine(NewProduct(10m, 5), 1)]).Value;
        order.ClearDomainEvents();
        return order;
    }

    [Fact]
    public void Place_copies_prices_computes_total_and_takes_stock()
    {
        var mat = NewProduct(59.90m, 10);
        var bottle = NewProduct(19.99m, 3);

        var result = Place([new OrderLine(mat, 2), new OrderLine(bottle, 3)]);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.New, result.Value.Status);
        Assert.Equal(Money.From(2 * 59.90m + 3 * 19.99m), result.Value.Total);
        Assert.Equal(2, result.Value.Items.Count);
        Assert.Equal(8, mat.Stock);
        Assert.Equal(0, bottle.Stock);
    }

    [Fact]
    public void Place_raises_order_placed_event()
    {
        var order = Place([new OrderLine(NewProduct(10m, 5), 3)]).Value;

        var placed = Assert.IsType<OrderPlaced>(Assert.Single(order.DomainEvents));
        Assert.Equal(order.Id, placed.OrderId);
        Assert.Equal(Customer, placed.UserId);
        Assert.Equal(Money.From(30m), placed.Total);
        Assert.Equal(3, placed.ItemCount);
    }

    [Fact]
    public void Place_does_not_touch_stock_when_any_line_fails()
    {
        var available = NewProduct(10m, 5);
        var scarce = NewProduct(10m, 1);

        var result = Place([new OrderLine(available, 2), new OrderLine(scarce, 2)]);

        Assert.Equal("order.insufficient_stock", result.Error!.Code);
        Assert.Equal(5, available.Stock);
        Assert.Equal(1, scarce.Stock);
    }

    [Fact]
    public void Place_rejects_inactive_product()
    {
        var result = Place([new OrderLine(NewProduct(10m, 5, isActive: false), 1)]);

        Assert.Equal("order.product_unavailable", result.Error!.Code);
    }

    [Fact]
    public void Place_rejects_empty_order()
    {
        var result = Place([]);

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
    }

    [Theory]
    [InlineData("")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
    public void Place_rejects_invalid_idempotency_key(string key)
    {
        var result = Place([new OrderLine(NewProduct(10m, 5), 1)], key);

        Assert.True(result.Error!.Details!.ContainsKey("Idempotency-Key"));
    }

    [Fact]
    public void HasSameLines_compares_products_and_quantities()
    {
        var product = NewProduct(10m, 5);
        var order = Place([new OrderLine(product, 2)], "key-1").Value;

        Assert.True(order.HasSameLines(new Dictionary<ProductId, int> { [product.Id] = 2 }));
        Assert.False(order.HasSameLines(new Dictionary<ProductId, int> { [product.Id] = 3 }));
        Assert.False(order.HasSameLines(new Dictionary<ProductId, int> { [product.Id] = 2, [ProductId.New()] = 1 }));
    }

    [Fact]
    public void Full_lifecycle_ends_in_delivered_with_no_further_transitions()
    {
        var order = NewOrder();

        Assert.True(order.MarkAsPaid(Now).IsSuccess);
        Assert.True(order.Ship(Now).IsSuccess);
        Assert.True(order.MarkAsDelivered(Now.AddDays(2)).IsSuccess);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(Now.AddDays(2), order.UpdatedAt);
        Assert.DoesNotContain(Enum.GetValues<OrderStatus>(), order.CanChangeStatusTo);
    }

    [Fact]
    public void Status_change_raises_event_with_previous_and_new_status()
    {
        var order = NewOrder();

        order.MarkAsPaid(Now);

        var changed = Assert.IsType<OrderStatusChanged>(Assert.Single(order.DomainEvents));
        Assert.Equal(OrderStatus.New, changed.PreviousStatus);
        Assert.Equal(OrderStatus.Paid, changed.NewStatus);
    }

    [Fact]
    public void Cancel_raises_event_with_lines_to_return_to_stock()
    {
        var order = NewOrder();

        Assert.True(order.Cancel(Now).IsSuccess);

        var cancelled = Assert.Single(order.DomainEvents.OfType<OrderCancelled>());
        var line = Assert.Single(cancelled.Lines);
        Assert.Equal(order.Items[0].ProductId, line.ProductId);
        Assert.Equal(1, line.Quantity);
        Assert.Single(order.DomainEvents.OfType<OrderStatusChanged>());
    }

    [Fact]
    public void Order_cannot_be_shipped_before_payment()
    {
        var order = NewOrder();

        var result = order.Ship(Now);

        Assert.Equal("order.invalid_status_transition", result.Error!.Code);
        Assert.Equal(OrderStatus.New, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void Shipped_order_cannot_be_cancelled()
    {
        var order = NewOrder();
        order.MarkAsPaid(Now);
        order.Ship(Now);
        order.ClearDomainEvents();

        var result = order.Cancel(Now);

        Assert.Equal("order.invalid_status_transition", result.Error!.Code);
        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void Place_applies_time_limited_and_promo_code_and_admin_discount()
    {
        var timed = NewProduct(100m, 5);
        timed.SetPromotion(PromotionType.TimeLimited, 20, null, Now.AddHours(-1), Now.AddHours(1), Now);

        var coded = NewProduct(50m, 5);
        coded.SetPromotion(PromotionType.PromoCode, 10, "KOD10", null, null, Now);

        var result = Order.Place(
            Customer,
            "jan@shop.local",
            Address,
            [new OrderLine(timed, 1), new OrderLine(coded, 2)],
            idempotencyKey: null,
            Now,
            promoCode: "kod10",
            adminDiscount: Money.From(15m),
            adminDiscountReason: "Stały klient");

        Assert.True(result.IsSuccess);
        var order = result.Value;
        Assert.Equal("KOD10", order.AppliedPromoCode);
        Assert.Equal(Money.From(170m), order.Subtotal); // 80 + 2 * 45
        Assert.Equal(Money.From(15m), order.AdminDiscount);
        Assert.Equal("Stały klient", order.AdminDiscountReason);
        Assert.Equal(Money.From(155m), order.Total);
    }

    [Fact]
    public void Place_rejects_invalid_promo_code_and_excessive_admin_discount_without_touching_stock()
    {
        var product = NewProduct(50m, 5);

        var badCode = Order.Place(Customer, "jan@shop.local", Address, [new OrderLine(product, 1)], null, Now, promoCode: "NIEMA");
        Assert.True(badCode.Error!.Details!.ContainsKey("PromoCode"));
        Assert.Equal(5, product.Stock);

        var tooBigDiscount = Order.Place(Customer, "jan@shop.local", Address, [new OrderLine(product, 1)], null, Now, adminDiscount: Money.From(60m));
        Assert.True(tooBigDiscount.Error!.Details!.ContainsKey(nameof(Order.AdminDiscount)));
        Assert.Equal(5, product.Stock);
    }

    [Fact]
    public void ApplyAdminDiscount_updates_new_order_and_rejects_paid_order()
    {
        var order = NewOrder(); // 10 PLN

        var ok = order.ApplyAdminDiscount(Money.From(3m), "Rabat", Now.AddMinutes(5));
        Assert.True(ok.IsSuccess);
        Assert.Equal(Money.From(10m), order.Subtotal);
        Assert.Equal(Money.From(3m), order.AdminDiscount);
        Assert.Equal(Money.From(7m), order.Total);

        order.MarkAsPaid(Now.AddMinutes(10));
        var rejected = order.ApplyAdminDiscount(Money.From(1m), null, Now.AddMinutes(11));
        Assert.Equal("order.discount_not_allowed", rejected.Error!.Code);
    }

    [Fact]
    public void Place_applies_multiple_codes_including_one_time_customer_voucher()
    {
        var codedProduct = NewProduct(100m, 5);
        codedProduct.SetPromotion(PromotionType.PromoCode, 20, "KOD20", null, null, Now); // 80 PLN

        var voucher = DiscountCode.Create(
            "VIP-ONCE",
            DiscountValueType.FixedAmount,
            15m,
            maxUses: 1,
            assignedEmail: "jan@shop.local",
            startsAt: null,
            endsAt: Now.AddDays(30),
            isActive: true,
            note: "Kupon papierowy",
            Now).Value;

        var placed = Order.Place(
            Customer,
            "jan@shop.local",
            Address,
            [new OrderLine(codedProduct, 1)],
            idempotencyKey: null,
            Now,
            promoCode: null,
            adminDiscount: Money.From(5m),
            adminDiscountReason: "Dodatkowy rabat",
            promoCodes: ["kod20", "vip-once"],
            discountCodes: [voucher]);

        Assert.True(placed.IsSuccess);
        var order = placed.Value;
        Assert.Equal("KOD20, VIP-ONCE", order.AppliedPromoCode);
        Assert.Equal(Money.From(80m), order.Subtotal);
        Assert.Equal(Money.From(15m), order.PromoDiscount);
        Assert.Equal(Money.From(5m), order.AdminDiscount);
        Assert.Equal(Money.From(60m), order.Total);
        Assert.Equal(1, voucher.UsedCount);

        // Ponowna próba użycia jednorazowego kodu musi się nie powieść
        var secondTry = Order.Place(
            Customer,
            "jan@shop.local",
            Address,
            [new OrderLine(NewProduct(50m, 5), 1)],
            idempotencyKey: null,
            Now,
            promoCodes: ["VIP-ONCE"],
            discountCodes: [voucher]);

        Assert.False(secondTry.IsSuccess);
        Assert.True(secondTry.Error!.Details!.ContainsKey("PromoCode"));
    }

    [Fact]
    public void Quote_calculates_promotions_and_vouchers_without_mutating_stock_or_voucher()
    {
        var timed = NewProduct(100m, 5);
        timed.SetPromotion(PromotionType.TimeLimited, 20, null, Now.AddHours(-1), Now.AddHours(1), Now);

        var coded = NewProduct(50m, 4);
        coded.SetPromotion(PromotionType.PromoCode, 10, "KOD10", null, null, Now);

        var voucher = DiscountCode.Create(
            "VIP-15",
            DiscountValueType.FixedAmount,
            15m,
            maxUses: 1,
            assignedEmail: "jan@shop.local",
            startsAt: null,
            endsAt: Now.AddDays(10),
            isActive: true,
            note: null,
            Now).Value;

        var quote = Order.Quote(
            "jan@shop.local",
            [new OrderLine(timed, 1), new OrderLine(coded, 2)],
            Now,
            promoCodes: ["kod10", "vip-15"],
            discountCodes: [voucher]);

        Assert.True(quote.IsSuccess);
        Assert.Equal(["KOD10", "VIP-15"], quote.Value.AppliedPromoCodes);
        Assert.Equal(Money.From(170m), quote.Value.Subtotal); // 80 + 2 * 45
        Assert.Equal(Money.From(15m), quote.Value.PromoDiscount);
        Assert.Equal(Money.From(155m), quote.Value.Total);
        Assert.Equal(5, timed.Stock);
        Assert.Equal(4, coded.Stock);
        Assert.Equal(0, voucher.UsedCount);
    }

    [Fact]
    public void Quote_rejects_inactive_and_insufficient_stock()
    {
        var inactive = NewProduct(10m, 5, isActive: false);
        var inactiveResult = Order.Quote("jan@shop.local", [new OrderLine(inactive, 1)], Now);
        Assert.Equal("order.product_unavailable", inactiveResult.Error!.Code);

        var low = NewProduct(10m, 1);
        var lowResult = Order.Quote("jan@shop.local", [new OrderLine(low, 2)], Now);
        Assert.Equal("order.insufficient_stock", lowResult.Error!.Code);
        Assert.Equal(1, low.Stock);
    }
}

public sealed class DiscountCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_and_redeem_respects_email_and_expiry_and_limit()
    {
        var voucher = DiscountCode.Create(
            " vip-test ",
            DiscountValueType.Percentage,
            10m,
            maxUses: 1,
            assignedEmail: "vip@shop.local",
            startsAt: Now.AddHours(-1),
            endsAt: Now.AddHours(2),
            isActive: true,
            note: null,
            Now).Value;

        Assert.Equal("VIP-TEST", voucher.Code);
        Assert.False(voucher.CanRedeem("other@shop.local", Now).IsSuccess);
        Assert.False(voucher.CanRedeem("vip@shop.local", Now.AddHours(3)).IsSuccess);
        Assert.Equal(Money.From(12.50m), voucher.CalculateDiscount(Money.From(125m)));

        Assert.True(voucher.Redeem("VIP@shop.local", Now).IsSuccess);
        Assert.Equal(1, voucher.UsedCount);
        Assert.False(voucher.CanRedeem("vip@shop.local", Now).IsSuccess);
    }
}

public sealed class StronglyTypedIdTests
{
    [Fact]
    public void Ids_compare_by_value()
    {
        var guid = Guid.CreateVersion7();

        Assert.Equal(ProductId.From(guid), ProductId.From(guid));
        Assert.Equal(guid.ToString(), ProductId.From(guid).ToString());
    }

    [Fact]
    public void TypeConverter_round_trips_string()
    {
        var id = OrderId.New();
        var converter = System.ComponentModel.TypeDescriptor.GetConverter(typeof(OrderId));

        Assert.Equal(id, converter.ConvertFromInvariantString(id.ToString()));
    }
}
