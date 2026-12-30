using System.Globalization;
using Shop.Admin.Api;

namespace Shop.Admin.Components.Shared;

public static class Format
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly TimeZoneInfo ShopTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    public static string Price(decimal value) => value.ToString("C", Polish);

    public static string Date(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, ShopTimeZone).ToString("dd.MM.yyyy HH:mm", Polish);

    /// <summary>Krótki numer do wyświetlania – pełne Id zostaje w adresie strony.</summary>
    public static string OrderNumber(Guid id) => id.ToString("N")[^8..].ToUpperInvariant();

    public static string StatusName(OrderStatus status) => status switch
    {
        OrderStatus.New => "Nowe",
        OrderStatus.Paid => "Opłacone",
        OrderStatus.Shipped => "Wysłane",
        OrderStatus.Delivered => "Dostarczone",
        OrderStatus.Cancelled => "Anulowane",
        _ => status.ToString()
    };

    public static string StatusAction(OrderStatus status) => status switch
    {
        OrderStatus.Paid => "Oznacz jako opłacone",
        OrderStatus.Shipped => "Oznacz jako wysłane",
        OrderStatus.Delivered => "Oznacz jako dostarczone",
        OrderStatus.Cancelled => "Anuluj zamówienie",
        _ => StatusName(status)
    };

    public static string StatusBadge(OrderStatus status) => status switch
    {
        OrderStatus.New => "text-bg-primary",
        OrderStatus.Paid => "text-bg-info",
        OrderStatus.Shipped => "text-bg-warning",
        OrderStatus.Delivered => "text-bg-success",
        _ => "text-bg-secondary"
    };

    public static string StatusRowClass(OrderStatus status) => status switch
    {
        OrderStatus.New => "order-row-new",
        OrderStatus.Paid => "order-row-paid",
        OrderStatus.Shipped => "order-row-shipped",
        OrderStatus.Delivered => "order-row-delivered",
        OrderStatus.Cancelled => "order-row-cancelled",
        _ => string.Empty
    };
}
