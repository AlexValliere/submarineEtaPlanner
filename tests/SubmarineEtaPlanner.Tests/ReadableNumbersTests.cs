using System.Globalization;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class ReadableNumbersTests
{
    [Theory]
    [InlineData("\u202F", "7\u00A0550\u00A0000,5")]
    [InlineData("\u2009", "7\u00A0550\u00A0000,5")]
    [InlineData("\u00A0", "7\u00A0550\u00A0000,5")]
    [InlineData(".", "7.550.000,5")]
    public void ThousandsUseASpaceTheFontHas(string separator, string expected)
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
        culture.NumberFormat.NumberGroupSeparator = separator;
        var readable = ReadableNumbers.For(culture);
        Assert.Equal(expected, 7_550_000.5.ToString("N1", readable));
        Assert.Equal(separator, culture.NumberFormat.NumberGroupSeparator);
        Assert.Same(readable, ReadableNumbers.For(culture));
    }

    [Fact]
    public void OtherCulturesAreLeftAlone()
        => Assert.Same(CultureInfo.InvariantCulture, ReadableNumbers.For(CultureInfo.InvariantCulture));
}
