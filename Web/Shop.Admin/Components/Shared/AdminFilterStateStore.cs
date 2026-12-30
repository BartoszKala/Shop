using System.Text.Json;
using Microsoft.JSInterop;

namespace Shop.Admin.Components.Shared;

/// <summary>Zapisuje i odczytuje filtry/sortowanie/stronę list admina w localStorage przeglądarki.</summary>
public sealed class AdminFilterStateStore(IJSRuntime js)
{
    private const string Prefix = "shop.admin.filters.";

    public async Task<T?> LoadAsync<T>(string key)
    {
        try
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", Prefix + key);
            return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JsonException)
        {
            return default;
        }
    }

    public async Task SaveAsync<T>(string key, T value)
    {
        try
        {
            var json = JsonSerializer.Serialize(value);
            await js.InvokeVoidAsync("localStorage.setItem", Prefix + key, json);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }

    public async Task ClearAsync(string key)
    {
        try
        {
            await js.InvokeVoidAsync("localStorage.removeItem", Prefix + key);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException)
        {
        }
    }
}
