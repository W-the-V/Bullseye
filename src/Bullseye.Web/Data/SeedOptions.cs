using Bullseye.Web.Domain;

namespace Bullseye.Web.Data;

/// <summary>
/// Options, flight data, packages and discount codes for the sample catalog. Apart from SeedCatalog, so
/// that shops seeded before these existed get them too. Products are found by name.
/// </summary>
public static class SeedOptions
{
    private sealed record Option(string Name, decimal Extra = 0, int? Weight = null, int? Spine = null);

    /// <summary>Lines of the specifications that stopped being true once there was a choice.</summary>
    private static readonly Dictionary<string, (string Old, string New)[]> Specifications = new()
    {
        ["Fledgling 62 Takedown Recurve"] = [("Draw weight: 20 lb at 28 in", "Draw weight: 16, 20 or 24 lb at 28 in"), ("Hand: Right", "Hand: Right or left")],
        ["Meridian 68 Olympic Recurve"] = [("Draw weight: 34 lb at 28 in", "Draw weight: 30, 34 or 38 lb at 28 in"), ("Hand: Right", "Hand: Right or left")],
        ["Solstice 66 Club Recurve"] = [("Draw weight: 28 lb at 28 in", "Draw weight: 24, 28 or 32 lb at 28 in"), ("Hand: Right", "Hand: Right or left")],
        ["Timberline Field Recurve"] = [("Draw weight: 40 lb at 28 in", "Draw weight: 35, 40 or 45 lb at 28 in"), ("Hand: Right", "Hand: Right or left")],
        ["Vantage 32 Compound"] = [("Draw weight: 60–70 lb", "Draw weight: 60 or 70 lb"), ("Hand: Right", "Hand: Right or left")],
        ["Pathfinder Adjustable Compound"] = [("Hand: Right", "Hand: Right or left")],
        ["Apex 38 Target Compound"] = [("Draw weight: 50–60 lb", "Draw weight: 50 or 60 lb"), ("Hand: Right", "Hand: Right or left")],
        ["Warden English Longbow"] = [("Draw weight: 45 lb at 28 in", "Draw weight: 40, 45 or 50 lb at 28 in")],
        ["Fenland Flatbow"] = [("Draw weight: 30 lb at 28 in", "Draw weight: 25 or 30 lb at 28 in"), ("Hand: Right", "Hand: Right or left")],
        ["Steppe Horsebow"] = [("Draw weight: 35 lb at 28 in", "Draw weight: 30, 35 or 40 lb at 28 in")],
        ["Kestrel Carbon Arrows, 12 pack"] = [("Spine: 500", "Spine: 400 to 900")],
        ["Range Day Aluminum Arrows, 12 pack"] = [("Spine: 1816", "Shaft size: 1716, 1816, 1916 or 2016")],
        ["Cedar Feathered Arrows, 6 pack"] = [("Spine: 40–45 lb", "Spine: 30 to 55 lb")],
        ["Thicket Hunting Arrows, 6 pack"] = [("Spine: 340", "Spine: 300, 340 or 400")],
        ["Three-Strap Leather Armguard"] = [("Length: 8 in", "Length: 7, 8 or 9 in")],
        ["Clearshot Finger Tab"] = [("Size: Medium", "Size: Small, medium or large"), ("Hand: Right", "Hand: Right or left")],
        ["Carbon Long Rod Stabilizer"] = [("Length: 28 in", "Length: 26, 28 or 30 in")],
        ["Screw-in Field Points, 12 pack"] = [("Weight: 100 gr", "Weight: 100 or 125 gr")],
    };

    public static void Apply(IReadOnlyCollection<Product> catalog)
    {
        var products = catalog.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());

        Bow("Fledgling 62 Takedown Recurve", BowStyle.Recurve, 62, 20, 7.9, 29, "#c4161f", Hands(16, 20, 24));
        Bow("Meridian 68 Olympic Recurve", BowStyle.Recurve, 68, 34, 8.75, 31, "#0f6aa3", Hands(30, 34, 38));
        Bow("Solstice 66 Club Recurve", BowStyle.Recurve, 66, 28, 8.5, 30, "#e0a800", Hands(24, 28, 32));
        Bow("Timberline Field Recurve", BowStyle.Recurve, 60, 40, 7.6, 29, "#7a4a24", Hands(35, 40, 45));
        Bow("Vantage 32 Compound", BowStyle.Compound, 32, 70, 6.25, 31, "#2b3136", Hands(60, 70));
        Bow("Pathfinder Adjustable Compound", BowStyle.Compound, 30, 60, 6.75, 30, "#46703b",
            [new("Right hand", Weight: 60), new("Left hand", Weight: 60)]);
        Bow("Apex 38 Target Compound", BowStyle.Compound, 38, 60, 7.5, 31, "#1b63b5", Hands(50, 60));
        Bow("Warden English Longbow", BowStyle.Longbow, 72, 45, 6.5, 31, "#b9874b",
            [new("40 lb", Weight: 40), new("45 lb", Weight: 45), new("50 lb", 15, 50)]);
        Bow("Fenland Flatbow", BowStyle.Longbow, 68, 30, 6.75, 29, "#5a3a24", Hands(25, 30));
        Bow("Steppe Horsebow", BowStyle.Horsebow, 52, 35, 6.5, 32, "#94552b",
            [new("30 lb", Weight: 30), new("35 lb", Weight: 35), new("40 lb", Weight: 40)]);

