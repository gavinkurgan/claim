using System;
using System.Security.Cryptography;
using System.Text;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.Match
{
    /// <summary>
    /// Shared-screen secrecy for hidden-commit exchanges.
    ///
    /// 1) <see cref="ButtonMap"/>: every exchange, each committing player's physical buttons are shuffled onto their
    ///    eligible card slots. Only that player sees the mapping (while holding Peek on their own controller), so
    ///    onlookers who watch WHICH button was pressed learn nothing about WHICH card it was. All buttons lock in with
    ///    identical visuals and sound.
    /// 2) <see cref="Commitment"/>: a salted hash of the chosen card, published at lock-in and checked at reveal.
    ///    Locally it guards against UI bugs; online it proves nobody changed their card after seeing the other's.
    /// Presentation-only: never touches the simulation RNG, so replays are unaffected.
    /// </summary>
    public sealed class ButtonMap
    {
        /// <summary>slotForButton[b] = card slot bound to physical button b, or -1 if that button is unused this exchange.</summary>
        public readonly int[] SlotForButton;

        private ButtonMap(int[] map) { SlotForButton = map; }

        /// <param name="buttons">Physical buttons available (e.g. 6: A, B, X, Y, L, R; single Joy-Con: 4 face + SL/SR).</param>
        /// <param name="slots">Eligible choices (reaction cards + "take it", or Strike cards). Must be ≤ buttons.</param>
        public static ButtonMap Create(int buttons, int slots, ulong seed)
        {
            if (slots > buttons) throw new ArgumentException("More choices than buttons; page the choices instead.");
            var order = new int[buttons];
            for (int i = 0; i < buttons; i++) order[i] = i;
            var rng = new GameRandom(seed, 0xB077045UL);
            for (int i = buttons - 1; i > 0; i--) { int j = rng.Range(0, i + 1); int t = order[i]; order[i] = order[j]; order[j] = t; }
            var map = new int[buttons];
            for (int b = 0; b < buttons; b++) map[b] = -1;
            for (int slot = 0; slot < slots; slot++) map[order[slot]] = slot; // a random button per slot
            return new ButtonMap(map);
        }

        public int ButtonForSlot(int slot)
        {
            for (int b = 0; b < SlotForButton.Length; b++) if (SlotForButton[b] == slot) return b;
            return -1;
        }
    }

    public readonly struct Commitment
    {
        public readonly string Hash;
        public readonly string Salt;
        private Commitment(string hash, string salt) { Hash = hash; Salt = salt; }

        public static Commitment Create(int cardInstanceId, string salt) => new Commitment(Digest(cardInstanceId, salt), salt);
        public bool Verify(int revealedCardInstanceId) => Digest(revealedCardInstanceId, Salt) == Hash;

        private static string Digest(int cardId, string salt)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(cardId + ":" + salt));
                var sb = new StringBuilder(64);
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
