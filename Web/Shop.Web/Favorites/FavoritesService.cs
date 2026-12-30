using System.Text.Json;
using Microsoft.JSInterop;

namespace Shop.Web.Favorites;

/// <summary>Zarządza listą ulubionych produktów w localStorage przeglądarki (przez window.shopFavorites).</summary>
public sealed class FavoritesService(IJSRuntime js)
{
    public const int MaxFavorites = 100;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<List<Guid>> GetAsync()
    {
        try
        {
            var json = await js.InvokeAsync<string>("shopFavorites.getJson");
            var raw = JsonSerializer.Deserialize<List<string>>(json, JsonOptions);
            if (raw is null)
            {
                return [];
            }

            var result = new List<Guid>();
            foreach (var item in raw)
            {
                if (Guid.TryParse(item, out var id) && id != Guid.Empty && !result.Contains(id))
                {
                    result.Add(id);
                }
            }

            return result.Take(MaxFavorites).ToList();
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JsonException)
        {
            return [];
        }
    }

    public async Task RemoveAsync(Guid productId)
    {
        try
        {
            await js.InvokeVoidAsync("shopFavorites.remove", productId.ToString());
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
            await js.InvokeVoidAsync("shopFavorites.removeMany", (object)ids);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task ClearAsync()
    {
        try
        {
            await js.InvokeVoidAsync("shopFavorites.clear");
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }
}
