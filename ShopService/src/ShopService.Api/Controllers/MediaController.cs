using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopService.Application.Common;

namespace ShopService.Api.Controllers;

public sealed record UploadedMediaResponse(string Url);

[ApiController]
[Produces("application/json")]
public sealed partial class MediaController(IWebHostEnvironment env) : ControllerBase
{
    private const long MaxFileSizeBytes = 5 * 1024 * 1024;

    [GeneratedRegex(@"^[a-f0-9]{32}\.(jpg|png|webp|gif)$")]
    private static partial Regex SafeFileNameRegex();

    private string ProductsDirectory => Path.Combine(env.ContentRootPath, "uploads", "products");

    [HttpPost("api/admin/media/products")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType<UploadedMediaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UploadedMediaResponse>> UploadProductImage(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length <= 0 || file.Length > MaxFileSizeBytes)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Nieprawidłowy plik",
                Detail = "Dozwolone są wyłącznie obrazy JPG, PNG, WebP lub GIF (maks. 5 MB)."
            });
        }

        await using var stream = file.OpenReadStream();
        var header = new byte[12];
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        var detected = DetectImageFormat(header.AsSpan(0, read));
        if (detected is null)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Nieobsługiwany format obrazu",
                Detail = "Dozwolone są wyłącznie obrazy JPG, PNG, WebP lub GIF (maks. 5 MB)."
            });
        }

        Directory.CreateDirectory(ProductsDirectory);
        var fileName = $"{Guid.CreateVersion7():N}{detected.Value.Extension}";
        var targetPath = Path.Combine(ProductsDirectory, fileName);

        stream.Position = 0;
        await using (var destination = System.IO.File.Create(targetPath))
        {
            await stream.CopyToAsync(destination, ct);
        }

        return Ok(new UploadedMediaResponse($"/media/products/{fileName}"));
    }

    [HttpGet("api/media/products/{fileName}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetProductImage(string fileName)
    {
        var match = SafeFileNameRegex().Match(fileName);
        if (!match.Success)
        {
            return NotFound();
        }

        var fullPath = Path.Combine(ProductsDirectory, fileName);
        if (!System.IO.File.Exists(fullPath))
        {
            return NotFound();
        }

        var contentType = match.Groups[1].Value switch
        {
            "jpg" => "image/jpeg",
            "png" => "image/png",
            "webp" => "image/webp",
            "gif" => "image/gif",
            _ => "application/octet-stream"
        };

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return PhysicalFile(fullPath, contentType);
    }

    private static (string Extension, string ContentType)? DetectImageFormat(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return (".jpg", "image/jpeg");
        }
        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return (".png", "image/png");
        }
        if (header.Length >= 6
            && header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38
            && (header[4] == 0x37 || header[4] == 0x39) && header[5] == 0x61)
        {
            return (".gif", "image/gif");
        }
        if (header.Length >= 12
            && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46
            && header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            return (".webp", "image/webp");
        }

        return null;
    }
}
