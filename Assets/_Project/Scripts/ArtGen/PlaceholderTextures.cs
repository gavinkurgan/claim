using System;
using System.Collections.Generic;

namespace Vaultbreakers.ArtGen
{
    /// <summary>
    /// Every placeholder 2D asset, keyed by file name. Card types follow docs/07: colour + shape + icon so they read
    /// for colour-blind players and on a 720p handheld (Strike ▲ red, Guard ■ green, Counter ◆ purple, Dash ➤ blue,
    /// Trick ● gold). Icons are drawn as bold geometric glyphs on a coloured disc.
    /// </summary>
    public static class PlaceholderTextures
    {
        public static readonly string[] CardTypes = { "strike", "guard", "counter", "dash", "trick" };
        public static readonly Rgba[] TypeColors =
        {
            Rgba.Hex(0xDB4540), Rgba.Hex(0x4DB361), Rgba.Hex(0x9459CC), Rgba.Hex(0x408CE6), Rgba.Hex(0xE6B840)
        };

        public static readonly string[] Statuses =
            { "poison", "burn", "bleed", "stun", "root", "slow", "blind", "marked", "shield", "haste", "regen", "greed", "focus", "daze" };

        public static readonly string[] Skills =
        {
            "shield_bash", "rally", "pickpocket", "smoke_bomb", "lunge", "feint", "snare_shot", "hawk_eye",
            "ember_burst", "blink", "mend_skill", "ward", "fam_cinder_puff", "fam_harden", "fam_seek", "fam_mire_grasp"
        };

        public static readonly string[] Classes = { "vanguard", "duelist", "ranger", "arcanist", "delver", "mender" };
        private static readonly Rgba[] ClassColors =
        {
            Rgba.Hex(0x598CD9), Rgba.Hex(0xD94D4D), Rgba.Hex(0x59B359), Rgba.Hex(0xA666D9), Rgba.Hex(0xE6B340), Rgba.Hex(0xEDEDD9)
        };

        public static readonly string[] FamiliarColorIds = { "natural", "dusk", "frost", "moss", "twilight", "coral", "prismatic", "gilded" };
        public static readonly Rgba[] FamiliarColorValues =
        {
            Rgba.Hex(0xD9BF99), Rgba.Hex(0x7359A6), Rgba.Hex(0xB3E6FF), Rgba.Hex(0x66A64D), Rgba.Hex(0x4D338C), Rgba.Hex(0xFF8073),
            Rgba.Hex(0xFF66CC), Rgba.Hex(0xFFD140)
        };

        private static readonly Rgba Ink = Rgba.Hex(0x1E1A18), White = Rgba.Hex(0xFAF7F0), Parchment = Rgba.Hex(0xEADFC4);

        /// <summary>All assets: (relative path, image). Paths group by kind: Cards/, Icons/Types/, Icons/Status/, …</summary>
        public static IEnumerable<(string path, Image image)> All()
        {
            yield return ("Palette/palette.png", Palette.Texture());
            for (int i = 0; i < CardTypes.Length; i++) yield return ($"Cards/frame_{CardTypes[i]}.png", CardFrame(i));
            yield return ("Cards/card_back.png", CardBack());
            for (int i = 0; i < CardTypes.Length; i++) yield return ($"Icons/Types/type_{CardTypes[i]}.png", TypeIcon(i, 64));
            foreach (string s in Statuses) yield return ($"Icons/Status/status_{s}.png", StatusIcon(s));
            foreach (string s in Skills) yield return ($"Icons/Skills/skill_{s}.png", SkillIcon(s));
            for (int i = 0; i < Classes.Length; i++) yield return ($"Icons/Classes/class_{Classes[i]}.png", ClassEmblem(i));
            foreach (string l in new[] { "relic", "treasure", "egg" }) yield return ($"Icons/Loot/loot_{l}.png", LootIcon(l));
            for (int i = 0; i < FamiliarColorIds.Length; i++) yield return ($"Icons/FamiliarColors/color_{FamiliarColorIds[i]}.png", ColorChip(i));
        }

