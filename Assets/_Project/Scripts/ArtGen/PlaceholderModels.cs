using System;
using System.Collections.Generic;

namespace Vaultbreakers.ArtGen
{
    /// <summary>
    /// Every placeholder model, keyed by the id the game uses (class ids, enemy definition ids, familiar ids, loot/tile
    /// ids). Silhouettes follow the art direction's shape language (docs/07): Vanguard = square/tower shield,
    /// Duelist = triangles/long coat, Ranger = asymmetric hood + bow, Arcanist = circles/rings, Delver = rounded +
    /// backpack + lantern, Mender = soft curves + bell staff. Units: metres; origin at the feet; facing −Z.
    /// Submesh 1 (TRIM) is tinted at runtime: seat colour on hunters, colour variant on familiars, purple on elites.
    /// </summary>
    public static class PlaceholderModels
    {
        public const int Body = 0, Trim = 1;
        private static int P(string swatch) => Palette.Index(swatch);

        public static readonly string[] Hunters = { "vanguard", "duelist", "ranger", "arcanist", "delver", "mender" };
        public static readonly string[] Enemies = { "monster_t1", "monster_t3", "monster_t5", "pursuer" };
        public static readonly string[] Familiars = { "emberling", "pebblet", "glimmer", "brood" };
        public static readonly string[] Loot = { "loot_relic", "loot_treasure", "loot_egg" };
        public static readonly string[] Tiles = { "tile_floor", "tile_wall", "tile_rubble", "tile_water", "tile_lava", "tile_highground", "tile_exit" };

        public static IEnumerable<string> All()
        {
            foreach (string[] group in new[] { Hunters, Enemies, Familiars, Loot, Tiles }) foreach (string id in group) yield return id;
        }

        public static MeshData Build(string id)
        {
            switch (id)
            {
                case "vanguard": return Vanguard();
                case "duelist": return Duelist();
                case "ranger": return Ranger();
                case "arcanist": return Arcanist();
                case "delver": return Delver();
                case "mender": return Mender();
                case "monster_t1": return Gloomling();
                case "monster_t3": return HuskBrute();
                case "monster_t5": return EliteGloom();
                case "pursuer": return Reclaimer();
                case "emberling": return Emberling();
                case "pebblet": return Pebblet();
                case "glimmer": return Glimmer();
                case "brood": return Brood();
                case "loot_relic": return Relic();
                case "loot_treasure": return Treasure();
                case "loot_egg": return Egg();
                case "tile_floor": return Floor("tile_floor", "stone", "stone_light");
                case "tile_wall": return Wall();
                case "tile_rubble": return Rubble();
                case "tile_water": return Liquid("tile_water", "water", "water_light");
                case "tile_lava": return Liquid("tile_lava", "lava", "lava_crust");
                case "tile_highground": return HighGround();
                case "tile_exit": return Exit();
                default: throw new ArgumentException("no placeholder model for " + id);
            }
        }

        // ------------------------------------------------------------------ hunters (≈1.1 m, 4.5 heads, chunky readable parts)

        private static MeshBuilder Humanoid(string name, string legs, string torso, string arms, string hair, float torsoWidth = 0.34f,
            bool longHair = false)
        {
            var b = new MeshBuilder(name);
            b.Box(new V3(-0.09f, 0.2f, 0), new V3(0.13f, 0.4f, 0.15f), P(legs));             // legs
            b.Box(new V3(0.09f, 0.2f, 0), new V3(0.13f, 0.4f, 0.15f), P(legs));
            b.Box(new V3(-0.09f, 0.03f, -0.03f), new V3(0.15f, 0.07f, 0.22f), P("leather_dark")); // boots
            b.Box(new V3(0.09f, 0.03f, -0.03f), new V3(0.15f, 0.07f, 0.22f), P("leather_dark"));
            b.Box(new V3(0, 0.58f, 0), new V3(torsoWidth, 0.38f, 0.2f), P(torso));         // torso
            b.Box(new V3(0, 0.42f, 0), new V3(torsoWidth + 0.02f, 0.06f, 0.22f), P("white"), Trim); // seat-colour belt
            b.Box(new V3(-torsoWidth / 2 - 0.06f, 0.58f, 0), new V3(0.1f, 0.34f, 0.11f), P(arms)); // arms
            b.Box(new V3(torsoWidth / 2 + 0.06f, 0.58f, 0), new V3(0.1f, 0.34f, 0.11f), P(arms));
            b.Sphere(new V3(0, 0.92f, 0), 0.17f, P("skin"), Body, true);                     // big anime head
            b.Sphere(new V3(0, 0.98f, 0.03f), new V3(0.18f, 0.14f, 0.17f), P(hair), Body, true); // hair cap
            if (longHair) b.Box(new V3(0, 0.82f, 0.12f), new V3(0.26f, 0.26f, 0.06f), P(hair));
            b.Box(new V3(-0.06f, 0.92f, -0.16f), new V3(0.05f, 0.06f, 0.02f), P("ink"));      // eyes
            b.Box(new V3(0.06f, 0.92f, -0.16f), new V3(0.05f, 0.06f, 0.02f), P("ink"));
            return b;
        }

