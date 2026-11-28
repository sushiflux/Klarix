using System.Globalization;

namespace Klarix.Api.Tests.Support;

public static class Decimals
{
    // xunit attributes cannot carry decimal literals, so theories pass doubles. Since .NET 11 a (decimal) cast keeps the
    // exact binary value of the double (0.01 becomes 0.0100000000000000002081668171), which is not the amount the test
    // means. The shortest round-trip text of the double is exactly the literal written in the attribute.
    public static decimal FromLiteral(double value) =>
        decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
}