        // ------------------------------------------------------------------ cards (256×384; the pip number is drawn by the UI)

        public static Image CardFrame(int type)
        {
            Rgba c = TypeColors[type];
            var img = new Image(256, 384, Parchment);
            img.FillRect(0, 0, 256, 384, c);                       // coloured border
            img.FillRect(14, 14, 228, 356, Parchment);             // paper
            img.FillRect(14, 14, 228, 90, c.Shade(1.1f));          // header band (pips sit here, top-right)
            img.StrokeRect(14, 14, 228, 356, 3, c.Shade(0.6f));
            DrawTypeShape(img, type, 60, 59, 34, White);           // small type shape, top-left
            DrawTypeShape(img, type, 128, 240, 80, new Rgba(c.R, c.G, c.B, 70)); // watermark
            img.FillRect(30, 330, 196, 4, c.Shade(0.8f));          // effect line rule
            return img;
        }

        public static Image CardBack()
        {
            var img = new Image(256, 384, Rgba.Hex(0x23263B));
            img.StrokeRect(10, 10, 236, 364, 6, Rgba.Hex(0xC9A54A));
            img.RegularPolygon(128, 192, 70, 8, 22.5f, Rgba.Hex(0x343A5C));        // vault door
            img.Ring(128, 192, 70, 6, Rgba.Hex(0xC9A54A));
            img.Ring(128, 192, 40, 5, Rgba.Hex(0xC9A54A));
            for (int i = 0; i < 4; i++)
            {
                double a = i * Math.PI / 2;
                img.Line(128, 192, 128 + (float)Math.Cos(a) * 40, 192 + (float)Math.Sin(a) * 40, 6, Rgba.Hex(0xC9A54A));
            }
            img.FillCircle(128, 192, 10, Rgba.Hex(0xE6C76A));
            return img;
        }

        public static Image TypeIcon(int type, int size)
        {
            var img = new Image(size, size, new Rgba(0, 0, 0, 0));
            float s = size / 64f;
            DrawTypeShape(img, type, 32 * s, 32 * s, 28 * s, Ink);
            DrawTypeShape(img, type, 32 * s, 32 * s, 24 * s, TypeColors[type]);
            return img;
        }

        /// <summary>Strike ▲, Guard ■, Counter ◆, Dash ➤ (chevron), Trick ●.</summary>
        private static void DrawTypeShape(Image img, int type, float cx, float cy, float r, Rgba c)
        {
            switch (type)
            {
                case 0: img.RegularPolygon(cx, cy + r * 0.15f, r, 3, -90, c); break;
                case 1: img.FillRect((int)(cx - r * 0.78f), (int)(cy - r * 0.78f), (int)(r * 1.56f), (int)(r * 1.56f), c); break;
                case 2: img.RegularPolygon(cx, cy, r, 4, -90, c); break;
                case 3: img.FillPolygon(new[] { (cx - r, cy - r * 0.8f), (cx + r, cy), (cx - r, cy + r * 0.8f), (cx - r * 0.35f, cy) }, c); break;
                default: img.FillCircle(cx, cy, r * 0.85f, c); break;
            }
        }

        // ------------------------------------------------------------------ icons (64×64, coloured disc + bold glyph)

        private static Image Disc(Rgba bg)
        {
            var img = new Image(64, 64, new Rgba(0, 0, 0, 0));
            img.FillCircle(32, 32, 31, Ink);
            img.FillCircle(32, 32, 28, bg);
            return img;
        }