        private static MeshData Vanguard()
        {
            MeshBuilder b = Humanoid("vanguard", "metal_dark", "metal", "metal", "hair_dark", 0.4f);
            b.Prism(new V3(0, 1.02f, 0), 0.19f, 0.14f, 8, P("metal"));                       // helm
            b.Box(new V3(-0.29f, 0.74f, 0), new V3(0.16f, 0.08f, 0.2f), P("white"), Trim);   // pauldrons (seat colour)
            b.Box(new V3(0.29f, 0.74f, 0), new V3(0.16f, 0.08f, 0.2f), P("white"), Trim);
            b.Box(new V3(-0.36f, 0.52f, -0.12f), new V3(0.06f, 0.62f, 0.42f), P("metal_dark")); // tower shield
            b.Box(new V3(-0.4f, 0.55f, -0.12f), new V3(0.02f, 0.3f, 0.18f), P("white"), Trim);  // shield emblem
            b.Box(new V3(0.34f, 0.5f, -0.16f), new V3(0.05f, 0.42f, 0.05f), P("metal"));      // short sword
            return b.Data;
        }

        private static MeshData Duelist()
        {
            MeshBuilder b = Humanoid("duelist", "leather_dark", "cloth_red", "cloth_red", "hair_light", 0.32f, longHair: true);
            b.Prism(new V3(0, 0.36f, 0.02f), 0.22f, 0.36f, 6, P("cloth_red"), Body, default, 0.18f); // long coat tails
            b.Box(new V3(0, 0.78f, -0.02f), new V3(0.3f, 0.08f, 0.24f), P("white"), Trim);    // scarf
            b.Box(new V3(-0.28f, 0.55f, -0.22f), new V3(0.03f, 0.62f, 0.03f), P("metal"), Body, new V3(-35, 0, 20)); // twin blades
            b.Box(new V3(0.28f, 0.55f, -0.22f), new V3(0.03f, 0.62f, 0.03f), P("metal"), Body, new V3(-35, 0, -20));
            b.Cone(new V3(0, 1.1f, 0.05f), 0.08f, 0.12f, 4, P("hair_light"), Body, new V3(20, 0, 0)); // spiky tuft
            return b.Data;
        }

        private static MeshData Ranger()
        {
            MeshBuilder b = Humanoid("ranger", "leather", "cloth_green", "leather", "hair_dark", 0.3f);
            b.Cone(new V3(0.03f, 1.04f, 0.04f), 0.2f, 0.32f, 6, P("cloth_green"), Body, new V3(-10, 0, -8)); // asymmetric hood
            b.Box(new V3(0, 0.75f, 0.02f), new V3(0.32f, 0.07f, 0.24f), P("white"), Trim);    // cloak clasp band
            b.Ring(new V3(-0.34f, 0.6f, -0.08f), 0.32f, 0.035f, 7, P("wood"), Body, new V3(0, 90, 0), 150f, 105f); // bow arc
            b.Prism(new V3(0.14f, 0.68f, 0.16f), 0.06f, 0.4f, 6, P("leather_dark"), Body, new V3(0, 0, -15)); // quiver
            b.Box(new V3(0.17f, 0.92f, 0.16f), new V3(0.05f, 0.08f, 0.05f), P("white"), Trim);   // fletching
            return b.Data;
        }

