using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bullseye.Web.Models;

/// <summary>Filters as they appear in the shop page's query string.</summary>
public class ShopFilter
{
    [FromQuery(Name = "q")] public string? Search { get; set; }
    [FromQuery(Name = "category")] public string? Category { get; set; }
    [FromQuery(Name = "skill")] public SkillLevel? Skill { get; set; }
    [FromQuery(Name = "min")] public decimal? MinPrice { get; set; }
    [FromQuery(Name = "max")] public decimal? MaxPrice { get; set; }
    [FromQuery(Name = "rating")] public int? MinRating { get; set; }
    [FromQuery(Name = "stock")] public bool InStockOnly { get; set; }
    [FromQuery(Name = "sort")] public ProductSort Sort { get; set; }
    [FromQuery(Name = "p")] public int PageNumber { get; set; } = 1;

    public ProductQuery ToQuery() => new()
    {
        // PostgreSQL rejects NUL characters in text, which would turn a crafted URL into a 500.
        Search = Search?.Replace("\0", ""),
        Category = Category?.Replace("\0", ""),
        Skill = Skill,
        // Whoever mixes the two up means the range between them.
        MinPrice = MinPrice > MaxPrice ? MaxPrice : MinPrice,
        MaxPrice = MinPrice > MaxPrice ? MinPrice : MaxPrice,
        MinRating = MinRating is >= 1 and <= 5 ? MinRating : null,
        InStockOnly = InStockOnly,
        Sort = Sort,
        Page = PageNumber,
    };

    public Dictionary<string, string> ToRouteValues(int page)
    {
        var values = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(Search)) values["q"] = Search;
        if (!string.IsNullOrWhiteSpace(Category)) values["category"] = Category;
        if (Skill is { } skill) values["skill"] = skill.ToString();
        if (MinPrice is { } min) values["min"] = min.ToString("0.##");
        if (MaxPrice is { } max) values["max"] = max.ToString("0.##");
        if (MinRating is { } rating) values["rating"] = rating.ToString();
        if (InStockOnly) values["stock"] = "true";
        if (Sort != ProductSort.Featured) values["sort"] = Sort.ToString();
        if (page > 1) values["p"] = page.ToString();
        return values;
    }
}

public record ShopPage(
    ShopFilter Filter, PagedResult<Product> Results, IReadOnlyList<Category> Categories, Category? CurrentCategory);

public record ProductPage(
    Product Product, IReadOnlyList<string> Images, int? SelectedOption, decimal FreeShippingThreshold, ReviewSection Reviews,
    IReadOnlyList<Bundle> Bundles, IReadOnlyList<Product> BoughtTogether, IReadOnlyList<Product> Related,
    IReadOnlyList<Product> Viewed, bool IsNotified);

public record OwnReviewsPage(PagedResult<ReviewItem> Reviews, IReadOnlyList<Product> ToReview);

public record HomePage(
    IReadOnlyList<Category> Categories, IReadOnlyList<Product> Featured, IReadOnlyList<Product> Viewed, decimal FreeShippingThreshold);

public record CartPage(CartSummary Cart, decimal FreeShippingThreshold);

