using System;
using System.Collections.Generic;

namespace Handball.Core
{
    /// <summary>
    /// One player's decision layer. Ball carrier logic (shoot / pass / drive / draw the foul),
    /// off-ball attacking movement, defensive marking and shot blocking, plus loose-ball chasing.
    /// </summary>
    public sealed class PlayerBrain
    {
        private readonly MatchEngine _m;
        private readonly TeamAI _teamAI;
        private readonly Rng _rng;
        private readonly Player _p;

        public readonly GoalkeeperAI Goalkeeper;
        private float _decisionTimer;
        private float _tackleCooldown;
        private float _pressure;
        private float _screenTimer;   // how long this player keeps a screen up
        private float _runTimer;
        private Vec3 _runTarget;
        private bool _hasRunTarget;

        public PlayerBrain(MatchEngine engine, Player p, TeamAI teamAI, Rng rng)
        {
            _m = engine;
            _p = p;
            _teamAI = teamAI;
            _rng = rng;
            _decisionTimer = rng.Range(0f, 0.2f);
            if (p.IsGoalkeeper) Goalkeeper = new GoalkeeperAI(engine, p, rng);
        }

        private int AttackDir => _p.Side == Side.Home ? 1 : -1;
        private int DefendDir => _p.Side == Side.Home ? -1 : 1;

        public Player Player => _p;

        public void Tick(float dt)
        {
            if (!_p.IsActive) return;
            _tackleCooldown -= dt;
            _decisionTimer -= dt;

            if (_p.IsGoalkeeper)
            {
                Goalkeeper.Tick(dt);
                if (_m.Ball.Holder == _p && _decisionTimer <= 0f)
                {
                    _decisionTimer = _m.IsFastBreak(_p.Side) ? 0.12f : 0.4f;
                    GoalkeeperDistribution();
                }
                return;
            }

            bool attacking = _m.State.Possession == _p.Side;

            if (_m.Ball.Holder == _p)
            {
                CarrierTick(dt);
            }
            else if (_m.Ball.State == BallState.Loose && IsNearestToLooseBall())
            {
                ChaseBall(dt);
            }
            else if (attacking)
            {
                OffBallAttack(dt);
            }
            else
            {
                OffBallDefence(dt);
            }
        }

        // ------------------------------------------------------------------ ball carrier
        private void CarrierTick(float dt)
        {
            PlayerMotor.FaceTowards(_p, CourtGeometry.GoalCenter(AttackDir), dt);

            if (_decisionTimer > 0f)
            {
                // keep driving while the decision timer runs
                if (_p.State != PlayerState.Carry && _p.State != PlayerState.Dribble)
                    _p.State = _p.IsDribbling ? PlayerState.Dribble : PlayerState.Carry;
                return;
            }

            // harder opposition reads the game faster; an easy one hesitates (the AI side is the away team)
            if (_p.Side != Side.Away) _decisionTimer = _rng.Range(0.14f, 0.24f);
            else switch (_m.State.Difficulty)
            {
                case Difficulty.Easy: _decisionTimer = _rng.Range(0.30f, 0.46f); break;
                case Difficulty.Hard: _decisionTimer = _rng.Range(0.09f, 0.16f); break;
                default: _decisionTimer = _rng.Range(0.14f, 0.24f); break;
            }

            float shotValue = EvaluateShot(_p, out float bestAimZ, out float bestAimY, out ShotType shotType);
            Player bestPass = FindBestPassTarget(out float passValue, out float passValueAfter);
            float pressure = PressureOn(_p);

            // forced to release the ball
            Team team = _m.TeamOf(_p.Side);
            bool passivePressure = team.PassiveWarningActive && team.PassesSinceWarning >= 3;

            float gate = team.PatientPossession ? 38f : 14f;
            bool builtUp = team.PossessionTime > gate || _m.IsFastBreak(_p.Side);
            // Judge the situation, not the shooter: dividing by his own skill keeps a better player from
            // crossing an absolute bar earlier and shooting from worse positions (that inversion showed up
            // in the difficulty tests: the more accurate side scored less).
            float skillFactor = 0.55f + 0.45f * _p.Accuracy;
            float shotDecision = shotValue / skillFactor;

            if (_m.ShotAllowed(_p.Side) && builtUp
                && (shotDecision > 0.55f || (passivePressure && shotDecision > 0.32f)))
            {
                _m.Shoot(_p, shotType, bestAimZ, bestAimY);
                return;
            }

            if (bestPass != null && passValueAfter > shotValue + 0.06f && (pressure < 1.6f || passValueAfter > 0.4f))
            {
                _m.Pass(_p, bestPass, ChoosePassType(_p, bestPass));
                return;
            }

            // 1 v 1: try to beat the closest defender
            Player nearest = _m.NearestOpponent(_p);
            if (nearest != null && pressure < 1.3f && _rng.Chance(0.35f + 0.3f * _p.DecisionAttr))
            {
                Vec3 side = new Vec3(0f, 0f, _rng.Chance(0.5f) ? 1f : -1f);
                Vec3 dir = (side * 1.2f + CourtGeometry.GoalCenter(AttackDir).Flat).Normalized;
                Drive(dir, 1f);
                return;
            }

            // otherwise attack the gap towards the goal
            Vec3 toGoal = (CourtGeometry.GoalCenter(AttackDir) - _p.Position).Flat;
            float distToGoal = CourtGeometry.DistanceToGoalLine(_p.Position, AttackDir);
            if (distToGoal > 8.5f)
            {
                Drive(toGoal, 1f);
                if (!_p.IsDribbling) _m.BeginDribble(_p);
            }
            else
            {
                // near the 9 m line: probe laterally for a shooting lane
                Vec3 lateral = new Vec3(0f, 0f, _p.Position.Z > 0f ? -1f : 1f);
                Drive(lateral, 0.8f);
            }
        }

