using System;

namespace Vaultbreakers.Core.Modes
{
    /// <summary>The three top-level choices on the mode-select screen. Each has its own color, icon and music sting.</summary>
    public enum ModeFamily : byte
    {
        Rivalry = 0,    // competitive: crimson, crossed blades
        Expedition = 1, // cooperative one-shot: teal, linked hands
        Saga = 2        // co-op story campaign: gold, open book
    }

    public enum VictoryCondition : byte
    {
        RelicEscape,        // "Grab & Escape": first to BANK N relics at an exit (evaluated, not the default)
        RelicGrab,          // "Grab": first to HOLD N relics at once wins instantly (no extraction)
        RelicHeist,         // "Heist": hold N relics, then reach the exit with all of them (no banking one at a time)
        RelicHold,          // "Grab & Hold": still hold N relics at the start of your next turn (rivals get one turn to respond)
        HighestBankedValue, // most loot value banked when the Dread clock ends the run
        ClearAndEscape,     // team banks every relic and every living hunter extracts
        StoryObjective      // chapter-specific objective (boss, escort, survive...)
    }

    public enum LootOwnership : byte { Individual, SharedPool }

    public enum KnockoutRule : byte
    {
        DropLootAndRespawn, // Rivalry: spill carried loot on the tile, respawn at start next round
        TeammateRevive,     // Expedition/Saga: downed; an adjacent ally spends 1 AP to revive
        Eliminated          // hardcore mutator
    }

    /// <summary>What happens when the Dread clock runs out.</summary>
    public enum TimeLimitRule : byte
    {
        Collapse,  // the vault collapses: match ends, ranked by relics held / loot
        Pursuers   // overtime: unstoppable-feeling Pursuers drop in, hunt the relic leader and capture relics;
                   // a hard cap still collapses the vault so matches always end
    }

    /// <summary>How much of a hunter's progression (gear + familiar) counts in this match.</summary>
    public enum EquipmentRule : byte
    {
        Full,            // stats, granted cards, familiar passive + active
        CardsAndActives, // gear/familiar CARDS and the familiar's active only; no stat bonuses
        Off              // starter kits only (pure skill)
    }

    public enum DeckFormat : byte { Sealed, Standard, Open }

    public enum TimeoutPolicy : byte
    {
        SkipTurn,    // turn ends; unused AP still converts to Brace
        AutoPlay,    // the bot brain plays the turn/response for you
        SafeDefault  // turn: brace + end. reaction: best Guard, else no response
    }

    [Serializable]
    public sealed class TimerConfig
    {
        public int TurnSeconds = 0;        // 0 = untimed (default for couch play)
        public int ReactionSeconds = 10;   // 0 = untimed
        public int BankSeconds = 0;        // chess-clock reserve used after TurnSeconds runs out
        public int IncrementSeconds = 0;   // added to bank each turn
        public TimeoutPolicy TurnPolicy = TimeoutPolicy.AutoPlay;
        public TimeoutPolicy ReactionPolicy = TimeoutPolicy.SafeDefault;
        public int PausesPerPlayer = 2;    // "Hold on!" tokens: freeze the clock once for 30s
        public int AutoPilotAfterTimeouts = 3; // consecutive timeouts → seat handed to a bot until the player presses a button

        public bool TurnTimed => TurnSeconds > 0;
        public bool ReactionTimed => ReactionSeconds > 0;
    }

    /// <summary>
    /// Every rule a mode can vary, in one serializable object. Modes are DATA, not subclasses: the
    /// mode-select screen just picks a RulesetDefinition asset (preset) and lets the host tweak mutators.
    /// </summary>
    [Serializable]
    public sealed class RulesetConfig
    {
        public string Id = "custom";
        public ModeFamily Family = ModeFamily.Rivalry;
        public VictoryCondition Victory = VictoryCondition.RelicEscape;
        public int RelicTarget = 3;
        public bool PvpAttacks = true;
        public bool FriendlyFire = false;
        public bool AllowSteal = true;
        public bool StealRelics = true;   // can Pickpocket lift relics (vs only treasure)? Tuned via RivalryEvaluation
        public LootOwnership Loot = LootOwnership.Individual;
        public KnockoutRule Knockout = KnockoutRule.DropLootAndRespawn;
        public DeckFormat Decks = DeckFormat.Standard;
        public bool DreadClock = true;
        public int DreadMax = 16;       // world phases until the vault collapses
        public int DreadWaveEvery = 4;  // escalation step
        public bool DreadWaves = true;  // every DreadWaveEvery: spawn a wave out of reach + promote one monster to Elite
        public int WaveBudgetBase = 1;  // wave budget (tier points: Grunt 1, Brute 3) = base + escalation index
        public int WaveGrowth = 2;      // each wave may raise the live population to (starting monsters + growth × wave index)
        public int MaxMonsters = 20;    // hard cap on live monsters incl. pursuers (Switch CPU/draw-call budget)
        public TimeLimitRule TimeLimit = TimeLimitRule.Collapse;
        public int PursuerCount = 0;              // pursuers in the first drop; 0 = auto (1 + players / 3)
        public int PursuerReinforceEvery = 3;     // rounds between extra drops while overtime lasts
        public int PursuerMax = 3;                // most pursuers alive at once
        public int PursuerHardCapRounds = 6;      // overtime length before the vault collapses anyway
        public bool OvertimeSuddenDeath = true;   // in overtime the relic target drops to 1 (every holder is Marked and hunted)
        public int HandSize = 5;
        public bool PersistentCampaign = false;
        public int DifficultyTier = 1;
        public bool LevelSync = true;
        public EquipmentRule Equipment = EquipmentRule.Full;
        /// <summary>
        /// Hidden-commit exchanges: the attacker's Strike value stays secret until the defender has committed a reaction,
        /// then both reveal at once (bluffing; Counter becomes a real bet). Monster strikes are hidden too. docs/14.
        /// </summary>
        public bool HiddenCommit = true;   // Rivalry: normalise stats so friends of different levels can play
        public TimerConfig Timer = new TimerConfig();

