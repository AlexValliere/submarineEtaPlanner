using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SubmarineEtaPlanner.UiPreview;

/// <summary>
/// Renders ImGui draw data on the CPU, so previews need no graphics device or game window.
/// Uses D3D's 8-bit subpixel positions and top-left fill rule: translucent quads must not blend twice on their diagonal.
/// </summary>
internal sealed unsafe class SoftwareRasterizer
{
    private readonly List<(uint[] Pixels, int Width, int Height)> textures = [];

    internal void SetTexture(int id, byte* rgba, int width, int height)
    {
        while (this.textures.Count <= id) this.textures.Add(([0xFFFFFFFF], 1, 1));
        this.textures[id] = (new Span<uint>(rgba, width * height).ToArray(), width, height);
    }

    internal uint[] Render(ImDrawDataPtr data, int width, int height, uint background)
    {
        var target = new uint[width * height];
        Array.Fill(target, background | 0xFF000000);
        var bands = Math.Max(1, Environment.ProcessorCount);
        var bandHeight = (height + bands - 1) / bands;
        var native = (nint)data.Handle;
        Parallel.For(0, bands, band =>
        {
            var top = band * bandHeight;
            var bottom = Math.Min(height, top + bandHeight);
            if (top < bottom) RenderBand((ImDrawData*)native, target, width, top, bottom);
        });
        return target;
    }

    private void RenderBand(ImDrawData* data, uint[] target, int width, int top, int bottom)
    {
        for (var listIndex = 0; listIndex < data->CmdListsCount; listIndex++)
        {
            var list = data->CmdLists[listIndex];
            var vertices = list->VtxBuffer.Data;
            var indices = list->IdxBuffer.Data;
            for (var commandIndex = 0; commandIndex < list->CmdBuffer.Size; commandIndex++)
            {
                ref var command = ref list->CmdBuffer.Data[commandIndex];
                if (command.UserCallback != null) continue;
                var x0 = Math.Max(0, (int)command.ClipRect.X);
                var y0 = Math.Max(top, (int)command.ClipRect.Y);
                var x1 = Math.Min(width, (int)command.ClipRect.Z);
                var y1 = Math.Min(bottom, (int)command.ClipRect.W);
                if (x0 >= x1 || y0 >= y1) continue;
                var textureId = (int)command.TextureId.Handle;
                var texture = this.textures[textureId >= 0 && textureId < this.textures.Count ? textureId : 0];
                for (var element = 0u; element + 2 < command.ElemCount; element += 3)
                {
                    var index = indices + command.IdxOffset + element;
                    Triangle(target, width, x0, y0, x1, y1, texture,
                        vertices[command.VtxOffset + index[0]],
                        vertices[command.VtxOffset + index[1]],
                        vertices[command.VtxOffset + index[2]]);
                }
            }
        }
    }

