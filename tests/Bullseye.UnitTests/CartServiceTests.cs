using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class CartServiceTests : IDisposable
{
    private static readonly CartOwner Visitor = new(null, null);
    private readonly TestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    private async Task<CartOwner> VisitorWithAsync(Product product, int quantity)
    {
        var result = await _db.CreateCartService().AddAsync(Visitor, product.Id, quantity);
        return new CartOwner(null, result.CartId);
    }

    [Fact]
    public async Task Adding_the_same_product_twice_raises_the_quantity()
    {
        var bow = _db.AddProduct("Bow", 30m);
        var owner = await VisitorWithAsync(bow, 1);

        await _db.CreateCartService().AddAsync(owner, bow.Id, 2);

        var cart = await _db.CreateCartService().GetAsync(owner);
        Assert.Equal(3, Assert.Single(cart.Lines).Quantity);
        Assert.Equal(90m, cart.Totals.Subtotal);
    }

    [Fact]
    public async Task Quantity_is_capped_at_stock_and_says_so()
    {
        var bow = _db.AddProduct("Bow", stock: 3);

        var result = await _db.CreateCartService().AddAsync(Visitor, bow.Id, 5);

        Assert.True(result.Succeeded);
        Assert.Contains("holds 3", result.Message);
        Assert.Equal(3, await _db.CreateCartService().CountAsync(new CartOwner(null, result.CartId)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(Cart.MaxQuantityPerLine + 1)]
    public async Task Invalid_quantities_are_rejected(int quantity)
    {
        var bow = _db.AddProduct("Bow", stock: 100);
        var owner = await VisitorWithAsync(bow, 2);

        Assert.False((await _db.CreateCartService().AddAsync(owner, bow.Id, quantity)).Succeeded);
        Assert.False((await _db.CreateCartService().SetQuantityAsync(owner, bow.Id, quantity)).Succeeded);
        Assert.Equal(2, await _db.CreateCartService().CountAsync(owner));
    }

    [Fact]
    public async Task Hidden_and_sold_out_products_cannot_be_added()
    {
        var hidden = _db.AddProduct("Hidden", configure: p => p.IsActive = false);
        var soldOut = _db.AddProduct("Sold out", stock: 0);

        Assert.False((await _db.CreateCartService().AddAsync(Visitor, hidden.Id, 1)).Succeeded);
        Assert.False((await _db.CreateCartService().AddAsync(Visitor, soldOut.Id, 1)).Succeeded);
    }

    [Fact]
    public async Task Setting_more_than_stock_is_refused()
    {
        var bow = _db.AddProduct("Bow", stock: 3);
        var owner = await VisitorWithAsync(bow, 1);

        Assert.False((await _db.CreateCartService().SetQuantityAsync(owner, bow.Id, 4)).Succeeded);
        Assert.Equal(1, await _db.CreateCartService().CountAsync(owner));
    }

    [Fact]
    public async Task Removing_takes_out_only_that_product_from_only_that_cart()
    {
        var bow = _db.AddProduct("Bow");
        var arrow = _db.AddProduct("Arrow");
        var owner = await VisitorWithAsync(bow, 1);
        await _db.CreateCartService().AddAsync(owner, arrow.Id, 1);
        var other = await VisitorWithAsync(bow, 1);

        await _db.CreateCartService().RemoveAsync(owner, bow.Id);

        Assert.Equal("Arrow", Assert.Single((await _db.CreateCartService().GetAsync(owner)).Lines).Product.Name);
        Assert.Equal(1, await _db.CreateCartService().CountAsync(other));
    }

    [Fact]
    public async Task A_visitor_cannot_open_an_account_cart_by_its_id()
    {
        var bow = _db.AddProduct("Bow");
        var user = new CartOwner(_db.AddUser(), null);
        var result = await _db.CreateCartService().AddAsync(user, bow.Id, 1);

        Assert.True((await _db.CreateCartService().GetAsync(new CartOwner(null, result.CartId))).IsEmpty);
    }

    [Fact]
    public async Task Merging_adds_to_the_account_cart_and_deletes_the_visitor_cart()
    {
        var bow = _db.AddProduct("Bow");
        var arrow = _db.AddProduct("Arrow");
        var user = new CartOwner(_db.AddUser(), null);
        await _db.CreateCartService().AddAsync(user, bow.Id, 1);
        var visitor = await VisitorWithAsync(bow, 2);
        await _db.CreateCartService().AddAsync(visitor, arrow.Id, 1);

        await _db.CreateCartService().MergeAsync(visitor.AnonymousCartId!.Value, user.UserId!);

        var cart = await _db.CreateCartService().GetAsync(user);
        Assert.Equal(3, cart.Lines.Single(l => l.Product.Name == "Bow").Quantity);
        Assert.Equal(4, cart.ItemCount);
        Assert.True((await _db.CreateCartService().GetAsync(visitor)).IsEmpty);
    }

    [Fact]
    public async Task Checkout_is_blocked_when_stock_drops_below_the_cart()
    {
        var bow = _db.AddProduct("Bow", stock: 5);
        var owner = await VisitorWithAsync(bow, 4);
        Assert.True((await _db.CreateCartService().GetAsync(owner)).CanCheckOut);

        _db.UpdateProduct(bow.Id, p => p.StockQuantity = 3);

        Assert.False((await _db.CreateCartService().GetAsync(owner)).CanCheckOut);
    }
}
