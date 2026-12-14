using System.ComponentModel.DataAnnotations;
using Bullseye.Web.Domain;
using Bullseye.Web.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Bullseye.Web.Areas.Admin.Models;

public record DashboardPage(
    int OpenOrders, decimal RevenueLast30Days, int OrdersLast30Days, int OpenReturns, int Reports,
    IReadOnlyList<WeekSales> Weeks, IReadOnlyList<BestSeller> BestSellers,
    IReadOnlyList<Product> LowStock, IReadOnlyList<Order> RecentOrders);

public record WeekSales(DateOnly Start, decimal Value, int Orders);

public record BestSeller(int ProductId, string Name, int Sold);

/// <param name="Draft">What was typed for the option DraftFor (or a new one) and could not be saved.</param>
public record OptionsPage(Product Product, IReadOnlyList<ProductVariant> Options, int? DraftFor = null, OptionForm? Draft = null);

public class OptionForm
{
    [Required(ErrorMessage = "Give the option a name."), StringLength(60)]
    public string Name { get; set; } = "";

    [Range(0, 9999.99)] public decimal PriceDifference { get; set; }
    [Range(0, 100000)] public int StockQuantity { get; set; }

    /// <summary>The stock on screen. Saving fails if a sale changed it since.</summary>
    public int ExpectedStock { get; set; }

    [Range(1, 150)] public int? DrawWeight { get; set; }
    [Range(100, 2000)] public int? Spine { get; set; }
    [Range(0, 1000)] public int SortOrder { get; set; }
    public bool IsActive { get; set; }
}

public class CodeForm : IValidatableObject
{
    [Required, RegularExpression("^[A-Za-z0-9]{3,30}$", ErrorMessage = "Use 3 to 30 letters and digits.")]
    public string Code { get; set; } = "";

    [Range(1, 100), Display(Name = "Percentage off")] public int? Percent { get; set; }
    [Range(0.01, 9999.99), Display(Name = "Or amount off")] public decimal? Amount { get; set; }
    [Range(0, 99999.99), Display(Name = "Minimum order")] public decimal MinimumSubtotal { get; set; }
    [Display(Name = "First day (UTC, optional)")] public DateOnly? FirstDay { get; set; }
    [Display(Name = "Last day (UTC, optional)")] public DateOnly? LastDay { get; set; }
    [Range(1, 1000), Display(Name = "Uses per customer (optional)")] public int? UsesPerCustomer { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Percent is null == Amount is null)
        {
            yield return new ValidationResult("Enter either a percentage or an amount.", [nameof(Percent)]);
        }

        if (LastDay?.Year > 2100)
        {
            yield return new ValidationResult("Leave this empty for a code without a last day.", [nameof(LastDay)]);
        }

        if (LastDay < FirstDay)
        {
            yield return new ValidationResult("The last day is before the first.", [nameof(LastDay)]);
        }
    }

    public DiscountCode ToCode() => new()
    {
        Code = Code.ToUpperInvariant(),
        Percent = Percent,
        Amount = Amount,
        MinimumSubtotal = MinimumSubtotal,
        StartsAt = FirstDay?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        EndsAt = LastDay?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        UsesPerCustomer = UsesPerCustomer,
    };
}

public record OffersPage(
    IReadOnlyList<DiscountCode> Codes, IReadOnlyDictionary<string, int> Uses, IReadOnlyList<Bundle> Bundles,
    IReadOnlyList<Product> Products, CodeForm NewCode, BundleForm NewBundle);

public class BundleForm
{
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [Required, StringLength(300)] public string Description { get; set; } = "";
    [Range(1, 90), Display(Name = "Percentage off")] public int PercentOff { get; set; } = 10;

    [MinLength(2, ErrorMessage = "Choose at least two products."), MaxLength(6, ErrorMessage = "Choose at most six products.")]
    [Display(Name = "Products")]
    public List<int> ProductIds { get; set; } = [];
}

public record OrdersPage(PagedResult<Order> Orders, OrderStatus? Status, string? Search);

