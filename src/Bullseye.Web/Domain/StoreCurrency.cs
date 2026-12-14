using System.Globalization;

namespace Bullseye.Web.Domain;

/// <summary>
/// The store's pretend money. Requests run under <see cref="Culture"/>, so <c>ToString("C")</c> gives
/// "B$12.50" everywhere in the views.
/// </summary>
public static class StoreCurrency
{
    public const string Name = "Bullseye Bucks";
    public const string Symbol = "B$";

    public static CultureInfo Culture { get; } = Create();

    public static string Format(decimal amount) => amount.ToString("C", Culture);

    private static CultureInfo Create()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        culture.NumberFormat.CurrencySymbol = Symbol;
        culture.NumberFormat.CurrencyNegativePattern = 1; // -B$12.50
        return CultureInfo.ReadOnly(culture);
    }
}
