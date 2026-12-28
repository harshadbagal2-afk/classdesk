namespace ClassDesk.Domain.Common;

/// <summary>
/// Utility helpers for integer minor-unit currency calculations (INR paise by default).
/// Floating-point types are never stored in the database for financial values.
/// </summary>
public static class Money
{
    public const string DefaultCurrency = "INR";
    public const long SubunitsPerUnit = 100;

    public static long FromMajor(decimal majorAmount) =>
        checked((long)decimal.Round(majorAmount * SubunitsPerUnit, 0, MidpointRounding.AwayFromZero));

    public static decimal ToMajor(long minorAmount) =>
        minorAmount / (decimal)SubunitsPerUnit;

    public static long ApplyPercentDiscount(long amountMinor, decimal percent)
    {
        if (amountMinor <= 0 || percent <= 0) return 0;
        var boundedPercent = Math.Min(percent, 100m);
        return checked((long)decimal.Round(amountMinor * boundedPercent / 100m, 0, MidpointRounding.AwayFromZero));
    }

    public static string Format(long minorAmount, string currencyCode = DefaultCurrency)
    {
        var major = ToMajor(minorAmount);
        return currencyCode.Equals("INR", StringComparison.OrdinalIgnoreCase)
            ? $"₹{major:N2}"
            : $"{currencyCode} {major:N2}";
    }
}
