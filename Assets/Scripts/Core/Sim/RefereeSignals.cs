using System;

namespace Handball.Core
{
    /// <summary>The hand signals a referee gives, as listed in the IHF rules under Hand Signals.</summary>
    public enum HandSignal
    {
        None,
        ThrowOff,            // the match starts: arm forward from the centre
        Goal,                // both arms vertical
        SevenMetre,          // arm raised, pointing at the goal
        TimeOut,             // hands forming a T
        TwoMinutes,          // arm up with two fingers, then the table
        Disqualification,    // red card, arm up
        Warning,             // yellow card, arm up
        ReportToDelegate,    // arm pointing at the delegate's table
        FreeThrow,           // arm pointing the way of the throw
        ThrowIn,             // arm pointing the way of the throw, from the line
        GoalkeeperThrow,     // arm pointing down and out
        PassivePlay,         // arm up, forewarning
        GoalAreaEntry,       // arm down, pointing into the goal area
        DoubleDribble,       // patting the ball
        Holding,             // one hand gripping the other wrist
        Blocking,            // arms crossed in front of the chest
        OffensiveFoul,       // fist up, other arm pointing the other way
        Distance,            // arm up with three fingers
        TimeOutCall          // referee's time-out, hands forming a T (same shape, longer hold)
    }

    /// <summary>
    /// Maps a match event to the signal a referee would give for it, and how long he holds it.
    /// Kept in the core (no Unity types) so it can be tested headlessly.
    /// </summary>
    public static class RefereeSignals
    {
        public const float ShortHold = 1.1f;
        public const float LongHold = 2.6f;

        public static HandSignal For(MatchEventType type, string reason, out float hold)
        {
            string r = (reason ?? "").ToLowerInvariant();
            hold = ShortHold;

            switch (type)
            {
                case MatchEventType.ThrowOff:
                    return HandSignal.ThrowOff;

                case MatchEventType.Goal:
                    hold = 1.4f;
                    return HandSignal.Goal;

                case MatchEventType.SevenMetre:
                    return HandSignal.SevenMetre;

                case MatchEventType.Timeout:
                    hold = LongHold;
                    return HandSignal.TimeOut;

                case MatchEventType.Suspension:
                    hold = LongHold;
                    return HandSignal.TwoMinutes;

                case MatchEventType.Disqualification:
                    hold = LongHold;
                    return HandSignal.Disqualification;

                case MatchEventType.Warning:
                    return HandSignal.Warning;

                case MatchEventType.PassivePlayWarning:
                    hold = LongHold;
                    return HandSignal.PassivePlay;

                case MatchEventType.PassivePlayCall:
                    hold = LongHold;
                    return HandSignal.PassivePlay;

                case MatchEventType.ThrowIn:
                    return HandSignal.ThrowIn;

                case MatchEventType.GoalKeeperThrow:
                    return HandSignal.GoalkeeperThrow;

                case MatchEventType.FreeThrow:
                    if (r.Contains("goal area") || r.Contains("area")) return HandSignal.GoalAreaEntry;
                    if (r.Contains("passive")) return HandSignal.PassivePlay;
                    if (r.Contains("steps") || r.Contains("3 seconds") || r.Contains("held")) return HandSignal.DoubleDribble;
                    if (r.Contains("var")) { hold = LongHold; return HandSignal.ReportToDelegate; }
                    return HandSignal.FreeThrow;

                case MatchEventType.Foul:
                    if (r.Contains("hold") || r.Contains("push") || r.Contains("hit")) return HandSignal.Holding;
                    if (r.Contains("block")) return HandSignal.Blocking;
                    if (r.Contains("offensive") || r.Contains("attacker")) return HandSignal.OffensiveFoul;
                    return HandSignal.Holding;

                case MatchEventType.Info:
                    if (r.Contains("var")) { hold = LongHold; return HandSignal.ReportToDelegate; }
                    if (r.Contains("time-out") || r.Contains("timeout")) { hold = LongHold; return HandSignal.TimeOut; }
                    return HandSignal.None;

                default:
                    return HandSignal.None;
            }
        }

        /// <summary>A second signal that follows the first, as the rules sequence them (signal, then direction).</summary>
        public static HandSignal FollowUp(HandSignal first)
        {
            switch (first)
            {
                case HandSignal.TwoMinutes:
                case HandSignal.Disqualification:
                case HandSignal.Warning:
                    return HandSignal.ReportToDelegate;
                case HandSignal.PassivePlay:
                    return HandSignal.None;
                default:
                    return HandSignal.None;
            }
        }
    }
}