        private void Drive(Vec3 dir, float speed)
        {
            if (!_p.IsDribbling && speed > 0.35f) _m.BeginDribble(_p);
            _p.State = _p.IsDribbling ? PlayerState.Dribble : PlayerState.Carry;
            _p.DesiredDirection = dir.Flat;
            _p.DesiredSpeed = speed;
        }

        /// <summary>Estimated value of shooting now: distance, angle, pressure and the keeper's position.</summary>
        public float EvaluateShot(Player p, out float aimZ, out float aimY, out ShotType type)
        {
            int dir = p.Side == Side.Home ? 1 : -1;
            float depth = CourtGeometry.DistanceToGoalLine(p.Position, dir);
            float zAbs = Math.Abs(p.Position.Z);
            float angleQuality = PlayerMotor.Clamp01(1.35f - zAbs / 9.5f);
            float distanceQuality = PlayerMotor.Clamp01(1.35f - depth / 12.5f);
            float pressure = PressureOn(p);
            float pressureQuality = PlayerMotor.Clamp(0.30f + pressure * 0.22f, 0.30f, 1f);
            float skill = 0.55f + 0.45f * p.Accuracy;

            float value = distanceQuality * angleQuality * pressureQuality * skill;

            // The pivot at the 6 m line is the best shot in the game, but only when he is free:
            // a marked pivot has no shot at all, which is why real pivots take four to six a match
            // while the backs carry the volume.
            if (p.Role == PlayerRole.Pivot)
            {
                if (depth < 7.5f)
                {
                    value *= 0.90f;
                    Player marker = _m.NearestOpponent(p);
                    if (marker != null)
                    {
                        float gap = (marker.Position - p.Position).LengthXZ;
                        if (gap < 1.4f) value *= 0.40f;
                        else if (gap < 2.0f) value *= 0.70f;
                    }
                }
                else value *= 0.80f;
            }

            // the wings live on the sharp angle: dangerous in the wing zone, wasteful outside it
            if (p.Role == PlayerRole.LeftWing || p.Role == PlayerRole.RightWing)
            {
                bool wingZone = depth < 8.5f && zAbs > 5.5f;
                value *= wingZone ? 1.38f : 0.72f;
            }

            // deep shots are low percentage: the backs should work the ball to 9-10 m first
            if (depth > 10.5f) value *= 0.78f;
            if (depth > 9.0f && (p.Role == PlayerRole.LeftBack || p.Role == PlayerRole.RightBack || p.Role == PlayerRole.CentreBack))
                value *= 0.93f;

            // the goalkeeper's position: shooting away from him is better
            Player gk = _m.GoalkeeperOf(_m.Other(p.Side));
            float side = 1f;
            if (gk != null)
            {
                side = gk.Position.Z > 0f ? -1f : 1f;
                value *= 1f - 0.18f * Math.Abs(gk.Position.Z) / 2.2f;
            }

            // aim at the far side of the goal, high or low depending on the role
            aimZ = side * _rng.Range(0.35f, 0.72f);
            aimY = p.Role == PlayerRole.Pivot ? _rng.Range(-0.55f, 0.15f) : _rng.Range(-0.1f, 0.75f);

            if (p.Role == PlayerRole.Pivot) type = ShotType.Pivot;
            else if (depth < 8.2f && (p.Role == PlayerRole.LeftWing || p.Role == PlayerRole.RightWing)) type = ShotType.Wing;
            else if (_m.IsFastBreak(p.Side)) type = ShotType.FastBreak;
            else if (depth > 9.5f) type = ShotType.Standing;
            else type = ShotType.Jump;

            return PlayerMotor.Clamp01(value);
        }

