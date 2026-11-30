using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Vaultbreakers.ArtGen;
using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Content;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.ProcGen;

namespace Vaultbreakers.Tests
{
    /// <summary>
    /// Placeholder art (engine-free generator): every game id has art, meshes are valid and in budget, and PNGs are
    /// well-formed. New content without art fails here instead of silently showing a capsule.
    /// </summary>
    public sealed class ArtGenTests
    {
        // docs/07 budgets (Switch): hunters ≤ 4k tris, monsters ≤ 3k, familiars ≤ 1.5k, props/tiles ≤ 500.
        private static int Budget(string id) =>
            PlaceholderModels.Hunters.Contains(id) ? 4000 : PlaceholderModels.Enemies.Contains(id) ? 3000
            : PlaceholderModels.Familiars.Contains(id) ? 1500 : 500;

        [Test]
        public void EveryModelBuildsValidMeshesWithinBudget()
        {
            foreach (string id in PlaceholderModels.All())
            {
                MeshData m = PlaceholderModels.Build(id);
                Assert.That(m.TriangleCount, Is.GreaterThan(0), id);
                Assert.That(m.TriangleCount, Is.LessThanOrEqualTo(Budget(id)), id);
                Assert.That(m.Normals.Count, Is.EqualTo(m.Positions.Count), id);
                Assert.That(m.UVs.Count, Is.EqualTo(m.Positions.Count), id);
                foreach (List<int> sub in m.Submeshes)
                {
                    Assert.That(sub.Count % 3, Is.Zero, id);
                    Assert.That(sub.All(i => i >= 0 && i < m.Positions.Count), id + ": index out of range");
                }
                Assert.That(m.Swatches.All(s => s >= 0 && s < Palette.Swatches.Count), id + ": bad swatch");
                foreach (V2 uv in m.UVs) Assert.That(uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1, id + ": UV outside texture");
                foreach (V3 n in m.Normals) Assert.That(Math.Abs(n.Length - 1f), Is.LessThan(1e-3f), id + ": normal not unit");
            }
        }

        [Test]
        public void ModelsStandOnTheirOriginAndFitTheGrid()
        {
            foreach (string id in PlaceholderModels.Hunters.Concat(PlaceholderModels.Enemies).Concat(PlaceholderModels.Familiars))
            {
                var (min, max) = PlaceholderModels.Build(id).Bounds();
                Assert.That(min.Y, Is.GreaterThan(-0.05f), id + " sinks below the floor");
                Assert.That(max.Y, Is.InRange(0.12f, 2.6f), id + " height");
            }
            foreach (string id in PlaceholderModels.Tiles)
            {
                var (min, max) = PlaceholderModels.Build(id).Bounds();
                Assert.That(max.X - min.X, Is.LessThanOrEqualTo(1.03f), id + " wider than a tile");
                Assert.That(max.Z - min.Z, Is.LessThanOrEqualTo(1.03f), id + " deeper than a tile");
            }
        }

        [Test]
        public void TintableTrimExistsWhereTheRuntimeTintsIt()
        {
            // Seat colour (hunters), colour variant (familiars) and elite purple go to submesh 1.
            foreach (string id in PlaceholderModels.Hunters.Concat(PlaceholderModels.Familiars).Append("monster_t5"))
                Assert.That(PlaceholderModels.Build(id).Submeshes[PlaceholderModels.Trim].Count, Is.GreaterThan(0), id);
        }

        [Test]
        public void CatalogCoversEveryGameId()
        {
            CollectionAssert.IsSubsetOf(LaunchContent.Classes, PlaceholderModels.Hunters);
            CollectionAssert.IsSubsetOf(LaunchContent.Classes, PlaceholderTextures.Classes);
            CollectionAssert.IsSubsetOf(LaunchContent.FamiliarIds, PlaceholderModels.Familiars);
            foreach (SpawnTier tier in Enum.GetValues(typeof(SpawnTier)))
                CollectionAssert.Contains(PlaceholderModels.Enemies, LaunchContent.Monster(tier).DefinitionId);
            CollectionAssert.Contains(PlaceholderModels.Enemies, MatchController.DefaultPursuer().DefinitionId);

            foreach (var skill in LaunchContent.AllSkills()) CollectionAssert.Contains(PlaceholderTextures.Skills, skill.Id);
            foreach (string fam in LaunchContent.FamiliarIds)
            {
                var h = new HunterSetup();
                LaunchContent.EquipFamiliar(h, fam);
                CollectionAssert.Contains(PlaceholderTextures.Skills, h.FamiliarActive.Id, fam + " active");
            }
            foreach (StatusType st in Enum.GetValues(typeof(StatusType)))
                CollectionAssert.Contains(PlaceholderTextures.Statuses, st.ToString().ToLowerInvariant());
            CollectionAssert.AreEquivalent(FamiliarColors.Table.Select(v => v.Id), PlaceholderTextures.FamiliarColorIds);
        }

        [Test]
        public void TexturesAreWellFormedPngs()
        {
            var paths = new HashSet<string>();
            foreach ((string path, Image img) in PlaceholderTextures.All())
            {
                Assert.That(paths.Add(path), "duplicate " + path);
                byte[] png = img.EncodePng();
                byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
                CollectionAssert.AreEqual(sig, png.Take(8).ToArray(), path);
                Assert.That(System.Text.Encoding.ASCII.GetString(png, 12, 4), Is.EqualTo("IHDR"), path);
                Assert.That(BigEndian(png, 16), Is.EqualTo(img.Width), path);
                Assert.That(BigEndian(png, 20), Is.EqualTo(img.Height), path);
                Assert.That(System.Text.Encoding.ASCII.GetString(png, png.Length - 8, 4), Is.EqualTo("IEND"), path);
            }
            Assert.That(paths, Has.Member("Palette/palette.png"));
            Assert.That(paths, Has.Member("Cards/card_back.png"));
        }

        [Test]
        public void PaletteSwatchesMapToTheirOwnCells()
        {
            Image tex = Palette.Texture();
            Assert.That(tex.Width, Is.EqualTo(Palette.Size));
            for (int i = 0; i < Palette.Swatches.Count; i++)
            {
                V2 uv = Palette.SwatchUV(i);
                int x = (int)(uv.X * Palette.Size), y = Palette.Size - 1 - (int)(uv.Y * Palette.Size); // image rows go down
                Rgba c = tex.Get(x, y), want = Palette.Swatches[i].color;
                Assert.That((c.R, c.G, c.B), Is.EqualTo((want.R, want.G, want.B)), Palette.Swatches[i].name);
            }
        }

        private static int BigEndian(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
    }
}
