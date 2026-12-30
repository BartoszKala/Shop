using System.Text.Encodings.Web;
using Microsoft.Extensions.Options;
using ShopService.Application.Abstractions;
using ShopService.Application.Options;
using ShopService.Application.Services;
using ShopService.Domain;
using ShopService.Domain.Entities;
using ShopService.Domain.Events;

namespace ShopService.UnitTests.Application;

public sealed class OrderEmailSenderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SendOrderPlaced_enqueues_html_escaped_order_confirmation()
    {
        var emails = new FakeEmailService();
        var sender = new OrderEmailSender(emails, Options.Create(new FrontendOptions
        {
            BaseUrl = "https://localhost:7100",
            OrderDetailsPath = "/moje-zamowienia"
        }));

        var orderId = OrderId.New();
        var expectedNumber = orderId.Value.ToString("N")[^8..].ToUpperInvariant();
        var address = new ShippingAddress("Jan <script>alert(1)</script>", "ul. Długa 1", "00-001", "Warszawa", "+48 600 000 000");
        var evt = new OrderPlaced(
            orderId,
            UserId.From(Guid.NewGuid()),
            "klient@shop.local",
            address,
            [new OrderPlaced.Line("Kubek <b>Pro</b>", Money.From(50m), 2, Money.From(100m))],
            Subtotal: Money.From(100m),
            PromoDiscount: Money.From(10m),
            AdminDiscount: Money.From(5m),
            AppliedPromoCode: "WITAMY10",
            Total: Money.From(85m),
            ItemCount: 2,
            OccurredAt: Now);

        sender.SendOrderPlaced(evt);

        var sent = Assert.Single(emails.Messages);
        Assert.Equal("klient@shop.local", sent.To);
        Assert.Equal("order.placed", sent.Name);
        Assert.Contains($"#{expectedNumber}", sent.Subject);
        Assert.DoesNotContain("<script>", sent.HtmlBody);
        Assert.DoesNotContain("<b>Pro</b>", sent.HtmlBody);
        Assert.Contains("&lt;script&gt;", sent.HtmlBody);
        Assert.Contains("WITAMY10", sent.HtmlBody);
        Assert.Contains("Rabat promocyjny", sent.HtmlBody);
        Assert.Contains("Rabat indywidualny", sent.HtmlBody);
        Assert.Contains("85,00", sent.HtmlBody);
        Assert.Contains(HtmlEncoder.Default.Encode("ul. Długa 1"), sent.HtmlBody);
        Assert.Contains($"https://localhost:7100/moje-zamowienia/{orderId}", sent.HtmlBody);
    }

    [Theory]
    [InlineData(OrderStatus.Paid, "jest w trakcie realizacji", "Potwierdziliśmy płatność")]
    [InlineData(OrderStatus.Shipped, "zostało wysłane", "przesyłka została nadana")]
    [InlineData(OrderStatus.Delivered, "zostało dostarczone", "Dziękujemy za zakupy")]
    [InlineData(OrderStatus.Cancelled, "zostało anulowane", "zostało anulowane")]
    public void SendOrderStatusChanged_enqueues_expected_message_per_status(
        OrderStatus status, string expectedSubjectPart, string expectedBodyPart)
    {
        var emails = new FakeEmailService();
        var sender = new OrderEmailSender(emails, Options.Create(new FrontendOptions
        {
            BaseUrl = "https://localhost:7100/",
            OrderDetailsPath = "/moje-zamowienia"
        }));

        var orderId = OrderId.New();
        var expectedNumber = orderId.Value.ToString("N")[^8..].ToUpperInvariant();
        var evt = new OrderStatusChanged(
            orderId,
            UserId.From(Guid.NewGuid()),
            "klient@shop.local",
            OrderStatus.New,
            status,
            Money.From(120m),
            Now);

        sender.SendOrderStatusChanged(evt);

        var sent = Assert.Single(emails.Messages);
        Assert.Equal("klient@shop.local", sent.To);
        Assert.Equal("order.status_changed", sent.Name);
        Assert.Contains($"#{expectedNumber}", sent.Subject);
        Assert.Contains(expectedSubjectPart, sent.Subject);
        Assert.Contains(expectedBodyPart, sent.HtmlBody);
        Assert.Contains($"https://localhost:7100/moje-zamowienia/{orderId}", sent.HtmlBody);
    }

    private sealed class FakeEmailService : IEmailService
    {
        public List<(string To, string Subject, string HtmlBody, string Name)> Messages { get; } = [];

        public void Enqueue(string to, string subject, string htmlBody, string name = "email") =>
            Messages.Add((to, subject, htmlBody, name));
    }
}
