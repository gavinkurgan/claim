using System;

namespace Vaultbreakers.Core.Combat
{
    /// <summary>
    /// Deliberately tiny stat block. Card pips (1–6) are the main source of variance, so stats stay in
    /// single digits; a +1 is meaningful and players can do the math in their heads at the table.
    /// </summary>
    [Serializable]
    public struct Stats
    {
        public int MaxHp;     // 18–40
        public int Attack;    // 0–5  added to Strike pips
        public int Defense;   // 0–5  subtracted from incoming damage
        public int Agility;   // 0–3  added to Dash (evade) pips
        public int ActionPoints; // usually 2; Haste +1
        public int Carry;     // loot slots

        public static Stats operator +(Stats a, Stats b) => new Stats
        {
            MaxHp = a.MaxHp + b.MaxHp,
            Attack = a.Attack + b.Attack,
            Defense = a.Defense + b.Defense,
            Agility = a.Agility + b.Agility,
            ActionPoints = a.ActionPoints + b.ActionPoints,
            Carry = a.Carry + b.Carry
        };
    }
}
