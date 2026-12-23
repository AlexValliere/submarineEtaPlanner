using System.Numerics;

namespace SubmarineEtaPlanner.Planner;

/// <summary>Fits the tree to the panel without shrinking sector codes or hit targets.</summary>
internal readonly record struct UnlockTreeCanvas(
    Vector2 Size, bool Vertical, float Radius, Vector2 Start, Vector2 Step)
{
    public Vector2 Center(UnlockTreePoint point)
        => Start + Step * (Vertical ? new Vector2(point.Row, point.Column) : new Vector2(point.Column, point.Row));

    public static UnlockTreeCanvas Fit(
        UnlockTreeLayout layout, float width, float height, float scale, Vector2 codeSize, Vector2 entrySize, Vector2 exitSize)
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
            return new(new(width, padding * 2 + entrySize.Y + exitSize.Y + depth * pitch), true, radius,
                new(branches == 0 ? width / 2 : side, padding + entrySize.Y),
                new((width - side * 2) / Math.Max(1, branches), pitch));
        }

        var span = width - padding * 2 - entrySize.X - exitSize.X;
        // Rows move closer together before the tree needs to scroll, and sit in the middle when there is room to spare.
        var roomy = Math.Max(pitch, 62f * scale);
        var rowSpacing = branches == 0 ? roomy : Math.Clamp((height - padding * 2) / branches, radius * 2 + 11f * scale, roomy);
        var used = padding * 2 + branches * rowSpacing;
        // Few steps stay close together too. Across a whole window their arrows would be hard to follow.
        var step = Math.Min(span / Math.Max(1, depth), 150f * scale);
        return new(new(width, Math.Max(height, used)), false, radius,
            new(padding + entrySize.X + (span - step * depth) / 2, padding + Math.Max(0, height - used) / 2),
            new(step, rowSpacing));
    }
}