        private Player FindBestPassTarget(out float valueNow, out float valueAfter)
        {
            valueNow = EvaluateShot(_p, out _, out _, out _);
            valueAfter = -1f;
            Player best = null;

            foreach (var mate in _m.TeamOf(_p.Side).OnCourtPlayers())
            {
                if (mate == _p || mate.IsGoalkeeper || !mate.IsActive) continue;
                Vec3 d = mate.Position - _p.Position;
                float dist = d.LengthXZ;
                if (dist < 1.2f || dist > 22f) continue;

                // is the lane blocked by a defender?
                float laneRisk = LaneRisk(_p.Position, mate.Position);
                float mateValue = EvaluateShot(mate, out _, out _, out _);
                float progress = (CourtGeometry.DistanceToGoalLine(_p.Position, AttackDir)
                                  - CourtGeometry.DistanceToGoalLine(mate.Position, AttackDir));
                float score = mateValue * 0.75f + progress * 0.035f + 0.15f - laneRisk * 0.5f;

                // don't pass back to a teammate under more pressure than you
                if (PressureOn(mate) < 0.8f) score += 0.08f;

                if (score > valueAfter)
                {
                    valueAfter = score;
                    best = mate;
                }
            }
            return best;
        }

        private PassType ChoosePassType(Player from, Player to)
        {
            float dist = (to.Position - from.Position).LengthXZ;
            float lane = LaneRisk(from.Position, to.Position);
            if (lane > 0.55f && dist < 9f) return PassType.Bounce;
            if (to.Role == PlayerRole.Pivot) return PassType.Side;
            if (dist > 14f) return PassType.Lob;
            return PassType.Shoulder;
        }

        // ------------------------------------------------------------------ off ball
        private void OffBallAttack(float dt)
        {
            Vec3 target = _teamAI.AttackTarget(_p);

            // the pivot sets a screen for the ball carrier
            Player carrier = _m.Ball.Holder;
            if (_p.Role == PlayerRole.Pivot && carrier != null && carrier != _p)
            {
                Player marker = _m.NearestOpponent(carrier);
                if (marker != null)
                {
                    Vec3 between = Vec3.Lerp(carrier.Position, marker.Position, 0.45f);
                    target = CourtGeometry.ClampToCourt(between, DefendDir, 0.6f);
                }
            }

            // a back-court player steps out to screen when the carrier is being pressed, then rolls to the
            // 6 m line: the pick-and-roll that every modern attack runs
            _screenTimer -= dt;
            bool isBack = _p.Role == PlayerRole.LeftBack || _p.Role == PlayerRole.RightBack || _p.Role == PlayerRole.CentreBack;
            if (isBack && carrier != null && carrier != _p && carrier.Side == _p.Side)
            {
                float gapToCarrier = (carrier.Position - _p.Position).LengthXZ;
                if (_screenTimer <= 0f && gapToCarrier < 8f && PressureOn(carrier) > 0.9f && _rng.Chance(0.5f))
                    _screenTimer = _rng.Range(1.6f, 2.8f);

                if (_screenTimer > 0f)
                {
                    Player marker = _m.NearestOpponent(carrier);
                    if (marker != null)
                    {
                        Vec3 screenSpot = Vec3.Lerp(carrier.Position, marker.Position, 0.55f);
                        target = CourtGeometry.ClampToCourt(screenSpot, DefendDir, 0.6f);
                        _p.DesiredSpeed = Math.Min(_p.DesiredSpeed, 0.6f);
                    }
                    // the last third of the screen is the roll to the goal area
                    if (_screenTimer < 0.7f)
                        target = CourtGeometry.SixMetreLinePoint(AttackDir, _p.Position.Z * 0.6f);
                }
            }

            // periodic cutting run for the wings
            if (_runTimer <= 0f && !_hasRunTarget && _rng.Chance(0.02f))
            {
                _hasRunTarget = true;
                _runTimer = _rng.Range(1.2f, 2.4f);
                _runTarget = CourtGeometry.SixMetreLinePoint(AttackDir, _p.Position.Z * 0.55f);
            }
            if (_hasRunTarget)
            {
                _runTimer -= dt;
                target = _runTarget;
                if (_runTimer <= 0f) _hasRunTarget = false;
            }

            float dist = (target - _p.Position).LengthXZ;
            MoveTowards(target, dist > 4f ? 1f : 0.65f, dist > 6f ? PlayerState.Run : PlayerState.Jog);
        }

