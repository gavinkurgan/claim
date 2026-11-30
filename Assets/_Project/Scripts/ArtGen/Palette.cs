using System.Collections.Generic;

namespace Vaultbreakers.ArtGen
{
    public struct Rgba
    {
        public byte R, G, B, A;
        public Rgba(byte r, byte g, byte b, byte a = 255) { R = r; G = g; B = b; A = a; }
        public static Rgba Hex(uint rgb) => new Rgba((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        public Rgba Shade(float k) => new Rgba(Clamp(R * k), Clamp(G * k), Clamp(B * k), A);
        public static Rgba Lerp(Rgba a, Rgba b, float t) =>
            new Rgba(Clamp(a.R + (b.R - a.R) * t), Clamp(a.G + (b.G - a.G) * t), Clamp(a.B + (b.B - a.B) * t), Clamp(a.A + (b.A - a.A) * t));
        private static byte Clamp(float v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
    }

    /// <summary>
    /// The shared 256×256 palette texture (16×16 swatches of 16 px) from the art direction doc: every generated model
    /// UV-maps onto these swatches, so one material renders the whole board and a biome reskin is a palette swap.
    /// </summary>
    public static class Palette
    {
        public const int Size = 256, Grid = 16, Cell = Size / Grid;

        // Named swatches (index = position in this list).
        public static readonly List<(string name, Rgba color)> Swatches = new List<(string, Rgba)>
        {
            ("white", Rgba.Hex(0xF2F0EA)),        // 0  trim base (tinted at runtime)
            ("skin", Rgba.Hex(0xF1C9A5)),         // 1
            ("hair_dark", Rgba.Hex(0x3A2E2A)),    // 2
            ("hair_light", Rgba.Hex(0xD9B15C)),   // 3
            ("leather", Rgba.Hex(0x7A4E2D)),      // 4
            ("leather_dark", Rgba.Hex(0x4B2F1C)), // 5
            ("metal", Rgba.Hex(0xA8AFB8)),        // 6
            ("metal_dark", Rgba.Hex(0x5F6670)),   // 7
            ("gold", Rgba.Hex(0xE3B341)),         // 8
            ("cloth_blue", Rgba.Hex(0x3E6FB5)),   // 9
            ("cloth_red", Rgba.Hex(0xB5423E)),    // 10
            ("cloth_green", Rgba.Hex(0x4E8A43)),  // 11
            ("cloth_purple", Rgba.Hex(0x7B4FB0)), // 12
            ("cloth_cream", Rgba.Hex(0xE8DFC8)),  // 13
            ("wood", Rgba.Hex(0x8B5E34)),         // 14
            ("wood_dark", Rgba.Hex(0x5A3A1E)),    // 15
            ("stone", Rgba.Hex(0x8C8780)),        // 16
            ("stone_dark", Rgba.Hex(0x5E5A55)),   // 17
            ("stone_light", Rgba.Hex(0xB3ADA4)),  // 18
            ("water", Rgba.Hex(0x3C7FB8)),        // 19
            ("water_light", Rgba.Hex(0x7FB6E0)),  // 20
            ("lava", Rgba.Hex(0xF06A1E)),         // 21
            ("lava_crust", Rgba.Hex(0x4A2418)),   // 22
            ("glow_cyan", Rgba.Hex(0x7FF5FF)),    // 23
            ("glow_gold", Rgba.Hex(0xFFE28A)),    // 24
            ("glow_green", Rgba.Hex(0x7DFFA8)),   // 25
            ("monster_gray", Rgba.Hex(0x55545C)), // 26
            ("monster_dark", Rgba.Hex(0x2C2B33)), // 27
            ("monster_purple", Rgba.Hex(0x6B3A7A)),// 28
            ("bone", Rgba.Hex(0xDCD3BE)),         // 29
            ("black", Rgba.Hex(0x16161A)),        // 30
            ("ember", Rgba.Hex(0xFF9A3C)),        // 31
            ("moss", Rgba.Hex(0x6E8F3A)),         // 32
            ("rust", Rgba.Hex(0x9A4B2C)),         // 33
            ("egg_shell", Rgba.Hex(0xEFE6D2)),    // 34
            ("egg_spot", Rgba.Hex(0x8FA7B8)),     // 35
            ("parchment", Rgba.Hex(0xEADFC4)),    // 36
            ("ink", Rgba.Hex(0x2A2420)),          // 37
        };

        public static int Index(string name)
        {
            for (int i = 0; i < Swatches.Count; i++) if (Swatches[i].name == name) return i;
            throw new KeyNotFoundException("palette swatch " + name);
        }

        public static Rgba Color(int index) => index >= 0 && index < Swatches.Count ? Swatches[index].color : new Rgba(255, 0, 255);

        /// <summary>UV of a swatch centre (v measured from the bottom, Unity convention; PNG row 0 is the top).</summary>
        public static V2 SwatchUV(int index) =>
            new V2((index % Grid * Cell + Cell / 2f) / Size, 1f - (index / Grid * Cell + Cell / 2f) / Size);

        public static Image Texture()
        {
            var img = new Image(Size, Size, Rgba.Hex(0x808080)); // unused cells: neutral grey (no magenta bleed under filtering)
            for (int i = 0; i < Swatches.Count; i++) img.FillRect(i % Grid * Cell, i / Grid * Cell, Cell, Cell, Swatches[i].color);
            return img;
        }
    }
}
