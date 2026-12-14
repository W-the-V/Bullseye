using Bullseye.Web.Domain;
using Bullseye.Web.Services;

namespace Bullseye.UnitTests;

public sealed class WalletServiceTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly string _userId;

    public WalletServiceTests() => _userId = _db.AddUser();

    public void Dispose() => _db.Dispose();

    private Task<decimal> BalanceAsync() => _db.CreateWalletService().GetBalanceAsync(_userId);

    private async Task<IReadOnlyList<WalletTransaction>> HistoryAsync() =>
        (await _db.CreateWalletService().GetHistoryAsync(_userId, 1)).Items;

    [Fact]
    public async Task A_new_customer_starts_with_the_welcome_gift_once()
    {
        Assert.Equal(TestDatabase.StartingBalance, await BalanceAsync());
        Assert.Equal(TestDatabase.StartingBalance, await BalanceAsync());

        Assert.Equal(WalletTransactionType.Welcome, Assert.Single(await HistoryAsync()).Type);
    }

    [Fact]
    public async Task Added_funds_show_in_the_balance_and_the_history()
    {
        Assert.True((await _db.CreateWalletService().AddFundsAsync(_userId, 250.50m)).Succeeded);

        Assert.Equal(TestDatabase.StartingBalance + 250.50m, await BalanceAsync());
        var newest = (await HistoryAsync())[0];
        Assert.Equal((WalletTransactionType.Added, 250.50m, TestDatabase.StartingBalance + 250.50m),
            (newest.Type, newest.Amount, newest.BalanceAfter));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.005)]
    [InlineData(1000000)]
    public async Task Unusable_amounts_change_nothing(double amount)
    {
        Assert.False((await _db.CreateWalletService().AddFundsAsync(_userId, (decimal)amount)).Succeeded);

        Assert.Equal(TestDatabase.StartingBalance, await BalanceAsync());
    }

    [Fact]
    public async Task The_balance_can_be_edited_down_to_zero()
    {
        var result = await _db.CreateWalletService().SetBalanceAsync(_userId, 0, TestDatabase.StartingBalance);

        Assert.True(result.Succeeded);
        Assert.Equal(0, await BalanceAsync());
        var newest = (await HistoryAsync())[0];
        Assert.Equal((WalletTransactionType.Adjusted, -TestDatabase.StartingBalance), (newest.Type, newest.Amount));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(1000000.01)]
    public async Task A_balance_outside_the_limits_is_refused(double balance)
    {
        var result = await _db.CreateWalletService().SetBalanceAsync(_userId, (decimal)balance, TestDatabase.StartingBalance);

        Assert.False(result.Succeeded);
        Assert.Equal(TestDatabase.StartingBalance, await BalanceAsync());
    }

    [Fact]
    public async Task An_edit_based_on_an_outdated_balance_is_refused()
    {
        await _db.CreateWalletService().AddFundsAsync(_userId, 10m);

        Assert.False((await _db.CreateWalletService().SetBalanceAsync(_userId, 5m, TestDatabase.StartingBalance)).Succeeded);
        Assert.Equal(TestDatabase.StartingBalance + 10m, await BalanceAsync());
    }

    [Fact]
    public async Task Payments_outside_an_order_transaction_are_a_programming_error() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _db.CreateWalletService().PayAsync(_userId, 1m, "BE-X", CancellationToken.None));

    [Fact]
    public async Task History_is_paged_and_pages_out_of_range_are_corrected()
    {
        for (var i = 0; i < WalletService.HistoryPageSize; i++)
        {
            await _db.CreateWalletService().AddFundsAsync(_userId, 1m);
        }

        var last = await _db.CreateWalletService().GetHistoryAsync(_userId, 99);

        Assert.Equal((2, 2), (last.Page, last.TotalPages));
        Assert.Equal(WalletTransactionType.Welcome, Assert.Single(last.Items).Type);
    }

    [Fact]
    public void Prices_use_the_store_currency()
    {
        Assert.Equal("B$1,234.50", StoreCurrency.Format(1234.5m));
        Assert.Equal("-B$3.00", StoreCurrency.Format(-3m));
    }
}