        private void OffBallDefence(float dt)
        {
            Player carrier = _m.Ball.Holder;
            Vec3 target = _teamAI.DefenceAnchor(_p);

            // individual marking: the assigned man, body between him and our goal, an arm's length away
            Player mark = _teamAI.MarkOf(_p);
            if (mark == null || mark == carrier || mark.Role == PlayerRole.Goalkeeper)
                mark = _m.NearestOpponent(_p);

            if (mark != null && mark != carrier && mark.Role != PlayerRole.Goalkeeper)
            {
                float markDist = (mark.Position - _p.Position).LengthXZ;
                // only mark when the man is on the ball side or is the pivot: otherwise the zone holds
                bool ballSide = (_m.Ball.Position - mark.Position).LengthXZ < 9f;
                if (markDist < 7f && Math.Abs(mark.Position.Z) < 9f && (ballSide || mark.Role == PlayerRole.Pivot))
                {
                    // stand goal-side of him at about 1.1 m: close enough to contest the catch, far enough
                    // not to be beaten by one step
                    Vec3 toGoal = (CourtGeometry.GoalCenter(DefendDir) - mark.Position).Flat.Normalized;
                    Vec3 spot = mark.Position + toGoal * 1.1f;
                    bool tight = mark.Role == PlayerRole.Pivot;
                    target = Vec3.Lerp(target, spot, tight ? 0.85f : 0.55f);
                }
            }

            // step into the shooting lane when the carrier is close to our goal: this is what turns marking
            // into a wall in front of the keeper instead of a row of men standing beside their opponents
            if (carrier != null && carrier.Side != _p.Side)
            {
                float carrierDepth2 = CourtGeometry.DistanceToGoalLine(carrier.Position, DefendDir);
                if (carrierDepth2 < 8.5f)
                {
                    Vec3 goal = CourtGeometry.GoalCenter(DefendDir);
                    float lane = PlayerBrain.PointSegmentDistance(_p.Position, carrier.Position, goal);
                    if (lane < 3.2f && (_p.Position - carrier.Position).LengthXZ > 0.9f)
                    {
                        Vec3 onLine = CourtGeometry.ClampToCourt(
                            Vec3.Lerp(carrier.Position, goal, 0.22f), DefendDir, 0.5f);
                        target = Vec3.Lerp(target, onLine, 0.7f);
                    }
                }
            }

            // block a shot that is on its way
            if (carrier != null && carrier.Side != _p.Side)
            {
                float carrierDepth = CourtGeometry.DistanceToGoalLine(carrier.Position, DefendDir);
                float myDepth = CourtGeometry.DistanceToGoalLine(_p.Position, DefendDir);
                float gap = (carrier.Position - _p.Position).LengthXZ;
                // arms up when he is close and goal-side of the shooter, whatever his exact z: the shot
                // goes to the goal, not to the shooter's own line
                if (carrierDepth < 10.5f && myDepth < carrierDepth + 0.3f && gap < 3.4f)
                    _p.State = PlayerState.Blocking;
            }

            // defensive pressure: a defender who stays glued to the carrier for a while earns one
            // contact attempt - not a tackle every frame, which is what made the steal count explode
            if (carrier != null && carrier.Side != _p.Side && !_m.PossessionGraceActive)
            {
                float d = (carrier.Position - _p.Position).LengthXZ;
                // a defender who has just fouled is beaten for a moment: no second bite at the same carrier
                if (d < HandballSpec.Tuning.TackleRange
                    && _m.State.MatchClock - _p.LastFoulClock > 1.6f)
                {
                    _pressure += dt;
                    if (_pressure > 1.2f && _tackleCooldown <= 0f)
                    {
                        _pressure = 0f;
                        _tackleCooldown = _rng.Range(4f, 9f);
                        if (_rng.Chance(0.55f + 0.25f * _p.TackleAttr))
                        {
                            _m.Tackle(_p, carrier);
                            return;
                        }
                    }
                }
                else _pressure = Mathf01(_pressure - dt * 0.6f);
            }

            float dist = (target - _p.Position).LengthXZ;
            MoveTowards(target, dist > 3f ? 0.9f : 0.55f, dist > 5f ? PlayerState.Run : PlayerState.Shuffle);
        }

