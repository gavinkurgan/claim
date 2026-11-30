using Vaultbreakers.Core.Combat;
using Vaultbreakers.Core.Events;
using Vaultbreakers.Core.Grid;

namespace Vaultbreakers.Core.Match
{
    // Simulation → presentation. Views animate these; they never mutate state themselves.
    public struct RoundStarted : IGameEvent { public int Round; public int Dread; }
    public struct TurnStarted : IGameEvent { public int UnitId; public int PlayerIndex; public int Round; }
    public struct TurnEnded : IGameEvent { public int UnitId; public int BraceGained; public bool TimedOut; }
    public struct WorldPhaseStarted : IGameEvent { public int Round; }
    public struct DreadAdvanced : IGameEvent { public int Dread; public int Max; public bool WaveTriggered; }
    public struct CardPlayed : IGameEvent { public int UnitId; public int CardInstanceId; public bool AsMovement; }
    public struct UnitMoved : IGameEvent { public int UnitId; public GridPos From; public GridPos To; public int Cost; }
    /// <summary>StrikePips is 0 when Hidden: in hidden-commit exchanges nobody learns the value until ExchangeRevealed.</summary>
    public struct AttackDeclared : IGameEvent { public int AttackerId; public int DefenderId; public int StrikePips; public bool AwaitingResponse; public bool Hidden; }
    /// <summary>Both committed cards flip at the same moment (fires just before AttackResolved).</summary>
    public struct ExchangeRevealed : IGameEvent { public int AttackerId; public int DefenderId; public int StrikePips; public ResponseKind Response; public int ResponsePips; }
    public struct AttackResolved : IGameEvent { public int AttackerId; public int DefenderId; public AttackOutcome Outcome; }
    public struct UnitDamaged : IGameEvent { public int UnitId; public int Amount; public int HpAfter; }
    public struct UnitKnockedOut : IGameEvent { public int UnitId; public int LootDropped; }
    public struct LootPickedUp : IGameEvent { public int UnitId; public string ItemId; public bool IsRelic; public bool IsEgg; }
    public struct LootBanked : IGameEvent { public int UnitId; public int PlayerIndex; public int Value; public int Relics; }
    public struct StatusApplied : IGameEvent { public int UnitId; public StatusType Type; public int Stacks; }
    public struct SkillUsed : IGameEvent { public int UnitId; public string SkillId; public int TargetId; }
    public struct LootStolen : IGameEvent { public int ThiefId; public int VictimId; public string ItemId; public bool IsRelic; }
    public struct DreadWave : IGameEvent { public int Index; public int Spawned; public int PromotedId; }
    /// <summary>One round of warning before overtime: UI siren, camera cut to the predicted target, portal VFX.</summary>
    public struct PursuersIncoming : IGameEvent { public int PredictedTargetId; public int Count; }
    public struct PursuersReleased : IGameEvent { public int Count; public int Round; public bool Reinforcement; }
    public struct RelicsCaptured : IGameEvent { public int PursuerId; public int VictimId; public int Count; }
    public struct RelicReburied : IGameEvent { public GridPos Position; }
    public struct CacheRevealed : IGameEvent { public GridPos Position; public int RevealerId; public bool ContainsEgg; }
    public struct UnitHealed : IGameEvent { public int UnitId; public int Amount; public int HpAfter; }
    public struct TrickPlayed : IGameEvent { public int UnitId; public string EffectId; public int TargetId; }
    public struct MatchEnded : IGameEvent { public int WinningPlayer; public bool TeamWon; public string Reason; }
}
