using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using PlaceholderModels = Vaultbreakers.ArtGen.PlaceholderModels;
using PlaceholderTextures = Vaultbreakers.ArtGen.PlaceholderTextures;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Data;
using Vaultbreakers.Runtime.Board;
using Vaultbreakers.Runtime.Bootstrap;
using Vaultbreakers.Runtime.Flow;
using Vaultbreakers.Runtime.Input;
using Vaultbreakers.Runtime.Prototype;
using Vaultbreakers.Runtime.UI;
using Object = UnityEngine.Object;

namespace Vaultbreakers.EditorTools
{
    /// <summary>
    /// "Vaultbreakers → Build Prototype Scenes": generates a complete, playable greybox prototype with zero manual setup.
    ///  1. Content assets from LaunchContent (ContentAssetGenerator)
    ///  2. Greybox materials + prefabs (tiles, units, loot markers, highlight, cursor)
    ///  3. Scenes: Boot, Title, ModeSelect (stub), Lobby, Hub (stub), Match, Results — UI built in code, every serialized
    ///     field wired via SerializedObject (so renames show up as warnings below, not silent nulls)
    ///  4. Build Settings (Boot first)
    /// Safe to re-run: it overwrites the generated scenes/prefabs/assets.
    /// </summary>
    public static class PrototypeSceneBuilder
    {
        private const string Scenes = "Assets/_Project/Scenes";
        private const string Prefabs = "Assets/_Project/Prefabs/Generated";
        private const string Materials = "Assets/_Project/Art/Materials/Generated";
        private const string InputAsset = "Assets/_Project/Settings/Vaultbreakers.inputactions";

        private static readonly List<string> Warnings = new List<string>();

        [MenuItem("Vaultbreakers/Build Prototype Scenes")]
        public static void Build()
        {
            Warnings.Clear();
            if (!EnsureTextMeshPro()) return;

            if (!RenderPipelineSetup.EnsureUrp()) Warnings.Add("URP not active: materials use the Built-in Standard shader (deprecated in newer Unity 6).");
            GameDatabase db = ContentAssetGenerator.Generate();
            int artCount = PlaceholderArtGenerator.Generate(); // models, card frames, icons (Assets/_Project/Art/Generated)
            if (artCount == 0) Warnings.Add("No placeholder art generated: greybox primitives are used instead.");
            ContentAssetGenerator.EnsureFolder(Scenes);
            ContentAssetGenerator.EnsureFolder(Prefabs);
            ContentAssetGenerator.EnsureFolder(Materials);

            var mats = BuildMaterials();
            var prefabs = BuildPrefabs(mats);
            var input = LoadInputReferences();

            var built = new List<string>
            {
                BuildBoot(db),
                BuildTitle(),
                BuildStub("ModeSelect"),
                BuildLobby(),
                BuildStub("Hub"),
                BuildMatch(prefabs, input),
                BuildResults()
            };
            EditorBuildSettings.scenes = built.Select(p => new EditorBuildSettingsScene(p, true)).ToArray();
            EditorSceneManager.OpenScene(built[0]);

            foreach (string w in Warnings) Debug.LogWarning("[Prototype builder] " + w);
            Debug.Log($"Prototype built: {built.Count} scenes. Press Play in Boot. Warnings: {Warnings.Count}. " +
                      "Controls: WASD/stick move cursor · Enter/A confirm · F/RT attack · M/X move-mode · Q,R skills · E interact · " +
                      "Space end turn · hold Tab/LT to peek · 1–6 / face buttons lock a secret card.");
        }

        // ------------------------------------------------------------------ TextMeshPro essentials

        private static bool EnsureTextMeshPro()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") != null) return true;
            // Import TMP Essential Resources (fonts/shaders/settings). Imported asynchronously, so ask for a re-run.
            Type importer = Type.GetType("TMPro.TMP_PackageResourceImporter, Unity.TextMeshPro.Editor");
            var method = importer?.GetMethod("ImportResources", new[] { typeof(bool), typeof(bool), typeof(bool) });
            if (method != null) method.Invoke(null, new object[] { true, false, false });
            else Debug.LogError("Import TextMeshPro Essential Resources (Window → TextMeshPro), then run this menu again.");
            EditorUtility.DisplayDialog("Vaultbreakers", "TextMeshPro essentials are being imported. Run 'Build Prototype Scenes' again once the import finishes.", "OK");
            return false;
        }

        // ------------------------------------------------------------------ materials & prefabs

