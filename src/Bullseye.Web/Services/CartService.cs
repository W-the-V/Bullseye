using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

/// <summary>Who is asking: a signed-in user, or a visitor holding an anonymous cart id.</summary>
public record CartOwner(string? UserId, Guid? AnonymousCartId);

public record CartLine(Product Product, int Quantity, ProductVariant? Variant = null)
{
    public decimal UnitPrice => Product.Price + (Variant?.PriceDifference ?? 0);
    public decimal LineTotal => UnitPrice * Quantity;
    public int Stock => Variant?.StockQuantity ?? Product.StockQuantity;
    public int MaxQuantity => Math.Min(Stock, Cart.MaxQuantityPerLine);

    /// <summary>The product got options after it was put in the cart.</summary>
    public bool NeedsOption => Variant is null && Product.Variants.Any(v => v.IsActive);

    public bool IsOffered => Product.IsActive && Variant is not { IsActive: false } && !NeedsOption && Stock > 0;
    public bool IsAvailable => IsOffered && Stock >= Quantity;
    public string Name => Variant is null ? Product.Name : $"{Product.Name}, {Variant.Name}";
}

/// <param name="Code">The discount code on the cart, whether or not it applies right now.</param>
public record CartSummary(
    Guid? CartId, IReadOnlyList<CartLine> Lines, OrderTotals Totals, string? Code = null, string? CodeProblem = null)
{
    public int ItemCount => Lines.Sum(l => l.Quantity);
    public bool IsEmpty => Lines.Count == 0;
    public bool CanCheckOut => !IsEmpty && Lines.All(l => l.IsAvailable);
}

public record CartChange(bool Succeeded, string Message, Guid? CartId = null);

public class CartService(ApplicationDbContext db, CartPricing pricing)
{
    public async Task<CartSummary> GetAsync(CartOwner owner, CancellationToken ct = default)
    {
        var cart = await FindCart(owner).AsNoTracking()
            .Include(c => c.Items).ThenInclude(i => i.Product).ThenInclude(p => p.Variants)
            .Include(c => c.Items).ThenInclude(i => i.Variant)
            .Include(c => c.DiscountCode)
            .FirstOrDefaultAsync(ct);

        var lines = cart?.Items.OrderBy(i => i.Id).Select(i => new CartLine(i.Product, i.Quantity, i.Variant)).ToList() ?? [];
        var (totals, problem) = await pricing.PriceAsync(lines, cart?.DiscountCode, owner.UserId, ct);
        return new CartSummary(cart?.Id, lines, totals, cart?.DiscountCode?.Code, problem);
    }

    public Task<int> CountAsync(CartOwner owner, CancellationToken ct = default) =>
        FindCart(owner).SelectMany(c => c.Items).SumAsync(i => i.Quantity, ct);

    /// <param name="variantId">Required for a product with options, and refused for one without.</param>
    public async Task<CartChange> AddAsync(
        CartOwner owner, int productId, int quantity, int? variantId = null, CancellationToken ct = default)
    {
        if (quantity is < 1 or > Cart.MaxQuantityPerLine)
        {
            return new CartChange(false, $"Choose a quantity between 1 and {Cart.MaxQuantityPerLine}.");
        }

        var product = await db.Products.AsNoTracking().Include(p => p.Variants.Where(v => v.IsActive))
            .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive, ct);
        if (product is null)
        {
            return new CartChange(false, "That product is no longer available.");
        }

        var variant = product.Variants.FirstOrDefault(v => v.Id == variantId);
        if (variant is null && product.Variants.Count > 0)
        {
            return new CartChange(false, $"Choose an option for {product.Name}.");
        }

        if (variant is null && variantId is not null)
        {
            return new CartChange(false, "That option is no longer available.");
        }

        var line = new CartLine(product, quantity, variant);
        if (line.Stock == 0)
        {
            return new CartChange(false, $"{line.Name} is out of stock.");
        }

