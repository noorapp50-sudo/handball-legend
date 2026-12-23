using System;
using System.Collections.Generic;

namespace Handball.Core
{
    public enum RestartType { ThrowOff, ThrowIn, FreeThrow, SevenMetre, GoalKeeperThrow }

    public struct MatchEvent
    {
        public float Clock;          // match clock, seconds elapsed since the opening throw-off
        public int Half;
        public MatchEventType Type;
        public Side Side;
        public Player Player;
        public string Text;
        public Vec3 Position;

        public override string ToString() =>
            $"[{Clock / 60f:F2}] {Type} {Side} {(Player != null ? Player.Name : "")} {Text}";
    }

    public sealed class RestartState
    {
        public RestartType Type;
        public Side Side;             // team taking the restart
        public Vec3 Spot;
        public Player Taker;
        public float DelayTimer;      // time taken to set up before the throw is executed
        public bool WhistleBlown;

        public void Clear()
        {
            Type = RestartType.ThrowOff;
            Side = Side.Home;
            Spot = Vec3.Zero;
            Taker = null;
            DelayTimer = 0f;
            WhistleBlown = false;
        }
    }

    public sealed class MatchState
    {
        public Difficulty Difficulty = Difficulty.Normal;
        public string ShootoutSummary;   // filled when a knockout is decided on seven-metre throws
        public int Half = 1;
        public float ClockSeconds = HandballSpec.HalfDuration;   // remaining in the current half
        public float MatchClock;                                 // elapsed match time, for the event log
        public MatchPhase Phase = MatchPhase.ThrowOff;
        public Side Possession = Side.Home;
        public Side LastGoalSide;
        public bool Running;
        public readonly RestartState Restart = new RestartState();
        public readonly List<MatchEvent> Events = new List<MatchEvent>();
        public bool Overtime;
        public int HalfTimeCount;

        public float ElapsedInHalf => (Overtime ? HandballSpec.OvertimeHalfDuration : HandballSpec.HalfDuration) - ClockSeconds;

        public void Log(MatchEventType type, Side side, Player player, string text, Vec3 pos)
        {
            Events.Add(new MatchEvent
            {
                Clock = MatchClock,
                Half = Half,
                Type = type,
                Side = side,
                Player = player,
                Text = text,
                Position = pos
            });
        }
    }
}