        private static MeshData Arcanist()
        {
            MeshBuilder b = Humanoid("arcanist", "cloth_purple", "cloth_purple", "cloth_purple", "hair_light", 0.3f, longHair: true);
            b.Cone(new V3(0, 0.3f, 0), 0.3f, 0.6f, 8, P("cloth_purple"), Body);               // robe
            b.Cone(new V3(0, 1.2f, 0.02f), 0.2f, 0.38f, 8, P("cloth_purple"), Body, new V3(-12, 0, 0)); // pointed hat
            b.Ring(new V3(0, 1.08f, 0.02f), 0.24f, 0.04f, 10, P("white"), Trim, new V3(90, 0, 0)); // hat brim ring
            b.Sphere(new V3(0.36f, 0.82f, -0.12f), 0.09f, P("glow_cyan"));                    // floating orb
            b.Ring(new V3(0.36f, 0.82f, -0.12f), 0.17f, 0.025f, 10, P("gold"), Body, new V3(60, 20, 0)); // orbit rings
            b.Ring(new V3(0.36f, 0.82f, -0.12f), 0.15f, 0.025f, 10, P("gold"), Body, new V3(-40, 70, 0));
            return b.Data;
        }

        private static MeshData Delver()
        {
            MeshBuilder b = Humanoid("delver", "leather", "leather", "cloth_cream", "hair_dark", 0.38f);
            b.Box(new V3(0, 0.62f, 0.2f), new V3(0.36f, 0.42f, 0.22f), P("leather_dark"));   // big backpack
            b.Box(new V3(0, 0.86f, 0.2f), new V3(0.3f, 0.08f, 0.18f), P("white"), Trim);      // bedroll (seat colour)
            b.Prism(new V3(0.28f, 0.4f, -0.08f), 0.05f, 0.12f, 6, P("glow_gold"));            // lantern on hip
            b.Box(new V3(0.28f, 0.48f, -0.08f), new V3(0.08f, 0.03f, 0.08f), P("metal_dark"));
            b.Box(new V3(0, 0.97f, -0.12f), new V3(0.26f, 0.06f, 0.06f), P("metal"));          // goggles band
            b.Prism(new V3(0, 1.04f, 0), 0.2f, 0.06f, 8, P("leather"), Body, default, 0.14f);  // rounded cap
            return b.Data;
        }

        private static MeshData Mender()
        {
            MeshBuilder b = Humanoid("mender", "cloth_cream", "cloth_cream", "cloth_cream", "hair_light", 0.3f, longHair: true);
            b.Cone(new V3(0, 0.32f, 0), 0.28f, 0.64f, 10, P("cloth_cream"), Body);            // soft robe
            b.Box(new V3(0, 0.62f, -0.11f), new V3(0.08f, 0.3f, 0.02f), P("white"), Trim);    // stole (seat colour)
            b.Ring(new V3(0, 1.2f, 0), 0.16f, 0.025f, 12, P("glow_gold"), Body, new V3(90, 0, 0)); // halo
            b.Prism(new V3(0.32f, 0.62f, -0.06f), 0.025f, 1.1f, 6, P("wood"));                 // staff
            b.Sphere(new V3(0.32f, 1.2f, -0.06f), 0.07f, P("gold"));                            // bell
            b.Cone(new V3(0.32f, 1.12f, -0.06f), 0.08f, 0.1f, 8, P("gold"), Body, new V3(180, 0, 0));
            return b.Data;
        }

        // ------------------------------------------------------------------ enemies

        private static MeshData Gloomling()
        {
            var b = new MeshBuilder("monster_t1");
            b.Sphere(new V3(0, 0.3f, 0), new V3(0.3f, 0.28f, 0.32f), P("monster_gray"), Body, true); // hunched blob
            b.Sphere(new V3(-0.1f, 0.38f, -0.26f), 0.05f, P("glow_cyan"));                          // eyes
            b.Sphere(new V3(0.1f, 0.38f, -0.26f), 0.05f, P("glow_cyan"));
            b.Cone(new V3(-0.24f, 0.12f, -0.18f), 0.05f, 0.14f, 4, P("bone"), Body, new V3(-70, 0, 0)); // claws
            b.Cone(new V3(0.24f, 0.12f, -0.18f), 0.05f, 0.14f, 4, P("bone"), Body, new V3(-70, 0, 0));
            b.Cone(new V3(0, 0.6f, 0.08f), 0.06f, 0.16f, 4, P("monster_dark"), Body, new V3(25, 0, 0)); // back spike
            return b.Data;
        }