        public static Image StatusIcon(string id)
        {
            switch (id)
            {
                case "poison": { var i = Disc(Rgba.Hex(0x5C9E3A)); Drop(i, White); return i; }
                case "burn": { var i = Disc(Rgba.Hex(0xE0602A)); Flame(i, Rgba.Hex(0xFFE08A)); return i; }
                case "bleed": { var i = Disc(Rgba.Hex(0xA02A2A)); Drop(i, Rgba.Hex(0xFFB0B0)); i.Line(18, 46, 46, 18, 4, White); return i; }
                case "stun": { var i = Disc(Rgba.Hex(0xE6C740)); i.Star(32, 32, 20, 9, 5, Ink); return i; }
                case "root": { var i = Disc(Rgba.Hex(0x6B4A2A)); Chain(i, Rgba.Hex(0xC8A87A)); return i; }
                case "slow": { var i = Disc(Rgba.Hex(0x4A6B8A)); Chevron(i, White, down: true); return i; }
                case "blind": { var i = Disc(Rgba.Hex(0x3A3A48)); Eye(i, White); i.Line(16, 48, 48, 16, 5, Rgba.Hex(0xE04848)); return i; }
                case "marked": { var i = Disc(Rgba.Hex(0xC03A3A)); i.Ring(32, 32, 18, 4, White); i.Ring(32, 32, 9, 4, White); i.FillCircle(32, 32, 3, White); return i; }
                case "shield": { var i = Disc(Rgba.Hex(0x5A7A9A)); ShieldGlyph(i, White); return i; }
                case "haste": { var i = Disc(Rgba.Hex(0x40A8E0)); Chevron(i, White, down: false, offset: -7); Chevron(i, White, down: false, offset: 7); return i; }
                case "regen": { var i = Disc(Rgba.Hex(0x4DB361)); Plus(i, White); return i; }
                case "greed": { var i = Disc(Rgba.Hex(0xC9A54A)); i.FillCircle(32, 32, 15, Rgba.Hex(0xFFE28A)); i.Ring(32, 32, 15, 3, Ink); i.FillRect(30, 22, 4, 20, Ink); return i; }
                case "focus": { var i = Disc(Rgba.Hex(0x9459CC)); i.RegularPolygon(32, 32, 16, 4, -90, White); i.RegularPolygon(32, 32, 7, 4, -90, Rgba.Hex(0x9459CC)); return i; }
                case "daze": { var i = Disc(Rgba.Hex(0x8A8AB8)); i.Ring(32, 32, 18, 3, White); i.Ring(36, 30, 10, 3, White); i.FillCircle(39, 28, 3, White); return i; }
                default: return Disc(Rgba.Hex(0xFF00FF));
            }
        }