        private void ChaseBall(float dt)
        {
            Vec3 target = new Vec3(_m.Ball.Position.X, 0f, _m.Ball.Position.Z);
            float dist = (target - _p.Position).LengthXZ;
            MoveTowards(target, 1f, PlayerState.Sprint);
        }

        // ------------------------------------------------------------------ helpers
        private void MoveTowards(Vec3 target, float speed, PlayerState style)
        {
            Vec3 d = target - _p.Position;
            float dist = d.LengthXZ;
            if (dist < 0.25f)
            {
                _p.DesiredDirection = Vec3.Zero;
                _p.DesiredSpeed = 0f;
                if (_p.State != PlayerState.Blocking) _p.State = PlayerState.Idle;
                return;
            }
            _p.State = style;
            _p.DesiredDirection = d.Flat;
            _p.DesiredSpeed = speed;
        }

        public float PressureOn(Player p)
        {
            float best = 99f;
            foreach (var o in _m.TeamOf(_m.Other(p.Side)).OnCourtPlayers())
            {
                if (!o.IsActive || o.IsGoalkeeper) continue;
                float d = (o.Position - p.Position).LengthXZ;
                if (d < best) best = d;
            }
            return best;
        }

        private float LaneRisk(Vec3 from, Vec3 to)
        {
            float risk = 0f;
            foreach (var o in _m.TeamOf(_m.Other(_p.Side)).OnCourtPlayers())
            {
                if (!o.IsActive || o.IsGoalkeeper) continue;
                float dist = PointSegmentDistance(o.Position, from, to);
                if (dist < 1.4f) risk += (1.4f - dist) / 1.4f;
            }
            return PlayerMotor.Clamp01(risk);
        }

        private static float Mathf01(float v) => v < 0f ? 0f : v;

        public static float PointSegmentDistance(Vec3 p, Vec3 a, Vec3 b)
        {
            Vec3 ab = new Vec3(b.X - a.X, 0f, b.Z - a.Z);
            Vec3 ap = new Vec3(p.X - a.X, 0f, p.Z - a.Z);
            float len2 = ab.SqrLength;
            if (len2 < 1e-6f) return ap.LengthXZ;
            float t = PlayerMotor.Clamp01(Vec3.Dot(ap, ab) / len2);
            Vec3 proj = new Vec3(a.X + ab.X * t, 0f, a.Z + ab.Z * t);
            return (p - proj).LengthXZ;
        }

        private bool IsNearestToLooseBall()
        {
            float mine = (_m.Ball.Position - _p.Position).LengthXZ;
            foreach (var mate in _m.TeamOf(_p.Side).OnCourtPlayers())
            {
                if (mate == _p || !mate.IsActive) continue;
                if ((_m.Ball.Position - mate.Position).LengthXZ < mine - 0.3f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ keeper distribution
        private void GoalkeeperDistribution()
        {
            // A save is the best counter-attack in handball: the keeper looks long first, for the
            // team-mate furthest up the court with an open lane, and only then short into the zone.
            int attackDir = _p.Side == Side.Home ? 1 : -1;
            bool breakOn = _m.IsFastBreak(_p.Side);

            Player best = null;
            float bestScore = -100f;
            foreach (var mate in _m.TeamOf(_p.Side).OnCourtPlayers())
            {
                if (mate == _p || !mate.IsActive) continue;

                float openness = 99f;
                foreach (var opp in _m.TeamOf(_m.Other(_p.Side)).OnCourtPlayers())
                {
                    if (!opp.IsActive) continue;
                    float d = (opp.Position - mate.Position).LengthXZ;
                    if (d < openness) openness = d;
                }

                float laneRisk = LaneRisk(_p.Position, mate.Position);
                float progress = attackDir > 0
                    ? mate.Position.X + CourtGeometry.HalfL
                    : CourtGeometry.HalfL - mate.Position.X;

                float score = Math.Min(openness, 12f) * 0.35f
                            + progress * (breakOn ? 0.085f : 0.02f)
                            - laneRisk * (breakOn ? 0.9f : 0.5f);

                if (mate.Role == PlayerRole.LeftWing || mate.Role == PlayerRole.RightWing) score += breakOn ? 0.9f : 0.6f;
                if (mate.IsGoalkeeper) score -= 10f;
                if (score > bestScore) { bestScore = score; best = mate; }
            }

            if (best == null) return;

            float dist = (best.Position - _p.Position).LengthXZ;
            PassType type = (breakOn && dist > 12f) || (!breakOn && dist > 14f)
                ? PassType.Lob
                : PassType.Shoulder;
            _m.Pass(_p, best, type);
        }
    }
}