public abstract class AddressFields
{
    [Required(ErrorMessage = "Enter the recipient's name."), StringLength(120), Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Enter a street address."), StringLength(120), Display(Name = "Street address")]
    public string Line1 { get; set; } = "";

    [StringLength(120), Display(Name = "Apartment, suite, unit (optional)")]
    public string? Line2 { get; set; }

    [Required(ErrorMessage = "Enter a city."), StringLength(80)]
    public string City { get; set; } = "";

    [Required(ErrorMessage = "Choose a state."), UsState]
    public string State { get; set; } = "";

    [Required(ErrorMessage = "Enter a ZIP code."), Display(Name = "ZIP code")]
    [RegularExpression(@"^[0-9]{5}(-[0-9]{4})?$", ErrorMessage = "Enter a ZIP code like 12345 or 12345-6789.")]
    public string PostalCode { get; set; } = "";

    [Phone(ErrorMessage = "Enter a valid phone number."), StringLength(30), Display(Name = "Phone (optional)")]
    public string? Phone { get; set; }

    public ShippingAddress ToAddress() => new()
    {
        FullName = FullName.Trim(),
        Line1 = Line1.Trim(),
        Line2 = Line2?.Trim(),
        City = City.Trim(),
        State = State,
        PostalCode = PostalCode,
        Phone = Phone?.Trim(),
    };

    public static T From<T>(ShippingAddress address, Action<T>? more = null) where T : AddressFields, new()
    {
        var form = new T
        {
            FullName = address.FullName,
            Line1 = address.Line1,
            Line2 = address.Line2,
            City = address.City,
            State = address.State,
            PostalCode = address.PostalCode,
            Phone = address.Phone,
        };
        more?.Invoke(form);
        return form;
    }
}

public class AddressForm : AddressFields
{
    [BindNever] public int? Id { get; set; }

    /// <summary>Then there is nothing to choose: another address has to be made the default instead.</summary>
    [BindNever] public bool IsAlreadyDefault { get; set; }

    [Display(Name = "Use this address by default")]
    public bool IsDefault { get; set; }
}

public class CheckoutForm : AddressFields
{
    /// <summary>The total on screen when the customer pressed the button.</summary>
    public decimal ExpectedTotal { get; set; }

    [Display(Name = "Save this address for next time")]
    public bool SaveAddress { get; set; }
}

public record CheckoutPage(CheckoutForm Form, CartSummary Cart, decimal Balance, IReadOnlyList<SavedAddress> Addresses)
{
    public decimal Remaining => Balance - Cart.Totals.Total;
    public bool CanPay => Remaining >= 0;
}

public class UsStateAttribute() : ValidationAttribute("Choose a state from the list.")
{
    public override bool IsValid(object? value) =>
        value is null or "" || (value is string code && UsStates.All.ContainsKey(code));
}

public static class UsStates
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["AL"] = "Alabama",
        ["AK"] = "Alaska",
        ["AZ"] = "Arizona",
        ["AR"] = "Arkansas",
        ["CA"] = "California",
        ["CO"] = "Colorado",
        ["CT"] = "Connecticut",
        ["DE"] = "Delaware",
        ["DC"] = "District of Columbia",
        ["FL"] = "Florida",
        ["GA"] = "Georgia",
        ["HI"] = "Hawaii",
        ["ID"] = "Idaho",
        ["IL"] = "Illinois",
        ["IN"] = "Indiana",
        ["IA"] = "Iowa",
        ["KS"] = "Kansas",
        ["KY"] = "Kentucky",
        ["LA"] = "Louisiana",
        ["ME"] = "Maine",
        ["MD"] = "Maryland",
        ["MA"] = "Massachusetts",
        ["MI"] = "Michigan",
        ["MN"] = "Minnesota",
        ["MS"] = "Mississippi",
        ["MO"] = "Missouri",
        ["MT"] = "Montana",
        ["NE"] = "Nebraska",
        ["NV"] = "Nevada",
        ["NH"] = "New Hampshire",
        ["NJ"] = "New Jersey",
        ["NM"] = "New Mexico",
        ["NY"] = "New York",
        ["NC"] = "North Carolina",
        ["ND"] = "North Dakota",
        ["OH"] = "Ohio",
        ["OK"] = "Oklahoma",
        ["OR"] = "Oregon",
        ["PA"] = "Pennsylvania",
        ["RI"] = "Rhode Island",
        ["SC"] = "South Carolina",
        ["SD"] = "South Dakota",
        ["TN"] = "Tennessee",
        ["TX"] = "Texas",
        ["UT"] = "Utah",
        ["VT"] = "Vermont",
        ["VA"] = "Virginia",
        ["WA"] = "Washington",
        ["WV"] = "West Virginia",
        ["WI"] = "Wisconsin",
        ["WY"] = "Wyoming",
    };
}