        private static MeshData HuskBrute()
        {
            var b = new MeshBuilder("monster_t3");
            b.Box(new V3(0, 0.55f, 0), new V3(0.62f, 0.62f, 0.42f), P("stone_dark"));          // slab torso
            b.Box(new V3(-0.42f, 0.42f, -0.05f), new V3(0.22f, 0.7f, 0.26f), P("stone"));      // huge arms
            b.Box(new V3(0.42f, 0.42f, -0.05f), new V3(0.22f, 0.7f, 0.26f), P("stone"));
            b.Box(new V3(-0.42f, 0.06f, -0.08f), new V3(0.28f, 0.14f, 0.32f), P("stone_dark"));  // fists
            b.Box(new V3(0.42f, 0.06f, -0.08f), new V3(0.28f, 0.14f, 0.32f), P("stone_dark"));
            b.Box(new V3(0, 0.95f, -0.05f), new V3(0.24f, 0.2f, 0.22f), P("stone"));           // small head
            b.Box(new V3(0, 0.96f, -0.17f), new V3(0.16f, 0.04f, 0.02f), P("ember"));           // ember eye slit
            b.Box(new V3(-0.12f, 0.12f, 0), new V3(0.18f, 0.24f, 0.22f), P("stone_dark"));      // stubby legs
            b.Box(new V3(0.12f, 0.12f, 0), new V3(0.18f, 0.24f, 0.22f), P("stone_dark"));
            return b.Data;
        }

        private static MeshData EliteGloom()
        {
            var b = new MeshBuilder("monster_t5");
            b.Sphere(new V3(0, 0.42f, 0), new V3(0.4f, 0.38f, 0.42f), P("monster_dark"), Body, true);
            b.Sphere(new V3(0, 0.45f, -0.05f), new V3(0.3f, 0.2f, 0.36f), P("white"), Trim, false); // elite markings (purple tint)
            b.Cone(new V3(-0.18f, 0.82f, -0.05f), 0.07f, 0.3f, 5, P("bone"), Body, new V3(0, 0, 25)); // horns
            b.Cone(new V3(0.18f, 0.82f, -0.05f), 0.07f, 0.3f, 5, P("bone"), Body, new V3(0, 0, -25));
            b.Sphere(new V3(-0.13f, 0.52f, -0.36f), 0.06f, P("glow_green"));
            b.Sphere(new V3(0.13f, 0.52f, -0.36f), 0.06f, P("glow_green"));
            b.Cone(new V3(-0.34f, 0.15f, -0.25f), 0.07f, 0.2f, 4, P("bone"), Body, new V3(-70, 0, 0));
            b.Cone(new V3(0.34f, 0.15f, -0.25f), 0.07f, 0.2f, 4, P("bone"), Body, new V3(-70, 0, 0));
            return b.Data;
        }

        private static MeshData Reclaimer()
        {
            var b = new MeshBuilder("pursuer");
            b.Cone(new V3(0, 0.75f, 0), 0.38f, 1.5f, 8, P("black"));                             // tall robe
            b.Cone(new V3(0, 1.62f, 0.02f), 0.2f, 0.4f, 6, P("monster_dark"), Body, new V3(-8, 0, 0)); // deep hood
            b.Box(new V3(-0.06f, 1.5f, -0.15f), new V3(0.05f, 0.03f, 0.02f), P("glow_gold"));   // eyes in the dark
            b.Box(new V3(0.06f, 1.5f, -0.15f), new V3(0.05f, 0.03f, 0.02f), P("glow_gold"));
            for (int i = 0; i < 4; i++)                                                           // chains around the robe
                b.Ring(new V3(0, 0.35f + i * 0.28f, 0), 0.34f - i * 0.06f, 0.025f, 10, P("metal_dark"), Body, new V3(90, 0, 0));
            b.Box(new V3(0.32f, 1.05f, -0.08f), new V3(0.08f, 0.5f, 0.08f), P("black"), Body, new V3(0, 0, -25)); // arm
            b.Box(new V3(0.46f, 0.72f, -0.1f), new V3(0.015f, 0.32f, 0.015f), P("metal_dark")); // censer chain
            b.Cone(new V3(0.46f, 0.52f, -0.1f), 0.1f, 0.14f, 6, P("gold"));                      // hourglass censer
            b.Cone(new V3(0.46f, 0.38f, -0.1f), 0.1f, 0.14f, 6, P("gold"), Body, new V3(180, 0, 0));
            b.Sphere(new V3(0.46f, 0.45f, -0.1f), 0.035f, P("glow_gold"));
            return b.Data;
        }

