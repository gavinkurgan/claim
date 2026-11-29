using System;
using Vaultbreakers.Core.Cards;

namespace Vaultbreakers.Core.Combat
{
    public enum ResponseKind : byte { None, Guard, Counter, Dash }

    /// <summary>Everything needed to resolve one exchange. Built by the match from units, cards and terrain.</summary>
    public struct AttackContext
    {
        public Stats Attacker;
        public Stats Defender;
        public int StrikePips;
        public ResponseKind Response;
        public int ResponsePips;

        // Positional / status modifiers (computed by the match, so the resolver stays pure)
        public bool AttackerOnHighGround;
        public bool Flanking;          // another hostile adjacent to the defender
        public bool DefenderMarked;
        public bool AttackerBlind;
        public bool DefenderBurning;   // Burn weakens Guard
        public bool DefenderGreedy;    // Greed: +1 damage taken
    }

    public struct AttackOutcome
    {
        public int DamageToDefender;
        public int DamageToAttacker;
        public bool Evaded;
        public bool Countered;
        public bool PerfectGuard;
        public bool CounterFailed;
        public int EffectiveStrike; // shown in the UI so players learn the math
    }

    /// <summary>
    /// Pure, deterministic exchange resolution. The rock-paper-scissors layer with numbers:
    ///  Guard   – safe, reduces damage by (Guard pips + DEF). Never fails, rarely wins.
    ///  Counter – if Counter pips  > Strike pips: attacker takes the hit instead.
    ///            if equal: both take 1 chip damage.
    ///            if lower: defender takes full damage +2 (the price of greed).
    ///  Dash    – if Dash pips + AGI ≥ effective Strike: fully evade. Otherwise full damage, no DEF.
    ///  None    – damage = Strike − DEF (minimum 1). Keeps your cards for your own turn.
    /// </summary>
    public static class CombatResolver
    {
        public const int FailedCounterPenalty = 2;

        public static int EffectiveStrike(in AttackContext c)
        {
            int pips = c.StrikePips;
            if (c.AttackerBlind) pips = Math.Max(1, pips - 2);
            int bonus = (c.AttackerOnHighGround ? 1 : 0) + (c.Flanking ? 1 : 0) + (c.DefenderMarked ? 1 : 0);
            return pips + bonus;
        }

        public static AttackOutcome Resolve(in AttackContext c)
        {
            var o = new AttackOutcome();
            int strike = EffectiveStrike(c);
            o.EffectiveStrike = strike;
            int power = strike + c.Attacker.Attack;
            int greed = c.DefenderGreedy ? 1 : 0;

            switch (c.Response)
            {
                case ResponseKind.None:
                    o.DamageToDefender = Math.Max(1, power - c.Defender.Defense) + greed;
                    break;

                case ResponseKind.Guard:
                {
                    int guardPips = c.DefenderBurning ? Math.Max(0, c.ResponsePips - 1) : c.ResponsePips;
                    int block = guardPips + c.Defender.Defense;
                    int dmg = Math.Max(0, power - block);
                    o.PerfectGuard = dmg == 0;
                    o.DamageToDefender = dmg == 0 ? 0 : dmg + greed;
                    break;
                }

                case ResponseKind.Counter:
                    if (c.ResponsePips > strike)
                    {
                        o.Countered = true;
                        o.DamageToAttacker = Math.Max(1, c.ResponsePips + c.Defender.Attack - c.Attacker.Defense);
                    }
                    else if (c.ResponsePips == strike)
                    {
                        o.DamageToAttacker = 1;
                        o.DamageToDefender = 1 + greed;
                    }
                    else
                    {
                        o.CounterFailed = true;
                        o.DamageToDefender = Math.Max(1, power - c.Defender.Defense) + FailedCounterPenalty + greed;
                    }
                    break;

                case ResponseKind.Dash:
                    if (c.ResponsePips + c.Defender.Agility >= strike)
                        o.Evaded = true;
                    else
                        o.DamageToDefender = power + greed; // committed to dodging: no armor
                    break;
            }
            return o;
        }

        public static ResponseKind ResponseFor(CardType type)
        {
            switch (type)
            {
                case CardType.Guard: return ResponseKind.Guard;
                case CardType.Counter: return ResponseKind.Counter;
                case CardType.Dash: return ResponseKind.Dash;
                default: return ResponseKind.None;
            }
        }
    }
}
