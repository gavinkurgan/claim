namespace Vaultbreakers.Core.Modes
{
    /// <summary>
    /// Seat requirements per mode family. Bots count as players everywhere, so a single human can always start a
    /// Rivalry match by filling seats with bots. Rivalry needs 3+ seats (it's designed for 3–6; 2-player duels
    /// snowball — see docs/08). Co-op modes run from 1 seat; bots can fill co-op seats too.
    /// </summary>
    public static class LobbyRules
    {
        public const int MaxSeats = 6;

        public static int MinSeats(ModeFamily family) => family == ModeFamily.Rivalry ? 3 : 1;

        /// <returns>null if the lobby can start, otherwise a player-facing reason.</returns>
        public static string CanStart(ModeFamily family, int occupiedSeats, int humanSeats)
        {
            if (humanSeats < 1) return "At least one player must join (press any button).";
            if (occupiedSeats > MaxSeats) return $"At most {MaxSeats} hunters.";
            int min = MinSeats(family);
            if (occupiedSeats < min) return $"{family} needs {min}+ hunters — add {min - occupiedSeats} bot(s) or players.";
            return null;
        }

        /// <summary>How many bots "Fill with bots" adds: up to the mode minimum, or up to <paramref name="preferred"/> if higher.</summary>
        public static int BotsToFill(ModeFamily family, int occupiedSeats, int preferred = 4)
        {
            int target = System.Math.Min(MaxSeats, System.Math.Max(MinSeats(family), preferred));
            return System.Math.Max(0, target - occupiedSeats);
        }
    }
}
