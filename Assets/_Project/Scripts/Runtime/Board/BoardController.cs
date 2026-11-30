using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using Vaultbreakers.Core.Cards;
using Vaultbreakers.Core.Commands;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Skills;

namespace Vaultbreakers.Runtime.Board
{
    /// <summary>
    /// MVP turn interaction for the awaited human seat:
    ///   select card (HandView or 1–7) → choose MOVE (face-down, reachable tiles light up) or ACTION (targets light up)
    ///   → confirm a tile/unit → command submitted.  E = interact, Q/R = skills, Space = end turn, Esc = cancel.
    /// Mouse hovers the grid directly; gamepads/Joy-Cons drive a snapping cursor. Input is accepted only from the
    /// device bound to the awaited seat (LocalPlayerRegistry), so six people can hold controllers safely.
    /// </summary>
    public sealed class BoardController : MonoBehaviour
    {
        public enum Mode { Idle, Move, Strike, SkillTarget, AttackTarget, TrickTarget }

        [SerializeField] private MatchRunner runner;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private Transform cursor;
        [SerializeField] private GameObject highlightPrefab;   // flat 1×1 quad, unlit, palette colour
        [Header("Input (from the project's .inputactions asset)")]
        [SerializeField] private InputActionReference point;       // Mouse position
        [SerializeField] private InputActionReference navigate;    // Stick / D-pad / WASD (Vector2)
        [SerializeField] private InputActionReference confirm;
        [SerializeField] private InputActionReference cancel;
        [SerializeField] private InputActionReference endTurn;
        [SerializeField] private InputActionReference interact;
        [SerializeField] private InputActionReference toggleMoveAction;
        [SerializeField] private InputActionReference skill1;
        [SerializeField] private InputActionReference skill2;
        [SerializeField] private InputActionReference attack;   // hidden-commit: pick a target first, the card is chosen secretly
        [SerializeField] private ExchangeController exchange;

        private readonly List<GridPos> _reach = new List<GridPos>(64);
        private readonly HashSet<GridPos> _valid = new HashSet<GridPos>();
        private readonly List<GameObject> _highlights = new List<GameObject>(64);
        private Card _selected;
        private SkillDef _selectedSkill;
        private Card _selectedTrick;
        private ActionTargeting.Kind _targetKind;
        private readonly List<ActionTargeting.Target> _targets = new List<ActionTargeting.Target>(16);
        private readonly Dictionary<GridPos, int> _unitAtTarget = new Dictionary<GridPos, int>(); // highlighted tile → target unit id
        private GridPos _cursorPos;
        private float _navRepeat;

        public Mode Current { get; private set; }
        public Card SelectedCard => _selected;
        public event System.Action<string> Toast; // illegal action feedback ("out of range")

        private MatchController Match => runner.Match;

        private void Awake()
        {
            Bind(confirm, OnConfirm); Bind(cancel, _ => Clear()); Bind(endTurn, OnEndTurn);
            Bind(interact, OnInteract); Bind(toggleMoveAction, OnToggle);
            Bind(skill1, ctx => OnSkill(ctx, 0)); Bind(skill2, ctx => OnSkill(ctx, 1));
            Bind(attack, OnAttack);
            point?.action.Enable(); navigate?.action.Enable();
            runner.DecisionChanged += OnDecision;
        }

        private void OnDestroy() => runner.DecisionChanged -= OnDecision;
        private void OnDecision(AwaitingInput _) => Clear();

        private static void Bind(InputActionReference r, System.Action<InputAction.CallbackContext> fn)
        {
            if (r == null) return;
            r.action.performed += fn;
            r.action.Enable();
        }

        private bool TryActor(InputAction.CallbackContext ctx, out Unit actor)
        {
            actor = null;
            if (Match == null || !runner.Board.IsIdle) return false;
            if (exchange != null && exchange.Busy) return false; // the Commit map shares these buttons during exchanges
            AwaitingInput a = Match.Awaiting;
            if (a.Kind != InputKind.Turn || a.IsBot) return false;
            if (!runner.Players.DeviceControlsSeat(ctx.control.device, a.PlayerIndex)) return false;
            actor = Match.State.Find(a.UnitId);
            return true;
        }

        // ------------------------------------------------------------------ selection (called by HandView too)

