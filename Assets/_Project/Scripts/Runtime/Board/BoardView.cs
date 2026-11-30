using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.ProcGen;
using Vaultbreakers.Runtime.Assets;

namespace Vaultbreakers.Runtime.Board
{
    /// <summary>
    /// Renders the board and animates simulation events in order.
    /// Switch-critical choices:
    ///  - Tiles are instanced once at generation time, then StaticBatchingUtility.Combine'd: a 36×36 board
    ///    becomes a handful of draw calls instead of ~1,300. (Lightmaps cannot be baked for procedural maps,
    ///    so tiles ship with lighting/AO baked into vertex colour / the palette texture.)
    ///  - All tiles share ONE material + ONE palette atlas, so the SRP Batcher and static batching both work.
    ///  - Unit views are pooled; no Instantiate/Destroy during a match.
    ///  - Events go into a queue and play sequentially; MatchRunner waits for IsIdle before the next decision.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        [System.Serializable]
        public struct TilePrefab { public TileType type; public GameObject prefab; }

        [SerializeField] private TilePrefab[] tilePrefabs;
        [SerializeField] private GameObject wallPrefab;
        [SerializeField] private GameObject unitPlaceholderPrefab;
        [SerializeField] private float tileSize = 1f;
        [SerializeField] private float moveSecondsPerTile = 0.08f;
        [SerializeField] private GameObject lootMarkerPrefab;     // fallback cube: gold = relic, bronze = treasure, cyan = egg

        [System.Serializable] public struct ArtEntry { public string id; public GameObject prefab; }
        [Header("Generated placeholder art (Vaultbreakers → Generate Placeholder Art)")]
        [SerializeField] private ArtEntry[] unitArt;      // class ids + enemy definition ids → model prefabs
        [SerializeField] private ArtEntry[] familiarArt;  // familiar ids → model prefabs (body = trim, tinted by colour variant)
        [SerializeField] private GameObject relicPrefab, treasurePrefab, eggPrefab;
        [SerializeField] private Camera frameCamera;               // positioned over the generated board
        [SerializeField] private Color[] seatColors =
        {
            new Color(0.25f, 0.55f, 1f), new Color(1f, 0.35f, 0.3f), new Color(0.3f, 0.85f, 0.4f),
            new Color(1f, 0.8f, 0.2f), new Color(0.75f, 0.4f, 1f), new Color(1f, 1f, 1f)
        };

        private readonly List<GameObject>[] _lootPools = { new List<GameObject>(8), new List<GameObject>(24), new List<GameObject>(4) }; // relic, treasure, egg
        private MaterialPropertyBlock _mpb;

        private readonly Queue<IEnumerator> _presentation = new Queue<IEnumerator>();
        private readonly Dictionary<int, Transform> _units = new Dictionary<int, Transform>();
        private MatchController _match;
        private AssetService _assets;
        private Transform _tileRoot;
        private bool _playing;

        public bool IsIdle => !_playing && _presentation.Count == 0;

        /// <summary>Big centre-screen banners (UI subscribes): Dread waves, Reclaimers incoming / released, relics reclaimed.</summary>
        public event System.Action<string> Announce;

        /// <summary>Both committed cards flip at once (UI shows them side by side, then the hit/evade plays).</summary>
        public event System.Action<ExchangeRevealed> Reveal;

        public void Construct(MatchController match, AssetService assets)
        {
            _match = match;
            _assets = assets;
            match.Bus.Subscribe<UnitMoved>(e => _presentation.Enqueue(AnimateMove(e)));
            match.Bus.Subscribe<UnitDamaged>(e => _presentation.Enqueue(Flash(e.UnitId)));
            match.Bus.Subscribe<UnitKnockedOut>(e => _presentation.Enqueue(KnockOut(e.UnitId)));
            match.Bus.Subscribe<ExchangeRevealed>(e => _presentation.Enqueue(Flip(e)));
            match.Bus.Subscribe<AttackResolved>(e => _presentation.Enqueue(Wait(0.25f)));
            match.Bus.Subscribe<DreadWave>(e => _presentation.Enqueue(Banner($"The vault stirs… {e.Spawned} monsters emerge", 1.2f)));
            match.Bus.Subscribe<PursuersIncoming>(e => _presentation.Enqueue(Banner("The Reclaimers are coming — next round!", 1.8f)));
            match.Bus.Subscribe<PursuersReleased>(e => _presentation.Enqueue(Banner(e.Reinforcement
                ? "Another Reclaimer arrives" : "THE RECLAIMERS HAVE COME FOR THE RELICS", 2.0f)));
            match.Bus.Subscribe<RelicsCaptured>(e => _presentation.Enqueue(Banner("A relic is reclaimed by the vault!", 1.2f)));

            // Keep unit views and loot markers in sync with state the sim changes without a move event
            // (respawns, wave / Reclaimer spawns, pickups, spills, reveals).
            match.Bus.Subscribe<TurnStarted>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<DreadWave>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<PursuersReleased>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<LootPickedUp>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<LootStolen>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<CacheRevealed>(e => _presentation.Enqueue(Sync()));
            match.Bus.Subscribe<RelicReburied>(e => _presentation.Enqueue(Sync()));
        }

