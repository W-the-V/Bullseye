namespace Bullseye.Web.Infrastructure;

/// <summary>The product illustrations shipped with the site. Admins pick from these.</summary>
public class ProductImageCatalog(IWebHostEnvironment environment)
{
    private const string Folder = "/images/products";

    public IReadOnlyList<string> All { get; } = environment.WebRootFileProvider
        .GetDirectoryContents(Folder)
        .Where(file => !file.IsDirectory && file.Name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        .Select(file => $"{Folder}/{file.Name}")
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>The close-up drawn for an illustration, or null when there is none.</summary>
    public string? FindDetail(string imageUrl) => _details.Contains(imageUrl) ? imageUrl.Replace(Folder, $"{Folder}/details") : null;

    private readonly HashSet<string> _details = environment.WebRootFileProvider
        .GetDirectoryContents($"{Folder}/details").Select(file => $"{Folder}/{file.Name}").ToHashSet();
}