        public void SelectCard(Card card, bool asMovement)
        {
            Unit actor = Match.CurrentHunter;
            _selected = card;
            _selectedSkill = null;
            Current = asMovement || card.Def.Type != CardType.Strike ? Mode.Move : Mode.Strike;
            RefreshTargets(actor);
        }

        private void OnToggle(InputAction.CallbackContext ctx)
        {
            if (!TryActor(ctx, out Unit actor) || _selected == null) return;
            if (_selected.Def.Type != CardType.Strike) return; // only Strikes have an on-board action in the MVP
            Current = Current == Mode.Move ? Mode.Strike : Mode.Move;
            RefreshTargets(actor);
        }

        /// <summary>Hidden-commit attack: highlight targets in range; the Strike card is picked later in a SecretCommitPanel.</summary>
        private void OnAttack(InputAction.CallbackContext ctx)
        {
            if (!TryActor(ctx, out Unit actor) || exchange == null || exchange.Busy || actor.ApRemaining < 1) return;
            bool hasStrike = false;
            foreach (Card c in actor.Deck.Hand) if (c.Def.Type == CardType.Strike) hasStrike = true;
            if (!hasStrike) { Toast?.Invoke("no Strike cards in hand"); return; }
            _selected = null;
            _selectedSkill = null;
            Current = Mode.AttackTarget;
            _valid.Clear();
            foreach (Unit o in Match.State.Units)
                if (o.IsActive && Match.State.AreHostile(actor, o) && o.Position.Manhattan(actor.Position) <= actor.AttackRange) _valid.Add(o.Position);
            ShowHighlights();
        }

        /// <summary>Skill slot 0/1 = class skills; slot 2 (if present) = familiar active. Targets come from the rules (dry-run).</summary>
        private void OnSkill(InputAction.CallbackContext ctx, int index)
        {
            if (!TryActor(ctx, out Unit actor) || index >= actor.Skills.Count) return;
            SkillDef s = actor.Skills[index];
            if (!actor.Cooldowns.IsReady(s.Id)) { Toast?.Invoke($"{s.Id} ready in {actor.Cooldowns.Remaining(s.Id)} round(s)"); return; }
            ActionTargeting.Kind kind = ActionTargeting.SkillTargets(Match.State, actor, s, _targets);
            if (_targets.Count == 0) { Toast?.Invoke("no valid target"); return; }
            if (kind == ActionTargeting.Kind.None) { Submit(new UseSkillCommand(actor.Id, s.Id)); return; }
            ClearSelection();
            _selectedSkill = s;
            Current = Mode.SkillTarget;
            ShowTargets(kind);
        }

        /// <summary>Called by HandView's USE button on a Trick card.</summary>
        public void SelectTrick(Card card)
        {
            Unit actor = Match.CurrentHunter;
            if (actor == null || actor.ApRemaining < 1) return;
            ActionTargeting.Kind kind = ActionTargeting.TrickTargets(Match.State, actor, card, _targets);
            if (_targets.Count == 0) { Toast?.Invoke("no valid target for that Trick"); return; }
            if (kind == ActionTargeting.Kind.None) { Submit(new PlayTrickCommand(actor.Id, card.InstanceId)); return; }
            ClearSelection();
            _selectedTrick = card;
            Current = Mode.TrickTarget;
            ShowTargets(kind);
        }

        private void ShowTargets(ActionTargeting.Kind kind)
        {
            _targetKind = kind;
            _valid.Clear();
            _unitAtTarget.Clear();
            foreach (ActionTargeting.Target t in _targets)
            {
                _valid.Add(t.Tile);
                if (t.UnitId >= 0) _unitAtTarget[t.Tile] = t.UnitId;
            }
            ShowHighlights();
        }

        private void ClearSelection()
        {
            _selected = null;
            _selectedSkill = null;
            _selectedTrick = null;
        }

        private void RefreshTargets(Unit actor)
        {
            _valid.Clear();
            if (Current == Mode.Move && _selected != null)
            {
                Match.GetReachable(actor, _selected, _reach);
                foreach (GridPos p in _reach) _valid.Add(p);
            }
            else if (Current == Mode.Strike)
            {
                foreach (Unit o in Match.State.Units)
                    if (o.IsActive && Match.State.AreHostile(actor, o) && o.Position.Manhattan(actor.Position) <= actor.AttackRange) _valid.Add(o.Position);
            }
            ShowHighlights();
        }

