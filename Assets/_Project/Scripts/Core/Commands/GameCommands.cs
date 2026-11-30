using System;
using Vaultbreakers.Core.Grid;
using Vaultbreakers.Core.Match;

namespace Vaultbreakers.Core.Commands
{
    public readonly struct CommandResult
    {
        public readonly bool Ok;
        public readonly string Error;
        private CommandResult(bool ok, string error) { Ok = ok; Error = error; }
        public static readonly CommandResult Success = new CommandResult(true, null);
        public static CommandResult Fail(string error) => new CommandResult(false, error);
        public override string ToString() => Ok ? "OK" : "FAIL: " + Error;
    }

    /// <summary>
    /// Every player/bot/timeout decision is a small serializable command. The match validates and applies it.
    /// Benefits: one code path for humans, bots and timeouts; a command log = replay file = bug report =
    /// future online lockstep message. Commands hold only ids and values, never object references.
    /// </summary>
    [Serializable]
    public abstract class GameCommand
    {
        public int ActorId;
        internal abstract CommandResult Apply(MatchController match);
    }

    /// <summary>Play a card face-down for movement equal to its pips.</summary>
    [Serializable]
    public sealed class MoveCommand : GameCommand
    {
        public int CardInstanceId;
        public GridPos Destination;
        public MoveCommand(int actorId, int cardInstanceId, GridPos destination)
        { ActorId = actorId; CardInstanceId = cardInstanceId; Destination = destination; }
        internal override CommandResult Apply(MatchController m) => m.HandleMove(this);
    }

    /// <summary>Play a Strike card against a unit in range.</summary>
    [Serializable]
    public sealed class AttackCommand : GameCommand
    {
        public int CardInstanceId;
        public int TargetId;
        public AttackCommand(int actorId, int cardInstanceId, int targetId)
        { ActorId = actorId; CardInstanceId = cardInstanceId; TargetId = targetId; }
        internal override CommandResult Apply(MatchController m) => m.HandleAttack(this);
    }

    /// <summary>Defender's reaction. CardInstanceId = -1 means "take it" (keep your cards).</summary>
    [Serializable]
    public sealed class RespondCommand : GameCommand
    {
        public int CardInstanceId;
        public bool TimedOut;
        public RespondCommand(int actorId, int cardInstanceId, bool timedOut = false)
        { ActorId = actorId; CardInstanceId = cardInstanceId; TimedOut = timedOut; }
        internal override CommandResult Apply(MatchController m) => m.HandleRespond(this);
    }

    /// <summary>Play a Trick card for its effect (1 AP). TargetId / Tile as the effect requires.</summary>
    [Serializable]
    public sealed class PlayTrickCommand : GameCommand
    {
        public int CardInstanceId;
        public int TargetId = -1;
        public GridPos Tile;
        public PlayTrickCommand(int actorId, int cardInstanceId, int targetId = -1, GridPos tile = default)
        { ActorId = actorId; CardInstanceId = cardInstanceId; TargetId = targetId; Tile = tile; }
        internal override CommandResult Apply(MatchController m) => m.HandleTrick(this);
    }

    /// <summary>Context action on the current tile: pick up loot, open chest, bank at exit, revive adjacent ally.</summary>
    [Serializable]
    public sealed class InteractCommand : GameCommand
    {
        public InteractCommand(int actorId) { ActorId = actorId; }
        internal override CommandResult Apply(MatchController m) => m.HandleInteract(this);
    }

    /// <summary>End turn. Unused AP converts to Brace (Shield) — passing is a real choice, not wasted time.</summary>
    [Serializable]
    public sealed class EndTurnCommand : GameCommand
    {
        public bool TimedOut;
        public EndTurnCommand(int actorId, bool timedOut = false) { ActorId = actorId; TimedOut = timedOut; }
        internal override CommandResult Apply(MatchController m) => m.HandleEndTurn(this);
    }
}
