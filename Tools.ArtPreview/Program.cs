using System;
using System.Collections.Generic;
using System.IO;
using Vaultbreakers.ArtGen;

/// <summary>Software rasterizer + contact sheets for ArtGen output (preview only; Unity renders the real thing).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "art-preview";
        Directory.CreateDirectory(outDir);

        // Models sheet: 6 columns, grouped rows.
        var groups = new (string title, string[] ids)[]
        {
            ("HUNTERS", PlaceholderModels.Hunters), ("ENEMIES", PlaceholderModels.Enemies),
            ("FAMILIARS", PlaceholderModels.Familiars), ("LOOT", PlaceholderModels.Loot), ("TILES", PlaceholderModels.Tiles)
        };
        const int cell = 200, cols = 7, label = 18;
        int rows = 0;
        foreach (var g in groups) rows += (g.ids.Length + cols - 1) / cols;
        var sheet = new Image(cols * cell, rows * (cell + label) + groups.Length * 24, Rgba.Hex(0x202028));
        Rgba[] seat = { Rgba.Hex(0x4080FF), Rgba.Hex(0xFF5A4D), Rgba.Hex(0x4DD966), Rgba.Hex(0xFFCC33), Rgba.Hex(0xBF66FF), Rgba.Hex(0xFFFFFF) };
        int y = 0, tris = 0;
        foreach (var g in groups)
        {
            sheet.Text(g.title, 6, y + 6, 2, Rgba.Hex(0xE6C76A));
            y += 24;
            for (int i = 0; i < g.ids.Length; i++)
            {
                MeshData m = PlaceholderModels.Build(g.ids[i]);
                tris += m.TriangleCount;
                Rgba trim = g.title == "HUNTERS" ? seat[i % seat.Length]
                          : g.title == "FAMILIARS" ? PlaceholderTextures.FamiliarColorValues[(i * 2 + 1) % PlaceholderTextures.FamiliarColorValues.Length]
                          : g.ids[i] == "monster_t5" ? Rgba.Hex(0x9933B3) : Rgba.Hex(0xF2F0EA);
                Image shot = Rasterizer.Render(m, cell, trim);
                int cx = i % cols * cell, cy = y + i / cols * (cell + label);
                sheet.Blit(shot, cx, cy);
                sheet.Text($"{g.ids[i]} {m.TriangleCount}T", cx + 4, cy + cell + 2, 1, Rgba.Hex(0xDDDDDD));
            }
            y += (g.ids.Length + cols - 1) / cols * (cell + label);
        }
        File.WriteAllBytes(Path.Combine(outDir, "models_sheet.png"), sheet.EncodePng());
        Console.WriteLine($"models: {tris} triangles total");

        // 2D sheet: every texture scaled to fit 96 px cells (cards 96×144).
        var textures = new List<(string path, Image img)>(PlaceholderTextures.All());
        const int tcell = 104;
        int tcols = 10, trows = (textures.Count + tcols - 1) / tcols;
        var tsheet = new Image(tcols * tcell, trows * (tcell + 50), Rgba.Hex(0x202028));
        for (int i = 0; i < textures.Count; i++)
        {
            (string path, Image img) = textures[i];
            float scale = Math.Min(96f / img.Width, 144f / img.Height);
            Image small = Scale(img, scale);
            int cx = i % tcols * tcell + 4, cy = i / tcols * (tcell + 50) + 2;
            tsheet.Blit(small, cx, cy);
            string name = Path.GetFileNameWithoutExtension(path);
            tsheet.Text(name.Length > 16 ? name.Substring(0, 16) : name, cx, cy + small.Height + 3, 1, Rgba.Hex(0xDDDDDD));
            Directory.CreateDirectory(Path.Combine(outDir, "textures", Path.GetDirectoryName(path)));
            File.WriteAllBytes(Path.Combine(outDir, "textures", path), img.EncodePng());
        }
        File.WriteAllBytes(Path.Combine(outDir, "textures_sheet.png"), tsheet.EncodePng());
        Console.WriteLine($"textures: {textures.Count}");
        return 0;
    }

    private static Image Scale(Image src, float s)
    {
        int w = Math.Max(1, (int)(src.Width * s)), h = Math.Max(1, (int)(src.Height * s));
        var dst = new Image(w, h, new Rgba(0, 0, 0, 0));
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) dst.Set(x, y, src.Get(Math.Min(src.Width - 1, (int)(x / s)), Math.Min(src.Height - 1, (int)(y / s))));
        return dst;
    }
}

public static class Rasterizer
{
    /// <summary>Orthographic 3/4 front view (camera in front of the −Z-facing model, 30° to the side, 28° down), flat Lambert, z-buffer.</summary>
    public static Image Render(MeshData m, int size, Rgba trim)
    {
        var img = new Image(size, size, Rgba.Hex(0x2C2C36));
        var depth = new float[size * size];
        for (int i = 0; i < depth.Length; i++) depth[i] = float.MaxValue;
        double yaw = -30 * Math.PI / 180, pitch = 28 * Math.PI / 180;
        V3 View(V3 p)
        {
            float x = (float)(p.X * Math.Cos(yaw) - p.Z * Math.Sin(yaw)), z = (float)(p.X * Math.Sin(yaw) + p.Z * Math.Cos(yaw));
            // Camera above, looking down: higher points are nearer (smaller depth).
            float y = (float)(p.Y * Math.Cos(pitch) + z * Math.Sin(pitch)), zz = (float)(-p.Y * Math.Sin(pitch) + z * Math.Cos(pitch));
            return new V3(x, y, zz);
        }
        var (min, max) = m.Bounds();
        float extent = Math.Max(Math.Max(max.X - min.X, max.Y - min.Y), max.Z - min.Z);
        float scale = size * 0.72f / Math.Max(0.2f, extent);
        V3 centre = View((min + max) * 0.5f);
        var light = new V3(-0.4f, 0.85f, -0.35f).Normalized;
        var trimSet = new HashSet<int>(m.Submeshes[1]);

        for (int t = 0; t + 2 < m.Positions.Count; t += 3)
        {
            V3 n = m.Normals[t];
            V3 vn = View(n);
            if (vn.Z > 0.05f) continue; // back-face (camera looks toward +Z in view space)
            Rgba baseColor = trimSet.Contains(t) ? trim : Palette.Color(m.Swatches[t]);
            float lambert = 0.45f + 0.55f * Math.Max(0f, V3.Dot(n, light));
            Rgba c = baseColor.Shade(lambert);
            var p = new V3[3];
            for (int k = 0; k < 3; k++)
            {
                V3 v = View(m.Positions[t + k]) - centre;
                p[k] = new V3(size / 2f + v.X * scale, size / 2f - v.Y * scale, v.Z);
            }
            Fill(img, depth, size, p[0], p[1], p[2], c);
        }
        return img;
    }

    private static void Fill(Image img, float[] depth, int size, V3 a, V3 b, V3 c, Rgba col)
    {
        int minX = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X)))), maxX = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        int minY = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), maxY = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area) < 1e-6f) return;
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / area;
                float w1 = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / area;
                float w2 = 1 - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                float z = w0 * a.Z + w1 * b.Z + w2 * c.Z;
                int i = y * size + x;
                if (z >= depth[i]) continue;
                depth[i] = z;
                img.Set(x, y, col);
            }
    }
}
