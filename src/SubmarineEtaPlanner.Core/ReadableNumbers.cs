using System.Globalization;

namespace SubmarineEtaPlanner;

/// <summary>French and some other formats put a narrow space between thousands. Dalamud's font has no such character and draws "?".</summary>
internal static class ReadableNumbers
{
    private const string Space = "\u00A0";
    private static (CultureInfo Source, CultureInfo Readable)? last;

    /// <summary>The same culture, with a space the font has.</summary>
    public static CultureInfo For(CultureInfo culture)
    {
        // Asked for every frame, so the answer is kept until the culture changes.
        if (last is { } known && ReferenceEquals(known.Source, culture)) return known.Readable;
        var readable = culture;
        if (culture.NumberFormat.NumberGroupSeparator is "\u202F" or "\u2009")
        {
            readable = (CultureInfo)culture.Clone();
            readable.NumberFormat.NumberGroupSeparator = Space;
        }
        last = (culture, readable);
        return readable;
    }
}