        /// <summary>Creates missing unit views, shows/hides by state, snaps positions, and rebuilds loot markers.</summary>
        private IEnumerator Sync()
        {
            foreach (Unit u in _match.State.Units)
            {
                if (!_units.TryGetValue(u.Id, out Transform t)) t = SpawnView(u);
                if (t.gameObject.activeSelf != u.IsActive) t.gameObject.SetActive(u.IsActive);
                t.position = ToWorld(u.Position);
            }
            // Elite promotions happen mid-match: refresh monster trim tint.
            foreach (Unit u in _match.State.Units)
                if (!u.IsHunter && u.IsElite && _units.TryGetValue(u.Id, out Transform ev)) Tint(ev.gameObject, new Color(0.6f, 0.2f, 0.7f), trimOnly: true);

            foreach (List<GameObject> pool in _lootPools) foreach (GameObject m in pool) m.SetActive(false);
            var used = new int[3];
            foreach (var pile in _match.State.GroundLoot)
            {
                bool relic = pile.Value.Exists(x => x.IsRelic), egg = pile.Value.Exists(x => x.IsEgg);
                int kind = relic ? 0 : egg ? 2 : 1;
                GameObject prefab = kind == 0 ? relicPrefab : kind == 2 ? eggPrefab : treasurePrefab;
                bool generated = prefab != null;
                if (!generated) prefab = lootMarkerPrefab;
                if (prefab == null) continue;
                List<GameObject> pool = _lootPools[kind];
                if (used[kind] == pool.Count) pool.Add(Instantiate(prefab, transform));
                GameObject marker = pool[used[kind]++];
                marker.transform.position = ToWorld(pile.Key) + (generated ? Vector3.zero : Vector3.up * 0.35f);
                if (!generated)
                {
                    marker.transform.localScale = Vector3.one * (relic ? 0.45f : 0.3f);
                    Tint(marker, relic ? new Color(1f, 0.85f, 0.1f) : egg ? new Color(0.3f, 0.95f, 1f) : new Color(0.7f, 0.45f, 0.2f));
                }
                marker.SetActive(true);
            }
            yield break;
        }

        private Transform SpawnView(Unit u)
        {
            // Generated placeholder model by id (production: Addressable prefab by key via _assets); capsule as fallback.
            GameObject art = Lookup(unitArt, u.DefinitionId);
            Transform view = Instantiate(art != null ? art : unitPlaceholderPrefab, ToWorld(u.Position), Quaternion.identity, transform).transform; // models face −Z = toward the camera
            view.name = $"{u.DefinitionId}#{u.Id}";
            if (art != null)
            {
                // Trim submesh only: seat colour on hunters, purple on elites; monsters otherwise keep palette colours.
                if (u.IsHunter) Tint(view.gameObject, seatColors[u.PlayerIndex % seatColors.Length], trimOnly: true);
                else if (u.IsElite || u.DefinitionId == "monster_t5") Tint(view.gameObject, new Color(0.6f, 0.2f, 0.7f), trimOnly: true);
            }
            else
            {
                Color c = u.IsHunter ? seatColors[u.PlayerIndex % seatColors.Length]
                    : u.IsPursuer ? new Color(0.1f, 0.1f, 0.12f) : u.IsElite ? new Color(0.6f, 0.1f, 0.6f) : new Color(0.45f, 0.45f, 0.45f);
                Tint(view.gameObject, c);
                if (!u.IsHunter) view.localScale = u.IsPursuer ? new Vector3(1.1f, 1.4f, 1.1f) : new Vector3(0.8f, 0.8f, 0.8f);
            }
            if (u.FamiliarId != null)
            {
                // Perched familiar in its (cosmetic) colour variant: generated model, or an orb as fallback.
                GameObject famArt = Lookup(familiarArt, u.FamiliarId);
                GameObject fam;
                if (famArt != null) fam = Instantiate(famArt);
                else { fam = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(fam.GetComponent<Collider>()); fam.transform.localScale = Vector3.one * 0.28f; }
                fam.name = $"Familiar_{u.FamiliarId}_{u.FamiliarColor}";
                fam.transform.SetParent(view, false);
                fam.transform.localPosition = famArt != null ? new Vector3(0.32f, 0.78f, 0.05f) : new Vector3(0.35f, 1.25f, 0f);
                Tint(fam, FamiliarColorTint(u.FamiliarColor), trimOnly: famArt != null);
            }
            _units[u.Id] = view;
            return view;
        }

