using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Bullseye.Web.Models;

public class ReviewForm
{
    public int? Id { get; set; }
    public int ProductId { get; set; }

    [Required(ErrorMessage = "Choose 1 to 5 stars."), Range(1, 5, ErrorMessage = "Choose 1 to 5 stars.")]
    public int Rating { get; set; }

    [Required(ErrorMessage = "Give your review a title."), StringLength(100)]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "Write a few words about the product."), Display(Name = "Review")]
    [StringLength(2000, MinimumLength = 10, ErrorMessage = "Write 10 to 2,000 characters.")]
    public string Body { get; set; } = "";

    [Display(Name = "Add photos (optional)")]
    public List<IFormFile> Photos { get; set; } = [];

    public List<Guid> RemovePhotos { get; set; } = [];

    [BindNever] public IReadOnlyList<Photo> CurrentPhotos { get; set; } = [];

    /// <summary>Where to go after saving: the product page, or the customer's own list.</summary>
    public string? ReturnUrl { get; set; }

    [ValidateNever] public Product Product { get; set; } = null!;

    public ReviewText ToText() => new(Rating, Title.Trim(), Body.Trim());
}

/// <summary>One review with its buttons. Product pages show the author, "My reviews" the product.</summary>
public record ReviewCard(ReviewItem Item, string? ViewerId, bool IsAdmin, string ReturnUrl, bool ShowProduct = false)
{
    public bool IsOwn => Item.Review.UserId == ViewerId;
}

public record ReviewSection(
    Product Product, PagedResult<ReviewItem> Reviews, int[] Distribution, ReviewSort Sort,
    string? ViewerId, bool IsAdmin, Review? Own, int? Stars = null)
{
    public string PageUrl(int page) => PageUrl(page, Stars);

    public string PageUrl(int page, int? stars) =>
        $"/shop/{Product.Slug}?reviews={Sort.ToString().ToLowerInvariant()}&rp={page}{(stars is null ? "" : $"&stars={stars}")}#reviews";
}

public record WalletPage(decimal Balance, PagedResult<WalletTransaction> History, string? ReturnUrl);
