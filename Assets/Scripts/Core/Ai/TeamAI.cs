using System;
using System.Collections.Generic;

namespace Handball.Core
{
    /// <summary>
    /// Team-level positioning. Encodes the 3-3 attacking formation and the 6-0 zone defence, plus the
    /// ball-side shift and the press rule. Individual decisions live in PlayerBrain.
    /// </summary>
    public sealed class TeamAI
    {
        private readonly MatchEngine _m;
        private readonly Team _team;
        private readonly Rng _rng;

        public TeamAI(MatchEngine engine, Team team, Rng rng)
        {
            _m = engine;
            _team = team;
            _rng = rng;
        }

        public int AttackDir => _team.AttackSide;    // +1 when attacking the goal at +X
        public int DefendDir => _team.GoalSide;      // -1 when defending the goal at -X

        // ------------------------------------------------------------------ attack shape
        /// <summary>Formation anchor for a player in positional attack (3-3).</summary>
        public Vec3 AttackAnchor(Player p)
        {
            float a = AttackDir;
            float ballZ = _m.Ball.Position.Z;
            float shift = PlayerMotor.Clamp(ballZ * 0.35f, -2.5f, 2.5f);
            float z = 0f, depth = 10f;   // depth = metres from the attacking goal line

            bool twoFour = _team.Attack == AttackSystem.TwoFour;

            switch (p.Role)
            {
                case PlayerRole.CentreBack: depth = twoFour ? 10.6f : 11.0f; z = 0f; break;
                // in 2-4 the two backs drop onto the line beside the pivot, leaving the centre back alone high
                case PlayerRole.LeftBack: depth = twoFour ? 8.4f : 10.0f; z = twoFour ? -3.4f : -6.2f; break;
                case PlayerRole.RightBack: depth = twoFour ? 8.4f : 10.0f; z = twoFour ? 3.4f : 6.2f; break;
                case PlayerRole.LeftWing: depth = 7.6f; z = -8.7f; break;
                case PlayerRole.RightWing: depth = 7.6f; z = 8.7f; break;
                case PlayerRole.Pivot: depth = 6.6f; z = 0f; break;
                default: depth = 9f; break;
            }

            // wings stay wide, the pivot slides along the 6 m line, the backs shift with the ball
            if (p.Role == PlayerRole.LeftWing || p.Role == PlayerRole.RightWing)
                z += PlayerMotor.Clamp(ballZ * 0.12f, -1.2f, 1.2f);
            else if (p.Role == PlayerRole.Pivot)
                z += PlayerMotor.Clamp(ballZ * 0.55f, -2.2f, 2.2f);
            else
                z += shift;

            if (p.Side == Side.Away) z = -z;

            float x = a * (CourtGeometry.HalfL - depth);
            var pos = new Vec3(x, 0f, z);
            return CourtGeometry.ClampToCourt(pos, DefendDir, 0.5f);
        }

        // ------------------------------------------------------------------ defence shape
        /// <summary>Zone slot for a player in a 6-0 defence, shifted towards the ball and pressing when close.</summary>
        public Vec3 DefenceAnchor(Player p)
        {
            float z, depth;
            if (_team.Defence == DefenceSystem.FiveOne)
            {
                // five on a line, one out front pressing the playmaker
                if (p.Role == PlayerRole.CentreBack)
                {
                    Vec3 ballPos = _m.Ball.Position;
                    Vec3 spot = new Vec3(DefendDir * (CourtGeometry.HalfL - 9.6f), 0f,
                        PlayerMotor.Clamp(ballPos.Z * 0.5f, -4f, 4f));
                    return CourtGeometry.ClampToCourt(spot, DefendDir, 0.4f);
                }
                switch (p.Role)
                {
                    case PlayerRole.Pivot: depth = 7.6f; z = -1.2f; break;
                    case PlayerRole.LeftBack: depth = 7.4f; z = -3.6f; break;
                    case PlayerRole.RightBack: depth = 7.4f; z = 3.6f; break;
                    case PlayerRole.LeftWing: depth = 8.0f; z = -6.4f; break;
                    case PlayerRole.RightWing: depth = 8.0f; z = 6.4f; break;
                    default: depth = 7.6f; z = 0f; break;
                }
                float shift5 = PlayerMotor.Clamp(_m.Ball.Position.Z * 0.40f, -3.0f, 3.0f);
                return CourtGeometry.ClampToCourt(new Vec3(DefendDir * (CourtGeometry.HalfL - depth), 0f, z + shift5), DefendDir, 0.35f);
            }

            if (_team.Defence == DefenceSystem.ThreeTwoOne)
            {
                switch (p.Role)
                {
                    case PlayerRole.CentreBack: depth = 10.2f; z = 0f; break;
                    case PlayerRole.LeftBack: depth = 8.6f; z = -3.0f; break;
                    case PlayerRole.RightBack: depth = 8.6f; z = 3.0f; break;
                    case PlayerRole.Pivot: depth = 6.6f; z = 0f; break;
                    case PlayerRole.LeftWing: depth = 6.6f; z = -4.2f; break;
                    case PlayerRole.RightWing: depth = 6.6f; z = 4.2f; break;
                    default: depth = 7.6f; z = 0f; break;
                }
                float shift3 = PlayerMotor.Clamp(_m.Ball.Position.Z * 0.35f, -2.6f, 2.6f);
                return CourtGeometry.ClampToCourt(new Vec3(DefendDir * (CourtGeometry.HalfL - depth), 0f, z + shift3), DefendDir, 0.35f);
            }

            switch (p.Role)
            {
                case PlayerRole.CentreBack: depth = 6.9f; z = -0.9f; break;
                case PlayerRole.Pivot: depth = 6.9f; z = 0.9f; break;
                case PlayerRole.LeftBack: depth = 7.2f; z = -3.4f; break;
                case PlayerRole.RightBack: depth = 7.2f; z = 3.4f; break;
                case PlayerRole.LeftWing: depth = 7.8f; z = -6.2f; break;
                case PlayerRole.RightWing: depth = 7.8f; z = 6.2f; break;
                default: depth = 7.2f; z = 0f; break;
            }

            Vec3 ball = _m.Ball.Position;
            float ballZ = ball.Z;
            float shift = PlayerMotor.Clamp(ballZ * 0.45f, -3.2f, 3.2f);
            z += shift;

            // press the ball carrier when he is inside the 9 m line: the nearest defender takes him,
            // a second defender steps out a metre behind to cover the shooting lane (a real 6-0 helps,
            // it does not leave the shooter alone behind the first block)
            Player carrier = _m.Ball.Holder;
            if (carrier != null && carrier.Side != _team.Side)
            {
                float carrierDepth = CourtGeometry.DistanceToGoalLine(carrier.Position, DefendDir);
                if (carrierDepth < 9.5f)
                {
                    Player first = _m.ClosestDefenderTo(carrier);
                    Player second = null;
                    float bestGap = 99f;
                    foreach (var d in _team.OnCourtPlayers())
                    {
                        if (d == first || d.IsGoalkeeper || !d.IsActive) continue;
                        float dd = (d.Position - carrier.Position).LengthXZ;
                        if (dd < bestGap) { bestGap = dd; second = d; }
                    }

                    if (p == first)
                    {
                        depth = Math.Min(carrierDepth - 0.4f, 9.6f);
                        z = carrier.Position.Z;
                    }
                    else if (p == second && bestGap < 6.5f)
                    {
                        depth = Math.Min(carrierDepth - 1.5f, 8.8f);
                        z = carrier.Position.Z * 0.55f;
                    }
                }
            }

            float x = DefendDir * (CourtGeometry.HalfL - depth);
            var pos = new Vec3(x, 0f, z);
            return CourtGeometry.ClampToCourt(pos, DefendDir, 0.35f);
        }