        private sealed class Mats { public Material Floor, Wall, Water, Rubble, Lava, High, Exit, Unit, Loot, Highlight, Cursor; }
        private sealed class PrefabSet { public GameObject Floor, Wall, Water, Rubble, Lava, High, Exit, Unit, Loot, Highlight, Cursor; }

        private static Mats BuildMaterials()
        {
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            Shader lit = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            Shader unlit = Shader.Find(urp ? "Universal Render Pipeline/Unlit" : "Unlit/Color");
            Material M(string name, Color c, bool isUnlit = false)
            {
                var m = new Material(isUnlit ? unlit : lit) { color = c, enableInstancing = true };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                AssetDatabase.CreateAsset(m, $"{Materials}/{name}.mat");
                return m;
            }
            return new Mats
            {
                Floor = M("Floor", new Color(0.55f, 0.52f, 0.48f)), Wall = M("Wall", new Color(0.25f, 0.27f, 0.32f)),
                Water = M("Water", new Color(0.25f, 0.5f, 0.75f)), Rubble = M("Rubble", new Color(0.45f, 0.38f, 0.3f)),
                Lava = M("Lava", new Color(0.95f, 0.35f, 0.1f)), High = M("HighGround", new Color(0.7f, 0.66f, 0.58f)),
                Exit = M("Exit", new Color(0.3f, 0.95f, 0.6f)), Unit = M("Unit", Color.white), Loot = M("Loot", Color.white),
                Highlight = M("Highlight", new Color(0.3f, 0.85f, 1f), true), Cursor = M("Cursor", new Color(1f, 1f, 0.3f), true)
            };
        }

        private static PrefabSet BuildPrefabs(Mats m)
        {
            GameObject Prim(string name, PrimitiveType type, Vector3 scale, Vector3 offset, Material mat, bool keepCollider = false)
            {
                var root = new GameObject(name);
                GameObject g = GameObject.CreatePrimitive(type);
                g.transform.SetParent(root.transform, false);
                g.transform.localScale = scale;
                g.transform.localPosition = offset;
                g.GetComponent<Renderer>().sharedMaterial = mat;
                if (!keepCollider) Object.DestroyImmediate(g.GetComponent<Collider>());
                string path = $"{Prefabs}/{name}.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                return prefab;
            }
            var tile = new Vector3(0.98f, 0.2f, 0.98f);
            return new PrefabSet
            {
                Floor = Prim("Tile_Floor", PrimitiveType.Cube, tile, new Vector3(0, -0.1f, 0), m.Floor),
                Wall = Prim("Tile_Wall", PrimitiveType.Cube, new Vector3(1f, 1.2f, 1f), new Vector3(0, 0.5f, 0), m.Wall),
                Water = Prim("Tile_Water", PrimitiveType.Cube, tile, new Vector3(0, -0.15f, 0), m.Water),
                Rubble = Prim("Tile_Rubble", PrimitiveType.Cube, new Vector3(0.98f, 0.35f, 0.98f), new Vector3(0, -0.02f, 0), m.Rubble),
                Lava = Prim("Tile_Lava", PrimitiveType.Cube, tile, new Vector3(0, -0.15f, 0), m.Lava),
                High = Prim("Tile_HighGround", PrimitiveType.Cube, new Vector3(0.98f, 0.6f, 0.98f), new Vector3(0, 0.1f, 0), m.High),
                Exit = Prim("Tile_Exit", PrimitiveType.Cylinder, new Vector3(0.9f, 0.05f, 0.9f), Vector3.zero, m.Exit),
                Unit = Prim("Unit_Placeholder", PrimitiveType.Capsule, new Vector3(0.6f, 0.6f, 0.6f), new Vector3(0, 0.6f, 0), m.Unit),
                Loot = Prim("Loot_Marker", PrimitiveType.Cube, Vector3.one, Vector3.zero, m.Loot),
                Highlight = Prim("Tile_Highlight", PrimitiveType.Quad, new Vector3(0.9f, 0.9f, 1f), new Vector3(0, 0.02f, 0), m.Highlight)
                    .WithRotation(new Vector3(90, 0, 0)),
                Cursor = Prim("Cursor", PrimitiveType.Cube, new Vector3(1f, 0.05f, 1f), Vector3.zero, m.Cursor)
            };
        }

        private static GameObject WithRotation(this GameObject prefab, Vector3 euler)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            root.transform.GetChild(0).localRotation = Quaternion.Euler(euler);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // ------------------------------------------------------------------ input

