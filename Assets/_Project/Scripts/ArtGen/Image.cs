using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Vaultbreakers.ArtGen
{
    /// <summary>Simple RGBA image with the drawing primitives the placeholder icons need. Row 0 is the TOP.</summary>
    public sealed class Image
    {
        public readonly int Width, Height;
        public readonly Rgba[] Pixels;

        public Image(int width, int height, Rgba fill = default)
        {
            Width = width; Height = height;
            Pixels = new Rgba[width * height];
            for (int i = 0; i < Pixels.Length; i++) Pixels[i] = fill;
        }

        public Rgba Get(int x, int y) => Pixels[y * Width + x];

        public void Set(int x, int y, Rgba c)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return;
            if (c.A == 255) { Pixels[y * Width + x] = c; return; }
            Rgba d = Pixels[y * Width + x];
            float a = c.A / 255f;
            Pixels[y * Width + x] = new Rgba((byte)(c.R * a + d.R * (1 - a)), (byte)(c.G * a + d.G * (1 - a)), (byte)(c.B * a + d.B * (1 - a)),
                (byte)Math.Min(255, c.A + d.A * (1 - a)));
        }

        public void FillRect(int x, int y, int w, int h, Rgba c)
        {
            for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + w; xx++) Set(xx, yy, c);
        }

        public void StrokeRect(int x, int y, int w, int h, int t, Rgba c)
        {
            FillRect(x, y, w, t, c); FillRect(x, y + h - t, w, t, c); FillRect(x, y, t, h, c); FillRect(x + w - t, y, t, h, c);
        }

        public void FillCircle(float cx, float cy, float r, Rgba c)
        {
            for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++)
                for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++)
                {
                    float d = (float)Math.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float cover = Math.Max(0f, Math.Min(1f, r - d + 0.5f)); // 1-px anti-aliased edge
                    if (cover > 0f) Set(x, y, new Rgba(c.R, c.G, c.B, (byte)(c.A * cover)));
                }
        }

        public void Ring(float cx, float cy, float r, float thickness, Rgba c)
        {
            for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++)
                for (int x = (int)(cx - r - 1); x <= cx + r + 1; x++)
                {
                    float d = (float)Math.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    if (d <= r && d >= r - thickness) Set(x, y, c);
                }
        }

        /// <summary>Even-odd scanline fill of a polygon given as (x, y) pairs in pixels.</summary>
        public void FillPolygon(IList<(float x, float y)> pts, Rgba c)
        {
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in pts) { minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y); }
            var xs = new List<float>();
            for (int y = (int)minY; y <= (int)maxY; y++)
            {
                float sy = y + 0.5f;
                xs.Clear();
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if ((a.y <= sy && b.y > sy) || (b.y <= sy && a.y > sy)) xs.Add(a.x + (sy - a.y) / (b.y - a.y) * (b.x - a.x));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                    for (int x = (int)Math.Round(xs[k]); x < (int)Math.Round(xs[k + 1]); x++) Set(x, y, c);
            }
        }

        public void Line(float x0, float y0, float x1, float y1, float thickness, Rgba c)
        {
            float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-3f) { FillCircle(x0, y0, thickness / 2, c); return; }
            float nx = -dy / len * thickness / 2, ny = dx / len * thickness / 2;
            FillPolygon(new[] { (x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny) }, c);
        }

        public void RegularPolygon(float cx, float cy, float r, int sides, float rotationDeg, Rgba c)
        {
            var pts = new List<(float, float)>();
            for (int i = 0; i < sides; i++)
            {
                double a = (rotationDeg + 360.0 * i / sides) * Math.PI / 180;
                pts.Add((cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r));
            }
            FillPolygon(pts, c);
        }

        public void Star(float cx, float cy, float rOuter, float rInner, int points, Rgba c)
        {
            var pts = new List<(float, float)>();
            for (int i = 0; i < points * 2; i++)
            {
                double a = (-90 + 180.0 * i / points) * Math.PI / 180;
                float r = i % 2 == 0 ? rOuter : rInner;
                pts.Add((cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r));
            }
            FillPolygon(pts, c);
        }

        public void Blit(Image src, int x, int y)
        {
            for (int yy = 0; yy < src.Height; yy++) for (int xx = 0; xx < src.Width; xx++) Set(x + xx, y + yy, src.Get(xx, yy));
        }

        // ------------------------------------------------------------------ tiny 5×7 font (labels on preview sheets)

        private static readonly Dictionary<char, string> Font = new Dictionary<char, string>
        {
            ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110",
            ['C'] = "01110100011000010000100001000101110", ['D'] = "11110100011000110001100011000111110",
            ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
            ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001",
            ['I'] = "01110001000010000100001000010001110", ['J'] = "00111000100001000010000101001001100",
            ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
            ['M'] = "10001110111010110101100011000110001", ['N'] = "10001110011010110011100011000110001",
            ['O'] = "01110100011000110001100011000101110", ['P'] = "11110100011000111110100001000010000",
            ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
            ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100",
            ['U'] = "10001100011000110001100011000101110", ['V'] = "10001100011000110001100010101000100",
            ['W'] = "10001100011000110101101011010101010", ['X'] = "10001100010101000100010101000110001",
            ['Y'] = "10001100010101000100001000010000100", ['Z'] = "11111000010001000100010001000011111",
            ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110",
            ['2'] = "01110100010000100010001000100011111", ['3'] = "11111000100010000010000011000101110",
            ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
            ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000",
            ['8'] = "01110100011000101110100011000101110", ['9'] = "01110100011000101111000010001001100",
            ['_'] = "00000000000000000000000000000011111", ['-'] = "00000000000000011111000000000000000",
            [' '] = "00000000000000000000000000000000000", ['.'] = "00000000000000000000000000110001100",
        };

        public void Text(string text, int x, int y, int scale, Rgba c)
        {
            int cx = x;
            foreach (char ch in text.ToUpperInvariant())
            {
                if (Font.TryGetValue(ch, out string bits))
                    for (int i = 0; i < 35; i++)
                        if (bits[i] == '1') FillRect(cx + i % 5 * scale, y + i / 5 * scale, scale, scale, c);
                cx += 6 * scale;
            }
        }

        // ------------------------------------------------------------------ PNG (no dependencies)

        public byte[] EncodePng()
        {
            using (var ms = new MemoryStream())
            {
                ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
                var ihdr = new byte[13];
                WriteBE(ihdr, 0, (uint)Width); WriteBE(ihdr, 4, (uint)Height);
                ihdr[8] = 8; ihdr[9] = 6; // 8-bit RGBA
                Chunk(ms, "IHDR", ihdr);

                var raw = new byte[Height * (Width * 4 + 1)];
                int o = 0;
                for (int y = 0; y < Height; y++)
                {
                    raw[o++] = 0; // filter: none
                    for (int x = 0; x < Width; x++) { Rgba p = Pixels[y * Width + x]; raw[o++] = p.R; raw[o++] = p.G; raw[o++] = p.B; raw[o++] = p.A; }
                }
                using (var z = new MemoryStream())
                {
                    z.WriteByte(0x78); z.WriteByte(0x9C); // zlib header
                    using (var d = new DeflateStream(z, CompressionLevel.Optimal, true)) d.Write(raw, 0, raw.Length);
                    var adler = new byte[4];
                    WriteBE(adler, 0, Adler32(raw));
                    z.Write(adler, 0, 4);
                    Chunk(ms, "IDAT", z.ToArray());
                }
                Chunk(ms, "IEND", new byte[0]);
                return ms.ToArray();
            }
        }

        private static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; WriteBE(len, 0, (uint)data.Length); s.Write(len, 0, 4);
            var td = new byte[4 + data.Length];
            for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
            Buffer.BlockCopy(data, 0, td, 4, data.Length);
            s.Write(td, 0, td.Length);
            var crc = new byte[4]; WriteBE(crc, 0, Crc(td)); s.Write(crc, 0, 4);
        }

        private static void WriteBE(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

        private static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            foreach (byte x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
            return (b << 16) | a;
        }

        private static uint[] _crc;
        private static uint Crc(byte[] data)
        {
            if (_crc == null)
            {
                _crc = new uint[256];
                for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; _crc[n] = c; }
            }
            uint crc = 0xFFFFFFFFu;
            foreach (byte x in data) crc = _crc[(crc ^ x) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }
    }
}