        // ------------------------------------------------------------------ confirm

        private void OnConfirm(InputAction.CallbackContext ctx)
        {
            if (!TryActor(ctx, out Unit actor) || !_valid.Contains(_cursorPos)) return;
            // A mouse click on a UI button (hand, panels) must not also act on the board tile under the cursor.
            if (ctx.control.device is Mouse && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            Unit target = Match.State.UnitAt(_cursorPos);
            int targetId = _unitAtTarget.TryGetValue(_cursorPos, out int id) ? id : -1;
            switch (Current)
            {
                case Mode.Move: Submit(new MoveCommand(actor.Id, _selected.InstanceId, _cursorPos)); break;
                case Mode.Strike: if (target != null) Submit(new AttackCommand(actor.Id, _selected.InstanceId, target.Id)); break;
                case Mode.AttackTarget:
                    if (target != null) exchange.BeginAttack(actor, target); // secret card choice happens in the commit panels
                    Clear();
                    break;
                case Mode.SkillTarget:
                    Submit(_targetKind == ActionTargeting.Kind.Tile
                        ? new UseSkillCommand(actor.Id, _selectedSkill.Id, -1, _cursorPos)
                        : new UseSkillCommand(actor.Id, _selectedSkill.Id, targetId));
                    break;
                case Mode.TrickTarget:
                    Submit(new PlayTrickCommand(actor.Id, _selectedTrick.InstanceId, targetId));
                    break;
            }
        }

        private void OnInteract(InputAction.CallbackContext ctx) { if (TryActor(ctx, out Unit a)) Submit(new InteractCommand(a.Id)); }
        private void OnEndTurn(InputAction.CallbackContext ctx) { if (TryActor(ctx, out Unit a)) Submit(new EndTurnCommand(a.Id)); }

        private void Submit(GameCommand cmd)
        {
            if (!runner.TrySubmit(cmd, out string error)) Toast?.Invoke(error);
            Clear();
        }

        public void Clear()
        {
            ClearSelection();
            Current = Mode.Idle;
            _valid.Clear();
            _unitAtTarget.Clear();
            ShowHighlights();
        }

        // ------------------------------------------------------------------ cursor

        private void Update()
        {
            if (Match == null) return;
            // Mouse: raycast onto the board plane. Gamepad: step the cursor with key-repeat.
            if (point != null && Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f)
            {
                Ray ray = worldCamera.ScreenPointToRay(point.action.ReadValue<Vector2>());
                if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter))
                {
                    Vector3 hit = ray.GetPoint(enter);
                    _cursorPos = new GridPos(Mathf.RoundToInt(hit.x), Mathf.RoundToInt(hit.z));
                }
            }
            Vector2 nav = navigate != null ? navigate.action.ReadValue<Vector2>() : Vector2.zero;
            _navRepeat -= Time.unscaledDeltaTime;
            if (nav.sqrMagnitude > 0.5f && _navRepeat <= 0f)
            {
                // Camera-relative stepping would rotate this by the camera yaw; MVP assumes the default yaw.
                _cursorPos = Mathf.Abs(nav.x) > Mathf.Abs(nav.y)
                    ? new GridPos(_cursorPos.X + (int)Mathf.Sign(nav.x), _cursorPos.Y)
                    : new GridPos(_cursorPos.X, _cursorPos.Y + (int)Mathf.Sign(nav.y));
                _navRepeat = 0.15f;
            }
            if (cursor != null) cursor.position = runner.Board.ToWorld(_cursorPos) + Vector3.up * 0.02f;
        }

        private void ShowHighlights()
        {
            int i = 0;
            foreach (GridPos p in _valid)
            {
                if (i == _highlights.Count) _highlights.Add(Instantiate(highlightPrefab, transform)); // pooled, grows once
                _highlights[i].transform.position = runner.Board.ToWorld(p) + Vector3.up * 0.01f;
                _highlights[i].SetActive(true);
                i++;
            }
            for (; i < _highlights.Count; i++) _highlights[i].SetActive(false);
        }
    }
}
