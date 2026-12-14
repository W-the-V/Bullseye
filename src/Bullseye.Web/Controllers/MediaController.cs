using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Bullseye.Web.Controllers;

public class MediaController(PhotoService photos) : Controller
{
    /// <summary>A photo never changes under its id, so browsers may keep it. Deleted ones are gone within a day.</summary>
    [HttpGet("/media/{id:guid}"), ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Photo(Guid id, CancellationToken ct) =>
        await photos.FindContentAsync(id, ct) is { } bytes ? File(bytes, "image/webp") : NotFound();
}