    private static void Triangle(uint[] target, int width, int clipX0, int clipY0, int clipX1, int clipY1,
        (uint[] Pixels, int Width, int Height) texture, in ImDrawVert a, in ImDrawVert b0, in ImDrawVert c0)
    {
        static long Fixed(float value) => (long)MathF.Round(value * 256f);
        long ax = Fixed(a.Pos.X), ay = Fixed(a.Pos.Y);
        long bx = Fixed(b0.Pos.X), by = Fixed(b0.Pos.Y);
        long cx = Fixed(c0.Pos.X), cy = Fixed(c0.Pos.Y);
        var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (area == 0) return;
        var b = b0;
        var c = c0;
        if (area < 0)
        {
            (b, c) = (c, b);
            (bx, cx) = (cx, bx);
            (by, cy) = (cy, by);
            area = -area;
        }

        var minX = Math.Max(clipX0, (int)(Math.Min(ax, Math.Min(bx, cx)) >> 8));
        var minY = Math.Max(clipY0, (int)(Math.Min(ay, Math.Min(by, cy)) >> 8));
        var maxX = Math.Min(clipX1 - 1, (int)((Math.Max(ax, Math.Max(bx, cx)) + 255) >> 8));
        var maxY = Math.Min(clipY1 - 1, (int)((Math.Max(ay, Math.Max(by, cy)) + 255) >> 8));
        if (minX > maxX || minY > maxY) return;

        static bool TopLeft(long dx, long dy) => dy < 0 || (dy == 0 && dx > 0);
        long abDx = bx - ax, abDy = by - ay, bcDx = cx - bx, bcDy = cy - by, caDx = ax - cx, caDy = ay - cy;
        var biasAb = TopLeft(abDx, abDy) ? 0 : -1;
        var biasBc = TopLeft(bcDx, bcDy) ? 0 : -1;
        var biasCa = TopLeft(caDx, caDy) ? 0 : -1;
        long startX = ((long)minX << 8) + 128, startY = ((long)minY << 8) + 128;
        var rowC = abDx * (startY - ay) - abDy * (startX - ax);
        var rowA = bcDx * (startY - by) - bcDy * (startX - bx);
        var rowB = caDx * (startY - cy) - caDy * (startX - cx);
        var inverse = 1f / area;
        Vector4 colorA = Unpack(a.Col), colorB = Unpack(b.Col), colorC = Unpack(c.Col);
        var flat = a.Col == b.Col && b.Col == c.Col;
        var solidUv = a.Uv == b.Uv && b.Uv == c.Uv;
        var solidTexel = solidUv ? Sample(texture, a.Uv) : default;

        for (var y = minY; y <= maxY; y++)
        {
            long wA = rowA, wB = rowB, wC = rowC;
            for (var x = minX; x <= maxX; x++)
            {
                if ((wA + biasBc | wB + biasCa | wC + biasAb) >= 0)
                {
                    float u = wA * inverse, v = wB * inverse, w = wC * inverse;
                    var color = flat ? colorA : colorA * u + colorB * v + colorC * w;
                    color *= solidUv ? solidTexel : Sample(texture, a.Uv * u + b.Uv * v + c.Uv * w);
                    if (color.W > 0f)
                    {
                        ref var pixel = ref target[y * width + x];
                        var below = Unpack(pixel);
                        var result = below + (color - below) * color.W;
                        pixel = Pack(result);
                    }
                }
                wA -= bcDy << 8;
                wB -= caDy << 8;
                wC -= abDy << 8;
            }
            rowA += bcDx << 8;
            rowB += caDx << 8;
            rowC += abDx << 8;
        }
    }

    private static Vector4 Sample((uint[] Pixels, int Width, int Height) texture, Vector2 uv)
    {
        var x = uv.X * texture.Width - .5f;
        var y = uv.Y * texture.Height - .5f;
        var fx = MathF.Floor(x);
        var fy = MathF.Floor(y);
        var tx = x - fx;
        var ty = y - fy;
        int x0 = Math.Clamp((int)fx, 0, texture.Width - 1), y0 = Math.Clamp((int)fy, 0, texture.Height - 1);
        int x1 = Math.Min(x0 + 1, texture.Width - 1), y1 = Math.Min(y0 + 1, texture.Height - 1);
        var p = texture.Pixels;
        return Vector4.Lerp(
            Vector4.Lerp(Unpack(p[y0 * texture.Width + x0]), Unpack(p[y0 * texture.Width + x1]), tx),
            Vector4.Lerp(Unpack(p[y1 * texture.Width + x0]), Unpack(p[y1 * texture.Width + x1]), tx), ty);
    }

    private static Vector4 Unpack(uint value)
        => new Vector4(value & 255, (value >> 8) & 255, (value >> 16) & 255, value >> 24) * (1f / 255f);

    private static uint Pack(Vector4 value)
    {
        value = Vector4.Clamp(value, Vector4.Zero, Vector4.One) * 255f + new Vector4(.5f);
        return (uint)value.X | (uint)value.Y << 8 | (uint)value.Z << 16 | 0xFF000000;
    }

    internal static void SavePng(string path, uint[] pixels, int stride, int left, int top, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var zip = new ZLibStream(raw, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var line = new byte[width * 3 + 1];
            var previous = new byte[width * 3];
            for (var y = 0; y < height; y++)
            {
                line[0] = 2; // The "up" filter compresses flat panels well.
                for (var x = 0; x < width; x++)
                {
                    var pixel = pixels[(top + y) * stride + left + x];
                    for (var channel = 0; channel < 3; channel++)
                    {
                        var value = (byte)(pixel >> (channel * 8));
                        line[1 + x * 3 + channel] = (byte)(value - previous[x * 3 + channel]);
                        previous[x * 3 + channel] = value;
                    }
                }
                zip.Write(line);
            }
        }
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = 2;
        Chunk(file, "IHDR"u8, header);
        Chunk(file, "IDAT"u8, raw.ToArray());
        Chunk(file, "IEND"u8, []);
    }

    private static void Chunk(Stream file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        file.Write(number);
        file.Write(type);
        file.Write(data);
        var crc = 0xFFFFFFFFu;
        foreach (var value in type) crc = Next(crc, value);
        foreach (var value in data) crc = Next(crc, value);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        file.Write(number);

        static uint Next(uint crc, byte value)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
            return crc;
        }
    }
}