        public static Image SkillIcon(string id)
        {
            switch (id)
            {
                case "shield_bash": { var i = Disc(ClassColors[0]); ShieldGlyph(i, White); i.Star(44, 20, 9, 4, 5, Rgba.Hex(0xFFE28A)); return i; }
                case "rally": { var i = Disc(ClassColors[0]); i.Line(24, 50, 24, 14, 4, White); i.FillPolygon(new[] { (26f, 14f), (48f, 20f), (26f, 28f) }, Rgba.Hex(0xFFE28A)); return i; }
                case "pickpocket": { var i = Disc(ClassColors[4]); i.FillCircle(32, 38, 13, Rgba.Hex(0x8B5E34)); i.FillRect(26, 18, 12, 10, Rgba.Hex(0x8B5E34)); i.FillCircle(32, 38, 5, Rgba.Hex(0xFFE28A)); return i; }
                case "smoke_bomb": { var i = Disc(ClassColors[4]); i.FillCircle(24, 36, 10, Rgba.Hex(0xBDBDC8)); i.FillCircle(36, 30, 12, Rgba.Hex(0xD8D8E0)); i.FillCircle(42, 40, 9, Rgba.Hex(0xBDBDC8)); return i; }
                case "lunge": { var i = Disc(ClassColors[1]); i.Line(14, 50, 48, 16, 5, White); i.RegularPolygon(50, 14, 7, 3, -45, White); return i; }
                case "feint": { var i = Disc(ClassColors[1]); i.RegularPolygon(26, 32, 12, 4, -90, new Rgba(250, 247, 240, 120)); i.RegularPolygon(38, 32, 12, 4, -90, White); return i; }
                case "snare_shot": { var i = Disc(ClassColors[2]); i.Line(12, 52, 44, 20, 4, White); Chain(i, Rgba.Hex(0xC8A87A)); return i; }
                case "hawk_eye": { var i = Disc(ClassColors[2]); Eye(i, White); i.Ring(32, 32, 22, 3, Rgba.Hex(0xFFE28A)); return i; }
                case "ember_burst": { var i = Disc(ClassColors[3]); Flame(i, Rgba.Hex(0xFF9A3C)); i.Ring(32, 34, 20, 3, Rgba.Hex(0xFFE08A)); return i; }
                case "blink": { var i = Disc(ClassColors[3]); i.Star(22, 40, 8, 3, 4, White); i.Star(42, 22, 12, 4, 4, White); return i; }
                case "mend_skill": { var i = Disc(ClassColors[5]); Plus(i, Rgba.Hex(0x4DB361)); return i; }
                case "ward": { var i = Disc(ClassColors[5]); ShieldGlyph(i, Rgba.Hex(0x7FB6E0)); Plus(i, White, 8); return i; }
                case "fam_cinder_puff": { var i = Disc(Rgba.Hex(0xE0602A)); Flame(i, Rgba.Hex(0xFFE08A)); return i; }
                case "fam_harden": { var i = Disc(Rgba.Hex(0x8C8780)); i.RegularPolygon(32, 32, 18, 6, 0, Rgba.Hex(0xB3ADA4)); return i; }
                case "fam_seek": { var i = Disc(Rgba.Hex(0x3A3A48)); i.FillCircle(32, 32, 10, Rgba.Hex(0xFFE28A)); i.Ring(32, 32, 20, 3, Rgba.Hex(0xFFE28A)); return i; }
                case "fam_mire_grasp": { var i = Disc(Rgba.Hex(0x6E8F3A)); Chain(i, Rgba.Hex(0x3A4A20)); return i; }
                default: return Disc(Rgba.Hex(0xFF00FF));
            }
        }

        public static Image ClassEmblem(int cls)
        {
            Image i = Disc(ClassColors[cls]);
            switch (cls)
            {
                case 0: i.FillRect(18, 16, 28, 32, Ink); i.FillRect(22, 20, 20, 24, ClassColors[0].Shade(1.2f)); break; // tower shield
                case 1: i.RegularPolygon(32, 34, 18, 3, -90, Ink); i.Line(32, 10, 32, 50, 3, White); break;            // blade triangle
                case 2: i.FillPolygon(new[] { (18f, 48f), (46f, 16f), (40f, 34f), (52f, 30f) }, Ink); break;            // asymmetric arrow
                case 3: i.Ring(32, 32, 18, 4, Ink); i.Ring(32, 32, 9, 4, Ink); break;                                   // rings
                case 4: i.FillCircle(32, 34, 15, Ink); i.FillRect(26, 14, 12, 8, Ink); break;                             // rounded pack
                default: i.FillCircle(32, 26, 10, Ink); i.FillPolygon(new[] { (20f, 46f), (44f, 46f), (32f, 30f) }, Ink); break; // bell
            }
            return i;
        }