        // ------------------------------------------------------------------ familiars (BODY is trim → tinted by colour variant)

        private static MeshData Emberling()
        {
            var b = new MeshBuilder("emberling");
            b.Sphere(new V3(0, 0.14f, 0), new V3(0.12f, 0.1f, 0.14f), P("white"), Trim, true);   // body
            b.Sphere(new V3(0, 0.25f, -0.12f), 0.08f, P("white"), Trim, true);                   // head
            b.Box(new V3(-0.14f, 0.2f, 0.02f), new V3(0.18f, 0.015f, 0.12f), P("white"), Trim, new V3(0, 0, 25)); // wings
            b.Box(new V3(0.14f, 0.2f, 0.02f), new V3(0.18f, 0.015f, 0.12f), P("white"), Trim, new V3(0, 0, -25));
            b.Cone(new V3(0, 0.12f, 0.2f), 0.04f, 0.16f, 4, P("white"), Trim, new V3(-80, 0, 0)); // tail
            b.Cone(new V3(0, 0.36f, -0.1f), 0.04f, 0.1f, 4, P("ember"));                         // flame tuft
            b.Box(new V3(-0.035f, 0.27f, -0.19f), new V3(0.025f, 0.03f, 0.01f), P("ink"));
            b.Box(new V3(0.035f, 0.27f, -0.19f), new V3(0.025f, 0.03f, 0.01f), P("ink"));
            return b.Data;
        }

        private static MeshData Pebblet()
        {
            var b = new MeshBuilder("pebblet");
            b.Sphere(new V3(0, 0.1f, 0), new V3(0.16f, 0.1f, 0.18f), P("white"), Trim, true);    // shell dome
            b.Box(new V3(0, 0.17f, 0), new V3(0.1f, 0.05f, 0.1f), P("stone_dark"), Body, new V3(0, 45, 0)); // shell plate
            b.Sphere(new V3(0, 0.1f, -0.19f), 0.06f, P("stone_light"));                            // head
            for (int i = 0; i < 4; i++)
                b.Box(new V3(i % 2 == 0 ? -0.11f : 0.11f, 0.03f, i < 2 ? -0.09f : 0.09f), new V3(0.05f, 0.06f, 0.05f), P("stone_light"));
            b.Box(new V3(-0.025f, 0.12f, -0.24f), new V3(0.02f, 0.02f, 0.01f), P("ink"));
            b.Box(new V3(0.025f, 0.12f, -0.24f), new V3(0.02f, 0.02f, 0.01f), P("ink"));
            return b.Data;
        }

        private static MeshData Glimmer()
        {
            var b = new MeshBuilder("glimmer");
            b.Sphere(new V3(0, 0.2f, 0), new V3(0.05f, 0.05f, 0.1f), P("hair_dark"));             // body
            b.Sphere(new V3(0, 0.18f, 0.1f), 0.05f, P("glow_gold"));                               // glowing abdomen
            for (int i = 0; i < 4; i++)                                                            // four wings (tinted)
                b.Box(new V3(i % 2 == 0 ? -0.1f : 0.1f, 0.22f, i < 2 ? -0.03f : 0.05f), new V3(0.16f, 0.01f, 0.1f), P("white"), Trim,
                    new V3(0, i < 2 ? -15 : 15, i % 2 == 0 ? 20 : -20));
            b.Box(new V3(-0.025f, 0.28f, -0.09f), new V3(0.01f, 0.08f, 0.01f), P("hair_dark"), Body, new V3(-20, 0, 15)); // antennae
            b.Box(new V3(0.025f, 0.28f, -0.09f), new V3(0.01f, 0.08f, 0.01f), P("hair_dark"), Body, new V3(-20, 0, -15));
            return b.Data;
        }