public enum CustomerKind
{
    Member,
    Guest,
    Demo,
}

public record CustomerRow(
    string Id, string Name, string? Email, CustomerKind Kind, bool IsConfirmed, bool HasTwoFactor, DateTime JoinedAt, int Orders, decimal Spent);

public record CustomersPage(PagedResult<CustomerRow> Customers, string? Search, CustomerKind Kind);

/// <param name="Balance">Null until the customer first needs a balance.</param>
public record CustomerPage(CustomerRow Customer, decimal? Balance, int Reviews, IReadOnlyList<Order> Orders);

public enum ProductState
{
    Visible,
    Hidden,
    LowStock,
    OnSale,
}

public record ProductsPage(
    PagedResult<Product> Products, string? Search, int? Category, ProductState? State, IReadOnlyList<Category> Categories);

/// <summary>Which numbers the arrow finder and the bow builder need for a product.</summary>
public enum ModelKind
{
    None,
    Bow,
    Arrow,
}

public class ProductForm : IValidatableObject
{
    public int Id { get; set; }

    /// <summary>The version that was loaded; a mismatch on save means someone or a sale got there first.</summary>
    public int Version { get; set; }

    [Required, StringLength(120)]
    public string Name { get; set; } = "";

    [Required, StringLength(60)]
    public string Brand { get; set; } = "";

