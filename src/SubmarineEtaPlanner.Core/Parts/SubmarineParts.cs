namespace SubmarineEtaPlanner.Planner;

/// <summary>SubmarinePart row IDs, shared by Tracker, the game catalog and inventory observations.</summary>
internal static class SubmarineParts
{
    private const string Classes = "SUWCY";
    private static readonly string[] ClassNames = ["Shark", "Unkiu", "Whale", "Coelacanth", "Syldra"];
    private static readonly string[] SlotNames = ["bow", "bridge", "hull", "stern"];

    public static string Name(int id)
        => $"{(id > 20 ? "Modified " : "")}{ClassNames[(id - 1) % 20 / 4]} {SlotNames[(id - 1) % 4]}";

    internal static int TypeCount => Classes.Length;
    internal static string TypeName(int type, bool modified) => $"{(modified ? "Modified " : "")}{ClassNames[type]}";
    internal static string Letter(int type, bool modified) => Classes[type] + (modified ? "+" : "");

    /// <summary>All four parts of one hull type.</summary>
    internal static SubmarineBuildParts Set(int type, bool modified)
    {
        var index = type + (modified ? Classes.Length : 0);
        return Rows([index, index, index, index]);
    }

    /// <summary>Which hull type a part is, and whether it is the modified one.</summary>
    internal static (int Type, bool Modified) TypeOf(int id) => ((id - 1) % 20 / 4, id > 20);

    public static bool IsComplete(SubmarineBuildParts parts)
        => Valid(parts.Hull, 3) && Valid(parts.Stern, 4) && Valid(parts.Bow, 1) && Valid(parts.Bridge, 2);

    private static bool Valid(int id, int offset)
        => id is >= 1 and <= 40 && (id - 1) % 4 + 1 == offset;

    public static string Format(SubmarineBuildParts parts)
        => $"{Identifier(parts.Hull)}{Identifier(parts.Stern)}{Identifier(parts.Bow)}{Identifier(parts.Bridge)}";

    private static string Identifier(int id)
        => id is >= 1 and <= 40 ? Classes[(id - 1) % 20 / 4] + (id > 20 ? "+" : "") : "?";

    public static bool IsProfileCode(string? code)
        => code is { Length: 4 } && code.All(c => Classes.Contains(char.ToUpperInvariant(c)));

    // Both code formats use hull, stern, bow, bridge. Game rows start with bow and bridge.
    private static SubmarineBuildParts Rows(ReadOnlySpan<int> classes)
        => new((ushort)(classes[0] * 4 + 3), (ushort)(classes[1] * 4 + 4),
            (ushort)(classes[2] * 4 + 1), (ushort)(classes[3] * 4 + 2));

    // Preserve the ETA catalog's Shark fallback for unrecognized letters.
    public static SubmarineBuildParts FromCode(string code)
    {
        static int Index(char value) => Math.Max(0, Classes.IndexOf(char.ToUpperInvariant(value)));
        return Rows([Index(code[0]), Index(code[1]), Index(code[2]), Index(code[3])]);
    }

    internal static bool TryParseFarmingBuild(string? code, out SubmarineBuildParts parts)
    {
        parts = SubmarineBuildParts.Empty;
        var text = code.AsSpan().Trim();
        if (text.Length is < 4 or > 8) return false;

        // The compact ++ suffix applies to all four slots. Otherwise each + belongs
        // to the preceding letter, including a single + after the bridge.
        var allModified = text.Length == 6 && text.EndsWith("++", StringComparison.Ordinal);
        if (allModified) text = text[..4];
        Span<int> classes = stackalloc int[4];
        for (var slot = 0; slot < classes.Length; slot++)
        {
            if (text.IsEmpty || !char.IsAsciiLetter(text[0])) return false;
            var index = Classes.IndexOf(char.ToUpperInvariant(text[0]));
            if (index < 0) return false;
            text = text[1..];
            var modified = !text.IsEmpty && text[0] == '+';
            if (modified) text = text[1..];
            classes[slot] = index + (allModified || modified ? Classes.Length : 0);
        }
        if (!text.IsEmpty) return false;
        parts = Rows(classes);
        return true;
    }

    public static int[] Slots(SubmarineBuildParts parts) => [parts.Hull, parts.Stern, parts.Bow, parts.Bridge];
}
