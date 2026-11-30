using UnityEngine;
using UnityEngine.SceneManagement;
using Vaultbreakers.Core.Modes;
using Vaultbreakers.Core.Save;
using Vaultbreakers.Core.StateMachines;
using Vaultbreakers.Runtime.Bootstrap;

namespace Vaultbreakers.Runtime.Flow
{
    public enum FlowState { Boot, Title, ModeSelect, Lobby, Hub, Match, Results }

    /// <summary>Data handed from the lobby to the match scene (no static "GameManager.Instance.currentMode").</summary>
    public sealed class MatchRequest
    {
        public RulesetConfig Rules;
        public ulong Seed;
        public int Depth = 1;
        public string[] SeatHunterIds;
        public bool[] SeatIsBot;
        public Core.AI.BotDifficulty[] SeatBotDifficulty; // per bot seat; humans use Normal for autopilot/timeouts
        public Core.Content.SeatLoadout[] SeatLoadouts;    // gear + familiar per seat (the ruleset's Equipment rule decides what counts)
    }

    /// <summary>
    /// Top-level hierarchical flow. Each state owns one scene (loaded additively on top of Boot) and its own
    /// nested logic. Scenes are thin: a scene's root "installer" MonoBehaviour receives Services + context
    /// via Construct() and wires its views. Adding a screen = add a state, not touch a god-object.
    /// </summary>
    public sealed class GameFlow
    {
        private readonly Services _services;
        private readonly StateMachine<FlowState> _fsm = new StateMachine<FlowState>();

        public ProfileSave Profile { get; private set; }
        public MatchRequest PendingMatch { get; set; }
        /// <summary>Human-readable outcome of the last match (Results scene).</summary>
        public string LastResult { get; set; }
        public bool Suspended { get; private set; }

        public GameFlow(Services services)
        {
            _services = services;
            _fsm.Add(FlowState.Boot, new BootState(this, services))
                .Add(FlowState.Title, new SceneState(this, "Title"))
                .Add(FlowState.ModeSelect, new SceneState(this, "ModeSelect"))
                .Add(FlowState.Lobby, new SceneState(this, "Lobby"))
                .Add(FlowState.Hub, new SceneState(this, "Hub"))
                .Add(FlowState.Match, new SceneState(this, "Match"))
                .Add(FlowState.Results, new SceneState(this, "Results"));
        }

        public Services Services => _services;
        public void Start() => _fsm.ChangeState(FlowState.Boot);
        public void Go(FlowState state) => _fsm.ChangeState(state);
        public void SetSuspended(bool suspended) => Suspended = suspended;

        public void Tick(float dt)
        {
            if (!Suspended) _fsm.Tick(dt);
        }

        internal void SetProfile(ProfileSave profile) => Profile = profile;

        public void SaveProfile()
        {
            Profile.SavedAtUnixSeconds = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _services.Saves.Save("profile", Profile);
        }

        private sealed class BootState : StateBase
        {
            private readonly GameFlow _flow;
            private readonly Services _s;
            public BootState(GameFlow flow, Services s) { _flow = flow; _s = s; }

            public override void Enter()
            {
                LoadStatus status = _s.Saves.TryLoadProfile("profile", out ProfileSave profile);
                if (status == LoadStatus.Corrupt) Debug.LogWarning("Profile corrupt and no backup — starting fresh.");
                if (status == LoadStatus.RecoveredFromBackup) Debug.LogWarning("Profile restored from backup.");
                _flow.SetProfile(profile ?? NewProfile());
            }

            public override void Tick(float dt) => _flow.Go(FlowState.Title); // next frame, outside Enter()

            private static ProfileSave NewProfile()
            {
                var p = new ProfileSave();
                p.UnlockedClassIds.AddRange(Core.Content.LaunchContent.Classes); // prototype: all six unlocked
                // Prototype: one of each familiar, already hatched, each with its own seeded cosmetic color.
                ulong seed = (ulong)System.DateTime.UtcNow.Ticks;
                foreach (string fam in Core.Content.LaunchContent.FamiliarIds)
                {
                    var color = Core.Familiars.FamiliarColors.Roll(seed++, colorLuck: 3);
                    p.Familiars.Add(new Core.Familiars.FamiliarInstance { FamiliarDefId = fam, Level = 5, ColorId = color.Id, ColorTier = color.Tier });
                }
                return p;
            }
        }

        /// <summary>Loads a scene additively; the scene's installer finds the flow via SceneContext.</summary>
        private sealed class SceneState : StateBase
        {
            private readonly GameFlow _flow;
            private readonly string _scene;
            public SceneState(GameFlow flow, string scene) { _flow = flow; _scene = scene; }

            public override void Enter()
            {
                SceneContext.Flow = _flow;
                SceneManager.LoadSceneAsync(_scene, LoadSceneMode.Additive);
            }

            public override void Exit()
            {
                Scene s = SceneManager.GetSceneByName(_scene);
                if (s.isLoaded) SceneManager.UnloadSceneAsync(s);
                Resources.UnloadUnusedAssets(); // between scenes only: never mid-match on Switch
            }
        }
    }

    /// <summary>
    /// The one sanctioned static: a handoff slot read by a scene's installer in Awake, then never again.
    /// Keeps scenes loadable by the flow without FindObjectOfType or singletons sprinkled through gameplay code.
    /// </summary>
    public static class SceneContext
    {
        public static GameFlow Flow;
    }
}
