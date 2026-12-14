using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.Web.Data;

/// <summary>
/// Past orders for the authors of the sample reviews. They make most reviews a verified purchase, and
/// give "bought together" and the admin charts something to show.
/// </summary>
public static class SeedOrders
{
    private static readonly (string City, string State, string Zip)[] Towns =
    [
        ("Denver", "CO", "80202"), ("Madison", "WI", "53703"), ("Boise", "ID", "83702"), ("Asheville", "NC", "28801"),
        ("Portland", "OR", "97205"), ("Duluth", "MN", "55802"), ("Burlington", "VT", "05401"), ("Tulsa", "OK", "74103"),
    ];

    /// <param name="reviews">Of the sample reviewers only, with their user and product loaded.</param>
    public static IEnumerable<Order> Create(IEnumerable<Review> reviews, PricingCalculator pricing)
    {
        var random = new Random(20260601); // The same orders every time.
        foreach (var byAuthor in reviews.GroupBy(r => r.UserId).OrderBy(g => g.First().User.UserName))
        {
            // Three in ten wrote about something they bought elsewhere.
            var bought = byAuthor.OrderBy(r => r.CreatedAt).ThenBy(r => r.ProductId).Where(_ => random.NextDouble() < 0.7).ToList();
            while (bought.Count > 0)
            {
                var together = bought.Take(random.Next(1, 4)).ToList();
                bought.RemoveRange(0, together.Count);
                yield return CreateOrder(together, random, pricing);
            }
        }
    }

    private static Order CreateOrder(List<Review> reviews, Random random, PricingCalculator pricing)
    {
        var user = reviews[0].User;
        var delivered = reviews[0].CreatedAt.AddDays(-random.Next(2, 15)).AddHours(-random.Next(0, 12));
        var placed = delivered.AddDays(-random.Next(3, 6)).AddHours(-random.Next(1, 20));
        var town = Towns[random.Next(Towns.Length)];
        var items = reviews.Select(review =>
        {
            var options = review.Product.Variants.Where(v => v.IsActive).OrderBy(v => v.SortOrder).ToList();
            var option = options.Count > 0 ? options[random.Next(options.Count)] : null;
            return new OrderItem
            {
                ProductId = review.ProductId,
                ProductName = review.Product.Name,
                VariantId = option?.Id,
                VariantName = option?.Name,
                UnitPrice = review.Product.Price + (option?.PriceDifference ?? 0),
                Quantity = review.Product.Price < 40 && random.Next(4) == 0 ? 2 : 1,
            };
        }).ToList();
        var totals = pricing.Calculate(items.Sum(i => i.LineTotal));

        var order = new Order
        {
            OrderNumber = OrderService.NewOrderNumber(),
            UserId = user.Id,
            Email = user.Email!,
            Status = OrderStatus.Delivered,
            ShippingAddress = new ShippingAddress
            {
                FullName = $"{user.FirstName} {user.LastName}",
                Line1 = $"{random.Next(1, 900)} Sample Street",
                City = town.City,
                State = town.State,
                PostalCode = town.Zip,
            },
            Subtotal = totals.Subtotal,
            Shipping = totals.Shipping,
            Tax = totals.Tax,
            Total = totals.Total,
            AmountPaid = totals.Total,
            PlacedAt = placed,
            UpdatedAt = delivered,
            DeliveredAt = delivered,
            TrackingNumber = $"DEMO{random.NextInt64(1_000_000_000_000):D12}",
        };
        order.Items.AddRange(items);
        order.Events.AddRange(
        [
            new() { Status = OrderStatus.Pending, At = placed },
            new() { Status = OrderStatus.Processing, At = placed.AddHours(5) },
            new() { Status = OrderStatus.Shipped, At = placed.AddDays(1) },
            new() { Status = OrderStatus.Delivered, At = delivered },
        ]);
        return order;
    }
}
