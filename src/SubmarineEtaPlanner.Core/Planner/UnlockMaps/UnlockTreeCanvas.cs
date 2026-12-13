using System.Numerics;

namespace SubmarineEtaPlanner.Planner;

/// <summary>Fits the tree to the panel without shrinking sector codes or hit targets.</summary>
internal readonly record struct UnlockTreeCanvas(
    Vector2 Size, bool Vertical, float Radius, Vector2 Start, Vector2 Step)
{
    public Vector2 Center(UnlockTreePoint point)
        => Start + Step * (Vertical ? new Vector2(point.Row, point.Column) : new Vector2(point.Column, point.Row));

    public static UnlockTreeCanvas Fit(
        UnlockTreeLayout layout, float width, float scale, Vector2 codeSize, Vector2 entrySize, Vector2 exitSize)
    {
        var radius = Math.Max(17f * scale, codeSize.Length() / 2 + 3f * scale);
        var padding = radius + 12f * scale;
        var depth = Math.Max(0, layout.ColumnCount - 1);
        var branches = Math.Max(0, layout.RowCount - 1);
        var pitch = radius * 2 + 22f * scale;
        var vertical = width < padding * 2 + entrySize.X + exitSize.X + depth * pitch;
        if (vertical)
        {
            // Leave room for the previous/next map label even on an outside branch.
            var side = Math.Max(padding, Math.Max(entrySize.X, exitSize.X) / 2 + 5f * scale);
            width = Math.Max(width, side * 2 + branches * (radius * 2 + 12f * scale));
            var height = padding * 2 + entrySize.Y + exitSize.Y + depth * pitch;
            return new(new(width, height), true, radius,
                new(branches == 0 ? width / 2 : side, padding + entrySize.Y),
                new((width - side * 2) / Math.Max(1, branches), pitch));
        }

        var span = width - padding * 2 - entrySize.X - exitSize.X;
        var rowSpacing = Math.Max(pitch, (branches < 4 ? 62f : 54f) * scale);
        return new(new(width, padding * 2 + branches * rowSpacing), false, radius,
            new(padding + entrySize.X + (depth == 0 ? span / 2 : 0), padding),
            new(span / Math.Max(1, depth), rowSpacing));
    }
}
