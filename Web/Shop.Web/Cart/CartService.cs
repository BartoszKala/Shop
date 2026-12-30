using System.Text.Json;
using Microsoft.JSInterop;

namespace Shop.Web.Cart;

public sealed record CartStorageItem(Guid ProductId, int Quantity);

public sealed record CartSnapshot(List<CartStorageItem> Items, List<string> PromoCodes);

/// <summary>
/// Zarządza koszykiem w localStorage przeglądarki (przez window.shopCart).
/// Przechowuje wyłącznie identyfikatory produktów, ilości i kody rabatowe – ceny i dostępność zawsze pochodzą z API.
/// </summary>
public sealed class CartService(IJSRuntime js)
{
    public const int MaxLines = 50;
    public const int MaxQuantityPerLine = 99;
    public const int MaxPromoCodes = 5;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CartSnapshot> GetAsync()
    {
        try
        {
            var json = await js.InvokeAsync<string>("shopCart.getJson");
            var parsed = JsonSerializer.Deserialize<CartSnapshot>(json, JsonOptions);
            if (parsed is null)
            {
                return new CartSnapshot([], []);
            }

            var items = parsed.Items?
                .Where(i => i.ProductId != Guid.Empty && i.Quantity is >= 1 and <= MaxQuantityPerLine)
                .DistinctBy(i => i.ProductId)
                .Take(MaxLines)
                .ToList() ?? [];

            var codes = parsed.PromoCodes?
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim().ToUpperInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxPromoCodes)
                .ToList() ?? [];

            return new CartSnapshot(items, codes);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JsonException)
        {
            return new CartSnapshot([], []);
        }
    }

    public async Task AddAsync(Guid productId, int quantity, string? productName = null, int? maxStock = null)
    {
        try
        {
            await js.InvokeAsync<object>("shopCart.add", productId.ToString(), quantity, productName, maxStock);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task SetQuantityAsync(Guid productId, int quantity)
    {
        try
        {
            await js.InvokeVoidAsync("shopCart.setQuantity", productId.ToString(), Math.Clamp(quantity, 0, MaxQuantityPerLine));
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task RemoveAsync(Guid productId)
    {
        try
        {
            await js.InvokeVoidAsync("shopCart.remove", productId.ToString());
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task RemoveManyAsync(IEnumerable<Guid> productIds)
    {
        try
        {
            var ids = productIds.Select(id => id.ToString()).ToArray();
            await js.InvokeVoidAsync("shopCart.removeMany", (object)ids);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task SetPromoCodesAsync(IEnumerable<string> codes)
    {
        try
        {
            var normalized = codes
                .Select(c => c.Trim().ToUpperInvariant())
                .Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxPromoCodes)
                .ToArray();
            await js.InvokeVoidAsync("shopCart.setPromoCodes", (object)normalized);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task ClearAsync()
    {
        try
        {
            await js.InvokeVoidAsync("shopCart.clear");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }
}
