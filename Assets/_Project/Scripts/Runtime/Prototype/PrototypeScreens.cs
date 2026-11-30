using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Runtime.Board;
using Vaultbreakers.Runtime.Flow;

namespace Vaultbreakers.Runtime.Prototype
{
    /// <summary>Title scene: one button into the lobby (mode select is folded into the lobby's preset picker for now).</summary>
    public sealed class TitleController : MonoBehaviour
    {
        [SerializeField] private Button playButton;
        private void Awake() => playButton.onClick.AddListener(() => SceneContext.Flow.Go(FlowState.Lobby));
    }

    /// <summary>Results scene: last match outcome + back to the lobby for a rematch.</summary>
    public sealed class ResultsController : MonoBehaviour
    {
        [SerializeField] private TMP_Text resultLabel;
        [SerializeField] private Button lobbyButton;

        private void Awake()
        {
            resultLabel.SetText(SceneContext.Flow?.LastResult ?? "Match over");
            lobbyButton.onClick.AddListener(() => SceneContext.Flow.Go(FlowState.Lobby));
        }
    }

    /// <summary>
    /// Prototype match HUD: banners (waves, Reclaimers), the simultaneous card reveal, illegal-move toasts, and a status
    /// line per hunter. Text-only on purpose: readable greybox for the first human playtests.
    /// </summary>
    public sealed class MatchHud : MonoBehaviour
    {
        [SerializeField] private MatchRunner runner;
        [SerializeField] private BoardView board;
        [SerializeField] private BoardController boardController;
        [SerializeField] private TMP_Text banner;
        [SerializeField] private TMP_Text reveal;
        [SerializeField] private TMP_Text toast;
        [SerializeField] private TMP_Text status;

        [System.Serializable] public struct IconEntry { public string id; public Sprite sprite; }
        [Header("Generated icons: skill_<id>, status_<name>")]
        [SerializeField] private IconEntry[] icons;
        [SerializeField] private Image[] skillSlots;          // Q, R, familiar
        [SerializeField] private TMP_Text[] skillCooldowns;
        [SerializeField] private Image[] statusSlots;         // active hunter's statuses
        private readonly System.Collections.Generic.Dictionary<string, Sprite> _icons = new System.Collections.Generic.Dictionary<string, Sprite>();

        private float _bannerUntil, _revealUntil, _toastUntil;
        private readonly StringBuilder _sb = new StringBuilder(512);

        private void Start()
        {
            if (icons != null) foreach (IconEntry e in icons) if (e.sprite != null) _icons[e.id] = e.sprite;
            board.Announce += text => Show(banner, text, ref _bannerUntil, 2.0f);
            board.Reveal += e =>
            {
                Unit a = runner.Match.State.Find(e.AttackerId), d = runner.Match.State.Find(e.DefenderId);
                string resp = e.Response == Core.Combat.ResponseKind.None ? "takes it" : $"{e.Response} {e.ResponsePips}";
                Show(reveal, $"{Name(a)}  STRIKE {e.StrikePips}   vs   {Name(d)}  {resp}", ref _revealUntil, 1.6f);
            };
            if (boardController != null) boardController.Toast += text => Show(toast, text, ref _toastUntil, 1.5f);
        }

        private static void Show(TMP_Text label, string text, ref float until, float seconds)
        {
            label.SetText(text);
            label.gameObject.SetActive(true);
            until = Time.unscaledTime + seconds;
        }

        private void Update()
        {
            if (banner.gameObject.activeSelf && Time.unscaledTime > _bannerUntil) banner.gameObject.SetActive(false);
            if (reveal.gameObject.activeSelf && Time.unscaledTime > _revealUntil) reveal.gameObject.SetActive(false);
            if (toast.gameObject.activeSelf && Time.unscaledTime > _toastUntil) toast.gameObject.SetActive(false);
            if (runner.Match == null || Time.frameCount % 10 != 0) return; // status is cheap but no need every frame

            MatchState s = runner.Match.State;
            AwaitingInput a = runner.Match.Awaiting;
            _sb.Clear();
            _sb.Append($"Round {s.Round}   Dread {s.Dread}/{s.Rules.DreadMax}   Relic target {s.RelicTarget}\n");
            foreach (int id in s.SeatOrder)
            {
                Unit h = s.Find(id);
                bool active = a.UnitId == id && a.Kind != InputKind.None;
                _sb.Append(active ? "▶ " : "   ");
                _sb.Append($"P{h.PlayerIndex + 1} {h.DefinitionId}{(h.IsBot ? " (bot)" : "")}  HP {h.Hp}/{h.Stats.MaxHp}  AP {h.ApRemaining}  ");
                _sb.Append($"Relics {h.CarriedRelics}  Bag {h.Carried.Count}/{h.Stats.Carry}");
                if (h.FamiliarId != null) _sb.Append($"  ✦{h.FamiliarId}({h.FamiliarColor})");
                if (active && !h.IsBot)
                    for (int k = 0; k < h.Skills.Count; k++)
                    {
                        int cd = h.Cooldowns.Remaining(h.Skills[k].Id);
                        _sb.Append($"  [{(k == 0 ? "Q" : k == 1 ? "R" : "Fam")}:{h.Skills[k].Id}{(cd > 0 ? " " + cd : "")}]");
                    }
                if (h.Statuses.Has(Core.Combat.StatusType.Marked)) _sb.Append("  [MARKED]");
                if (!h.IsActive) _sb.Append("  (down)");
                _sb.Append('\n');
            }
            status.SetText(_sb);
            UpdateIcons(a.Kind == InputKind.Turn ? s.Find(a.UnitId) : null);
        }

        /// <summary>Skill bar (icon + cooldown) and status icons for the hunter whose turn it is.</summary>
        private void UpdateIcons(Unit u)
        {
            for (int i = 0; skillSlots != null && i < skillSlots.Length; i++)
            {
                bool has = u != null && i < u.Skills.Count && _icons.TryGetValue("skill_" + u.Skills[i].Id, out Sprite sp);
                skillSlots[i].gameObject.SetActive(has);
                if (!has) continue;
                skillSlots[i].sprite = _icons["skill_" + u.Skills[i].Id];
                int cd = u.Cooldowns.Remaining(u.Skills[i].Id);
                skillSlots[i].color = cd > 0 ? new Color(1f, 1f, 1f, 0.35f) : Color.white;
                if (skillCooldowns != null && i < skillCooldowns.Length) skillCooldowns[i].SetText(cd > 0 ? cd.ToString() : "");
            }
            int slot = 0;
            if (u != null && statusSlots != null)
                foreach (Core.Combat.StatusInstance st in u.Statuses.All)
                {
                    if (slot >= statusSlots.Length) break;
                    if (!_icons.TryGetValue("status_" + st.Type.ToString().ToLowerInvariant(), out Sprite sp)) continue;
                    statusSlots[slot].sprite = sp;
                    statusSlots[slot].gameObject.SetActive(true);
                    slot++;
                }
            for (int i = slot; statusSlots != null && i < statusSlots.Length; i++) statusSlots[i].gameObject.SetActive(false);
        }

        private static string Name(Unit u) => u == null ? "?" : u.IsHunter ? $"P{u.PlayerIndex + 1} {u.DefinitionId}" : u.IsPursuer ? "Reclaimer" : u.DefinitionId;
    }
}