        private static Dictionary<string, InputActionReference> LoadInputReferences()
        {
            var refs = new Dictionary<string, InputActionReference>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(InputAsset))
                if (o is InputActionReference r && r.action != null) refs[$"{r.action.actionMap.name}/{r.action.name}"] = r;
            if (refs.Count == 0) Warnings.Add($"No InputActionReferences found in {InputAsset} — is the Input System package installed?");
            return refs;
        }

        private static InputActionReference In(Dictionary<string, InputActionReference> refs, string key)
        {
            if (refs.TryGetValue(key, out InputActionReference r)) return r;
            Warnings.Add("Missing input action " + key);
            return null;
        }

        // ------------------------------------------------------------------ scenes

        private static Scene NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        private static string Save(Scene scene, string name)
        {
            string path = $"{Scenes}/{name}.unity";
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        private static string BuildBoot(GameDatabase db)
        {
            Scene s = NewScene();
            var cam = new GameObject("UI Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
            cam.cullingMask = 0;
            cam.depth = -10;

            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();

            var boot = new GameObject("Bootstrap");
            LocalPlayerRegistry registry = boot.AddComponent<LocalPlayerRegistry>();
            GameBootstrap bootstrap = boot.AddComponent<GameBootstrap>();
            Wire(bootstrap, ("database", db), ("playerRegistry", registry));
            return Save(s, "Boot");
        }

        private static string BuildStub(string name)
        {
            Scene s = NewScene();
            new GameObject(name + " (prototype stub — flow goes Title → Lobby → Match → Results)");
            return Save(s, name);
        }

        private static string BuildTitle()
        {
            Scene s = NewScene();
            Transform canvas = Canvas("Canvas");
            Text(canvas, "Title", "VAULTBREAKERS", 96, Box(0.1f, 0.6f, 0.9f, 0.85f));
            Text(canvas, "Subtitle", "greybox prototype", 36, Box(0.1f, 0.52f, 0.9f, 0.6f));
            Button play = Btn(canvas, "Play", "PLAY", Box(0.4f, 0.3f, 0.6f, 0.4f));
            Wire(canvas.gameObject.AddComponent<TitleController>(), ("playButton", play));
            return Save(s, "Title");
        }

        private static string BuildResults()
        {
            Scene s = NewScene();
            Transform canvas = Canvas("Canvas");
            TMP_Text label = Text(canvas, "Result", "Match over", 64, Box(0.1f, 0.5f, 0.9f, 0.75f));
            Button back = Btn(canvas, "Lobby", "BACK TO LOBBY", Box(0.38f, 0.3f, 0.62f, 0.4f));
            Wire(canvas.gameObject.AddComponent<ResultsController>(), ("resultLabel", label), ("lobbyButton", back));
            return Save(s, "Results");
        }

        private static string BuildLobby()
        {
            Scene s = NewScene();
            Transform canvas = Canvas("Canvas");
            Text(canvas, "Header", "LOBBY — press any button to join · add bots to fill seats", 40, Box(0.02f, 0.9f, 0.98f, 0.98f));

            // Left column: preset + mutators
            Button prev = Btn(canvas, "PrevPreset", "<", Box(0.02f, 0.78f, 0.06f, 0.85f));
            TMP_Text preset = Text(canvas, "Preset", "Preset", 32, Box(0.07f, 0.78f, 0.33f, 0.85f));
            Button next = Btn(canvas, "NextPreset", ">", Box(0.34f, 0.78f, 0.38f, 0.85f));
            (TMP_Text timeL, Button timeB) = Row(canvas, "TimeLimit", 0.68f);
            (TMP_Text timerL, Button timerB) = Row(canvas, "Timer", 0.58f);
            (TMP_Text wavesL, Button wavesB) = Row(canvas, "Waves", 0.48f);
            (TMP_Text equipL, Button equipB) = Row(canvas, "Equipment", 0.38f);
            Button fill = Btn(canvas, "FillBots", "FILL WITH BOTS", Box(0.02f, 0.22f, 0.38f, 0.3f));
            Button start = Btn(canvas, "Start", "START MATCH", Box(0.02f, 0.08f, 0.38f, 0.18f));
            TMP_Text warn = Text(canvas, "Warning", "", 26, Box(0.02f, 0.01f, 0.6f, 0.07f));
            warn.color = new Color(1f, 0.6f, 0.5f);

            // Right: six seats (2 columns × 3 rows)
            var lobby = canvas.gameObject.AddComponent<LobbyController>();
            var so = new SerializedObject(lobby);
            SerializedProperty slots = so.FindProperty("slots");
            slots.arraySize = 6;
            for (int i = 0; i < 6; i++)
            {
                int col = i % 2, row = i / 2;
                float x0 = 0.42f + col * 0.29f, y1 = 0.86f - row * 0.27f;
                Transform seat = Panel(canvas, $"Seat{i + 1}", new Color(0.15f, 0.16f, 0.2f, 0.9f), Box(x0, y1 - 0.25f, x0 + 0.27f, y1)).transform;
                SerializedProperty el = slots.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("title").objectReferenceValue = Text(seat, "Title", "Press any button to join", 26, Box(0.03f, 0.76f, 0.97f, 0.98f));
                el.FindPropertyRelative("hunterLabel").objectReferenceValue = Text(seat, "Hunter", "", 20, Box(0.03f, 0.53f, 0.97f, 0.76f));
                el.FindPropertyRelative("gearButton").objectReferenceValue = Btn(seat, "Gear", "GEAR", Box(0.03f, 0.29f, 0.48f, 0.5f));
                el.FindPropertyRelative("familiarButton").objectReferenceValue = Btn(seat, "Familiar", "FAMILIAR", Box(0.52f, 0.29f, 0.97f, 0.5f));
                el.FindPropertyRelative("addBotButton").objectReferenceValue = Btn(seat, "AddBot", "ADD BOT", Box(0.03f, 0.03f, 0.48f, 0.25f));
                el.FindPropertyRelative("difficultyButton").objectReferenceValue = Btn(seat, "Difficulty", "LEVEL", Box(0.03f, 0.03f, 0.31f, 0.25f));
                el.FindPropertyRelative("classButton").objectReferenceValue = Btn(seat, "Class", "CLASS", Box(0.35f, 0.03f, 0.64f, 0.25f));
                el.FindPropertyRelative("removeButton").objectReferenceValue = Btn(seat, "Remove", "REMOVE", Box(0.68f, 0.03f, 0.97f, 0.25f));
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Wire(lobby, ("presetLabel", preset), ("prevPreset", prev), ("nextPreset", next),
                ("timeLimitLabel", timeL), ("timeLimitButton", timeB), ("timerLabel", timerL), ("timerButton", timerB),
                ("wavesLabel", wavesL), ("wavesButton", wavesB), ("equipmentLabel", equipL), ("equipmentButton", equipB),
                ("fillBotsButton", fill), ("startButton", start), ("startWarning", warn));
            return Save(s, "Lobby");
        }

        private static (TMP_Text, Button) Row(Transform parent, string name, float y)
        {
            TMP_Text label = Text(parent, name + "Label", name, 28, Box(0.02f, y, 0.3f, y + 0.08f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Button b = Btn(parent, name + "Button", "CHANGE", Box(0.31f, y + 0.01f, 0.38f, y + 0.07f));
            return (label, b);
        }

        private static string BuildMatch(PrefabSet p, Dictionary<string, InputActionReference> input)
        {
            Scene s = NewScene();
            var camGo = new GameObject("Match Camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.07f, 0.09f);
            camGo.tag = "MainCamera";
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            light.shadows = LightShadows.Hard;

            var boardGo = new GameObject("Board");
            BoardView board = boardGo.AddComponent<BoardView>();
            MatchRunner runner = boardGo.AddComponent<MatchRunner>();
            BoardController controller = boardGo.AddComponent<BoardController>();
            ExchangeController exchange = boardGo.AddComponent<ExchangeController>();
            GameObject cursor = (GameObject)PrefabUtility.InstantiatePrefab(p.Cursor);
            cursor.name = "Cursor";

            // Generated placeholder art wins; greybox primitives remain as the fallback.
            GameObject Art(string id, GameObject fallback) { GameObject g = PlaceholderArtGenerator.Prefab(id); return g != null ? g : fallback; }
            p.Floor = Art("tile_floor", p.Floor); p.Wall = Art("tile_wall", p.Wall); p.Water = Art("tile_water", p.Water);
            p.Rubble = Art("tile_rubble", p.Rubble); p.Lava = Art("tile_lava", p.Lava); p.High = Art("tile_highground", p.High);
            p.Exit = Art("tile_exit", p.Exit);

            var tileSo = new SerializedObject(board);
            SerializedProperty tiles = tileSo.FindProperty("tilePrefabs");
            var map = new (TileType, GameObject)[]
            {
                (TileType.Floor, p.Floor), (TileType.Door, p.Floor), (TileType.Rubble, p.Rubble), (TileType.Water, p.Water),
                (TileType.Lava, p.Lava), (TileType.Exit, p.Exit), (TileType.HighGround, p.High)
            };
            tiles.arraySize = map.Length;
            for (int i = 0; i < map.Length; i++)
            {
                SerializedProperty el = tiles.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("type").enumValueIndex = Array.IndexOf(Enum.GetValues(typeof(TileType)), map[i].Item1);
                el.FindPropertyRelative("prefab").objectReferenceValue = map[i].Item2;
            }
            tileSo.ApplyModifiedPropertiesWithoutUndo();
            Wire(board, ("wallPrefab", p.Wall), ("unitPlaceholderPrefab", p.Unit), ("lootMarkerPrefab", p.Loot), ("frameCamera", cam),
                ("relicPrefab", PlaceholderArtGenerator.Prefab("loot_relic")), ("treasurePrefab", PlaceholderArtGenerator.Prefab("loot_treasure")),
                ("eggPrefab", PlaceholderArtGenerator.Prefab("loot_egg")));
            WireArtTable(board, "unitArt", PlaceholderModels.Hunters.Concat(PlaceholderModels.Enemies));
            WireArtTable(board, "familiarArt", PlaceholderModels.Familiars);

            // ---- UI
            Transform canvas = Canvas("HUD");
            TurnTimerView timer = BuildTimer(canvas);
            HandView hand = BuildHand(canvas, runner, controller, input);
            ReactionPanel reaction = BuildReaction(canvas, runner);
            SecretCommitPanel attackerPanel = BuildCommitPanel(canvas, "AttackerCommit", Box(0.01f, 0.32f, 0.3f, 0.7f), input);
            SecretCommitPanel defenderPanel = BuildCommitPanel(canvas, "DefenderCommit", Box(0.7f, 0.32f, 0.99f, 0.7f), input);

            TMP_Text banner = Text(canvas, "Banner", "", 52, Box(0.1f, 0.78f, 0.9f, 0.9f));
            TMP_Text reveal = Text(canvas, "Reveal", "", 44, Box(0.15f, 0.55f, 0.85f, 0.65f));
            reveal.color = new Color(1f, 0.9f, 0.4f);
            TMP_Text toast = Text(canvas, "Toast", "", 30, Box(0.3f, 0.26f, 0.7f, 0.31f));
            toast.color = new Color(1f, 0.6f, 0.5f);
            TMP_Text status = Text(canvas, "Status", "", 22, Box(0.01f, 0.72f, 0.45f, 0.99f));
            status.alignment = TextAlignmentOptions.TopLeft;
            MatchHud hud = canvas.gameObject.AddComponent<MatchHud>();
            Wire(hud, ("runner", runner), ("board", board), ("boardController", controller),
                ("banner", banner), ("reveal", reveal), ("toast", toast), ("status", status));
            BuildHudIcons(canvas, hud);
            foreach (Object cardUi in new Object[] { hand, attackerPanel, defenderPanel }) WireCardArt(cardUi);

            Wire(runner, ("board", board), ("timerView", timer));
            Wire(exchange, ("runner", runner), ("attackerPanel", attackerPanel), ("defenderPanel", defenderPanel));
            Wire(controller, ("runner", runner), ("worldCamera", cam), ("cursor", cursor.transform), ("highlightPrefab", p.Highlight),
                ("point", In(input, "Board/Point")), ("navigate", In(input, "Board/Navigate")), ("confirm", In(input, "Board/Confirm")),
                ("cancel", In(input, "Board/Cancel")), ("endTurn", In(input, "Board/EndTurn")), ("interact", In(input, "Board/Interact")),
                ("toggleMoveAction", In(input, "Board/ToggleMove")), ("skill1", In(input, "Board/Skill1")), ("skill2", In(input, "Board/Skill2")),
                ("attack", In(input, "Board/Attack")), ("exchange", exchange));
            return Save(s, "Match");
        }

        /// <summary>Fills a BoardView ArtEntry[] (id → generated prefab); missing prefabs are skipped (fallback capsule/orb).</summary>
        private static void WireArtTable(Object target, string field, IEnumerable<string> ids)
        {
            var so = new SerializedObject(target);
            SerializedProperty arr = so.FindProperty(field);
            if (arr == null) { Warnings.Add($"{target.GetType().Name}.{field} not found"); return; }
            var entries = ids.Select(id => (id, prefab: PlaceholderArtGenerator.Prefab(id))).Where(e => e.prefab != null).ToList();
            arr.arraySize = entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                SerializedProperty el = arr.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("id").stringValue = entries[i].id;
                el.FindPropertyRelative("prefab").objectReferenceValue = entries[i].prefab;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Card frames (CardType order) + card back on any component with typeFrames/cardBack fields.</summary>
        private static void WireCardArt(Object target)
        {
            var so = new SerializedObject(target);
            SerializedProperty frames = so.FindProperty("typeFrames");
            if (frames == null) { Warnings.Add($"{target.GetType().Name}.typeFrames not found"); return; }
            string[] types = { "strike", "guard", "counter", "dash", "trick" };
            frames.arraySize = types.Length;
            for (int i = 0; i < types.Length; i++)
                frames.GetArrayElementAtIndex(i).objectReferenceValue = PlaceholderArtGenerator.Sprite($"Cards/frame_{types[i]}.png");
            SerializedProperty back = so.FindProperty("cardBack");
            if (back != null) back.objectReferenceValue = PlaceholderArtGenerator.Sprite("Cards/card_back.png");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Skill bar (Q, R, familiar) with cooldown numbers + a row of status icons, bottom-left.</summary>
        private static void BuildHudIcons(Transform canvas, MatchHud hud)
        {
            var skillImages = new List<Image>();
            var cooldowns = new List<TMP_Text>();
            string[] keys = { "Q", "R", "FAM" };
            for (int i = 0; i < 3; i++)
            {
                float x0 = 0.01f + i * 0.055f;
                Image img = Panel(canvas, $"Skill{i + 1}", Color.white, Box(x0, 0.13f, x0 + 0.05f, 0.22f)).GetComponent<Image>();
                img.preserveAspect = true;
                TMP_Text cd = Text(img.transform, "Cooldown", "", 40, Box(0, 0, 1, 1));
                Text(img.transform, "Key", keys[i], 16, Box(0, -0.25f, 1, 0));
                skillImages.Add(img);
                cooldowns.Add(cd);
            }
            var statusImages = new List<Image>();
            for (int i = 0; i < 6; i++)
            {
                float x0 = 0.01f + i * 0.03f;
                Image img = Panel(canvas, $"Status{i + 1}", Color.white, Box(x0, 0.07f, x0 + 0.028f, 0.115f)).GetComponent<Image>();
                img.preserveAspect = true;
                statusImages.Add(img);
            }
            var so = new SerializedObject(hud);
            void Fill<T>(string field, List<T> items) where T : Object
            {
                SerializedProperty arr = so.FindProperty(field);
                if (arr == null) { Warnings.Add($"MatchHud.{field} not found"); return; }
                arr.arraySize = items.Count;
                for (int i = 0; i < items.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
            Fill("skillSlots", skillImages);
            Fill("skillCooldowns", cooldowns);
            Fill("statusSlots", statusImages);
            var icons = PlaceholderTextures.Skills.Select(id => ("skill_" + id, $"Icons/Skills/skill_{id}.png"))
                .Concat(PlaceholderTextures.Statuses.Select(id => ("status_" + id, $"Icons/Status/status_{id}.png")))
                .Select(e => (e.Item1, sprite: PlaceholderArtGenerator.Sprite(e.Item2))).Where(e => e.sprite != null).ToList();
            SerializedProperty iconArr = so.FindProperty("icons");
            if (iconArr != null)
            {
                iconArr.arraySize = icons.Count;
                for (int i = 0; i < icons.Count; i++)
                {
                    SerializedProperty el = iconArr.GetArrayElementAtIndex(i);
                    el.FindPropertyRelative("id").stringValue = icons[i].Item1;
                    el.FindPropertyRelative("sprite").objectReferenceValue = icons[i].sprite;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            foreach (Image img in skillImages.Concat(statusImages)) img.gameObject.SetActive(false);
        }

        private static TurnTimerView BuildTimer(Transform canvas)
        {
            GameObject root = Panel(canvas, "TurnTimer", new Color(0, 0, 0, 0.5f), Box(0.9f, 0.88f, 0.99f, 0.99f));
            Image fill = Panel(root.transform, "Fill", Color.white, Box(0.05f, 0.05f, 0.95f, 0.95f)).GetComponent<Image>();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            TMP_Text label = Text(root.transform, "Seconds", "", 40, Box(0, 0, 1, 1));
            GameObject bank = Text(root.transform, "Bank", "BANK", 18, Box(0, 0, 1, 0.25f)).gameObject;
            GameObject paused = Text(root.transform, "Paused", "PAUSED", 18, Box(0, 0.75f, 1, 1)).gameObject;
            TurnTimerView view = root.AddComponent<TurnTimerView>();
            Wire(view, ("fill", fill), ("label", label), ("bankBadge", bank), ("pausedBadge", paused));
            return view;
        }

        private static HandView BuildHand(Transform canvas, MatchRunner runner, BoardController board, Dictionary<string, InputActionReference> input)
        {
            var host = new GameObject("Hand", typeof(RectTransform));
            host.transform.SetParent(canvas, false);
            Stretch(host.GetComponent<RectTransform>(), Box(0, 0, 1, 1));
            HandView hand = host.AddComponent<HandView>();
            GameObject content = Panel(host.transform, "Content", new Color(0, 0, 0, 0), Box(0.2f, 0.01f, 0.8f, 0.24f));
            TMP_Text ap = Text(content.transform, "AP", "AP 2", 30, Box(0f, 0.85f, 0.15f, 1f));

            var so = new SerializedObject(hand);
            SerializedProperty slots = so.FindProperty("slots");
            slots.arraySize = 7;
            for (int i = 0; i < 7; i++)
            {
                float x0 = i / 7f + 0.005f, x1 = (i + 1) / 7f - 0.005f;
                GameObject card = Panel(content.transform, $"Card{i + 1}", new Color(0.9f, 0.88f, 0.8f), Box(x0, 0f, x1, 0.82f));
                Image frame = card.GetComponent<Image>();
                TMP_Text pips = Text(card.transform, "Pips", "3", 56, Box(0.05f, 0.45f, 0.95f, 0.95f));
                pips.color = Color.black;
                TMP_Text type = Text(card.transform, "Type", "STRIKE", 18, Box(0.05f, 0.3f, 0.95f, 0.45f));
                type.color = Color.black;
                Button action = Btn(card.transform, "Action", "USE", Box(0.05f, 0.03f, 0.48f, 0.27f));
                Button move = Btn(card.transform, "Move", "MOVE", Box(0.52f, 0.03f, 0.95f, 0.27f));
                GameObject back = Panel(card.transform, "FaceDown", new Color(0.2f, 0.22f, 0.35f), Box(0, 0, 1, 1));
                Text(back.transform, "Hint", "hold PEEK", 18, Box(0, 0.4f, 1, 0.6f));
                SerializedProperty el = slots.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("root").objectReferenceValue = card;
                el.FindPropertyRelative("actionButton").objectReferenceValue = action;
                el.FindPropertyRelative("moveButton").objectReferenceValue = move;
                el.FindPropertyRelative("frame").objectReferenceValue = frame;
                el.FindPropertyRelative("pips").objectReferenceValue = pips;
                el.FindPropertyRelative("typeLabel").objectReferenceValue = type;
                el.FindPropertyRelative("faceDown").objectReferenceValue = back;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Wire(hand, ("content", content), ("runner", runner), ("board", board), ("apLabel", ap), ("peek", In(input, "Commit/Peek")));
            return hand;
        }

        private static ReactionPanel BuildReaction(Transform canvas, MatchRunner runner)
        {
            var host = new GameObject("ReactionPanel", typeof(RectTransform));
            host.transform.SetParent(canvas, false);
            Stretch(host.GetComponent<RectTransform>(), Box(0, 0, 1, 1));
            ReactionPanel panel = host.AddComponent<ReactionPanel>();
            GameObject content = Panel(host.transform, "Content", new Color(0, 0, 0, 0.8f), Box(0.3f, 0.3f, 0.7f, 0.75f));
            TMP_Text header = Text(content.transform, "Header", "", 30, Box(0.02f, 0.85f, 0.98f, 0.98f));
            var so = new SerializedObject(panel);
            SerializedProperty options = so.FindProperty("options");
            options.arraySize = 7;
            for (int i = 0; i < 7; i++)
            {
                float y1 = 0.83f - i * 0.1f;
                Button b = Btn(content.transform, $"Option{i + 1}", "", Box(0.05f, y1 - 0.09f, 0.95f, y1));
                SerializedProperty el = options.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("root").objectReferenceValue = b.gameObject;
                el.FindPropertyRelative("button").objectReferenceValue = b;
                el.FindPropertyRelative("label").objectReferenceValue = b.GetComponentInChildren<TMP_Text>();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Button take = Btn(content.transform, "TakeIt", "Take it", Box(0.05f, 0.02f, 0.95f, 0.11f));
            Wire(panel, ("content", content), ("runner", runner), ("header", header), ("takeItButton", take),
                ("takeItLabel", take.GetComponentInChildren<TMP_Text>()));
            return panel;
        }

        private static SecretCommitPanel BuildCommitPanel(Transform canvas, string name, Rect box, Dictionary<string, InputActionReference> input)
        {
            var host = new GameObject(name, typeof(RectTransform));
            host.transform.SetParent(canvas, false);
            Stretch(host.GetComponent<RectTransform>(), Box(0, 0, 1, 1));
            SecretCommitPanel panel = host.AddComponent<SecretCommitPanel>();
            GameObject content = Panel(host.transform, "Content", new Color(0.05f, 0.05f, 0.08f, 0.92f), box);
            TMP_Text header = Text(content.transform, "Header", "", 24, Box(0.02f, 0.86f, 0.98f, 0.99f));
            GameObject locked = Text(content.transform, "Locked", "LOCKED ✓", 48, Box(0, 0.35f, 1, 0.6f)).gameObject;

            var so = new SerializedObject(panel);
            SerializedProperty slots = so.FindProperty("slots");
            slots.arraySize = 6;
            for (int i = 0; i < 6; i++)
            {
                int col = i % 3, row = i / 3;
                float x0 = 0.03f + col * 0.32f, y1 = 0.82f - row * 0.41f;
                GameObject slot = Panel(content.transform, $"Slot{i + 1}", new Color(0, 0, 0, 0), Box(x0, y1 - 0.39f, x0 + 0.3f, y1));
                GameObject back = Panel(slot.transform, "Back", new Color(0.2f, 0.22f, 0.35f), Box(0, 0, 1, 1));
                GameObject face = Panel(slot.transform, "Face", new Color(0.9f, 0.88f, 0.8f), Box(0, 0, 1, 1));
                TMP_Text pips = Text(face.transform, "Pips", "", 44, Box(0, 0.45f, 1, 0.95f)); pips.color = Color.black;
                TMP_Text type = Text(face.transform, "Type", "", 16, Box(0, 0.28f, 1, 0.45f)); type.color = Color.black;
                TMP_Text btn = Text(face.transform, "Button", "", 22, Box(0, 0.02f, 1, 0.26f)); btn.color = new Color(0.1f, 0.3f, 0.8f);
                SerializedProperty el = slots.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("root").objectReferenceValue = slot;
                el.FindPropertyRelative("back").objectReferenceValue = back;
                el.FindPropertyRelative("face").objectReferenceValue = face;
                el.FindPropertyRelative("pips").objectReferenceValue = pips;
                el.FindPropertyRelative("type").objectReferenceValue = type;
                el.FindPropertyRelative("buttonLabel").objectReferenceValue = btn;
            }
            SerializedProperty buttons = so.FindProperty("buttons");
            buttons.arraySize = 6;
            for (int i = 0; i < 6; i++) buttons.GetArrayElementAtIndex(i).objectReferenceValue = In(input, $"Commit/Button{i + 1}");
            so.ApplyModifiedPropertiesWithoutUndo();
            Wire(panel, ("content", content), ("header", header), ("lockedBadge", locked), ("peek", In(input, "Commit/Peek")));
            return panel;
        }

        // ------------------------------------------------------------------ uGUI helpers

        private static Rect Box(float xMin, float yMin, float xMax, float yMax) => Rect.MinMaxRect(xMin, yMin, xMax, yMax);

        private static Transform Canvas(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return go.transform;
        }

        private static void Stretch(RectTransform rt, Rect anchors)
        {
            rt.anchorMin = anchors.min;
            rt.anchorMax = anchors.max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static GameObject Panel(Transform parent, string name, Color color, Rect anchors)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Stretch(go.GetComponent<RectTransform>(), anchors);
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static TMP_Text Text(Transform parent, string name, string text, float size, Rect anchors)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Stretch(go.GetComponent<RectTransform>(), anchors);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        private static Button Btn(Transform parent, string name, string label, Rect anchors)
        {
            GameObject go = Panel(parent, name, new Color(0.25f, 0.3f, 0.45f), anchors);
            Button b = go.AddComponent<Button>();
            b.targetGraphic = go.GetComponent<Image>();
            Text(go.transform, "Label", label, 24, Box(0, 0, 1, 1));
            return b;
        }

        /// <summary>Assigns private [SerializeField]s by name; unknown names become warnings (renames never fail silently).</summary>
        private static void Wire(Object target, params (string field, Object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach ((string field, Object value) in values)
            {
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null) { Warnings.Add($"{target.GetType().Name}.{field} not found"); continue; }
                prop.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
