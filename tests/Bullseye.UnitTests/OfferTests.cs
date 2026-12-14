using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

/// <summary>Options, packages, discount codes and gift cards. Shipping is 10 below 100, and tax 10%.</summary>
public sealed class OfferTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _userId;

    public OfferTests() => _userId = _db.AddUser();

    public void Dispose() => _db.Dispose();

    private CartOwner Owner => new(_userId, null);

    private Product AddWithOptions(string name = "Bow", params (string Name, decimal Extra, int Stock)[] options) =>
        _db.AddProduct(name, 40m, options.Sum(o => o.Stock), p => p.Variants.AddRange(options.Select((o, i) =>
            new ProductVariant { Name = o.Name, PriceDifference = o.Extra, StockQuantity = o.Stock, SortOrder = i })));

    private Task<CartChange> AddAsync(Product product, int quantity = 1, int option = -1) =>
        _db.CreateCartService().AddAsync(Owner, product.Id, quantity, option < 0 ? null : product.Variants[option].Id);

    private async Task<CheckoutResult> PlaceAsync() => await _db.CreateOrderService().PlaceOrderAsync(
        _userId, "robin@example.com",
        new() { FullName = "R", Line1 = "L", City = "C", State = "CO", PostalCode = "80202" },
        (await _db.CreateCartService().GetAsync(Owner)).Totals.Total);

    private int StockOfOption(int id) => _db.Query(db => db.ProductVariants.Single(v => v.Id == id).StockQuantity);

    [Fact]
    public async Task A_product_with_options_needs_one_of_its_own()
    {
        var bow = AddWithOptions("Bow", ("30 lb", 0, 5));
        var other = AddWithOptions("Other", ("40 lb", 0, 5));

        Assert.False((await AddAsync(bow)).Succeeded);
        Assert.False((await _db.CreateCartService().AddAsync(Owner, bow.Id, 1, other.Variants[0].Id)).Succeeded);
        Assert.True((await AddAsync(bow, 1, 0)).Succeeded);
    }

    [Fact]
    public async Task Each_option_is_its_own_cart_line_with_its_own_price_and_stock()
    {
        var bow = AddWithOptions("Bow", ("30 lb", 0, 5), ("40 lb", 10, 2));
        await AddAsync(bow, 1, 0);
        await AddAsync(bow, 1, 1);
        Assert.False((await _db.CreateCartService().SetQuantityAsync(Owner, bow.Id, 3, bow.Variants[1].Id)).Succeeded);

        var cart = await _db.CreateCartService().GetAsync(Owner);

        Assert.Equal([40m, 50m], cart.Lines.Select(l => l.UnitPrice).Order());
        Assert.Equal(90m, cart.Totals.Subtotal);
    }

    [Fact]
    public async Task Ordering_and_cancelling_move_the_stock_of_the_option_and_the_product_together()
    {
        var bow = AddWithOptions("Bow", ("30 lb", 0, 5), ("40 lb", 10, 2));
        await AddAsync(bow, 2, 1);

        var order = (await PlaceAsync()).Order!;
        Assert.Equal((5, 0), (_db.StockOf(bow.Id), StockOfOption(bow.Variants[1].Id)));
        Assert.Equal("40 lb", order.Items.Single().VariantName);

        Assert.True(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));
        Assert.Equal((7, 2), (_db.StockOf(bow.Id), StockOfOption(bow.Variants[1].Id)));
    }

    [Fact]
    public async Task A_package_takes_its_percentage_off_every_complete_set()
    {
        var bow = _db.AddProduct("Bow", 100m);
        var tab = _db.AddProduct("Tab", 20m);
        _db.Add(new Bundle { Name = "Set", Description = "x", PercentOff = 10, Items = { new() { ProductId = bow.Id }, new() { ProductId = tab.Id } } });
        await AddAsync(bow, 2);
        Assert.Equal(0, (await _db.CreateCartService().GetAsync(Owner)).Totals.BundleDiscount);

        await AddAsync(tab);

        Assert.Equal(12m, (await _db.CreateCartService().GetAsync(Owner)).Totals.BundleDiscount);
    }

    [Theory]
    [InlineData(10, null, 8)]
    [InlineData(null, 25, 25)]
    [InlineData(null, 500, 80)]
    public async Task A_code_takes_a_share_or_an_amount_off_the_goods(int? percent, int? amount, decimal discount)
    {
        _db.Add(new DiscountCode { Code = "SAVE", Percent = percent, Amount = amount });
        await AddAsync(_db.AddProduct("Bow", 40m), 2);

        Assert.True((await _db.CreateCartService().ApplyCodeAsync(Owner, " save ")).Succeeded);

        var totals = (await _db.CreateCartService().GetAsync(Owner)).Totals;
        Assert.Equal(discount, totals.CodeDiscount);
        Assert.Equal((80 - discount) * 1.1m + 10, totals.Total);
        Assert.Equal(totals.Total, (await PlaceAsync()).Order!.AmountPaid);
    }

    [Fact]
    public async Task Codes_that_are_off_expired_too_small_or_used_up_take_nothing_off()
    {
        _db.Add(
            new DiscountCode { Code = "OFF", Percent = 10, IsActive = false },
            new DiscountCode { Code = "OLD", Percent = 10, EndsAt = DateTime.UtcNow.AddMinutes(-1) },
            new DiscountCode { Code = "SOON", Percent = 10, StartsAt = DateTime.UtcNow.AddDays(1) },
            new DiscountCode { Code = "BIG", Percent = 10, MinimumSubtotal = 1000 },
            new DiscountCode { Code = "ONCE", Percent = 10, UsesPerCustomer = 1 });
        var bow = _db.AddProduct("Bow", 40m);
        await AddAsync(bow);
        Assert.False((await _db.CreateCartService().ApplyCodeAsync(Owner, "OFF")).Succeeded);
        Assert.False((await _db.CreateCartService().ApplyCodeAsync(Owner, "NONE")).Succeeded);
        foreach (var code in new[] { "OLD", "SOON", "BIG" })
        {
            await _db.CreateCartService().ApplyCodeAsync(Owner, code);
            var cart = await _db.CreateCartService().GetAsync(Owner);
            Assert.Equal(0, cart.Totals.CodeDiscount);
            Assert.Contains(code, cart.CodeProblem);
        }

        Assert.True((await _db.CreateCartService().ApplyCodeAsync(Owner, "ONCE")).Succeeded);
        Assert.Equal("ONCE", (await PlaceAsync()).Order!.DiscountCode);
        await AddAsync(bow);
        await _db.CreateCartService().ApplyCodeAsync(Owner, "ONCE");
        Assert.Null((await PlaceAsync()).Order!.DiscountCode);
    }

    [Fact]
    public async Task A_gift_card_moves_money_once()
    {
        var friend = _db.AddUser("friend@example.com");

        Assert.True((await _db.CreateGiftCardService().BuyAsync(_userId, 50m)).Succeeded);
        var code = (await _db.CreateGiftCardService().GetBoughtAsync(_userId)).Single().Code;
        Assert.True((await _db.CreateGiftCardService().RedeemAsync(friend, code.ToLowerInvariant().Replace("-", " "))).Succeeded);
        Assert.False((await _db.CreateGiftCardService().RedeemAsync(friend, code)).Succeeded);

        Assert.Equal(TestDatabase.StartingBalance - 50, await _db.CreateWalletService().GetBalanceAsync(_userId));
        Assert.Equal(TestDatabase.StartingBalance + 50, await _db.CreateWalletService().GetBalanceAsync(friend));
    }

    [Theory]
    [InlineData(4.99)]
    [InlineData(10.005)]
    [InlineData(1000.01)]
    [InlineData(900)] // More than the balance.
    public async Task A_gift_card_that_is_not_allowed_or_affordable_is_not_sold(decimal amount)
    {
        Assert.False((await _db.CreateGiftCardService().BuyAsync(_userId, amount)).Succeeded);
        Assert.Empty(await _db.CreateGiftCardService().GetBoughtAsync(_userId));
        Assert.Equal(TestDatabase.StartingBalance, await _db.CreateWalletService().GetBalanceAsync(_userId));
    }
}
