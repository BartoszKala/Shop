using System.ComponentModel.DataAnnotations;

namespace ShopService.Application.Options;

public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;

    public string OrderDetailsPath { get; set; } = "/moje-zamowienia";
}
