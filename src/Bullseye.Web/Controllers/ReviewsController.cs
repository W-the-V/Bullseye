using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Bullseye.Web.Infrastructure;
using Bullseye.Web.Models;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Controllers;

[Authorize, MembersOnly, Route("reviews")]
public class ReviewsController(ReviewService reviews, ApplicationDbContext db, AdminAccess admin, ILogger<ReviewsController> logger) : StoreController
{
    /// <summary>More than the photos may have, so that one that is a little too large gets an explanation.</summary>
    private const long MaxFormBytes = PhotoService.MaxPerReview * 2 * PhotoService.MaxUploadBytes;

    [HttpGet("")]
    public async Task<IActionResult> Index(int p = 1, CancellationToken ct = default) =>
        View(new OwnReviewsPage(await reviews.GetByUserAsync(UserId, p, ct), await reviews.GetToReviewAsync(UserId, ct)));

    /// <summary>The address shown when a review was incomplete. Reloading it has no form to show.</summary>
    [HttpGet("create")]
    public IActionResult Create() => RedirectToAction(nameof(Index));

    [HttpPost("create"), EnableRateLimiting(RateLimitPolicies.Uploads), RequestSizeLimit(MaxFormBytes)]
    public async Task<IActionResult> Create(ReviewForm form, CancellationToken ct)
    {
        form.Id = null;
        if (await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == form.ProductId && p.IsActive) is not { } product)
        {
            return NotFound();
        }

        // Before the photos, which take most of the work.
        if (await reviews.FindByAuthorAsync(product.Id, UserId, ct) is not null)
        {
            return AlreadyReviewed(product);
        }

        var photos = await ReadPhotosAsync(form, ct);
        if (!ModelState.IsValid)
        {
            form.Product = product;
            return View("Form", form);
        }

        if (!await reviews.CreateAsync(product.Id, UserId, form.ToText(), photos))
        {
            return AlreadyReviewed(product);
        }

        TempData["Notice"] = "Thanks, your review is on the page.";
        return Redirect(ProductUrl(product));
    }

    private RedirectResult AlreadyReviewed(Product product)
    {
        Notify(false, "You have already reviewed this product. You can edit your review instead.");
        return Redirect(ProductUrl(product));
    }

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, string? returnUrl, CancellationToken ct) =>
        await reviews.FindOwnAsync(id, UserId, ct) is { } review
            ? View("Form", new ReviewForm
            {
                Id = review.Id,
                ProductId = review.ProductId,
                Product = review.Product,
                Rating = review.Rating,
                Title = review.Title,
                Body = review.Body,
                ReturnUrl = returnUrl,
                CurrentPhotos = review.Photos,
            })
            : NotFound();

    [HttpPost("{id:int}/edit"), EnableRateLimiting(RateLimitPolicies.Uploads), RequestSizeLimit(MaxFormBytes)]
    public async Task<IActionResult> Edit(int id, ReviewForm form, CancellationToken ct)
    {
        if (await reviews.FindOwnAsync(id, UserId) is not { } review)
        {
            return NotFound();
        }

        form.Id = id;
        form.Product = review.Product;
        form.CurrentPhotos = review.Photos;
        var photos = await ReadPhotosAsync(form, ct);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        if (!await reviews.UpdateAsync(id, UserId, form.ToText(), photos, form.RemovePhotos))
        {
            ModelState.AddModelError("", "Your review was changed in another window. Try again.");
            return View("Form", form);
        }

        TempData["Notice"] = "Review updated.";
        return Back(form.ReturnUrl, review.Product);
    }

    [HttpPost("{id:int}/delete"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Delete(int id, string? returnUrl)
    {
        var asAdmin = false;
        if (!await reviews.DeleteAsync(id, UserId))
        {
            asAdmin = await admin.IsAllowedAsync(User) && await reviews.DeleteAsync(id, UserId, asAdmin: true);
            if (!asAdmin)
            {
                return NotFound();
            }

            await admin.AuditAsync(User, $"Deleted review {id}");
        }

        logger.LogInformation("Review {ReviewId} deleted by {UserId} (as admin: {AsAdmin})", id, UserId, asAdmin);
        TempData["Notice"] = "Review deleted.";
        return Back(returnUrl, null);
    }

    [HttpPost("{id:int}/vote"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Vote(int id, VoteChoice? choice, string? returnUrl)
    {
        // Nullable, so a missing or unreadable choice is not taken for "None", which removes the vote.
        if (choice is null || await reviews.VoteAsync(id, UserId, choice.Value) is not { } votes)
        {
            return NotFound();
        }

        return Request.IsAjax()
            ? Json(new { votes.Up, votes.Down, Mine = choice.ToString() })
            : Back(returnUrl, null);
    }

    [HttpPost("{id:int}/report"), EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<IActionResult> Report(int id, string? reason, string? returnUrl)
    {
        reason = reason?.Trim() ?? "";
        if (reason.Length is < 3 or > 300)
        {
            Notify(false, "Tell us what is wrong with the review, in 3 to 300 characters.");
            return Back(returnUrl, null);
        }

        if (!await reviews.ReportAsync(id, UserId, reason))
        {
            return NotFound();
        }

        Notify(true, "Thanks for telling us. We will look at this review.");
        return Back(returnUrl, null);
    }

    private async Task<IReadOnlyList<Photo>> ReadPhotosAsync(ReviewForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return []; // The form is shown again anyway, so spare the work.
        }

        var kept = form.CurrentPhotos.Count(p => !form.RemovePhotos.Contains(p.Id));
        var (photos, problem) = await PhotoService.ReadAsync(form.Photos, PhotoService.MaxPerReview - kept, ct);
        if (problem is not null)
        {
            ModelState.AddModelError(nameof(form.Photos), problem);
        }

        return photos ?? [];
    }

    private static string ProductUrl(Product product) => $"/shop/{product.Slug}#reviews";

    private IActionResult Back(string? returnUrl, Product? product) =>
        Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl)
        : product is { IsActive: true } ? Redirect(ProductUrl(product))
        : RedirectToAction(nameof(Index));
}
