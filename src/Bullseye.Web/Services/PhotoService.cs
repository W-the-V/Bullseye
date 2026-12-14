using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Bullseye.Web.Services;

/// <summary>
/// Turns uploads into pictures that are safe to show. The upload is decoded and encoded again as WebP,
/// so nothing of the original file survives: no hidden scripts, and no location data from a phone.
/// </summary>
public class PhotoService(ApplicationDbContext db)
{
    public const int MaxPerReview = 3;
    public const int MaxPerProduct = 6;
    public const long MaxUploadBytes = 8 * 1024 * 1024;

    private const int MaxSide = 1400;

    /// <summary>A small file can unpack to gigabytes, so the size it claims is checked before decoding.</summary>
    private const long MaxPixels = 40_000_000;

    private static readonly SKEncodedImageFormat[] Accepted =
        [SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

    /// <summary>Decoding is the most memory a request can ask for, so only a few run at once.</summary>
    private static readonly SemaphoreSlim Decoders = new(2);

    /// <summary>Reads every file first, so that one bad file means none are stored. Null and a message when refused.</summary>
    public static async Task<(IReadOnlyList<Photo>? Photos, string? Problem)> ReadAsync(
        IReadOnlyCollection<IFormFile> files, int allowed, CancellationToken ct = default)
    {
        if (files.Count > allowed)
        {
            return (null, allowed <= 0 ? "There is no room for more photos." : $"Add at most {allowed} {(allowed == 1 ? "photo" : "photos")}.");
        }

        var photos = new List<Photo>();
        foreach (var file in files)
        {
            if (file.Length > MaxUploadBytes)
            {
                return (null, $"Each photo can be at most {MaxUploadBytes / 1024 / 1024} MB.");
            }

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            await Decoders.WaitAsync(ct);
            try
            {
                if (Convert(buffer.ToArray()) is not { } photo)
                {
                    return (null, "Use JPEG, PNG or WebP photos, up to 40 megapixels.");
                }

                photos.Add(photo);
            }
            finally
            {
                Decoders.Release();
            }
        }

        return (photos, null);
    }

    public static Photo? Convert(byte[] upload)
    {
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data);
        if (codec is null || !Accepted.Contains(codec.EncodedFormat)
            || codec.Info.Width < 1 || codec.Info.Height < 1
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return null;
        }

        using var original = SKBitmap.Decode(codec);
        if (original is null)
        {
            return null;
        }

        // Phones store photos on their side with a note on how to turn them. That note is not kept.
        var turned = codec.EncodedOrigin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        var (width, height) = turned ? (original.Height, original.Width) : (original.Width, original.Height);
        var scale = Math.Min(1f, MaxSide / (float)Math.Max(width, height));
        var size = new SKSizeI(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));

        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height));
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(scale);
        Turn(surface.Canvas, codec.EncodedOrigin, width, height);
        using var image = SKImage.FromBitmap(original);
        surface.Canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var snapshot = surface.Snapshot();
        using var encoded = snapshot.Encode(SKEncodedImageFormat.Webp, 82);
        return new Photo
        {
            Width = size.Width,
            Height = size.Height,
            Content = new PhotoContent { Bytes = encoded.ToArray() },
        };
    }

    public Task<byte[]?> FindContentAsync(Guid id, CancellationToken ct) =>
        db.PhotoContents.Where(c => c.PhotoId == id
                && db.Photos.Any(p => p.Id == id && (p.ReviewId != null || p.ProductId != null)))
            .Select(c => c.Bytes).FirstOrDefaultAsync(ct);

    private static void Turn(SKCanvas canvas, SKEncodedOrigin origin, int width, int height)
    {
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1, width / 2f, 0); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180, width / 2f, height / 2f); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1, 0, height / 2f); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(width, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(width, height); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, height); canvas.RotateDegrees(-90); break;
        }
    }
}