        Arrow("Kestrel Carbon Arrows, 12 pack", 350, 6.2, 500, "#ffd21f",
            [.. new[] { 400, 500, 600, 700, 900 }.Select(s => new Option($"Spine {s}", Spine: s))]);
        Arrow("Range Day Aluminum Arrows, 12 pack", 400, 7.14, 756, "#c4161f",
            [new("1716, spine 880", Spine: 880), new("1816, spine 756", Spine: 756), new("1916, spine 623", Spine: 623), new("2016, spine 531", Spine: 531)]);
        Arrow("Cedar Feathered Arrows, 6 pack", 480, 8.7, 600, "#f1f2ee",
            [new("30 to 35 lb", Spine: 800), new("40 to 45 lb", Spine: 600), new("50 to 55 lb", Spine: 500)]);
        Arrow("Thicket Hunting Arrows, 6 pack", 430, 7.4, 340, "#46703b",
            [new("Spine 300", 4, Spine: 300), new("Spine 340", Spine: 340), new("Spine 400", Spine: 400)]);
        Arrow("Safe-Tip Youth Arrows, 6 pack", 380, 7.9, null, "#0f6aa3", [], 15);

        AddOptions("Three-Strap Leather Armguard", [new("Small, 7 in"), new("Medium, 8 in"), new("Large, 9 in")]);
        AddOptions("Clearshot Finger Tab",
            [.. new[] { "Right", "Left" }.SelectMany(hand => new[] { "small", "medium", "large" }.Select(size => new Option($"{hand} hand, {size}")))]);
        AddOptions("Carbon Long Rod Stabilizer", [new("26 in"), new("28 in"), new("30 in", 6)]);
        AddOptions("Screw-in Field Points, 12 pack", [new("100 gr"), new("125 gr")]);

        if (products.TryGetValue("Micrometer Target Sight", out var sight)) { sight.Attachment = BowAttachment.Sight; }
        if (products.TryGetValue("Carbon Long Rod Stabilizer", out var rod)) { rod.Attachment = BowAttachment.Stabilizer; }

        foreach (var (name, lines) in Specifications)
        {
            if (products.TryGetValue(name, out var product))
            {
                product.Specifications = string.Join('\n', product.Specifications.Split('\n')
                    .Select(line => lines.FirstOrDefault(l => l.Old == line.Trim()).New ?? line));
            }
        }

        Option[] Hands(params int[] weights) =>
            [.. new[] { "Right", "Left" }.SelectMany(hand => weights.Select(w => new Option($"{hand} hand, {w} lb", Weight: w)))];

        void Bow(string name, BowStyle style, double length, int weight, double brace, double maxDraw, string color, Option[] options)
        {
            if (products.TryGetValue(name, out var product))
            {
                product.Bow = new BowSpec
                {
                    Style = style,
                    Length = length,
                    DrawWeight = weight,
                    BraceHeight = brace,
                    MaxDrawLength = maxDraw,
                    Color = color,
                };
                AddOptions(name, options);
            }
        }

        void Arrow(string name, double mass, double diameter, int? spine, string color, Option[] options, int? maxWeight = null)
        {
            if (products.TryGetValue(name, out var product))
            {
                product.Arrow = new ArrowSpec { Mass = mass, Diameter = diameter, Spine = spine, Color = color, MaxDrawWeight = maxWeight };
                AddOptions(name, options);
            }
        }

        // Shares out the stock there is, so the product's own number stays right.
        void AddOptions(string name, Option[] options)
        {
            if (!products.TryGetValue(name, out var product) || product.Variants.Count > 0)
            {
                return;
            }

            for (var i = 0; i < options.Length; i++)
            {
                product.Variants.Add(new ProductVariant
                {
                    Name = options[i].Name,
                    PriceDifference = options[i].Extra,
                    DrawWeight = options[i].Weight,
                    Spine = options[i].Spine,
                    SortOrder = i,
                    StockQuantity = product.StockQuantity / options.Length + (i < product.StockQuantity % options.Length ? 1 : 0),
                });
            }
        }
    }

    public static IEnumerable<Bundle> CreateBundles(IReadOnlyCollection<Product> catalog)
    {
        var sets = new[]
        {
            (Name: "First arrows", Text: "Everything for your first evening at the club: a light bow, a dozen arrows and an armguard.", Percent: 15,
                Products: new[] { "Fledgling 62 Takedown Recurve", "Range Day Aluminum Arrows, 12 pack", "Three-Strap Leather Armguard" }),
            (Name: "Competition setup", Text: "The bow with the finer sight and the stiffer long rod that most archers move up to for 70 meters.", Percent: 10,
                Products: ["Meridian 68 Olympic Recurve", "Micrometer Target Sight", "Carbon Long Rod Stabilizer"]),
            (Name: "Backyard range", Text: "A block that stops anything, faces to aim at, and arrows you can find in the grass.", Percent: 12,
                Products: ["Stopblock Layered Foam Target", "122 cm Paper Target Faces, 5 pack", "Kestrel Carbon Arrows, 12 pack"]),
        };
        foreach (var set in sets)
        {
            var products = set.Products.Select(name => catalog.FirstOrDefault(p => p.Name == name)).OfType<Product>().ToList();
            if (products.Count == set.Products.Length)
            {
                var bundle = new Bundle { Name = set.Name, Description = set.Text, PercentOff = set.Percent };
                bundle.Items.AddRange(products.Select(p => new BundleItem { Product = p }));
                yield return bundle;
            }
        }
    }

    public static IEnumerable<DiscountCode> CreateCodes() =>
    [
        new() { Code = "WELCOME10", Percent = 10, UsesPerCustomer = 1 },
        new() { Code = "BULLSEYE25", Amount = 25, MinimumSubtotal = 200 },
    ];
}
