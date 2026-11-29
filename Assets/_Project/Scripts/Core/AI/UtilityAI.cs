using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.AI
{
    /// <summary>
    /// Minimal utility AI. An option's score = base weight × product of its considerations (each 0..1).
    /// Why utility AI (ranked for this project):
    ///  1. Utility scoring  – data-tunable, cheap (a few dozen evaluations per monster), easy to give
    ///                        archetypes personality by swapping weights. ← chosen
    ///  2. Behaviour trees  – great for real-time action; verbose for turn-based "pick best move".
    ///  3. GOAP             – powerful planning, overkill and harder to debug for a solo dev.
    ///  4. MCTS/minimax     – too expensive with 6 players, hidden hands and Switch CPU budgets.
    /// </summary>
    public sealed class UtilityOption<TContext>
    {
        public readonly string Name;
        public readonly float Weight;
        public readonly List<Func<TContext, float>> Considerations = new List<Func<TContext, float>>(4);

        public UtilityOption(string name, float weight = 1f) { Name = name; Weight = weight; }

        public UtilityOption<TContext> With(Func<TContext, float> consideration)
        {
            Considerations.Add(consideration);
            return this;
        }

        public float Score(TContext ctx)
        {
            float score = Weight;
            for (int i = 0; i < Considerations.Count && score > 0f; i++)
                score *= Clamp01(Considerations[i](ctx));
            return score;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public static class UtilityCurves
    {
        /// <summary>1 when value ≤ min, 0 when value ≥ max (e.g. "closer is better").</summary>
        public static float Inverse(float value, float min, float max) =>
            max <= min ? 0f : 1f - Math.Max(0f, Math.Min(1f, (value - min) / (max - min)));

        public static float Linear(float value, float min, float max) =>
            max <= min ? 0f : Math.Max(0f, Math.Min(1f, (value - min) / (max - min)));
    }
}
