using System;

namespace Handball.Core
{
    /// <summary>
    /// The rule book, as code. Owns the 3-step / 3-second limits, the goal-area rule, the punishment
    /// ladder, passive play and the validation of restarts. The engine calls into this; it never moves
    /// players itself except through the engine's restart setup.
    /// </summary>
    public sealed class RulesEngine
    {
        private readonly MatchEngine _m;

        public RulesEngine(MatchEngine engine) { _m = engine; }

        // ---------------------------------------------------------------- carrier rules
        /// <summary>Rule 7:2-3 — 3 seconds and 3 steps while the ball is held.</summary>
        public void UpdateCarrier(Player p, float dt)
        {
            if (p == null) return;

            if (p.IsDribbling)
            {
                p.DribbleTimer += dt;
                p.StepCount = 0;
                p.StepAccum = 0f;
                p.HoldTimer = 0f;
                return;
            }

            p.HoldTimer += dt;
            p.StepAccum += p.Velocity.LengthXZ * dt;
            while (p.StepAccum >= HandballSpec.Tuning.StrideLength)
            {
                p.StepAccum -= HandballSpec.Tuning.StrideLength;
                p.StepCount++;
            }

            if (p.HoldTimer > HandballSpec.MaxHoldTime)
            {
                _m.Turnover(p, FoulType.ThreeSeconds, "held the ball more than 3 seconds");
                return;
            }

            if (p.StepCount > HandballSpec.MaxSteps)
            {
                _m.Turnover(p, FoulType.TooManySteps, "took more than 3 steps");
            }
        }

        // ---------------------------------------------------------------- goal area (Rule 6)
        /// <summary>Called after movement: a court player may not stand in the goal area.</summary>
        public void CheckGoalArea(Player p)
        {
            if (p == null || p.IsGoalkeeper || !p.IsActive) return;
            if (_m.State.Phase != MatchPhase.InPlay) return;
            int ownGoalSide = p.Side == Side.Home ? -1 : 1;
            if (!CourtGeometry.IsInsideGoalArea(p.Position, ownGoalSide)) return;

            float last;
            if (_areaCooldown.TryGetValue(p.Id, out last) && _m.State.MatchClock - last < 4f) return;
            _areaCooldown[p.Id] = _m.State.MatchClock;

            bool hadBall = _m.Ball.Holder == p;
            Vec3 spot = p.Position;
            _m.AwardFreeThrow(_m.Other(p.Side), spot, "entered the goal area", hadBall ? p : null);
            if (hadBall)
                _m.Discipline.Apply(p, FoulType.AreaEntry, false);
        }

        private readonly System.Collections.Generic.Dictionary<int, float> _areaCooldown =
            new System.Collections.Generic.Dictionary<int, float>();

        // ---------------------------------------------------------------- punishments (Rule 16)
        public sealed class DisciplineSystem
        {
            private readonly MatchEngine _m;

            public DisciplineSystem(MatchEngine engine) { _m = engine; }

            /// <summary>
            /// Applies the progressive punishment ladder: warning -> 2 min -> red.
            /// A team gets at most 3 warnings; a player at most 1; a player with a suspension can no longer
            /// be warned. A third suspension disqualifies.
            /// </summary>
            public PunishmentType Apply(Player p, FoulType foul, bool clearChance)
            {
                if (p == null) return PunishmentType.None;
                Team team = _m.TeamOf(p.Side);

                // Direct suspension class: destroying a clear chance, area entry with the ball.
                if (clearChance || foul == FoulType.AreaEntry) return Suspend(p, foul);

                // otherwise the ladder: one warning per player while the team has warnings left
                if (p.Warnings == 0 && team.Warnings < HandballSpec.MaxTeamWarnings)
                {
                    p.Warnings++;
                    team.Warnings++;
                    _m.State.Log(MatchEventType.Warning, p.Side, p, "warning", p.Position);
                    return PunishmentType.Warning;
                }

                // after that only the serious fouls are suspensions; the rest stay free throws
                // progressive punishment: a repeat offender is more likely to sit down, but not automatically
                if (_m.Rng.Chance(p.SuspensionCount > 0 ? 0.55f : 0.22f)) return Suspend(p, foul);
                return PunishmentType.None;
            }

            public PunishmentType Suspend(Player p, FoulType foul)
            {
                if (p == null) return PunishmentType.None;
                p.SuspensionCount++;
                if (p.SuspensionCount >= 3)
                {
                    p.IsDisqualified = true;
                    p.OnCourt = false;
                    _m.State.Log(MatchEventType.Disqualification, p.Side, p,
                        "disqualified after a third suspension", p.Position);
                    _m.TeamOf(p.Side).Suspensions++;
                    return PunishmentType.Disqualification;
                }

                p.SuspensionTimer = HandballSpec.SuspensionDuration;
                p.OnCourt = false;
                p.State = PlayerState.Suspended;
                _m.TeamOf(p.Side).Suspensions++;
                _m.State.Log(MatchEventType.Suspension, p.Side, p, "2-minute suspension", p.Position);
                _m.OnPlayerSuspended(p);
                return PunishmentType.Suspension;
            }
        }

        // ---------------------------------------------------------------- passive play (Rule 7:11-12)
        public void UpdatePassivePlay(Team team, float dt)
        {
            if (team == null) return;
            if (_m.State.Possession != team.Side)
            {
                team.ResetPassivePlay();
                return;
            }

            team.PassiveClock += dt;

            if (!team.PassiveWarningActive && team.PassiveClock > 45f)
            {
                team.PassiveWarningActive = true;
                team.PassesSinceWarning = 0;
                _m.State.Log(MatchEventType.PassivePlayWarning, team.Side, null,
                    "forewarning signal for passive play", _m.Ball.Position);
            }

            // the referee's judgement is not only a pass count: after the forewarning the attack must produce
            // a clear chance, and holding the ball without passing is exactly the passive play the rule targets
            if (team.PassiveWarningActive && team.PassiveClock > 45f + 12f)
            {
                _m.State.Log(MatchEventType.PassivePlayCall, team.Side, null, "passive play", _m.Ball.Position);
                _m.AwardFreeThrow(_m.Other(team.Side), _m.Ball.Position, "passive play", null);
                return;
            }

            if (team.PassiveWarningActive && team.PassesSinceWarning > HandballSpec.PassiveMaxPasses)
            {
                _m.State.Log(MatchEventType.PassivePlayCall, team.Side, null, "passive play", _m.Ball.Position);
                _m.AwardFreeThrow(_m.Other(team.Side), _m.Ball.Position, "passive play", null);
            }
        }

        public void OnPass(Team team)
        {
            if (team.PassiveWarningActive) team.PassesSinceWarning++;
        }

        public void OnShot(Team team)
        {
            team.PassiveWarningActive = false;
            team.PassesSinceWarning = 0;
            team.PassiveClock = 0f;
        }
    }
}