        public static Image LootIcon(string id)
        {
            var i = new Image(64, 64, new Rgba(0, 0, 0, 0));
            switch (id)
            {
                case "relic":
                    i.FillRect(22, 48, 20, 6, Rgba.Hex(0xE3B341)); i.FillRect(29, 30, 6, 18, Rgba.Hex(0xE3B341));
                    i.FillPolygon(new[] { (18f, 18f), (46f, 18f), (40f, 32f), (24f, 32f) }, Rgba.Hex(0xE3B341));
                    i.FillCircle(32, 14, 7, Rgba.Hex(0x7FF5FF)); break;
                case "treasure":
                    i.FillRect(12, 28, 40, 24, Rgba.Hex(0x8B5E34)); i.FillRect(12, 18, 40, 12, Rgba.Hex(0x5A3A1E));
                    i.FillRect(28, 26, 8, 10, Rgba.Hex(0xE3B341)); i.StrokeRect(12, 18, 40, 34, 2, Ink); break;
                default:
                    i.FillCircle(32, 34, 18, Rgba.Hex(0xEFE6D2)); i.FillCircle(32, 26, 14, Rgba.Hex(0xEFE6D2));
                    i.FillCircle(38, 30, 3, Rgba.Hex(0x8FA7B8)); i.FillCircle(26, 40, 3, Rgba.Hex(0x8FA7B8)); break;
            }
            return i;
        }

        public static Image ColorChip(int index)
        {
            var i = new Image(32, 32, new Rgba(0, 0, 0, 0));
            i.FillCircle(16, 16, 15, Ink);
            if (FamiliarColorIds[index] == "prismatic")
                for (int k = 0; k < 6; k++) i.FillPolygon(Wedge(16, 16, 13, k * 60, (k + 1) * 60), Hue(k / 6f));
            else i.FillCircle(16, 16, 13, FamiliarColorValues[index]);
            if (FamiliarColorIds[index] == "gilded") i.Star(16, 16, 7, 3, 4, White);
            return i;
        }

        // ------------------------------------------------------------------ glyph helpers

        private static void Drop(Image i, Rgba c) { i.FillCircle(32, 38, 12, c); i.FillPolygon(new[] { (21f, 34f), (32f, 12f), (43f, 34f) }, c); }
        private static void Flame(Image i, Rgba c) { i.FillCircle(32, 40, 11, c); i.FillPolygon(new[] { (21f, 38f), (28f, 14f), (34f, 26f), (40f, 18f), (43f, 38f) }, c); }
        private static void Chain(Image i, Rgba c) { i.Ring(24, 32, 9, 4, c); i.Ring(40, 32, 9, 4, c); }
        private static void Eye(Image i, Rgba c) { i.FillPolygon(new[] { (12f, 32f), (32f, 20f), (52f, 32f), (32f, 44f) }, c); i.FillCircle(32, 32, 7, Ink); }
        private static void Plus(Image i, Rgba c, int r = 16) { i.FillRect(32 - r, 28, r * 2, 8, c); i.FillRect(28, 32 - r, 8, r * 2, c); }
        private static void ShieldGlyph(Image i, Rgba c) => i.FillPolygon(new[] { (18f, 16f), (46f, 16f), (46f, 32f), (32f, 50f), (18f, 32f) }, c);
        private static void Chevron(Image i, Rgba c, bool down, float offset = 0)
        {
            if (down) i.FillPolygon(new[] { (16f, 20f), (32f, 34f), (48f, 20f), (48f, 30f), (32f, 44f), (16f, 30f) }, c);
            else i.FillPolygon(new[] { (24 + offset, 16f), (38 + offset, 32f), (24 + offset, 48f), (18 + offset, 48f), (32 + offset, 32f), (18 + offset, 16f) }, c);
        }

        private static List<(float, float)> Wedge(float cx, float cy, float r, float a0, float a1)
        {
            var pts = new List<(float, float)> { (cx, cy) };
            for (float a = a0; a <= a1; a += 10) pts.Add((cx + (float)Math.Cos(a * Math.PI / 180) * r, cy + (float)Math.Sin(a * Math.PI / 180) * r));
            return pts;
        }

        private static Rgba Hue(float h)
        {
            float r = Math.Abs(h * 6 - 3) - 1, g = 2 - Math.Abs(h * 6 - 2), b = 2 - Math.Abs(h * 6 - 4);
            byte C(float v) => (byte)(Math.Max(0, Math.Min(1, v)) * 255);
            return new Rgba(C(r), C(g), C(b));
        }
    }
}