    [Required(ErrorMessage = "Choose a category."), Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [Display(Name = "Skill level"), EnumDataType(typeof(SkillLevel))]
    public SkillLevel SkillLevel { get; set; }

    [Required, StringLength(200), Display(Name = "Short description")]
    public string ShortDescription { get; set; } = "";

    [Required, StringLength(4000)]
    public string Description { get; set; } = "";

    [StringLength(2000), Display(Name = "Specifications (one \"Label: value\" per line)")]
    public string? Specifications { get; set; }

    [Range(0.01, 99999.99), DataType(DataType.Currency)]
    public decimal Price { get; set; }

    [Range(0.01, 99999.99), Display(Name = "Former price (optional)")]
    public decimal? CompareAtPrice { get; set; }

    [Range(0, 100000), Display(Name = "In stock")]
    public int StockQuantity { get; set; }

    [Required(ErrorMessage = "Choose an image."), Display(Name = "Image")]
    public string ImageUrl { get; set; } = "";

    [Display(Name = "Feature on the home page")]
    public bool IsFeatured { get; set; }

    [Display(Name = "Visible in the shop")]
    public bool IsActive { get; set; } = true;

    // ---- For the arrow finder and the bow builder ----

    [Display(Name = "This product is"), EnumDataType(typeof(ModelKind))]
    public ModelKind ModelKind { get; set; }

    [Display(Name = "On a bow, it is"), EnumDataType(typeof(BowAttachment))]
    public BowAttachment Attachment { get; set; }

    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "Choose a color.")]
    public string Color { get; set; } = "#7a4a24";

    [EnumDataType(typeof(BowStyle))] public BowStyle Style { get; set; }
    [Range(30.0, 90.0), Display(Name = "Length (in)")] public double? Length { get; set; }
    [Range(5, 150), Display(Name = "Draw weight (lb)")] public int? DrawWeight { get; set; }
    [Range(3.0, 12.0), Display(Name = "Brace height (in)")] public double? BraceHeight { get; set; }
    [Range(20.0, 36.0), Display(Name = "Longest draw (in)")] public double? MaxDrawLength { get; set; }

    [Range(100.0, 1500.0), Display(Name = "Weight with point (grains)")] public double? Mass { get; set; }
    [Range(3.0, 15.0), Display(Name = "Diameter (mm)")] public double? Diameter { get; set; }
    [Range(100, 2000), Display(Name = "Spine (optional)")] public int? Spine { get; set; }
    [Range(5, 150), Display(Name = "Strongest bow (lb, optional)")] public int? MaxDrawWeight { get; set; }

    [ValidateNever] public IReadOnlyList<Category> Categories { get; set; } = [];
    [ValidateNever] public IReadOnlyList<string> Images { get; set; } = [];
    [BindNever] public bool HasOptions { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CompareAtPrice <= Price)
        {
            yield return new ValidationResult(
                "The former price must be higher than the current price.", [nameof(CompareAtPrice)]);
        }

        (string Name, object? Value)[] needed = ModelKind switch
        {
            ModelKind.Bow => [(nameof(Length), Length), (nameof(DrawWeight), DrawWeight), (nameof(BraceHeight), BraceHeight), (nameof(MaxDrawLength), MaxDrawLength)],
            ModelKind.Arrow => [(nameof(Mass), Mass), (nameof(Diameter), Diameter)],
            _ => [],
        };
        foreach (var (name, _) in needed.Where(n => n.Value is null))
        {
            yield return new ValidationResult("Enter a number.", [name]);
        }
    }

    public static ProductForm From(Product product) => new()
    {
        Id = product.Id,
        Version = product.Version,
        Name = product.Name,
        Brand = product.Brand,
        CategoryId = product.CategoryId,
        SkillLevel = product.SkillLevel,
        ShortDescription = product.ShortDescription,
        Description = product.Description,
        Specifications = product.Specifications,
        Price = product.Price,
        CompareAtPrice = product.CompareAtPrice,
        StockQuantity = product.StockQuantity,
        ImageUrl = product.ImageUrl,
        IsFeatured = product.IsFeatured,
        IsActive = product.IsActive,
        Attachment = product.Attachment,
        ModelKind = product.Bow is not null ? ModelKind.Bow : product.Arrow is not null ? ModelKind.Arrow : ModelKind.None,
        Color = product.Bow?.Color ?? product.Arrow?.Color ?? "#7a4a24",
        Style = product.Bow?.Style ?? BowStyle.Recurve,
        Length = product.Bow?.Length,
        DrawWeight = product.Bow?.DrawWeight,
        BraceHeight = product.Bow?.BraceHeight,
        MaxDrawLength = product.Bow?.MaxDrawLength,
        Mass = product.Arrow?.Mass,
        Diameter = product.Arrow?.Diameter,
        Spine = product.Arrow?.Spine,
        MaxDrawWeight = product.Arrow?.MaxDrawWeight,
    };

    /// <summary>The product's bow and arrow data must be loaded, so that it is changed rather than added again.</summary>
    public void ApplyTo(Product product)
    {
        product.Attachment = Attachment;
        product.Bow = ModelKind == ModelKind.Bow ? product.Bow ?? new BowSpec { Color = Color } : null;
        if (product.Bow is { } bow)
        {
            (bow.Style, bow.Color, bow.Length, bow.DrawWeight, bow.BraceHeight, bow.MaxDrawLength) =
                (Style, Color, Length!.Value, DrawWeight!.Value, BraceHeight!.Value, MaxDrawLength!.Value);
        }

        product.Arrow = ModelKind == ModelKind.Arrow ? product.Arrow ?? new ArrowSpec { Color = Color } : null;
        if (product.Arrow is { } arrow)
        {
            (arrow.Color, arrow.Mass, arrow.Diameter, arrow.Spine, arrow.MaxDrawWeight) =
                (Color, Mass!.Value, Diameter!.Value, Spine, MaxDrawWeight);
        }

        product.Name = Name.Trim();
        product.Brand = Brand.Trim();
        product.CategoryId = CategoryId!.Value;
        product.SkillLevel = SkillLevel;
        product.ShortDescription = ShortDescription.Trim();
        product.Description = Description.Trim();
        product.Specifications = Specifications?.Trim() ?? "";
        product.Price = decimal.Round(Price, 2);
        product.CompareAtPrice = CompareAtPrice is { } was ? decimal.Round(was, 2) : null;
        product.StockQuantity = StockQuantity;
        product.ImageUrl = ImageUrl;
        product.IsFeatured = IsFeatured;
        product.IsActive = IsActive;
    }
}
