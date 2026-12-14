using Bullseye.Web.Domain;
using Bullseye.Web.Options;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class FulfillmentTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _userId;

    public FulfillmentTests() => _userId = _db.AddUser();

    public void Dispose() => _db.Dispose();

    private async Task<Order> DeliverAsync(Product product, int quantity)
    {
        var owner = new CartOwner(_userId, null);
        await _db.CreateCartService().AddAsync(owner, product.Id, quantity);
        var total = (await _db.CreateCartService().GetAsync(owner)).Totals.Total;
        var order = (await _db.CreateOrderService().PlaceOrderAsync(_userId, "robin@example.com",
            new() { FullName = "R", Line1 = "L", City = "C", State = "CO", PostalCode = "80202" }, total)).Order!;
        foreach (var status in new[] { OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered })
        {
            Assert.True(await _db.CreateOrderService().ChangeStatusAsync(await FindAsync(order.OrderNumber), status));
        }

        return await FindAsync(order.OrderNumber);
    }

    private async Task<Order> FindAsync(string number) => (await _db.CreateOrderService().FindAnyAsync(number))!;

    private Task<string?> AskAsync(Order order, int quantity) => _db.CreateReturnService()
        .RequestAsync(_userId, order.OrderNumber, new Dictionary<int, int> { [order.Items[0].Id] = quantity }, "Too long");

    private int LastReturn() => _db.Query(db => db.ReturnRequests.Max(r => r.Id));

    [Fact]
    public async Task An_order_keeps_a_timeline_and_sends_an_email_for_the_steps_that_matter()
    {
        var order = await DeliverAsync(_db.AddProduct("Bow"), 1);

        Assert.Equal([OrderStatus.Pending, OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered], order.Events.OrderBy(e => e.Id).Select(e => e.Status));
        Assert.NotNull(order.TrackingNumber);
        Assert.NotNull(order.DeliveredAt);
        Assert.Equal(["Pending", "Processing", "Shipped", "Delivered"], _db.Emails);
    }

    [Fact]
    public async Task Returning_in_parts_refunds_exactly_what_the_goods_cost()
    {
        var bow = _db.AddProduct("Bow", 33.33m, stock: 3);
        var order = await DeliverAsync(bow, 3);
        var before = await _db.CreateWalletService().GetBalanceAsync(_userId);

        foreach (var _ in Enumerable.Range(0, 3))
        {
            Assert.Null(await AskAsync(order, 1));
            Assert.True(await _db.CreateReturnService().DecideAsync(LastReturn(), approve: true));
        }

        Assert.NotNull(await AskAsync(order, 1));
        Assert.Equal(before + order.Total - order.Shipping, await _db.CreateWalletService().GetBalanceAsync(_userId));
        Assert.Equal(3, _db.StockOf(bow.Id));
    }

    [Fact]
    public async Task A_declined_return_pays_nothing_and_can_be_asked_again()
    {
        var order = await DeliverAsync(_db.AddProduct("Bow", 50m), 1);
        var before = await _db.CreateWalletService().GetBalanceAsync(_userId);
        Assert.Null(await AskAsync(order, 1));
        Assert.NotNull(await AskAsync(order, 1)); // The first request is still open.

        Assert.True(await _db.CreateReturnService().DecideAsync(LastReturn(), approve: false));
        Assert.False(await _db.CreateReturnService().DecideAsync(LastReturn(), approve: true));

        Assert.Equal(before, await _db.CreateWalletService().GetBalanceAsync(_userId));
        Assert.Null(await AskAsync(order, 1));
        Assert.Contains("Return declined", _db.Emails);
    }

    [Fact]
    public async Task Only_your_own_orders_of_the_last_30_days_can_be_returned()
    {
        var order = await DeliverAsync(_db.AddProduct("Bow", 50m), 1);
        var wanted = new Dictionary<int, int> { [order.Items[0].Id] = 1 };

        Assert.NotNull(await _db.CreateReturnService().RequestAsync(_db.AddUser("other@example.com"), order.OrderNumber, wanted, "Mine now"));
        Assert.False(ReturnService.IsOpenFor(order, DateTime.UtcNow.AddDays(31)));
        Assert.True(ReturnService.IsOpenFor(order, DateTime.UtcNow.AddDays(29)));
    }

    [Fact]
    public async Task The_automatic_warehouse_takes_one_step_at_a_time()
    {
        var owner = new CartOwner(_userId, null);
        await _db.CreateCartService().AddAsync(owner, _db.AddProduct("Bow").Id, 1);
        var order = (await _db.CreateOrderService().PlaceOrderAsync(_userId, "robin@example.com",
            new() { FullName = "R", Line1 = "L", City = "C", State = "CO", PostalCode = "80202" },
            (await _db.CreateCartService().GetAsync(owner)).Totals.Total)).Order!;
        Task RunAsync(bool on, int minutes) => new FulfillmentService(
                _db.CreateContext(), _db.CreateOrderService(), _db.CreateReturnService(),
                Microsoft.Extensions.Options.Options.Create(new FulfillmentOptions { Automatic = on }),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<FulfillmentService>.Instance)
            .AdvanceAsync(DateTime.UtcNow.AddMinutes(minutes), default);

        await RunAsync(false, 60);
        Assert.Equal(OrderStatus.Pending, (await FindAsync(order.OrderNumber)).Status);
        await RunAsync(true, 1);
        Assert.Equal(OrderStatus.Pending, (await FindAsync(order.OrderNumber)).Status);
        foreach (var status in new[] { OrderStatus.Processing, OrderStatus.Shipped, OrderStatus.Delivered })
        {
            await RunAsync(true, 60);
            Assert.Equal(status, (await FindAsync(order.OrderNumber)).Status);
        }
    }
}