        private static MeshData Brood()
        {
            var b = new MeshBuilder("brood");
            b.Sphere(new V3(0, 0.12f, 0), new V3(0.15f, 0.12f, 0.15f), P("white"), Trim, true);  // blob
            b.Prism(new V3(-0.06f, 0.26f, -0.04f), 0.015f, 0.1f, 5, P("white"), Trim, new V3(0, 0, 15)); // eyestalks
            b.Prism(new V3(0.06f, 0.26f, -0.04f), 0.015f, 0.1f, 5, P("white"), Trim, new V3(0, 0, -15));
            b.Sphere(new V3(-0.075f, 0.32f, -0.04f), 0.035f, P("bone"));
            b.Sphere(new V3(0.075f, 0.32f, -0.04f), 0.035f, P("bone"));
            b.Sphere(new V3(-0.075f, 0.32f, -0.07f), 0.015f, P("ink"));
            b.Sphere(new V3(0.075f, 0.32f, -0.07f), 0.015f, P("ink"));
            b.Sphere(new V3(0.08f, 0.05f, 0.1f), 0.04f, P("moss"));                                 // mire bubbles
            b.Sphere(new V3(-0.1f, 0.04f, 0.06f), 0.03f, P("moss"));
            return b.Data;
        }

        // ------------------------------------------------------------------ loot

        private static MeshData Relic()
        {
            var b = new MeshBuilder("loot_relic");
            b.Prism(new V3(0, 0.04f, 0), 0.14f, 0.08f, 8, P("gold"), Body, default, 0.1f);        // base
            b.Prism(new V3(0, 0.18f, 0), 0.03f, 0.2f, 6, P("gold"));                              // stem
            b.Prism(new V3(0, 0.33f, 0), 0.06f, 0.1f, 8, P("gold"), Body, default, 0.13f);        // cup
            b.Sphere(new V3(0, 0.45f, 0), 0.08f, P("glow_cyan"));                                  // gem
            b.Ring(new V3(0, 0.45f, 0), 0.13f, 0.015f, 12, P("glow_gold"), Body, new V3(80, 0, 0)); // halo glint
            return b.Data;
        }

        private static MeshData Treasure()
        {
            var b = new MeshBuilder("loot_treasure");
            b.Box(new V3(0, 0.12f, 0), new V3(0.4f, 0.24f, 0.28f), P("wood"));                    // chest body
            b.Prism(new V3(0, 0.25f, 0), 0.14f, 0.4f, 6, P("wood_dark"), Body, new V3(0, 0, 90), -1f, 1f); // rounded lid
            b.Box(new V3(-0.14f, 0.18f, 0), new V3(0.04f, 0.38f, 0.3f), P("gold"));               // bands
            b.Box(new V3(0.14f, 0.18f, 0), new V3(0.04f, 0.38f, 0.3f), P("gold"));
            b.Box(new V3(0, 0.2f, -0.15f), new V3(0.07f, 0.08f, 0.02f), P("gold"));               // lock
            return b.Data;
        }

        private static MeshData Egg()
        {
            var b = new MeshBuilder("loot_egg");
            b.Sphere(new V3(0, 0.18f, 0), new V3(0.12f, 0.17f, 0.12f), P("egg_shell"), Body, true);
            b.Sphere(new V3(0.07f, 0.24f, -0.07f), 0.03f, P("egg_spot"));
            b.Sphere(new V3(-0.08f, 0.15f, -0.06f), 0.025f, P("egg_spot"));
            b.Sphere(new V3(0.02f, 0.3f, 0.08f), 0.025f, P("egg_spot"));
            b.Prism(new V3(0, 0.02f, 0), 0.12f, 0.04f, 8, P("moss"));                               // nest
            return b.Data;
        }

        // ------------------------------------------------------------------ tiles (1 m grid, top surface at y = 0)

