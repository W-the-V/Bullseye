using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.Web.Data;

/// <summary>A new demo account, and a little history so its pages are not empty.</summary>
public static class SeedDemo
{
    public const decimal OpeningBalance = 2500m;

    private static readonly (int DaysAgo, OrderStatus Status, (string Product, int Quantity)[] Lines)[] Orders =
    [
        (64, OrderStatus.Delivered, [("Solstice 66 Club Recurve", 1), ("Kestrel Carbon Arrows, 12 pack", 1)]),
        (12, OrderStatus.Delivered, [("Clearshot Finger Tab", 1), ("122 cm Paper Target Faces, 5 pack", 2)]),
        (2, OrderStatus.Shipped, [("Carbon Long Rod Stabilizer", 1)]),
    ];

    private static readonly (string Product, bool Notify)[] Wishes = [("Micrometer Target Sight", false), ("Steppe Horsebow", true)];

    /// <summary>A season of practice: the name, the distance, the face, and how widely the arrows spread.</summary>
    private static readonly (int DaysAgo, string Name, int Distance, int Face, double Spread)[] Sessions =
    [
        (58, "First night back", 18, 60, .36), (51, "Club evening", 18, 60, .33), (43, "Practice", 18, 60, .30), (36, "Club evening", 18, 40, .34),
        (29, "Practice", 18, 40, .30), (21, "Club evening", 18, 40, .27), (13, "New finger tab", 18, 40, .24), (4, "Club evening", 18, 40, .21),
    ];

    public static readonly string[] ProductNames =
        Orders.SelectMany(o => o.Lines).Select(l => l.Product).Concat(Wishes.Select(w => w.Product)).Distinct().ToArray();

    public const string AddressPrefix = "demo-";

    private static ShippingAddress CreateAddress() => new()
    {
        FullName = "Robin Demo",
        Line1 = "1 Example Lane",
        City = "Springfield",
        State = "IL",
        PostalCode = "62701",
    };

