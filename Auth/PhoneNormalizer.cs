namespace TayinSepeti.Hangfire.Auth;

public static class PhoneNormalizer
{
    /// <summary>
    /// Normalizes Turkish mobile phone numbers identically to tayin-api AuthService:
    /// strips non-digits, removes leading country/trunk prefixes (0090 / 90 / 0), keeps 10 digits.
    /// </summary>
    public static string Normalize(string raw)
    {
        var digits = new string(raw.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("0090", StringComparison.Ordinal) && digits.Length >= 14)
        {
            digits = digits[4..];
        }
        else if (digits.StartsWith("90", StringComparison.Ordinal) && digits.Length >= 11)
        {
            digits = digits[2..];
        }

        digits = digits.TrimStart('0');
        return digits.Length > 10 ? digits[..10] : digits;
    }
}
