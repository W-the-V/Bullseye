using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class OrderServiceTests : IDisposable
{
    private static ShippingAddress NewAddress() => new()
    {
        FullName = "Robin Archer",
        Line1 = "1 Range Road",
        City = "Denver",
        State = "CO",
        PostalCode = "80202",
    };

    private readonly TestDatabase _db = new();
    private readonly string _userId;

    public OrderServiceTests() => _userId = _db.AddUser();

    public void Dispose() => _db.Dispose();

    private CartOwner Owner => new(_userId, null);

    private Task AddToCartAsync(Product product, int quantity) =>
        _db.CreateCartService().AddAsync(Owner, product.Id, quantity);

    private async Task<CheckoutResult> PlaceAsync(decimal? expectedTotal = null) =>
        await _db.CreateOrderService().PlaceOrderAsync(_userId, "robin@example.com", NewAddress(), expectedTotal
            ?? (await _db.CreateCartService().GetAsync(Owner)).Totals.Total);

    [Fact]
    public async Task Placing_an_order_takes_stock_and_empties_the_cart()
    {
        var bow = _db.AddProduct("Bow", 40m, stock: 5);
        await AddToCartAsync(bow, 2);

        var result = await PlaceAsync();

        Assert.Equal(CheckoutError.None, result.Error);
        Assert.Equal(98m, result.Order!.Total); // 80 + 10 shipping + 8 tax
        Assert.Equal(3, _db.StockOf(bow.Id));
        Assert.True((await _db.CreateCartService().GetAsync(Owner)).IsEmpty);
    }

    [Fact]
    public async Task An_order_is_paid_from_the_balance()
    {
        await AddToCartAsync(_db.AddProduct("Bow", 40m), 2);

        var order = (await PlaceAsync()).Order!;

        Assert.Equal(98m, order.AmountPaid);
        Assert.Equal(TestDatabase.StartingBalance - 98m, await _db.CreateWalletService().GetBalanceAsync(_userId));
        var payment = (await _db.CreateWalletService().GetHistoryAsync(_userId, 1)).Items[0];
        Assert.Equal((WalletTransactionType.Purchase, -98m, order.OrderNumber), (payment.Type, payment.Amount, payment.OrderNumber));
    }

    [Fact]
    public async Task An_order_the_customer_cannot_afford_changes_nothing()
    {
        var bow = _db.AddProduct("Bow", 400m, stock: 5);
        await AddToCartAsync(bow, 2);

        Assert.Equal(CheckoutError.InsufficientFunds, (await PlaceAsync()).Error);

        Assert.Equal(5, _db.StockOf(bow.Id));
        Assert.Equal(2, await _db.CreateCartService().CountAsync(Owner));
        Assert.Equal(TestDatabase.StartingBalance, await _db.CreateWalletService().GetBalanceAsync(_userId));
    }

    [Fact]
    public async Task The_whole_balance_can_be_spent()
    {
        await AddToCartAsync(_db.AddProduct("Bow", 250m), 1);
        await _db.CreateWalletService().SetBalanceAsync(_userId, 275m, TestDatabase.StartingBalance);

        Assert.Equal(CheckoutError.None, (await PlaceAsync()).Error);
        Assert.Equal(0, await _db.CreateWalletService().GetBalanceAsync(_userId));
    }

    [Fact]
    public async Task Cancelling_an_order_refunds_it_once()
    {
        await AddToCartAsync(_db.AddProduct("Bow", 40m), 1);
        var order = (await PlaceAsync()).Order!;

        Assert.True(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));
        Assert.False(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));

        Assert.Equal(TestDatabase.StartingBalance, await _db.CreateWalletService().GetBalanceAsync(_userId));
    }

    [Fact]
    public async Task An_empty_cart_cannot_be_ordered() =>
        Assert.Equal(CheckoutError.EmptyCart, (await PlaceAsync(0)).Error);

    [Fact]
    public async Task One_unavailable_item_rolls_everything_back()
    {
        var bow = _db.AddProduct("Bow", stock: 5);
        var arrow = _db.AddProduct("Arrow", stock: 5);
        await AddToCartAsync(bow, 1);
        await AddToCartAsync(arrow, 5);
        _db.UpdateProduct(arrow.Id, p => p.StockQuantity = 4);

        var result = await PlaceAsync();

        Assert.Equal(CheckoutError.ItemUnavailable, result.Error);
        Assert.Equal(5, _db.StockOf(bow.Id));
        Assert.Equal(6, await _db.CreateCartService().CountAsync(Owner));
        Assert.Empty((await _db.CreateOrderService().GetForUserAsync(_userId)).Items);
    }

    [Fact]
    public async Task A_price_change_after_the_customer_saw_the_total_stops_the_order()
    {
        var bow = _db.AddProduct("Bow", 40m);
        await AddToCartAsync(bow, 1);
        var seen = (await _db.CreateCartService().GetAsync(Owner)).Totals.Total;
        _db.UpdateProduct(bow.Id, p => p.Price = 45m);

        Assert.Equal(CheckoutError.TotalChanged, (await PlaceAsync(seen)).Error);
        Assert.Equal(10, _db.StockOf(bow.Id));
    }

    [Fact]
    public async Task Orders_keep_the_name_and_price_they_were_placed_with()
    {
        var bow = _db.AddProduct("Bow", 40m);
        await AddToCartAsync(bow, 1);
        var order = (await PlaceAsync()).Order!;

        _db.UpdateProduct(bow.Id, p => { p.Name = "Renamed"; p.Price = 99m; });

        var item = Assert.Single((await _db.CreateOrderService().FindForUserAsync(_userId, order.OrderNumber))!.Items);
        Assert.Equal("Bow", item.ProductName);
        Assert.Equal(40m, item.UnitPrice);
    }

    [Fact]
    public async Task Customers_cannot_see_or_cancel_each_others_orders()
    {
        await AddToCartAsync(_db.AddProduct("Bow"), 1);
        var order = (await PlaceAsync()).Order!;
        var stranger = _db.AddUser("stranger@example.com");

        Assert.Null(await _db.CreateOrderService().FindForUserAsync(stranger, order.OrderNumber));
        Assert.False(await _db.CreateOrderService().CancelByCustomerAsync(stranger, order.OrderNumber));
    }

    [Fact]
    public async Task Order_numbers_are_found_in_any_letter_case()
    {
        await AddToCartAsync(_db.AddProduct("Bow"), 1);
        var order = (await PlaceAsync()).Order!;

        Assert.NotNull(await _db.CreateOrderService().FindForUserAsync(_userId, order.OrderNumber.ToLowerInvariant()));
    }

    [Fact]
    public async Task Cancelling_returns_stock_exactly_once()
    {
        var bow = _db.AddProduct("Bow", stock: 5);
        await AddToCartAsync(bow, 2);
        var order = (await PlaceAsync()).Order!;

        Assert.True(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));
        Assert.False(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));
        // A second request that read the order before the first cancel finished.
        Assert.False(await _db.CreateOrderService().ChangeStatusAsync(order, OrderStatus.Cancelled));

        Assert.Equal(5, _db.StockOf(bow.Id));
    }

    [Fact]
    public async Task A_customer_cannot_cancel_once_processing_has_started()
    {
        await AddToCartAsync(_db.AddProduct("Bow"), 1);
        var order = (await PlaceAsync()).Order!;
        Assert.True(await _db.CreateOrderService().ChangeStatusAsync(order, OrderStatus.Processing));

        Assert.False(await _db.CreateOrderService().CancelByCustomerAsync(_userId, order.OrderNumber));
    }
}