        public bool IsCompetitive => Family == ModeFamily.Rivalry;

        /// <summary>
        /// Default Rivalry preset "Relic Race" = Grab & Hold: hold 2 of the 3 relics at the start of your turn to win.
        /// Chosen over Grab & Escape after the RivalryEvaluation simulations (docs/08).
        /// </summary>
        public static RulesetConfig RelicRace()
        {
            RulesetConfig r = RelicHold();
            r.TimeLimit = TimeLimitRule.Pursuers; // overtime pursuers + sudden death (docs/09)
            return r;
        }

        /// <summary>Evaluated (rejected as default): first to BANK 2 relics at the exit. Kept as a lobby option.</summary>
        public static RulesetConfig GrabAndEscape() => new RulesetConfig
        {
            Id = "rivalry.grab_and_escape", Family = ModeFamily.Rivalry, Victory = VictoryCondition.RelicEscape,
            RelicTarget = 2, DreadMax = 20, PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, Decks = DeckFormat.Standard, LevelSync = true, Equipment = EquipmentRule.CardsAndActives
        };

        /// <summary>Evaluated alternative to Relic Race: first to hold N relics wins on the spot. See docs/08.</summary>
        public static RulesetConfig RelicGrab() => new RulesetConfig
        {
            Id = "rivalry.relic_grab", Family = ModeFamily.Rivalry, Victory = VictoryCondition.RelicGrab,
            RelicTarget = 2, DreadMax = 20, PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, Decks = DeckFormat.Standard, LevelSync = true, Equipment = EquipmentRule.CardsAndActives
        };

        /// <summary>Evaluated hybrid: grab N relics, then extract them in one run while Marked. See docs/08.</summary>
        public static RulesetConfig RelicHeist() => new RulesetConfig
        {
            Id = "rivalry.heist", Family = ModeFamily.Rivalry, Victory = VictoryCondition.RelicHeist,
            RelicTarget = 2, DreadMax = 20, PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, Decks = DeckFormat.Standard, LevelSync = true, Equipment = EquipmentRule.CardsAndActives
        };

        /// <summary>Grab & Hold: hold N relics through one full round of rival turns (Marked while holding). See docs/08.</summary>
        public static RulesetConfig RelicHold() => new RulesetConfig
        {
            Id = "rivalry.relic_race", Family = ModeFamily.Rivalry, Victory = VictoryCondition.RelicHold,
            RelicTarget = 2, DreadMax = 20, PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, Decks = DeckFormat.Standard, LevelSync = true, Equipment = EquipmentRule.CardsAndActives
        };

        public static RulesetConfig Bounty() => new RulesetConfig
        {
            Id = "rivalry.bounty", Family = ModeFamily.Rivalry, Victory = VictoryCondition.HighestBankedValue,
            PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, DreadMax = 14, Equipment = EquipmentRule.CardsAndActives
        };

        public static RulesetConfig Expedition() => new RulesetConfig
        {
            Id = "expedition.clear_escape", Family = ModeFamily.Expedition, Victory = VictoryCondition.ClearAndEscape,
            PvpAttacks = false, FriendlyFire = false, AllowSteal = false, Loot = LootOwnership.SharedPool,
            Knockout = KnockoutRule.TeammateRevive, Decks = DeckFormat.Open, DreadMax = 20, LevelSync = false
        };

        public static RulesetConfig Saga(int chapter) => new RulesetConfig
        {
            Id = "saga.chapter_" + chapter, Family = ModeFamily.Saga, Victory = VictoryCondition.StoryObjective,
            PvpAttacks = false, AllowSteal = false, Loot = LootOwnership.SharedPool,
            Knockout = KnockoutRule.TeammateRevive, Decks = DeckFormat.Open, PersistentCampaign = true,
            DifficultyTier = 1 + chapter / 2, DreadMax = 18 + chapter, LevelSync = false
        };
    }
}