        private static MeshData Floor(string id, string main, string accent)
        {
            var b = new MeshBuilder(id);
            b.Box(new V3(0, -0.12f, 0), new V3(0.98f, 0.2f, 0.98f), P(main));
            b.Box(new V3(0, -0.015f, 0), new V3(0.86f, 0.03f, 0.86f), P(accent));                 // bevelled top inset
            b.Box(new V3(0, -0.004f, 0), new V3(0.86f, 0.012f, 0.03f), P(main));                  // flagstone seam
            return b.Data;
        }

        private static MeshData Wall()
        {
            var b = new MeshBuilder("tile_wall");
            b.Box(new V3(0, 0.5f, 0), new V3(1f, 1.2f, 1f), P("stone_dark"));
            for (int row = 0; row < 3; row++)                                                     // brick courses
                for (int i = 0; i < 2; i++)
                {
                    float x = (i - 0.5f) * 0.5f + (row % 2 == 0 ? -0.03f : 0.03f); // staggered, but inside the tile
                    b.Box(new V3(x, 0.1f + row * 0.36f, -0.505f), new V3(0.42f, 0.3f, 0.02f), P("stone"));
                }
            b.Box(new V3(0, 1.11f, 0), new V3(1.02f, 0.06f, 1.02f), P("stone_light"));            // cap
            return b.Data;
        }

        private static MeshData Rubble()
        {
            var b = new MeshBuilder("tile_rubble");
            b.Box(new V3(0, -0.12f, 0), new V3(0.98f, 0.2f, 0.98f), P("stone"));
            b.Box(new V3(-0.2f, 0.07f, -0.15f), new V3(0.3f, 0.18f, 0.25f), P("stone_dark"), Body, new V3(10, 25, 5));
            b.Box(new V3(0.22f, 0.05f, 0.18f), new V3(0.26f, 0.14f, 0.22f), P("stone_light"), Body, new V3(-8, -30, 12));
            b.Box(new V3(0.15f, 0.04f, -0.25f), new V3(0.16f, 0.1f, 0.14f), P("rust"), Body, new V3(15, 50, 0));
            b.Box(new V3(-0.22f, 0.03f, 0.25f), new V3(0.14f, 0.08f, 0.12f), P("stone_dark"), Body, new V3(0, 10, -15));
            return b.Data;
        }

        private static MeshData Liquid(string id, string main, string accent)
        {
            var b = new MeshBuilder(id);
            b.Box(new V3(0, -0.16f, 0), new V3(0.98f, 0.14f, 0.98f), P("stone_dark"));
            b.Box(new V3(0, -0.07f, 0), new V3(0.9f, 0.04f, 0.9f), P(main));
            b.Box(new V3(-0.18f, -0.045f, 0.1f), new V3(0.3f, 0.01f, 0.06f), P(accent));          // ripples / crust
            b.Box(new V3(0.2f, -0.045f, -0.18f), new V3(0.22f, 0.01f, 0.05f), P(accent));
            return b.Data;
        }

        private static MeshData HighGround()
        {
            var b = new MeshBuilder("tile_highground");
            b.Box(new V3(0, 0.08f, 0), new V3(0.98f, 0.36f, 0.98f), P("stone_light"));
            b.Box(new V3(0, -0.06f, -0.42f), new V3(0.6f, 0.08f, 0.16f), P("stone"));            // step
            b.Box(new V3(0, 0.265f, 0), new V3(0.8f, 0.01f, 0.8f), P("stone"));
            return b.Data;
        }

        private static MeshData Exit()
        {
            var b = new MeshBuilder("tile_exit");
            b.Box(new V3(0, -0.12f, 0), new V3(0.98f, 0.2f, 0.98f), P("stone"));
            b.Prism(new V3(0, -0.01f, 0), 0.4f, 0.02f, 12, P("glow_green"));                      // portal disk
            b.Prism(new V3(-0.4f, 0.45f, 0.3f), 0.07f, 0.9f, 6, P("stone_light"));                 // arch pillars
            b.Prism(new V3(0.4f, 0.45f, 0.3f), 0.07f, 0.9f, 6, P("stone_light"));
            b.Box(new V3(0, 0.92f, 0.3f), new V3(0.95f, 0.1f, 0.14f), P("stone_light"));
            b.Box(new V3(0, 0.45f, 0.31f), new V3(0.66f, 0.8f, 0.02f), P("glow_green"));           // shimmering veil
            return b.Data;
        }
    }
}