    public static ApplicationUser CreateUser()
    {
        var email = $"{AddressPrefix}{Guid.NewGuid():N}@sample.invalid"; // .invalid addresses never receive email.
        return new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            IsDemo = true,
            FirstName = "Robin",
            LastName = "Demo",
            Avatar = "fox",
        };
    }

    private static ScoreRound CreateRound(ApplicationUser user, int daysAgo, string name, int distance, int face, double spread)
    {
        var round = new ScoreRound
        {
            UserId = user.Id,
            Name = name,
            Day = DateOnly.FromDateTime(user.CreatedAt.AddDays(-daysAgo)),
            Distance = distance,
            FaceSize = face,
            ArrowsPerEnd = 3,
            EndCount = 10,
        };
        for (var i = 0; i < round.ArrowsPerEnd * round.EndCount; i++)
        {
            // A normal distribution around a spot a little off center, as with a sight that is not quite right.
            var length = spread * Math.Sqrt(-2 * Math.Log(1 - Random.Shared.NextDouble()));
            var angle = Random.Shared.NextDouble() * 2 * Math.PI;
            var (x, y) = (Math.Clamp(length * Math.Cos(angle) + .04, -1.4, 1.4), Math.Clamp(length * Math.Sin(angle) - .03, -1.4, 1.4));
            var (score, isX) = ScoreService.ScoreAt(x, y);
            round.Arrows.Add(new ScoreArrow { End = i / round.ArrowsPerEnd + 1, Score = score, IsX = isX, X = x, Y = y });
        }

        return round;
    }

    private static void AddEvents(Order order)
    {
        var at = order.PlacedAt;
        foreach (var status in new[] { OrderStatus.Pending, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered }
                     .Where(s => s <= order.Status))
        {
            order.Events.Add(new OrderEvent { Status = status, At = at });
            order.UpdatedAt = at;
            at = at.AddDays(status == OrderStatus.Shipped ? 3 : 0.6);
        }

        if (order.Status == OrderStatus.Shipped)
        {
            order.UpdatedAt = DateTime.UtcNow; // So that it arrives a few minutes after the visitor does.
        }

        order.TrackingNumber = $"DEMO{Random.Shared.NextInt64(1_000_000_000_000):D12}";
        order.DeliveredAt = order.Status == OrderStatus.Delivered ? order.UpdatedAt : null;
    }

    public static void AddHistory(
        ApplicationDbContext db, ApplicationUser user, IEnumerable<Product> catalog, PricingCalculator pricing)
    {
        // A shop may have renamed, removed or doubled up on the sample products.
        var products = catalog.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var wallet = new Wallet { UserId = user.Id, Balance = OpeningBalance };
        db.Wallets.Add(wallet);
        Record(WalletTransactionType.Welcome, OpeningBalance, user.CreatedAt.AddDays(-65), null);

        foreach (var (daysAgo, status, lines) in Orders)
        {
            if (!lines.All(l => products.ContainsKey(l.Product)))
            {
                continue;
            }

            var totals = pricing.Calculate(lines.Sum(l => products[l.Product].Price * l.Quantity));
            if (totals.Total > wallet.Balance)
            {
                continue;
            }

            var placed = user.CreatedAt.AddDays(-daysAgo);
            var order = new Order
            {
                OrderNumber = OrderService.NewOrderNumber(),
                UserId = user.Id,
                Email = user.Email!,
                Status = status,
                ShippingAddress = CreateAddress(),
                Subtotal = totals.Subtotal,
                Shipping = totals.Shipping,
                Tax = totals.Tax,
                Total = totals.Total,
                AmountPaid = totals.Total,
                PlacedAt = placed,
                UpdatedAt = placed,
            };
            order.Items.AddRange(lines.Select(l => (Product: products[l.Product], l.Quantity)).Select(l =>
            {
                // One that costs nothing extra, because the total above is from the product's own price.
                var option = l.Product.Variants.Where(v => v.IsActive && v.PriceDifference == 0).MinBy(v => v.SortOrder);
                return new OrderItem
                {
                    ProductId = l.Product.Id,
                    ProductName = l.Product.Name,
                    VariantId = option?.Id,
                    VariantName = option?.Name,
                    UnitPrice = l.Product.Price,
                    Quantity = l.Quantity,
                };
            }));
            AddEvents(order);
            db.Orders.Add(order);
            wallet.Balance -= totals.Total;
            Record(WalletTransactionType.Purchase, -totals.Total, placed, order.OrderNumber);
            if (order.Items.Find(i => i.Quantity > 1) is { } spare && status == OrderStatus.Delivered)
            {
                ReturnOne(order, spare);
            }
        }

        db.SavedAddresses.Add(new SavedAddress { UserId = user.Id, Address = CreateAddress(), IsDefault = true });
        foreach (var (name, notify) in Wishes.Where(w => products.ContainsKey(w.Product)))
        {
            var product = products[name];
            db.WishlistItems.Add(new WishlistItem
            {
                UserId = user.Id,
                ProductId = product.Id,
                NotifyWhenBack = notify && product.StockQuantity == 0,
                CreatedAt = user.CreatedAt.AddDays(-3),
            });
        }

        db.ScoreRounds.AddRange(Sessions.Select(s => CreateRound(user, s.DaysAgo, s.Name, s.Distance, s.Face, s.Spread)));

        void ReturnOne(Order order, OrderItem item)
        {
            var at = order.DeliveredAt!.Value.AddDays(2);
            var refund = ReturnService.Refund(order, 0, item.UnitPrice);
            var request = new ReturnRequest
            {
                Reason = "I ordered one too many.",
                Status = ReturnStatus.Approved,
                RefundAmount = refund,
                CreatedAt = at,
                DecidedAt = at.AddDays(1),
            };
            request.Items.Add(new ReturnItem { OrderItem = item, Quantity = 1 });
            order.Returns.Add(request);
            order.AmountRefunded = refund;
            wallet.Balance += refund;
            Record(WalletTransactionType.Refund, refund, at.AddDays(1), order.OrderNumber);
        }

        void Record(WalletTransactionType type, decimal amount, DateTime at, string? orderNumber) =>
            db.WalletTransactions.Add(new WalletTransaction
            {
                UserId = user.Id,
                Type = type,
                Amount = amount,
                BalanceAfter = wallet.Balance,
                CreatedAt = at,
                OrderNumber = orderNumber,
            });
    }
}