        private static Color FamiliarColorTint(string colorId)
        {
            switch (colorId)
            {
                case "dusk": return new Color(0.45f, 0.35f, 0.65f);
                case "frost": return new Color(0.7f, 0.9f, 1f);
                case "moss": return new Color(0.4f, 0.65f, 0.3f);
                case "twilight": return new Color(0.3f, 0.2f, 0.55f);
                case "coral": return new Color(1f, 0.5f, 0.45f);
                case "prismatic": return Color.HSVToRGB(Time.time * 0.2f % 1f, 0.6f, 1f);
                case "gilded": return new Color(1f, 0.82f, 0.25f);
                default: return new Color(0.85f, 0.75f, 0.6f); // natural
            }
        }

        /// <summary>
        /// Tints via MaterialPropertyBlock (keeps SRP-batching friendly shared materials). trimOnly: generated models put
        /// tintable parts in material slot 1 (the white "Trim" material), so only that slot changes.
        /// </summary>
        private void Tint(GameObject go, Color c, bool trimOnly = false)
        {
            _mpb ??= new MaterialPropertyBlock();
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                int index = trimOnly ? 1 : -1;
                if (trimOnly && r.sharedMaterials.Length < 2) continue;
                _mpb.Clear();
                _mpb.SetColor("_BaseColor", c); // URP
                _mpb.SetColor("_Color", c);     // built-in
                if (index >= 0) r.SetPropertyBlock(_mpb, index); else r.SetPropertyBlock(_mpb);
            }
        }

        private static GameObject Lookup(ArtEntry[] table, string id)
        {
            if (table == null || id == null) return null;
            foreach (ArtEntry e in table) if (e.id == id) return e.prefab;
            return null;
        }

        public void BuildDungeon(DungeonResult d)
        {
            _tileRoot = new GameObject("Tiles").transform;
            _tileRoot.SetParent(transform, false);
            GridMap map = d.Map;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    var p = new GridPos(x, y);
                    TileType t = map.Get(p);
                    GameObject prefab = t == TileType.Wall ? (HasFloorNeighbour(map, p) ? wallPrefab : null) : PrefabFor(t);
                    if (prefab == null) continue; // solid rock nobody can see: don't spawn it at all
                    Instantiate(prefab, ToWorld(p), Quaternion.identity, _tileRoot);
                }
            // Runtime static batching needs Read/Write enabled on tile meshes (small meshes: acceptable cost).
            StaticBatchingUtility.Combine(_tileRoot.gameObject);

            foreach (Unit u in _match.State.Units) SpawnView(u);
            _presentation.Enqueue(Sync());

            if (frameCamera != null)
            {
                Vector3 centre = ToWorld(new GridPos(map.Width / 2, map.Height / 2));
                frameCamera.transform.position = centre + new Vector3(0f, map.Width * 0.9f, -map.Height * 0.65f);
                frameCamera.transform.LookAt(centre);
            }
        }

        private void Update()
        {
            if (_playing || _presentation.Count == 0) return;
            StartCoroutine(Play(_presentation.Dequeue()));
        }

        private IEnumerator Play(IEnumerator step)
        {
            _playing = true;
            yield return step;
            _playing = false;
        }

        private IEnumerator AnimateMove(UnitMoved e)
        {
            if (!_units.TryGetValue(e.UnitId, out Transform t)) yield break;
            Vector3 from = ToWorld(e.From), to = ToWorld(e.To);
            float duration = Mathf.Max(0.1f, e.Cost * moveSecondsPerTile);
            // Straight lerp for the MVP; production replays the DistanceField path tile by tile.
            for (float k = 0f; k < 1f; k += Time.deltaTime / duration)
            {
                t.position = Vector3.Lerp(from, to, k);
                yield return null;
            }
            t.position = to;
        }

        private IEnumerator Flash(int unitId)
        {
            if (!_units.TryGetValue(unitId, out Transform t)) yield break;
            Vector3 s = t.localScale;
            t.localScale = s * 1.15f;
            yield return new WaitForSeconds(0.12f);
            t.localScale = s;
        }

        private IEnumerator KnockOut(int unitId)
        {
            if (_units.TryGetValue(unitId, out Transform t)) t.gameObject.SetActive(false);
            yield return new WaitForSeconds(0.3f);
        }

        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        private IEnumerator Flip(ExchangeRevealed e)
        {
            Reveal?.Invoke(e);
            yield return new WaitForSeconds(1.4f); // both cards face-up long enough to read across the room
        }

        /// <summary>Holds the presentation queue so a banner (and its siren/camera cut, wired in the UI) can't be missed.</summary>
        private IEnumerator Banner(string text, float seconds)
        {
            Announce?.Invoke(text);
            yield return new WaitForSeconds(seconds);
        }

        private GameObject PrefabFor(TileType t)
        {
            foreach (TilePrefab tp in tilePrefabs) if (tp.type == t) return tp.prefab;
            return tilePrefabs.Length > 0 ? tilePrefabs[0].prefab : null;
        }

        private static bool HasFloorNeighbour(GridMap map, GridPos p)
        {
            for (int d = 0; d < 4; d++) if (map.IsWalkable(p + GridPos.Directions4[d])) return true;
            return false;
        }

        public Vector3 ToWorld(GridPos p) => new Vector3(p.X * tileSize, 0f, p.Y * tileSize);
    }
}
