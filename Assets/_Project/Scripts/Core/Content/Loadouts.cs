using System;
using Vaultbreakers.Core.Match;

namespace Vaultbreakers.Core.Content
{
    /// <summary>A seat's progression choices made in the lobby: gear on/off and an equipped familiar (with its cosmetic color).</summary>
    [Serializable]
    public struct SeatLoadout
    {
        public bool Gear;            // Level-Sync gear kit (Rare iLvl 10 weapon + armor)
        public string FamiliarId;    // null/empty = none
        public int FamiliarLevel;
        public string FamiliarColor; // cosmetic only (FamiliarColors id)

        public static SeatLoadout None => default;
        public bool HasFamiliar => !string.IsNullOrEmpty(FamiliarId);
    }

    public static class Loadouts
    {
        /// <summary>Level Sync caps familiars at Lv 5 in competitive play (GDD §6).</summary>
        public const int LevelSyncFamiliarCap = 5;

        /// <summary>
        /// Applies a lobby loadout to a hunter. How much of it counts in the match is the ruleset's Equipment rule
        /// (Full / Cards & actives / Off), enforced later by MatchFactory — so the lobby never needs to know.
        /// </summary>
        public static void Apply(HunterSetup h, SeatLoadout loadout, bool levelSync)
        {
            if (loadout.Gear) LaunchContent.EquipGear(h);
            if (loadout.HasFamiliar)
            {
                int level = Math.Max(1, loadout.FamiliarLevel);
                if (levelSync) level = Math.Min(level, LevelSyncFamiliarCap);
                LaunchContent.EquipFamiliar(h, loadout.FamiliarId, level);
                h.FamiliarColor = string.IsNullOrEmpty(loadout.FamiliarColor) ? "natural" : loadout.FamiliarColor;
            }
        }
    }
}
