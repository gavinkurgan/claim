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
        RelicRace,          // first to bank N relics at an exit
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
        public VictoryCondition Victory = VictoryCondition.RelicRace;
        public int RelicTarget = 3;
        public bool PvpAttacks = true;
        public bool FriendlyFire = false;
        public bool AllowSteal = true;
        public LootOwnership Loot = LootOwnership.Individual;
        public KnockoutRule Knockout = KnockoutRule.DropLootAndRespawn;
        public DeckFormat Decks = DeckFormat.Standard;
        public bool DreadClock = true;
        public int DreadMax = 16;       // world phases until the vault collapses
        public int DreadWaveEvery = 4;  // escalation step
        public int HandSize = 5;
        public bool PersistentCampaign = false;
        public int DifficultyTier = 1;
        public bool LevelSync = true;   // Rivalry: normalise stats so friends of different levels can play
        public TimerConfig Timer = new TimerConfig();

        public bool IsCompetitive => Family == ModeFamily.Rivalry;

        public static RulesetConfig RelicRace() => new RulesetConfig
        {
            Id = "rivalry.relic_race", Family = ModeFamily.Rivalry, Victory = VictoryCondition.RelicRace,
            RelicTarget = 2, DreadMax = 20, // 3 relics on the map, first to 2: a majority forces contact PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, Decks = DeckFormat.Standard, LevelSync = true
        };

        public static RulesetConfig Bounty() => new RulesetConfig
        {
            Id = "rivalry.bounty", Family = ModeFamily.Rivalry, Victory = VictoryCondition.HighestBankedValue,
            PvpAttacks = true, AllowSteal = true, Loot = LootOwnership.Individual,
            Knockout = KnockoutRule.DropLootAndRespawn, DreadMax = 14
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