        try
        {
            return await AddOnceAsync(owner, line, ct);
        }
        catch (DbUpdateException)
        {
            // A parallel request (double click, second tab) created the same cart or line first.
            db.ChangeTracker.Clear();
            return await AddOnceAsync(owner, line, ct);
        }
    }

    public async Task<CartChange> SetQuantityAsync(
        CartOwner owner, int productId, int quantity, int? variantId = null, CancellationToken ct = default)
    {
        if (quantity is < 1 or > Cart.MaxQuantityPerLine)
        {
            return new CartChange(false, $"Choose a quantity between 1 and {Cart.MaxQuantityPerLine}.");
        }

        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId, ct);
        var variant = await db.ProductVariants.AsNoTracking().FirstOrDefaultAsync(v => v.Id == variantId, ct);
        if (product is not null && new CartLine(product, quantity, variant) is var line && line.Stock < quantity)
        {
            return new CartChange(false, $"Only {line.Stock} of {line.Name} in stock.");
        }

        // A single statement: the line may be removed or checked out by another request at any moment.
        var cartIds = FindCart(owner).Select(c => c.Id);
        var updated = await db.CartItems
            .Where(i => i.ProductId == productId && i.VariantId == variantId && cartIds.Contains(i.CartId))
            .ExecuteUpdateAsync(set => set.SetProperty(i => i.Quantity, quantity), ct);
        if (updated == 0)
        {
            return new CartChange(false, "That item is no longer in your cart.");
        }

        await TouchAsync(owner, ct);
        return new CartChange(true, "Cart updated.");
    }

    public async Task RemoveAsync(CartOwner owner, int productId, int? variantId = null, CancellationToken ct = default)
    {
        var cartIds = FindCart(owner).Select(c => c.Id);
        await db.CartItems
            .Where(i => i.ProductId == productId && i.VariantId == variantId && cartIds.Contains(i.CartId))
            .ExecuteDeleteAsync(ct);
    }

    public async Task<CartChange> ApplyCodeAsync(CartOwner owner, string? text, CancellationToken ct = default)
    {
        var normalized = text?.Trim().ToUpperInvariant() ?? "";
        var code = await db.DiscountCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Code == normalized && c.IsActive, ct);
        if (code is null)
        {
            return new CartChange(false, "We do not know that code. Check the spelling.");
        }

        var updated = await FindCart(owner).ExecuteUpdateAsync(set => set
            .SetProperty(c => c.DiscountCodeId, code.Id)
            .SetProperty(c => c.UpdatedAt, DateTime.UtcNow), ct);
        return updated == 0
            ? new CartChange(false, "Put something in your cart first.")
            : new CartChange(true, $"Code {code.Code} added.");
    }

    public Task RemoveCodeAsync(CartOwner owner, CancellationToken ct = default) =>
        FindCart(owner).ExecuteUpdateAsync(set => set.SetProperty(c => c.DiscountCodeId, (int?)null), ct);

    /// <summary>
    /// Moves a visitor's cart into their account at sign-in. False when some items had sold out.
    /// </summary>
    public Task<bool> MergeAsync(Guid anonymousCartId, string userId) =>
        MergeAsync(new CartOwner(null, anonymousCartId), userId);

    /// <summary>The source may also be the cart of a guest who now signs in.</summary>
    public async Task<bool> MergeAsync(CartOwner from, string userId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var source = FindCart(from);
        var items = await source.AsNoTracking().SelectMany(c => c.Items).ToListAsync();
        var codeId = await source.Select(c => c.DiscountCodeId).FirstOrDefaultAsync();

        // Deleting first claims the cart: a second sign-in with the same cookie finds nothing to copy.
        if (await source.ExecuteDeleteAsync() == 0)
        {
            return true;
        }

        // Lock the account's cart before touching its lines. Otherwise two sign-ins, or a sign-in and a
        // checkout, could each hold a line the other one needs.
        var owner = new CartOwner(userId, null);
        await EnsureCartAsync(owner);
        await TouchAsync(owner, CancellationToken.None);

        if (codeId is not null)
        {
            await FindCart(owner).ExecuteUpdateAsync(set => set.SetProperty(c => c.DiscountCodeId, codeId));
        }

        var complete = true;
        foreach (var item in items)
        {
            complete &= (await AddAsync(owner, item.ProductId, item.Quantity, item.VariantId)).Succeeded;
        }

        await transaction.CommitAsync();
        return complete;
    }

    private async Task EnsureCartAsync(CartOwner owner)
    {
        if (await FindCart(owner).AnyAsync())
        {
            return;
        }

        var cart = new Cart { UserId = owner.UserId };
        db.Carts.Add(cart);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            db.Entry(cart).State = EntityState.Detached; // A parallel request created it first.
        }
    }

    private async Task<CartChange> AddOnceAsync(CartOwner owner, CartLine add, CancellationToken ct)
    {
        var (quantity, productId, variantId) = (add.Quantity, add.Product.Id, add.Variant?.Id);
        var cart = await FindCart(owner).AsNoTracking().FirstOrDefaultAsync(ct);
        if (cart is null)
        {
            cart = new Cart { UserId = owner.UserId };
            db.Carts.Add(cart);
            await db.SaveChangesAsync(ct);
        }

        var max = add.MaxQuantity;
        var line = db.CartItems.Where(i => i.CartId == cart.Id && i.ProductId == productId && i.VariantId == variantId);
        var requested = quantity + await line.Select(i => i.Quantity).FirstOrDefaultAsync(ct); // For the message only.

        // Added in the database, so two clicks at once count twice.
        var updated = await line.ExecuteUpdateAsync(
            set => set.SetProperty(i => i.Quantity, i => i.Quantity + quantity > max ? max : i.Quantity + quantity), ct);
        if (updated == 0)
        {
            db.CartItems.Add(new CartItem
            {
                CartId = cart.Id,
                ProductId = productId,
                VariantId = variantId,
                Quantity = Math.Min(quantity, max),
            });
            await db.SaveChangesAsync(ct);
        }

        await TouchAsync(owner, ct);
        return requested > max
            ? new CartChange(true, $"Your cart now holds {max} of {add.Name}, the most you can order.", cart.Id)
            : new CartChange(true, $"{add.Name} added to your cart.", cart.Id);
    }

    /// <summary>Keeps a cart in use from being cleaned up.</summary>
    private Task TouchAsync(CartOwner owner, CancellationToken ct) =>
        FindCart(owner).ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, DateTime.UtcNow), ct);

    private IQueryable<Cart> FindCart(CartOwner owner) => owner switch
    {
        { UserId: { } userId } => db.Carts.Where(c => c.UserId == userId),
        // The UserId check stops a cookie from addressing a cart that belongs to an account.
        { AnonymousCartId: { } id } => db.Carts.Where(c => c.Id == id && c.UserId == null),
        _ => db.Carts.Where(_ => false),
    };
}
