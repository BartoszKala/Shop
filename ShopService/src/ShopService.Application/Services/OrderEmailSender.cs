using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.Extensions.Options;
using ShopService.Application.Abstractions;
using ShopService.Application.Options;
using ShopService.Domain;
using ShopService.Domain.Entities;
using ShopService.Domain.Events;

namespace ShopService.Application.Services;

public sealed class OrderEmailSender(IEmailService emailService, IOptions<FrontendOptions> frontendOptions)
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private readonly FrontendOptions _frontend = frontendOptions.Value;

    public void SendOrderPlaced(OrderPlaced order)
    {
        var number = OrderNumber(order.OrderId);
        var orderUrl = OrderUrl(order.OrderId);

        var rows = new StringBuilder();
        foreach (var item in order.Items)
        {
            rows.Append(
                $"""
                 <tr>
                   <td style="padding:8px 0;border-bottom:1px solid #e4e4e7">{Html(item.ProductName)}</td>
                   <td style="padding:8px 8px;border-bottom:1px solid #e4e4e7;text-align:right;white-space:nowrap">{item.Quantity}</td>
                   <td style="padding:8px 8px;border-bottom:1px solid #e4e4e7;text-align:right;white-space:nowrap">{Html(Price(item.UnitPrice))}</td>
                   <td style="padding:8px 0;border-bottom:1px solid #e4e4e7;text-align:right;white-space:nowrap">{Html(Price(item.LineTotal))}</td>
                 </tr>
                 """);
        }

        var summaryRows = new StringBuilder();
        summaryRows.Append(SummaryRow("Suma częściowa", Price(order.Subtotal)));
        if (order.PromoDiscount > Money.Zero)
        {
            summaryRows.Append(SummaryRow("Rabat promocyjny", "−" + Price(order.PromoDiscount), "#15803d"));
        }
        if (order.AdminDiscount > Money.Zero)
        {
            summaryRows.Append(SummaryRow("Rabat indywidualny", "−" + Price(order.AdminDiscount), "#15803d"));
        }
        if (!string.IsNullOrWhiteSpace(order.AppliedPromoCode))
        {
            summaryRows.Append(SummaryRow("Kody rabatowe", order.AppliedPromoCode));
        }

        var address = order.ShippingAddress;
        var body =
            $"""
             <h1 style="margin:0 0 12px;font-size:20px">Dziękujemy za zamówienie #{Html(number)}</h1>
             <p style="margin:0 0 16px">Twoje zamówienie zostało przyjęte i oczekuje na potwierdzenie płatności oraz rozpoczęcie realizacji.</p>

             <table style="width:100%;border-collapse:collapse;font-size:14px;margin:16px 0">
               <thead>
                 <tr>
                   <th style="padding:8px 0;border-bottom:2px solid #e4e4e7;text-align:left">Produkt</th>
                   <th style="padding:8px 8px;border-bottom:2px solid #e4e4e7;text-align:right">Ilość</th>
                   <th style="padding:8px 8px;border-bottom:2px solid #e4e4e7;text-align:right">Cena</th>
                   <th style="padding:8px 0;border-bottom:2px solid #e4e4e7;text-align:right">Wartość</th>
                 </tr>
               </thead>
               <tbody>
                 {rows}
               </tbody>
             </table>

             <table style="width:100%;border-collapse:collapse;font-size:14px;margin:12px 0 20px">
               {summaryRows}
               <tr>
                 <td style="padding:10px 0 0;border-top:2px solid #e4e4e7;font-weight:700">Razem do zapłaty</td>
                 <td style="padding:10px 0 0;border-top:2px solid #e4e4e7;text-align:right;font-weight:700;font-size:16px">{Html(Price(order.Total))}</td>
               </tr>
             </table>

             <div style="background:#f4f4f5;border-radius:6px;padding:12px 16px;font-size:14px;margin:16px 0">
               <div style="font-weight:600;margin-bottom:4px">Adres dostawy</div>
               <div>{Html(address.Recipient)}</div>
               <div>{Html(address.Street)}</div>
               <div>{Html(address.PostalCode)} {Html(address.City)}</div>
               <div style="color:#52525b">Tel.: {Html(address.Phone)}</div>
             </div>

             <p style="margin:20px 0 0"><a href="{Html(orderUrl)}">Zobacz szczegóły zamówienia</a></p>
             """;

        emailService.Enqueue(order.CustomerEmail, $"Potwierdzenie zamówienia #{number}", body, "order.placed");
    }

    public void SendOrderStatusChanged(OrderStatusChanged change)
    {
        var number = OrderNumber(change.OrderId);
        var orderUrl = OrderUrl(change.OrderId);

        var (subject, heading, message) = change.NewStatus switch
        {
            OrderStatus.Paid => (
                $"Zamówienie #{number} jest w trakcie realizacji",
                $"Zamówienie #{number} jest w trakcie realizacji",
                $"Potwierdziliśmy płatność za Twoje zamówienie na kwotę <strong>{Html(Price(change.Total))}</strong>. Rozpoczynamy kompletowanie i realizację przesyłki."),
            OrderStatus.Shipped => (
                $"Zamówienie #{number} zostało wysłane",
                $"Zamówienie #{number} zostało wysłane",
                "Twoja przesyłka została nadana i jest w drodze pod wskazany adres dostawy."),
            OrderStatus.Delivered => (
                $"Zamówienie #{number} zostało dostarczone",
                $"Zamówienie #{number} zostało dostarczone",
                "Twoje zamówienie zostało dostarczone. Dziękujemy za zakupy w naszym sklepie!"),
            OrderStatus.Cancelled => (
                $"Zamówienie #{number} zostało anulowane",
                $"Zamówienie #{number} zostało anulowane",
                "Twoje zamówienie zostało anulowane."),
            _ => (
                $"Zmiana statusu zamówienia #{number}",
                $"Zmiana statusu zamówienia #{number}",
                $"Status Twojego zamówienia został zmieniony na <strong>{Html(change.NewStatus.ToString())}</strong>.")
        };

        var body =
            $"""
             <h1 style="margin:0 0 12px;font-size:20px">{Html(heading)}</h1>
             <p style="margin:0 0 16px">{message}</p>
             <p style="margin:20px 0 0"><a href="{Html(orderUrl)}">Sprawdź szczegóły zamówienia w sklepie</a></p>
             """;

        emailService.Enqueue(change.CustomerEmail, subject, body, "order.status_changed");
    }

    private string OrderUrl(OrderId id) =>
        $"{_frontend.BaseUrl.TrimEnd('/')}{_frontend.OrderDetailsPath.TrimEnd('/')}/{id}";

    private static string SummaryRow(string label, string value, string? color = null)
    {
        var valueStyle = color is null
            ? "padding:4px 0;text-align:right;white-space:nowrap"
            : $"padding:4px 0;text-align:right;white-space:nowrap;color:{color}";
        return
            $"""
             <tr>
               <td style="padding:4px 0;color:#52525b">{Html(label)}</td>
               <td style="{valueStyle}">{Html(value)}</td>
             </tr>
             """;
    }

    private static string OrderNumber(OrderId id) => id.Value.ToString("N")[^8..].ToUpperInvariant();

    private static string Price(Money money) => money.Amount.ToString("C", Polish);

    private static string Html(string value) => HtmlEncoder.Default.Encode(value);
}
