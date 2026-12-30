using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shop.Admin.Api;

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}

/// <summary>Błąd z odpowiedzi API (ProblemDetails). <see cref="Code"/> to kod z pola <c>code</c>, np. <c>category.slug_taken</c>.</summary>
public sealed record ApiError(int Status, string? Code, string Message, IReadOnlyDictionary<string, string[]> FieldErrors)
{
    public const string SessionExpiredCode = "web.session_expired";
    public const string UnavailableCode = "web.service_unavailable";

    public static readonly ApiError SessionExpired = new(
        StatusCodes.Status401Unauthorized, SessionExpiredCode, "Sesja wygasła. Zaloguj się ponownie.", new Dictionary<string, string[]>());

    public static readonly ApiError Unavailable = new(
        StatusCodes.Status503ServiceUnavailable, UnavailableCode, "Serwis jest chwilowo niedostępny. Spróbuj ponownie za chwilę.",
        new Dictionary<string, string[]>());

    public bool IsSessionExpired => Code == SessionExpiredCode;
}

public class ApiResult
{
    protected ApiResult(ApiError? error) => Error = error;

    public ApiError? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static ApiResult Success() => new(null);

    public static implicit operator ApiResult(ApiError error) => new(error);

    public static async Task<ApiResult<T>> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            return await ReadErrorAsync(response, ct);
        }

        var value = await response.Content.ReadFromJsonAsync<T>(ApiJson.Options, ct);
        return value is null ? ApiError.Unavailable : value;
    }

    public static async Task<ApiResult> ReadAsync(HttpResponseMessage response, CancellationToken ct) =>
        response.IsSuccessStatusCode ? Success() : await ReadErrorAsync(response, ct);

    private static async Task<ApiError> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        ProblemDetailsBody? problem = null;
        if (response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json")
        {
            try
            {
                problem = await response.Content.ReadFromJsonAsync<ProblemDetailsBody>(ApiJson.Options, ct);
            }
            catch (JsonException)
            {
            }
        }

        // 401 bez treści to odrzucony token (JwtBearer); 401 z kodem to np. błędne hasło przy logowaniu
        if (response.StatusCode == HttpStatusCode.Unauthorized && problem?.Code is null)
        {
            return ApiError.SessionExpired;
        }

        var message = problem?.Detail ?? status switch
        {
            StatusCodes.Status403Forbidden => "Brak uprawnień do tej operacji.",
            StatusCodes.Status404NotFound => "Nie znaleziono zasobu.",
            StatusCodes.Status400BadRequest => "Popraw zaznaczone pola.",
            StatusCodes.Status429TooManyRequests => "Zbyt wiele prób. Odczekaj chwilę i spróbuj ponownie.",
            >= 500 => ApiError.Unavailable.Message,
            _ => problem?.Title ?? "Operacja nie powiodła się."
        };

        return new ApiError(status, problem?.Code, message, problem?.Errors ?? new Dictionary<string, string[]>());
    }

    private sealed record ProblemDetailsBody(string? Title, string? Detail, string? Code, Dictionary<string, string[]>? Errors);
}

public sealed class ApiResult<T> : ApiResult
{
    private readonly T? _value;

    private ApiResult(T value) : base(null) => _value = value;

    private ApiResult(ApiError error) : base(error)
    {
    }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("A failed result has no value.");

    public static ApiResult<T> Success(T value) => new(value);

    public static implicit operator ApiResult<T>(T value) => new(value);

    public static implicit operator ApiResult<T>(ApiError error) => new(error);
}