        // ---------------------------------------------------------------- individual marking
        private readonly Dictionary<Player, Player> _marks = new Dictionary<Player, Player>();
        private float _markTimer;

        /// <summary>
        /// Greedy man-marking assignment, refreshed about once a second: the defender nearest the attacking
        /// pivot takes him, the rest pick up the nearest unclaimed attacker. The carrier is left to the
        /// pressing defender, so nobody is assigned twice.
        /// </summary>
        public Player MarkOf(Player defender)
        {
            Player carrier = _m.Ball.Holder;
            if (carrier == null || carrier.Side == _team.Side) return null;

            if (_markTimer <= 0f || _marks.Count == 0)
            {
                _markTimer = 1.0f;
                _marks.Clear();

                var attackers = new List<Player>();
                foreach (var a in _m.TeamOf(carrier.Side).OnCourtPlayers())
                    if (a.IsActive && !a.IsGoalkeeper && a != carrier) attackers.Add(a);

                Player pressing = _m.ClosestDefenderTo(carrier);

                // the pivot first: whoever is closest to him owns him
                Player pivot = null;
                foreach (var a in attackers) if (a.Role == PlayerRole.Pivot) { pivot = a; break; }
                if (pivot != null)
                {
                    Player best = null; float bestD = 99f;
                    foreach (var dfn in _team.OnCourtPlayers())
                    {
                        if (!dfn.IsActive || dfn.IsGoalkeeper || dfn == pressing) continue;
                        float dd = (dfn.Position - pivot.Position).LengthXZ;
                        if (dd < bestD) { bestD = dd; best = dfn; }
                    }
                    if (best != null) _marks[best] = pivot;
                }

                foreach (var a in attackers)
                {
                    if (a == pivot) continue;
                    Player best = null; float bestD = 99f;
                    foreach (var dfn in _team.OnCourtPlayers())
                    {
                        if (!dfn.IsActive || dfn.IsGoalkeeper || dfn == pressing || _marks.ContainsKey(dfn)) continue;
                        float dd = (dfn.Position - a.Position).LengthXZ;
                        if (dd < bestD) { bestD = dd; best = dfn; }
                    }
                    if (best != null) _marks[best] = a;
                }
            }

            _markTimer -= MatchEngine.Dt;
            return _marks.TryGetValue(defender, out var mark) ? mark : null;
        }

        /// <summary>Where a player should be when the team is attacking in transition.</summary>
        public Vec3 FastBreakLane(Player p)
        {
            float a = AttackDir;
            float z = p.Role == PlayerRole.LeftWing ? -7.5f
                    : p.Role == PlayerRole.RightWing ? 7.5f
                    : p.Role == PlayerRole.Pivot ? 0f
                    : p.Role == PlayerRole.CentreBack ? 0f
                    : p.Role == PlayerRole.LeftBack ? -4f : 4f;
            if (p.Side == Side.Away) z = -z;
            return new Vec3(a * (CourtGeometry.HalfL - 5.5f), 0f, z);
        }

        /// <summary>Chosen attacking anchor: formation in set attack, lane in a fast break.</summary>
        public Vec3 AttackTarget(Player p)
        {
            bool fastBreak = _m.IsFastBreak(_team.Side);
            return fastBreak ? FastBreakLane(p) : AttackAnchor(p);
        }
    }
}
