using System;
using System.Collections.Generic;

namespace Handball.Core
{
    public struct HumanInput
    {
        public Vec3 Move;
        public bool Sprint;
        public bool ShootHeld;
        public bool PassPressed;
        public bool TacklePressed;
    }

    /// <summary>
    /// The match: owns both teams, the ball, the clock, the rule book and the AI, and advances the
    /// simulation one fixed step at a time. Deterministic for a given seed.
    /// </summary>
    public sealed class MatchEngine
    {
        public const float Dt = 1f / 60f;

        public MatchState State { get; private set; }
        public Team Home { get; private set; }
        public Team Away { get; private set; }
        public Ball Ball { get; private set; }
        public Rng Rng { get; private set; }
        public RulesEngine Rules { get; private set; }
        public RulesEngine.DisciplineSystem Discipline { get; private set; }

        public TeamAI HomeAI { get; private set; }
        public TeamAI AwayAI { get; private set; }
        public readonly List<PlayerBrain> Brains = new List<PlayerBrain>();

        public Team HumanTeam;              // null = AI v AI
        public Player HumanControlled;
        public ControlMode ControlMode = ControlMode.None;
        public Referee[] Referees;
        public Player FixedControlled;      // used by ControlMode.Player
        public HumanInput Input;

        private float _phaseTimer;
        private Player _passReceiver;
        private float _fastBreakTimer;
        private Side _fastBreakSide;
        private float _lastShotTimer;
        private bool _restartExecuted;
        private float _subCheckTimer;
        private float _deadBallWatch;   // catches a dead or motionless loose ball nobody resolves
        private float _emptyGoalTimer;   // hysteresis so the keeper is not pulled and returned every possession
        private float _possessionGrace;
        private float _deadBallTimer;
        private float _holdWatch;
        private Player _holdWatchPlayer;
        private readonly float[] _shotCooldown = new float[2];

        /// <summary>A team cannot fire again instantly after a shot: prevents pinball rebounds at the goal.</summary>
        public bool ShotAllowed(Side s) => _shotCooldown[(int)s] <= 0f;

        public bool PossessionGraceActive => _possessionGrace > 0f;

        public MatchEngine(int seed, Difficulty difficulty = Difficulty.Normal)
        {
            Rng = new Rng(seed);
            State = new MatchState();
            State.Difficulty = difficulty;
            Ball = new Ball();
            Rules = new RulesEngine(this);
            Discipline = new RulesEngine.DisciplineSystem(this);

            Home = BuildTeam(Side.Home, "NILE", 1);
            Away = BuildTeam(Side.Away, "DELTA", 2);

            Referees = new Referee[]
            {
                new Referee { Id = 1, Position = new Vec3(-4f, 0f, -4f) },
                new Referee { Id = 2, Position = new Vec3(4f, 0f, 4f) }
            };

            HomeAI = new TeamAI(this, Home, new Rng(seed + 17));
            AwayAI = new TeamAI(this, Away, new Rng(seed + 29));

            foreach (var p in Home.Players)
            {
                var b = new PlayerBrain(this, p, HomeAI, new Rng(seed + p.Id * 31 + 7));
                Brains.Add(b);
                _brainsByPlayer[p] = b;
            }
            foreach (var p in Away.Players)
            {
                var b = new PlayerBrain(this, p, AwayAI, new Rng(seed + p.Id * 37 + 11));
                Brains.Add(b);
                _brainsByPlayer[p] = b;
            }
        }

        // ------------------------------------------------------------------ setup
        private Team BuildTeam(Side side, string name, int baseNumber)
        {
            var team = new Team { Side = side, Name = name };
            PlayerRole[] roles =
            {
                PlayerRole.Goalkeeper, PlayerRole.LeftWing, PlayerRole.LeftBack, PlayerRole.CentreBack,
                PlayerRole.RightBack, PlayerRole.RightWing, PlayerRole.Pivot
            };

            for (int i = 0; i < HandballSpec.SquadSize; i++)
            {
                PlayerRole role = roles[i % roles.Length];
                var p = new Player
                {
                    Id = (side == Side.Home ? 100 : 200) + i,
                    Side = side,
                    Role = role,
                    Number = baseNumber * 10 + i,
                    Name = name + " " + role,
                    OnCourt = i < HandballSpec.PlayersPerSide
                };

                // attributes: the first-choice seven are the strongest
                bool starter = i < HandballSpec.PlayersPerSide;
                float skill = starter ? Rng.Range(0.72f, 0.93f) : Rng.Range(0.62f, 0.84f);

                float diffOff = side == Side.Away
                    ? (State.Difficulty == Difficulty.Easy ? -0.18f
                     : State.Difficulty == Difficulty.Hard ? 0.15f : 0f)
                    : 0f;
                // NOTE: the difficulty attribute offset is parked. It inverted in testing (a stronger away
                // side scored fewer goals, a weaker one more), so only the decision-speed effect ships until
                // the cause is found. See STATUS.md checkpoint 12.
                p.SpeedAttr = PlayerMotor.Clamp01(skill + diffOff + Rng.Range(-0.06f, 0.08f));
                p.AccelAttr = PlayerMotor.Clamp01(skill + diffOff + Rng.Range(-0.06f, 0.08f));
                p.ThrowPower = PlayerMotor.Clamp01(skill + Rng.Range(-0.05f, 0.09f));
                p.Accuracy = PlayerMotor.Clamp01(skill + diffOff + Rng.Range(-0.08f, 0.08f));
                p.JumpAttr = PlayerMotor.Clamp01(skill + Rng.Range(-0.08f, 0.08f));
                p.ReactionAttr = PlayerMotor.Clamp01(skill + diffOff + Rng.Range(-0.08f, 0.08f));
                p.TackleAttr = PlayerMotor.Clamp01(skill + diffOff + Rng.Range(-0.1f, 0.06f));
                p.DecisionAttr = PlayerMotor.Clamp01(skill + Rng.Range(-0.06f, 0.08f));
                if (role == PlayerRole.Goalkeeper) p.ReactionAttr = PlayerMotor.Clamp01(skill + 0.06f);

                // real body variety by position: keepers and backs are tall, wings are smaller and quicker
                float baseHeight;
                switch (role)
                {
                    case PlayerRole.Goalkeeper: baseHeight = 1.94f; break;
                    case PlayerRole.LeftBack:
                    case PlayerRole.RightBack: baseHeight = 1.93f; break;
                    case PlayerRole.CentreBack: baseHeight = 1.88f; break;
                    case PlayerRole.Pivot: baseHeight = 1.91f; break;
                    default: baseHeight = 1.82f; break;      // wings
                }
                p.Height = baseHeight + Rng.Range(-0.04f, 0.05f);

                team.Players.Add(p);
            }
            return team;
        }

        /// <summary>Start the match (or the next period) with a throw-off.</summary>
        public void StartMatch()
        {
            State.Half = 1;
            State.Overtime = false;
            State.ClockSeconds = HandballSpec.HalfDuration;
            State.MatchClock = 0f;
            SetupThrowOff(Side.Home, true);
        }

        public void StartSecondHalf()
        {
            State.Half = 2;
            State.ClockSeconds = HandballSpec.HalfDuration;
            Home.TimeoutsThisHalf = 0;
            Away.TimeoutsThisHalf = 0;
            foreach (var t in new[] { Home, Away })
            {
                t.ResetPassivePlay();
                foreach (var p in t.Players) p.SuspensionTimer = 0f;
            }
            SetupThrowOff(Away.Side, true);
        }

        // ------------------------------------------------------------------ main tick
        public void Tick()
        {
            if (State.Phase == MatchPhase.Finished || State.Phase == MatchPhase.HalfTime) return;
            ClampEveryone();

            switch (State.Phase)
            {
                case MatchPhase.GoalScored:
                    _phaseTimer -= Dt;
                    TickPlayers(Dt, true);
                    if (_phaseTimer <= 0f) SetupThrowOff(Other(State.LastGoalSide), true);
                    return;

                case MatchPhase.TeamTimeout:
                    _phaseTimer -= Dt;
                    TickPlayers(Dt, true);
                    if (_phaseTimer <= 0f)
                    {
                        State.Phase = MatchPhase.InPlay;
                        State.Log(MatchEventType.Timeout, Side.Home, null, "play resumes", Vec3.Zero);
                    }
                    return;

                case MatchPhase.ThrowOff:
                case MatchPhase.FreeThrow:
                case MatchPhase.ThrowIn:
                case MatchPhase.GoalKeeperThrow:
                case MatchPhase.SevenMetre:
                    TickRestart(Dt);
                    return;
            }

            TickInPlay(Dt);
            ClampEveryone();
        }

        /// <summary>Nothing on the court may end a tick outside the lines, whatever a restart or a shove did.</summary>
        private void ClampEveryone()
        {
            foreach (var t in new[] { Home, Away })
            {
                if (t == null) continue;
                foreach (var p in t.Players)
                {
                    if (!p.OnCourt) continue;
                    p.Position = CourtGeometry.ClampToCourt(p.Position, 0, 0.3f);
                }
            }
        }

        /// <summary>Keeps the controlled player in step with the chosen control mode.</summary>
        private void UpdateControlledPlayer()
        {
            if (HumanTeam == null || ControlMode == ControlMode.None)
            {
                HumanControlled = null;
                return;
            }
            HumanControlled = ControlSelector.Select(this, HumanTeam.Side, ControlMode, FixedControlled);
        }

        private void TickInPlay(float dt)
        {
            UpdateControlledPlayer();
            UpdatePendingFoul(dt);
            State.MatchClock += dt;
            State.ClockSeconds -= dt;

            Team attacking = TeamOf(State.Possession);
            attacking.PossessionTime += dt;
            attacking.TotalPossession += dt;
            TeamOf(Other(State.Possession)).PossessionTime = 0f;
            Rules.UpdatePassivePlay(attacking, dt);
            Rules.UpdatePassivePlay(TeamOf(Other(State.Possession)), dt);

            if (_emptyGoalTimer > 0f) _emptyGoalTimer -= dt;
            if (_fastBreakTimer > 0f) _fastBreakTimer -= dt;
            if (_possessionGrace > 0f) _possessionGrace -= dt;
            _shotCooldown[0] -= dt;
            _shotCooldown[1] -= dt;
            _lastShotTimer += dt;

            RefereePositioning.Update(this, dt);
            TickPlayers(dt, false);
            TickBall(dt);
            CheckOutOfPlay();
            CheckPickups();

            // A dead or motionless loose ball during open play is a stall: nobody is going to resolve it,
            // so the referee restarts with a free throw to the side in possession. Without this the clock
            // runs out on a match where nothing happens.
            if (State.Phase == MatchPhase.InPlay)
            {
                bool stuck = Ball.State == BallState.Dead
                          || (Ball.State == BallState.Loose && Ball.Velocity.LengthXZ < 0.6f);
                _deadBallWatch = stuck ? _deadBallWatch + dt : 0f;
                if (_deadBallWatch > 6f)
                {
                    _deadBallWatch = 0f;
                    AwardFreeThrow(State.Possession, Ball.Position, "play restarted", null);
                }
            }
            else _deadBallWatch = 0f;

            _subCheckTimer -= dt;
            if (_subCheckTimer <= 0f)
            {
                _subCheckTimer = 2f;
                RestoreSuspendedPlayers();
                AutoSubstitutions();
                ConsiderTeamTimeout();
                ConsiderEmptyGoal();
            }


            if (State.ClockSeconds <= 0f)
            {
                State.ClockSeconds = 0f;
                EndPeriod();
            }
        }

        private void TickPlayers(float dt, bool celebration)
        {
            // suspension clocks run for everyone, on court or not (Rule 16: a suspension is 2 minutes)
            foreach (var p in Home.Players) p.TickTimers(dt);
            foreach (var p in Away.Players) p.TickTimers(dt);

            foreach (var p in Home.Players) if (p.OnCourt) UpdatePlayer(p, dt, celebration);
            foreach (var p in Away.Players) if (p.OnCourt) UpdatePlayer(p, dt, celebration);
            ResolvePlayerCollisions();
        }

        private void UpdatePlayer(Player p, float dt, bool celebration)
        {
            if (celebration)
            {
                p.TickTimers(dt);
                p.DesiredSpeed = 0f;
                PlayerMotor.Step(p, dt, p.Side == Side.Home ? -1 : 1);
                return;
            }

            bool human = HumanTeam != null && HumanControlled == p && State.Phase == MatchPhase.InPlay;
            if (human) ApplyHumanInput(p, dt);
            else
            {
                var brain = BrainOf(p);
                if (brain != null) brain.Tick(dt);
            }

            PlayerMotor.Step(p, dt, p.IsGoalkeeper ? 0 : (p.Side == Side.Home ? -1 : 1));
            Rules.CheckGoalArea(p);
        }

        private void ApplyHumanInput(Player p, float dt)
        {
            p.DesiredDirection = Input.Move.LengthXZ > 0.1f ? Input.Move.Flat : Vec3.Zero;
            p.DesiredSpeed = Input.Move.LengthXZ > 0.1f ? (Input.Sprint ? 1f : 0.6f) : 0f;
            if (p.State != PlayerState.Carry && p.State != PlayerState.Dribble && p.State != PlayerState.Blocking)
                p.State = Input.Sprint ? PlayerState.Sprint : PlayerState.Run;

            if (Ball.Holder == p)
            {
                if (Input.ShootHeld)
                {
                    p.State = PlayerState.WindUp;
                    PlayerMotor.FaceTowards(p, CourtGeometry.GoalCenter(p.Side == Side.Home ? 1 : -1), dt);
                }
                else if (Input.PassPressed)
                {
                    var brain = BrainOf(p);
                    var mate = brain != null ? BestHumanPassTarget(p) : null;
                    if (mate != null) Pass(p, mate, PassType.Shoulder);
                }
            }
            else if (Input.TacklePressed && Ball.Holder != null && Ball.Holder.Side != p.Side)
            {
                if ((Ball.Holder.Position - p.Position).LengthXZ < HandballSpec.Tuning.TackleRange * 1.4f)
                    Tackle(p, Ball.Holder);
            }
        }

        private Player BestHumanPassTarget(Player p)
        {
            Player best = null;
            float bestScore = float.MinValue;
            foreach (var mate in TeamOf(p.Side).OnCourtPlayers())
            {
                if (mate == p || !mate.IsActive) continue;
                Vec3 toMate = mate.Position - p.Position;
                Vec3 dir = toMate.Flat;
                float align = Vec3.Dot(dir, new Vec3((float)Math.Cos(p.Facing), 0f, (float)Math.Sin(p.Facing)));
                float score = align * 2f - toMate.LengthXZ * 0.05f;
                if (score > bestScore) { bestScore = score; best = mate; }
            }
            return best;
        }

        // ------------------------------------------------------------------ ball
        private void TickBall(float dt)
        {
            Player holder = Ball.Holder;
            if (holder != null)
            {
                if (holder.IsDribbling) Ball.Position = Ball.DribblePosition(holder, holder.DribbleTimer);
                else Ball.Position = Ball.HeldPosition(holder);
                Rules.UpdateCarrier(holder, dt);
                return;
            }

            Vec3 previous = Ball.Position;
            BallPhysics.Step(Ball, dt);
            CheckInterceptions(previous, dt);
            CheckGoalLine(previous);

            // a ball that has come down and slowed becomes a loose ball
            if (Ball.State == BallState.InFlight)
            {
                bool onFloor = Ball.Position.Y <= Ball.Radius + 0.06f;
                bool slow = Ball.Velocity.LengthXZ < 2.2f;
                if ((onFloor && slow) || Ball.FlightTime > 4.5f)
                    Ball.State = BallState.Loose;
            }
        }

        private void CheckInterceptions(Vec3 previous, float dt)
        {
            if (Ball.State != BallState.InFlight && Ball.State != BallState.Loose) return;
            if (Ball.Velocity.LengthXZ < 1.5f && Ball.Position.Y < 1.2f)
            {
                return; // slow ball on the floor is handled by CheckPickups
            }

            foreach (var team in new[] { Home, Away })
            {
                foreach (var p in team.OnCourtPlayers())
                {
                    if (!p.IsActive || p == Ball.LastTouch) continue;
                    Vec3 d = Ball.Position - p.Position;
                    float horizontal = PlayerBrain.PointSegmentDistance(p.Position, previous, Ball.Position);
                    float vertical = Ball.Position.Y - 1.4f;
                    float reach = p.IsGoalkeeper ? 1.0f : 0.85f;
                    if (horizontal < reach && Math.Abs(vertical) < (p.IsGoalkeeper ? 1.2f : 1.0f))
                    {
                        // catching a fast ball is harder than a slow one
                        float speed = Ball.Velocity.Length;
                        // per-tick chance: the ball is only near a player for a few frames, so the
                        // exposure has to be scaled by dt or every pass gets intercepted
                        float perSecond = PlayerMotor.Clamp01(1.25f - speed / 26f) * (0.65f + 0.35f * p.ReactionAttr) * 3.3f;
                        float catchChance = 1f - (float)Math.Exp(-perSecond * dt);
                        if (Rng.Chance(catchChance))
                        {
                            CatchBall(p);
                            return;
                        }
                    }
                }
            }
        }

        private void CatchBall(Player p)
        {
            bool wasPassToTeammate = _passReceiver != null && _passReceiver.Side == p.Side;
            Ball.AttachTo(p);
            p.IsDribbling = false;
            p.StepCount = 0;
            p.StepAccum = 0f;
            p.HoldTimer = 0f;
            if (State.Possession != p.Side)
            {
                var newTeam = TeamOf(p.Side);
                newTeam.PassesInPossession = 0;
                newTeam.PossessionTime = 0f;
                // some possessions are patient build-ups, which is where passive play actually happens
                newTeam.PatientPossession = Rng.Chance(0.45f);
            }
            State.Possession = p.Side;
            _possessionGrace = p.IsGoalkeeper ? 1.8f : 0.9f;
            if (wasPassToTeammate && p == _passReceiver) p.Passes++;

            if (p.IsGoalkeeper)
            {
                // a catch after a save is not a second save: saves are counted where the shot is stopped
                _fastBreakSide = p.Side;
                _fastBreakTimer = 7.0f;
            }
            _passReceiver = null;
        }

        private void CheckPickups()
        {
            if (Ball.Holder != null) return;
            if (Ball.State != BallState.Loose) return;
            if (Ball.Position.Y > 1.3f) return;

            Player best = null;
            float bestDist = 1.1f;
            foreach (var team in new[] { Home, Away })
            {
                foreach (var p in team.OnCourtPlayers())
                {
                    if (!p.IsActive) continue;
                    float d = (p.Position - Ball.Position).LengthXZ;
                    if (d < bestDist) { bestDist = d; best = p; }
                }
            }
            if (best != null) CatchBall(best);
        }

        private void CheckGoalLine(Vec3 previous)
        {
            int side = Ball.Velocity.X >= 0f ? 1 : -1;
            float plane = side * CourtGeometry.HalfL;

            bool crossed = side > 0 ? previous.X < plane && Ball.Position.X >= plane
                                    : previous.X > plane && Ball.Position.X <= plane;
            if (!crossed) return;

            Player gk = GoalkeeperOf(side > 0 ? Side.Away : Side.Home);

            // the outcome was decided at release: honour it exactly
            if (Ball.OutcomeLocked)
            {
                if (Ball.Outcome == ShotOutcome.Goal)
                {
                    if (CourtGeometry.IsInGoalMouth(Ball.Position, side)) { ScoreGoal(side > 0 ? Side.Home : Side.Away); return; }
                }
                else if (Ball.Outcome == ShotOutcome.Save && gk != null && gk.IsActive)
                {
                    gk.Saves++;
                    TeamOf(gk.Side).Saves++;
                    State.Log(MatchEventType.Save, gk.Side, gk, "save", Ball.Position);
                    _fastBreakSide = gk.Side;
                    _fastBreakTimer = 7.0f;
                    if (Rng.Chance(0.75f)) { CatchBall(gk); Ball.OutcomeLocked = false; return; }
                    Ball.OutcomeLocked = false;
                    Ball.MakeLoose(new Vec3(-Ball.Velocity.X * 0.25f, 2.2f,
                        (Ball.Position.Z >= 0f ? 1f : -1f) * Rng.Range(3f, 6f)));
                    return;
                }
                Ball.OutcomeLocked = false;
            }

            // goalkeeper save: reach envelope around the keeper
            if (gk != null && gk.IsActive)
            {
                float lateral = Math.Abs(Ball.Position.Z - gk.Position.Z);
                float height = Ball.Position.Y;
                float reachLateral = HandballSpec.Tuning.GkLateralReach + 0.55f;
                bool inReach = lateral <= reachLateral && height <= HandballSpec.Tuning.GkHighReach && height >= 0f;
                if (inReach)
                {
                    float quality = 1f - lateral / Math.Max(0.1f, reachLateral);
                    float saveChance = (0.32f + 0.42f * quality) * (0.60f + 0.38f * gk.ReactionAttr);
                    if (Rng.Chance(saveChance))
                    {
                        gk.Saves++;
                        TeamOf(gk.Side).Saves++;
                        State.Log(MatchEventType.Save, gk.Side, gk, "save", Ball.Position);
                        _fastBreakSide = gk.Side;
                        _fastBreakTimer = 7.0f;
                        if (Rng.Chance(0.75f))
                        {
                            CatchBall(gk);
                            return;
                        }
                        Ball.MakeLoose(new Vec3(-Ball.Velocity.X * 0.25f, 2.2f,
                            (Ball.Position.Z >= 0f ? 1f : -1f) * Rng.Range(3f, 6f)));
                        return;
                    }
                }
            }

            if (CourtGeometry.IsInGoalMouth(Ball.Position, side))
            {
                ScoreGoal(side > 0 ? Side.Home : Side.Away);
                return;
            }

            // post or wide: the ball goes behind the line, so it is a goalkeeper throw
            if (Math.Abs(Ball.Position.Z) < CourtGeometry.HalfGoal + 0.25f && Ball.Position.Y < HandballSpec.GoalHeight + 0.25f)
                State.Log(MatchEventType.Post, side > 0 ? Side.Home : Side.Away, Ball.LastTouch, "hit the post", Ball.Position);
            else
                State.Log(MatchEventType.Miss, side > 0 ? Side.Home : Side.Away, Ball.LastTouch, "shot wide", Ball.Position);

            SetupGoalKeeperThrow(side > 0 ? Side.Away : Side.Home);
        }

        private void CheckOutOfPlay()
        {
            if (Ball.Holder != null) return;
            if (Math.Abs(Ball.Position.Z) > CourtGeometry.HalfW - Ball.Radius)
            {
                Side taking = Ball.LastTouchSide == Side.Home ? Side.Away : Side.Home;
                Vec3 spot = new Vec3(Ball.Position.X, 0f, Math.Sign(Ball.Position.Z) * (CourtGeometry.HalfW - 0.1f));
                SetupThrowIn(taking, spot);
            }
        }

        // ------------------------------------------------------------------ goals & scoring
        public void ScoreGoal(Side scoringSide)
        {
            // Video refereeing: in the closing five minutes a goal can go to review, and a quarter of the
            // reviews find an attacking foul in the build-up and overturn it.
            if (State.Phase == MatchPhase.InPlay && State.ClockSeconds < 300f && Rng.Chance(0.05f))
            {
                Player lastTouch = Ball.LastTouch;
                bool overturned = Rng.Chance(0.25f);
                State.Log(MatchEventType.Info, scoringSide, lastTouch,
                    overturned ? "VAR: goal overturned, attacking foul in the build-up"
                               : "VAR: goal confirmed", Ball.Position);

                if (overturned)
                {
                    Team offender = TeamOf(scoringSide);
                    offender.Turnovers++;
                    offender.ResetPassivePlay();
                    Vec3 spot = Ball.Position;
                    Ball.AttachTo(null);
                    Ball.State = BallState.Dead;
                    AwardFreeThrow(Other(scoringSide), spot, "VAR overturned the goal", null);
                    return;
                }
            }

            Team team = TeamOf(scoringSide);
            team.Score++;
            team.Goals++;
            Player scorer = Ball.LastTouch;
            if (scorer != null && scorer.Side == scoringSide) scorer.Goals++;
            if (_passReceiver != null && _passReceiver.Side == scoringSide && scorer != _passReceiver) _passReceiver.Assists++;

            State.LastGoalSide = scoringSide;
            Player gkAtGoal = GoalkeeperOf(Other(scoringSide));
            State.Log(MatchEventType.Goal, scoringSide, scorer,
                "goal gkPos=" + (gkAtGoal != null ? gkAtGoal.Position.ToString() + " gkSt=" + gkAtGoal.State : "NONE")
                + " from=" + (scorer != null ? scorer.Position.ToString() : "?"), Ball.Position);

            if (_fastBreakTimer > 0f && _fastBreakSide == scoringSide) team.FastBreakGoals++;

            // the scorer and his nearest team-mates throw their arms up for the goal phase
            if (scorer != null && scorer.Side == scoringSide) scorer.State = PlayerState.Celebrating;
            int celebrating = 0;
            foreach (var mate in team.OnCourtPlayers())
            {
                if (mate == scorer || mate.IsGoalkeeper || celebrating >= 2) continue;
                if (scorer != null && (mate.Position - scorer.Position).LengthXZ < 8f)
                {
                    mate.State = PlayerState.Celebrating;
                    celebrating++;
                }
            }

            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            State.Phase = MatchPhase.GoalScored;
            _phaseTimer = 1.8f;
            _fastBreakTimer = 0f;
            team.ResetPassivePlay();
        }

        // ------------------------------------------------------------------ actions
        /// <summary>Probabilities for one shot, before any randomness. Pure and testable.</summary>
        public struct ShotProbabilities
        {
            public float Goal, Save, Block, Miss;
            public Player Blocker;
            public float BlockQuality;
        }

        /// <summary>
        /// Scores a shot: distance, angle, pressure, skill and shot type set the quality, the
        /// defenders in the lane can block it, and the goalkeeper's ability and how far off his line
        /// he stands decide how much of the rest he takes away.
        /// </summary>
        public ShotProbabilities ScoreShot(Player p, ShotType type)
        {
            var probs = new ShotProbabilities();
            int dir = p.Side == Side.Home ? 1 : -1;
            Player gk = GoalkeeperOf(Other(p.Side));

            float depth = CourtGeometry.DistanceToGoalLine(p.Position, dir);
            float zAbs = Math.Abs(p.Position.Z);
            float nearest = 99f;
            Player blockerCandidate = null;
            float bestBlockQ = 0f;
            Vec3 goalCentre = CourtGeometry.GoalCenter(dir);
            foreach (var d in TeamOf(Other(p.Side)).OnCourtPlayers())
            {
                if (!d.IsActive || d.IsGoalkeeper) continue;
                float dist = (d.Position - p.Position).LengthXZ;
                if (dist < nearest) { nearest = dist; }
                bool inFront = (d.Position.X - p.Position.X) * dir > 0f;
                float lane = PlayerBrain.PointSegmentDistance(d.Position, p.Position, goalCentre);
                if (!inFront || lane > 2.4f) continue;

                float reach = 0.55f + 0.45f * d.JumpAttr;
                float laneQ = PlayerMotor.Clamp01(1f - lane / 2.4f);
                float gapQ = PlayerMotor.Clamp01(1f - (dist - 0.6f) / 5.5f);
                float blockQ = laneQ * gapQ * reach;
                if (d.State == PlayerState.Blocking) blockQ *= 1.25f;
                if (blockQ > bestBlockQ) { bestBlockQ = blockQ; blockerCandidate = d; }
            }

            float distanceQ = PlayerMotor.Clamp01(1.15f - (depth - 5f) / 9.5f);
            float angleQ = PlayerMotor.Clamp01(1.20f - zAbs / 8.5f);
            float pressureQ = PlayerMotor.Clamp(0.45f + 0.16f * nearest, 0.45f, 1f);
            float skillQ = 0.75f + 0.25f * p.Accuracy;
            float typeQ = type == ShotType.Pivot ? 1.45f
                        : type == ShotType.SevenMetre ? 1.30f
                        : type == ShotType.FastBreak ? 1.10f
                        : type == ShotType.Wing ? 0.95f
                        : type == ShotType.Standing ? 0.88f : 1f;
            float quality = PlayerMotor.Clamp01(distanceQ * angleQ * pressureQ * skillQ * typeQ);

            float pBlock = blockerCandidate != null
                ? PlayerMotor.Clamp(0.06f + 0.85f * bestBlockQ, 0f, 0.52f)
                : 0f;
            // a pivot shoots from the line with the defender on his back: the body is between the ball and
            // the block, so a defender in the lane stops far less of it than he would a back-court shot
            if (type == ShotType.Pivot) pBlock *= 0.4f;
            float pMiss = 0.04f;
            float pGoal = PlayerMotor.Clamp(0.10f + 0.78f * quality, 0.05f, 0.88f);
            float pSave = Math.Max(0.16f, 1f - pGoal - pBlock - pMiss);

            // the goalkeeper: ability, plus the angle he takes away by standing off his line on a close shot
            float gkFactor = 1f;
            if (gk != null)
            {
                float gkSkill = 0.65f * gk.ReactionAttr + 0.35f * gk.Accuracy;
                float offLine = CourtGeometry.DistanceToGoalLine(gk.Position, dir);
                float closeRange = PlayerMotor.Clamp01((9f - depth) / 5f);
                float angleTaken = closeRange * 0.22f * PlayerMotor.Clamp01(offLine / 1.8f);
                gkFactor = 0.70f + 0.60f * gkSkill + angleTaken;
            }
            pSave *= gkFactor;

            float total = pGoal + pSave + pBlock + pMiss;
            probs.Goal = pGoal / total;
            probs.Save = pSave / total;
            probs.Block = pBlock / total;
            probs.Miss = pMiss / total;
            probs.Blocker = blockerCandidate;
            probs.BlockQuality = bestBlockQ;
            return probs;
        }

        public void Shoot(Player p, ShotType type, float aimZ, float aimY)
        {
            if (Ball.Holder != p) return;
            _shotCooldown[(int)p.Side] = 8.0f;

            int dir = p.Side == Side.Home ? 1 : -1;
            Player gk = GoalkeeperOf(Other(p.Side));
            var sp = ScoreShot(p, type);
            Player blockerCandidate = sp.Blocker;
            float bestBlockQ = sp.BlockQuality;
            float pBlock = sp.Block, pMiss = sp.Miss, pSave = sp.Save, pGoal = sp.Goal;

            float roll = Rng.NextFloat();
            ShotOutcome outcome;
            if (roll < pBlock) outcome = ShotOutcome.Block;
            else if (roll < pBlock + pMiss) outcome = ShotOutcome.Miss;
            else if (roll < pBlock + pMiss + pSave) outcome = ShotOutcome.Save;
            else outcome = ShotOutcome.Goal;

            // ---- aim the flight so it matches the outcome
            float gkZ = gk != null ? gk.Position.Z : 0f;
            float targetZ, targetY;
            switch (outcome)
            {
                case ShotOutcome.Goal:
                    targetZ = (gkZ >= 0f ? -1f : 1f) * Rng.Range(0.75f, 1.28f);
                    targetY = Rng.Range(0.25f, 1.85f);
                    break;
                case ShotOutcome.Save:
                    targetZ = gkZ + Rng.Range(-0.35f, 0.35f);
                    targetY = Rng.Range(0.5f, 1.7f);
                    break;
                case ShotOutcome.Miss:
                    targetZ = (Rng.Chance(0.5f) ? 1f : -1f) * Rng.Range(1.62f, 2.2f);
                    targetY = Rng.Range(0.2f, 1.9f);
                    break;
                default:
                    targetZ = 0f;
                    targetY = 1.2f;
                    break;
            }

            Vec3 target = new Vec3(dir * CourtGeometry.HalfL, targetY, targetZ);
            Vec3 from = Ball.HeldPosition(p);
            float speed = ShotSpeed(type, p);
            float flight = Math.Max(0.10f, (target - from).LengthXZ / speed);

            if (outcome == ShotOutcome.Block && blockerCandidate != null)
            {
                Vec3 deflect = (from - blockerCandidate.Position).Flat * 3f + new Vec3(0f, 2f, Rng.Range(-2f, 2f));
                Ball.Release(deflect);
                Ball.MakeLoose(deflect);
                Ball.LastTouch = blockerCandidate;
                Ball.LastTouchSide = blockerCandidate.Side;
                blockerCandidate.Turnovers++;
                State.Log(MatchEventType.Block, blockerCandidate.Side, blockerCandidate, "blocked the shot", blockerCandidate.Position);
                TeamOf(p.Side).Turnovers++;
                p.Shots++;
                TeamOf(p.Side).Shots++;
                Rules.OnShot(TeamOf(p.Side));
                return;
            }

            Vec3 launch = BallPhysics.SolveLaunch(from, target, flight);
            Ball.Release(launch);
            Ball.Outcome = outcome;
            Ball.OutcomeLocked = true;
            Ball.LastTouch = p;
            Ball.LastTouchSide = p.Side;
            p.Shots++;
            p.HoldTimer = 0f;
            p.StepCount = 0;
            p.StepAccum = 0f;
            p.IsDribbling = false;
            TeamOf(p.Side).Shots++;
            Rules.OnShot(TeamOf(p.Side));
            _lastShotTimer = 0f;
            State.Log(MatchEventType.Shot, p.Side, p, type.ToString() + " shot", p.Position);
        }

        private float ShotSpeed(ShotType type, Player p)
        {
            float power = 0.82f + 0.24f * p.ThrowPower;
            switch (type)
            {
                case ShotType.Wing: return HandballSpec.Tuning.WingShotSpeed * power;
                case ShotType.Pivot: return HandballSpec.Tuning.PivotShotSpeed * power;
                case ShotType.SevenMetre: return HandballSpec.Tuning.SevenMetreShotSpeed * power;
                case ShotType.FastBreak: return HandballSpec.Tuning.BackShotSpeed * power * 0.95f;
                case ShotType.Standing: return HandballSpec.Tuning.BackShotSpeed * power * 0.92f;
                default: return HandballSpec.Tuning.BackShotSpeed * power;
            }
        }

        private Player BlockingDefender(Player shooter)
        {
            int dir = shooter.Side == Side.Home ? 1 : -1;
            Vec3 goal = CourtGeometry.GoalCenter(dir);
            Player best = null;
            float bestDist = 0.95f;
            foreach (var d in TeamOf(Other(shooter.Side)).OnCourtPlayers())
            {
                if (!d.IsActive || d.IsGoalkeeper) continue;
                float dist = PlayerBrain.PointSegmentDistance(d.Position, shooter.Position, goal);
                bool inFront = (d.Position.X - shooter.Position.X) * dir > 0f;
                if (inFront && dist < bestDist) { bestDist = dist; best = d; }
            }
            return best;
        }

        public void Pass(Player from, Player to, PassType type)
        {
            if (Ball.Holder != from || to == null) return;

            Vec3 lead = to.Position + to.Velocity * 0.35f;
            Vec3 fromPos = Ball.HeldPosition(from);
            float dist = (lead - fromPos).LengthXZ;
            float speed = type == PassType.Lob ? HandballSpec.Tuning.PassSpeed * 0.75f
                        : dist < 8f ? HandballSpec.Tuning.ShortPassSpeed : HandballSpec.Tuning.PassSpeed;
            float flight = Math.Max(0.12f, dist / speed);

            Vec3 aim = lead.WithY(1.35f);
            if (type == PassType.Bounce) aim = new Vec3(lead.X, 0.15f, lead.Z);

            float err = (1f - from.Accuracy) * 0.6f;
            aim = aim + new Vec3(Rng.Gaussian() * err, Rng.Gaussian() * err * 0.4f, Rng.Gaussian() * err);

            Vec3 launch = BallPhysics.SolveLaunch(fromPos, aim, flight);
            Ball.Release(launch);
            Ball.LastTouch = from;
            Ball.LastTouchSide = from.Side;
            from.HoldTimer = 0f;
            from.StepCount = 0;
            from.StepAccum = 0f;
            from.IsDribbling = false;
            from.Passes++;
            TeamOf(from.Side).PassesInPossession++;
            _passReceiver = to;
            Rules.OnPass(TeamOf(from.Side));
            State.Log(MatchEventType.Info, from.Side, from, "pass to " + to.Name, from.Position);
        }

        public void BeginDribble(Player p)
        {
            if (Ball.Holder != p) return;
            p.IsDribbling = true;
            p.StepCount = 0;
            p.StepAccum = 0f;
            p.HoldTimer = 0f;
            Ball.State = BallState.Dribbling;
            p.State = PlayerState.Dribble;
        }

        public void EndDribble(Player p)
        {
            if (p == null) return;
            p.IsDribbling = false;
            if (Ball.Holder == p) Ball.State = BallState.Held;
        }

        public void Tackle(Player defender, Player carrier)
        {
            if (defender == null || carrier == null || Ball.Holder != carrier) return;
            if (!defender.IsActive) return;

            float skill = 0.45f + 0.10f * defender.TackleAttr - 0.14f * carrier.DecisionAttr;
            bool clean = Rng.Chance(PlayerMotor.Clamp01(skill));

            if (clean)
            {
                Ball.MakeLoose(new Vec3(Rng.Range(-2f, 2f), 1.2f, Rng.Range(-2f, 2f)));
                Ball.LastTouch = defender;
                Ball.LastTouchSide = defender.Side;
                _possessionGrace = 1.2f;
                defender.Turnovers++;
                carrier.Turnovers++;
                TeamOf(carrier.Side).Turnovers++;
                State.Log(MatchEventType.Steal, defender.Side, defender, "stole the ball", defender.Position);
                _fastBreakSide = defender.Side;
                _fastBreakTimer = 4f;
                return;
            }

            CommitFoul(defender, carrier);
        }

        /// <summary>
        /// A foul by the defender on the carrier: free throw, the punishment ladder, and a seven-metre
        /// throw when a clear chance was taken away. The referee may hold the whistle instead (advantage).
        /// </summary>
        public void CommitFoul(Player defender, Player carrier)
        {
            int dir = carrier.Side == Side.Home ? 1 : -1;
            float depth = CourtGeometry.DistanceToGoalLine(carrier.Position, dir);
            // a clear chance is not "anywhere inside 9.5 m": it is a carrier with a real path to goal,
            // no other defender between him and the keeper (rule 8:10 d)
            bool clearChance = depth < 5.8f && Ball.Holder == carrier;
            if (clearChance)
            {
                foreach (var other in TeamOf(defender.Side).OnCourtPlayers())
                {
                    if (other == defender || other.IsGoalkeeper || !other.IsActive) continue;
                    float od = CourtGeometry.DistanceToGoalLine(other.Position, dir);
                    if (od < depth - 0.6f && Math.Abs(other.Position.Z - carrier.Position.Z) < 2.2f)
                    {
                        clearChance = false;
                        break;
                    }
                }
            }
            defender.FoulsCommitted++;
            defender.LastFoulClock = State.MatchClock;

            // Rule 13:1 / 17:3 — the referee delays the whistle when the foul does not stop the attack.
            // A foul far from goal on a carrier who keeps the ball is played on; the punishment is applied
            // at the next stoppage. A clear chance is never played on: that is a seven-metre throw.
            if (!clearChance && depth > 11.0f && Ball.Holder == carrier && !carrier.IsSuspended
                && !_pendingFoul.Active && Rng.Chance(0.3f))
            {
                _pendingFoul.Begin(defender, carrier, carrier.Position, carrier.Side, 2.2f);
                State.Log(MatchEventType.Foul, defender.Side, defender, "foul, advantage played", defender.Position);
                return;
            }

            State.Log(MatchEventType.Foul, defender.Side, defender, "foul", defender.Position);
            AwardFreeThrow(carrier.Side, carrier.Position, "foul", defender);
            Discipline.Apply(defender, FoulType.Holding, clearChance);
            if (clearChance) SetupSevenMetre(carrier.Side);
        }

        public void Turnover(Player offender, FoulType type, string reason)
        {
            if (offender == null) return;
            State.Log(MatchEventType.Foul, offender.Side, offender, reason, offender.Position);
            offender.Turnovers++;
            TeamOf(offender.Side).Turnovers++;
            TeamOf(offender.Side).TechnicalFaults++;
            offender.IsDribbling = false;
            offender.StepCount = 0;
            offender.HoldTimer = 0f;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            AwardFreeThrow(Other(offender.Side), offender.Position, reason, offender);
        }

        /// <summary>A foul the referee has seen but held the whistle on.</summary>
        public sealed class PendingFoul
        {
            public bool Active;
            public Player Offender;
            public Player Carrier;
            public Vec3 Spot;
            public Side Side;
            public float Timer;

            public void Begin(Player offender, Player carrier, Vec3 spot, Side side, float timer)
            {
                Active = true; Offender = offender; Carrier = carrier; Spot = spot; Side = side; Timer = timer;
            }

            public void Clear()
            {
                Active = false; Offender = null; Carrier = null; Timer = 0f;
            }
        }

        private readonly PendingFoul _pendingFoul = new PendingFoul();

        /// <summary>True while the referee is letting a fouled attack run.</summary>
        public bool AdvantageActive => _pendingFoul.Active;

        /// <summary>
        /// The delayed whistle: if the fouled team keeps the ball the attack stands and the punishment is
        /// served at the next stoppage; if they lose it, play comes back for the free throw.
        /// </summary>
        private void UpdatePendingFoul(float dt)
        {
            if (!_pendingFoul.Active) return;
            _pendingFoul.Timer -= dt;

            bool attackingTeamHasBall = Ball.Holder != null && Ball.Holder.Side == _pendingFoul.Side;
            bool stillPlaying = State.Phase == MatchPhase.InPlay;

            if (!stillPlaying || !attackingTeamHasBall || _pendingFoul.Timer <= 0f)
            {
                var offender = _pendingFoul.Offender;
                var side = _pendingFoul.Side;
                Vec3 spot = _pendingFoul.Spot;
                bool lostIt = !attackingTeamHasBall && stillPlaying;
                _pendingFoul.Clear();

                if (offender != null)
                {
                    Discipline.Apply(offender, FoulType.Holding, false);
                    if (lostIt && State.Phase == MatchPhase.InPlay)
                        AwardFreeThrow(side, spot, "foul after advantage", offender);
                }
            }
        }

        public void OnPlayerSuspended(Player p)
        {
            if (Ball.Holder == p)
            {
                Ball.AttachTo(null);
                Ball.State = BallState.Dead;
            }
            _fastBreakTimer = 0f;
        }

        // ------------------------------------------------------------------ restarts
        public void AwardFreeThrow(Side team, Vec3 spot, string reason, Player offender)
        {
            if (State.Phase == MatchPhase.GoalScored || State.Phase == MatchPhase.Finished) return;

            int attackDir = team == Side.Home ? 1 : -1;
            Vec3 pos = CourtGeometry.ClampToCourt(spot, Other(team) == Side.Home ? -1 : 1, 0.4f);
            // a free throw is never inside the attacking 9 m line
            if (CourtGeometry.DistanceOutsideFreeThrowLine(pos, attackDir) < 0f)
            {
                Vec3 goal = CourtGeometry.GoalCenter(attackDir);
                Vec3 dir = (pos - goal).Flat;
                pos = goal + dir * (HandballSpec.FreeThrowLineDepth + 0.4f);
                pos = new Vec3(pos.X, 0f, pos.Z);
            }

            State.Restart.Clear();
            State.Restart.Type = RestartType.FreeThrow;
            State.Restart.Side = team;
            State.Restart.Spot = pos;
            State.Restart.DelayTimer = 2.2f;
            State.Phase = MatchPhase.FreeThrow;
            State.Possession = team;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            Ball.Position = pos;
            _passReceiver = null;
            _restartExecuted = false;
            TeamOf(team).ResetPassivePlay();
            State.Log(MatchEventType.FreeThrow, team, offender, reason, pos);
        }

        public void SetupSevenMetre(Side team)
        {
            int attackDir = team == Side.Home ? 1 : -1;
            Vec3 spot = new Vec3(attackDir * (CourtGeometry.HalfL - HandballSpec.SevenMetreLineDepth), 0f, 0f);
            State.Restart.Clear();
            State.Restart.Type = RestartType.SevenMetre;
            State.Restart.Side = team;
            State.Restart.Spot = spot;
            State.Restart.DelayTimer = 2.4f;
            State.Phase = MatchPhase.SevenMetre;
            State.Possession = team;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            Ball.Position = spot;
            _restartExecuted = false;

            // Rule 14:1 - every other player must stand at least 3 m behind the 7 m line, so everyone
            // except the taker and the defending goalkeeper clears the free-throw line
            float keepOut = CourtGeometry.HalfL - (HandballSpec.FreeThrowLineDepth + 1.0f);
            foreach (var p in TeamOf(Other(team)).OnCourtPlayers())
            {
                if (p.IsGoalkeeper) continue;
                p.Position = CourtGeometry.ClampToCourt(new Vec3(attackDir * keepOut, 0f, p.Position.Z), attackDir, 0.6f);
            }
            foreach (var p in TeamOf(team).OnCourtPlayers())
            {
                if (p.IsGoalkeeper) continue;
                float depth = CourtGeometry.DistanceToGoalLine(p.Position, attackDir);
                if (depth < HandballSpec.FreeThrowLineDepth + 1.0f)
                    p.Position = CourtGeometry.ClampToCourt(new Vec3(attackDir * keepOut, 0f, p.Position.Z), attackDir, 0.6f);
            }

            State.Log(MatchEventType.SevenMetre, team, null, "7-metre throw", spot);
        }

        public void SetupThrowIn(Side team, Vec3 spot)
        {
            State.Restart.Clear();
            State.Restart.Type = RestartType.ThrowIn;
            State.Restart.Side = team;
            // the ball leaves the court before a throw-in is given, so the spot must be pulled back onto
            // the court or the taker ends up standing outside the touchline
            State.Restart.Spot = CourtGeometry.ClampToCourt(new Vec3(spot.X, 0f, spot.Z), 0, 0.35f);
            State.Restart.DelayTimer = 1.6f;
            State.Phase = MatchPhase.ThrowIn;
            State.Possession = team;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            Ball.Position = State.Restart.Spot;
            _restartExecuted = false;
            TeamOf(team).ResetPassivePlay();
        }

        public void SetupGoalKeeperThrow(Side team)
        {
            int dir = team == Side.Home ? -1 : 1;
            Vec3 spot = new Vec3(dir * (CourtGeometry.HalfL - 1.2f), 0f, Rng.Range(-1.5f, 1.5f));
            State.Restart.Clear();
            State.Restart.Type = RestartType.GoalKeeperThrow;
            State.Restart.Side = team;
            State.Restart.Spot = spot;
            State.Restart.DelayTimer = 1.4f;
            State.Phase = MatchPhase.GoalKeeperThrow;
            State.Possession = team;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            Ball.Position = spot;
            _restartExecuted = false;
            TeamOf(team).ResetPassivePlay();
        }

        public void SetupThrowOff(Side team, bool initial)
        {
            State.Restart.Clear();
            State.Restart.Type = RestartType.ThrowOff;
            State.Restart.Side = team;
            State.Restart.Spot = Vec3.Zero;
            State.Restart.DelayTimer = 2.5f;
            State.Phase = MatchPhase.ThrowOff;
            State.Possession = team;
            Ball.AttachTo(null);
            Ball.State = BallState.Dead;
            Ball.Position = new Vec3(0f, 1.2f, 0f);
            _restartExecuted = false;
            _fastBreakTimer = 0f;
            Home.ResetPassivePlay();
            Away.ResetPassivePlay();

            // players back to their halves
            foreach (var t in new[] { Home, Away })
            {
                int dir = t.Side == Side.Home ? -1 : 1;
                foreach (var p in t.Players)
                {
                    if (!p.OnCourt) continue;
                    Vec3 anchor = t.Side == team ? HomeAIFor(t).AttackAnchor(p) : HomeAIFor(t).DefenceAnchor(p);
                    Vec3 pos = CourtGeometry.ClampToCourt(anchor, 0, 0.6f);
                    if (Math.Sign(pos.X) != Math.Sign(dir) && Math.Abs(pos.X) > 0.5f)
                        pos = new Vec3(dir * Math.Abs(pos.X) * 0.9f, 0f, pos.Z);
                    p.ResetForRestart(pos, dir > 0 ? 0f : (float)Math.PI);
                }
            }
        }

        private TeamAI HomeAIFor(Team t) => t.Side == Side.Home ? HomeAI : AwayAI;

        private void TickRestart(float dt)
        {
            State.Restart.DelayTimer -= dt;
            TickPlayers(dt, false);

            if (State.Restart.DelayTimer > 0f || _restartExecuted) return;

            _restartExecuted = true;
            ExecuteRestart();
        }

        private void ExecuteRestart()
        {
            Side side = State.Restart.Side;
            Team team = TeamOf(side);
            int attackDir = side == Side.Home ? 1 : -1;

            Player taker = PickTaker(team, State.Restart.Type);
            if (taker == null)
            {
                foreach (var candidate in team.OnCourtPlayers())
                {
                    if (candidate.IsActive && !candidate.IsGoalkeeper) { taker = candidate; break; }
                }
            }
            if (taker == null)
            {
                Ball.MakeLoose(new Vec3(0f, 0.5f, 0f));
                Ball.Position = State.Restart.Spot.WithY(Ball.Radius + 0.05f);
                State.Phase = MatchPhase.InPlay;
                return;
            }

            State.Restart.Taker = taker;
            taker.Position = CourtGeometry.ClampToCourt(State.Restart.Spot, 0, 0.35f);
            taker.Velocity = Vec3.Zero;
            taker.IsDribbling = false;
            Ball.AttachTo(taker);

            switch (State.Restart.Type)
            {
                case RestartType.SevenMetre:
                    Shoot(taker, ShotType.SevenMetre, Rng.Chance(0.5f) ? 0.85f : -0.85f, Rng.Range(-0.2f, 0.5f));
                    break;

                case RestartType.ThrowOff:
                {
                    Player mate = BestRestartTarget(team, taker);
                    if (mate != null) Pass(taker, mate, PassType.Shoulder);
                    break;
                }

                default:
                {
                    // a free throw close to the goal becomes a shot, otherwise a pass
                    float depth = CourtGeometry.DistanceToGoalLine(State.Restart.Spot, attackDir);
                    if (depth < 9.5f && Rng.Chance(0.12f))
                    {
                        var brain = BrainOf(taker);
                        if (brain != null)
                        {
                            float value = brain.EvaluateShot(taker, out float az, out float ay, out ShotType st);
                            if (value > 0.2f)
                            {
                                Shoot(taker, st, az, ay);
                                break;
                            }
                        }
                    }
                    Player mate = BestRestartTarget(team, taker);
                    if (mate != null) Pass(taker, mate, PassType.Shoulder);
                    break;
                }
            }

            State.Phase = MatchPhase.InPlay;
            State.Possession = side;
            _fastBreakTimer = State.Restart.Type == RestartType.GoalKeeperThrow ? 6.5f : 0f;
            _fastBreakSide = side;
        }

        private Player PickTaker(Team team, RestartType type)
        {
            if (type == RestartType.SevenMetre || type == RestartType.FreeThrow)
            {
                Player best = null;
                float bestDist = float.MaxValue;
                foreach (var p in team.OnCourtPlayers())
                {
                    if (!p.IsActive || p.IsGoalkeeper) continue;
                    float d = (p.Position - State.Restart.Spot).LengthXZ;
                    if (d < bestDist) { bestDist = d; best = p; }
                }
                return best ?? team.ByRole(PlayerRole.CentreBack);
            }
            if (type == RestartType.GoalKeeperThrow) return team.Goalkeeper();
            return team.ByRole(PlayerRole.CentreBack) ?? team.ByRole(PlayerRole.LeftBack);
        }

        private Player BestRestartTarget(Team team, Player taker)
        {
            Player best = null;
            float bestScore = float.MinValue;
            int attackDir = team.Side == Side.Home ? 1 : -1;
            foreach (var mate in team.OnCourtPlayers())
            {
                if (mate == taker || !mate.IsActive) continue;
                float depth = CourtGeometry.DistanceToGoalLine(mate.Position, attackDir);
                float score = -depth * 0.2f + (mate.Role == PlayerRole.Pivot ? 2f : 0f);
                if (mate.IsGoalkeeper) score -= 5f;
                if (score > bestScore) { bestScore = score; best = mate; }
            }
            return best;
        }

        // ------------------------------------------------------------------ helpers
        public Team TeamOf(Side s) => s == Side.Home ? Home : Away;
        public Side Other(Side s) => s == Side.Home ? Side.Away : Side.Home;

        public Player GoalkeeperOf(Side s) => TeamOf(s).Goalkeeper();

        public Player NearestOpponent(Player p)
        {
            Player best = null;
            float bestD = float.MaxValue;
            foreach (var o in TeamOf(Other(p.Side)).OnCourtPlayers())
            {
                if (!o.IsActive) continue;
                float d = (o.Position - p.Position).LengthXZ;
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        public Player ClosestDefenderTo(Player attacker)
        {
            return NearestOpponent(attacker);
        }

        public bool IsFastBreak(Side s) => _fastBreakTimer > 0f && _fastBreakSide == s;

        public PlayerBrain BrainOf(Player p)
        {
            if (p == null) return null;
            return _brainsByPlayer.TryGetValue(p, out var brain) ? brain : null;
        }

        private readonly Dictionary<Player, PlayerBrain> _brainsByPlayer = new Dictionary<Player, PlayerBrain>();

        private void ResolvePlayerCollisions()
        {
            var all = new List<Player>();
            foreach (var p in Home.Players) if (p.OnCourt && p.IsActive) all.Add(p);
            foreach (var p in Away.Players) if (p.OnCourt && p.IsActive) all.Add(p);

            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    Player a = all[i], b = all[j];
                    Vec3 d = b.Position - a.Position;
                    float dist = d.LengthXZ;
                    float minDist = HandballSpec.Tuning.PlayerRadius * 2f;
                    if (dist > 0.001f && dist < minDist)
                    {
                        Vec3 push = d.Flat * ((minDist - dist) * 0.5f);
                        a.Position = a.Position - push;
                        b.Position = b.Position + push;
                    }
                }
            }
        }

        private void CheckGoalAreaAll()
        {
            // goal-area enforcement runs inside UpdatePlayer for every on-court player
        }

        /// <summary>A suspension is two minutes, not the rest of the match: bring the player back when it ends.</summary>
        private void RestoreSuspendedPlayers()
        {
            foreach (var team in new[] { Home, Away })
            {
                foreach (var p in team.Players)
                {
                    if (p.IsDisqualified || p.OnCourt) continue;
                    if (p.SuspensionTimer > 0f) continue;
                    if (!p.ServedSuspensionThisSequence) continue;
                    if (team.ActiveCourtPlayers() >= HandballSpec.PlayersPerSide) continue;

                    p.OnCourt = true;
                    p.ServedSuspensionThisSequence = false;
                    p.State = PlayerState.Idle;
                    int dir = team.Side == Side.Home ? -1 : 1;
                    if (p.IsGoalkeeper)
                        p.Position = new Vec3(dir * (CourtGeometry.HalfL - 0.9f), 0f, 0f);
                    else
                        p.Position = CourtGeometry.ClampToCourt(new Vec3(dir * (CourtGeometry.HalfL - 9f), 0f, 0f), dir, 0.6f);
                    State.Log(MatchEventType.Substitution, team.Side, p, "back on court", p.Position);
                }
            }
        }

        /// <summary>
        /// The 7 against 6: a team chasing the game pulls the goalkeeper and plays an extra court player,
        /// and puts him back the moment possession is lost. Rule 4:3 - the keeper may be replaced at any time.
        /// </summary>
        private void ConsiderEmptyGoal()
        {
            if (State.Overtime == false && State.Phase != MatchPhase.InPlay) return;

            foreach (var team in new[] { Home, Away })
            {
                bool wants = false;
                if (State.Possession == team.Side && team.PossessionTime > 4f)
                {
                    float remaining = State.ClockSeconds;
                    int deficit = TeamOf(Other(team.Side)).Score - team.Score;
                    bool manDown = team.ActiveCourtPlayers() < HandballSpec.PlayersPerSide;
                    bool chasing = (remaining < 120f && deficit >= 1) || (remaining < 200f && deficit >= 3);
                    wants = chasing || (manDown && remaining < 90f);
                }

                if (wants && !team.EmptyGoal && _emptyGoalTimer <= 0f) { SetEmptyGoal(team, true); _emptyGoalTimer = 25f; }
                else if (!wants && team.EmptyGoal) { SetEmptyGoal(team, false); _emptyGoalTimer = 8f; }
            }
        }

        /// <summary>Swaps the goalkeeper for an extra court player, or back.</summary>
        public void SetEmptyGoal(Team team, bool on)
        {
            if (team.EmptyGoal == on) return;
            Player gk = team.Goalkeeper() ?? team.PulledKeeper;

            if (on)
            {
                Player extra = null;
                foreach (var p in team.Players)
                {
                    if (p.IsGoalkeeper || p.OnCourt || p.IsDisqualified || p.SuspensionTimer > 0f) continue;
                    extra = p; break;
                }
                if (extra == null) return;
                if (gk != null) gk.OnCourt = false;
                team.PulledKeeper = gk;
                team.EmptyGoalExtra = extra;
                extra.OnCourt = true;
                extra.Position = CourtGeometry.ClampToCourt(
                    new Vec3(team.AttackSide * (CourtGeometry.HalfL - 9f), 0f, 0f), team.GoalSide, 0.6f);
                team.EmptyGoal = true;
                State.Log(MatchEventType.Substitution, team.Side, extra, "goalkeeper pulled for a seventh court player", extra.Position);
            }
            else
            {
                // the extra player leaves and the keeper sprints back
                Player extra = team.EmptyGoalExtra;
                if (extra != null) extra.OnCourt = false;
                team.EmptyGoalExtra = null;
                if (gk != null)
                {
                    gk.OnCourt = true;
                    gk.Position = new Vec3(team.GoalSide * (CourtGeometry.HalfL - 0.9f), 0f, 0f);
                }
                team.EmptyGoal = false;
                team.PulledKeeper = null;
                State.Log(MatchEventType.Substitution, team.Side, gk, "goalkeeper back on", gk != null ? gk.Position : Vec3.Zero);
            }
        }

        /// <summary>Rule 2:10 - a team may take three one-minute time-outs per match, never in overtime.</summary>
        /// <summary>A time-out called by the person at the screen, under the same limits as the AI's (rule 2:10).</summary>
        public bool CallTeamTimeout(Side side)
        {
            if (State.Overtime || State.Phase != MatchPhase.InPlay) return false;
            Team team = TeamOf(side);
            if (team.TimeoutsLeft <= 0 || team.TimeoutsThisHalf >= 2) return false;

            team.TimeoutsLeft--;
            team.TimeoutsThisHalf++;
            State.Phase = MatchPhase.TeamTimeout;
            _phaseTimer = 60f;
            State.Log(MatchEventType.Timeout, side, null, "team time-out", Vec3.Zero);
            return true;
        }

        private void ConsiderTeamTimeout()
        {
            if (State.Overtime || State.Phase != MatchPhase.InPlay) return;

            foreach (var team in new[] { Home, Away })
            {
                if (team.TimeoutsLeft <= 0 || team.TimeoutsThisHalf >= 2) continue;
                if (State.Possession != team.Side) continue;

                int deficit = TeamOf(Other(team.Side)).Score - team.Score;
                float played = HandballSpec.HalfDuration - State.ClockSeconds;
                bool lateInHalf = played > 20f * 60f;
                bool tired = team.ActiveCourtPlayers() > 0 && AverageStamina(team) < 0.55f;

                if ((lateInHalf && deficit >= 3) || (lateInHalf && tired))
                {
                    team.TimeoutsLeft--;
                    team.TimeoutsThisHalf++;
                    State.Phase = MatchPhase.TeamTimeout;
                    _phaseTimer = 60f;
                    State.Log(MatchEventType.Timeout, team.Side, null, "team time-out", Vec3.Zero);
                    return;
                }
            }
        }

        private float AverageStamina(Team team)
        {
            float sum = 0f;
            int n = 0;
            foreach (var p in team.OnCourtPlayers()) { sum += p.Stamina; n++; }
            return n > 0 ? sum / n : 1f;
        }

        /// <summary>A team must always have a goalkeeper on court: bring one on if the starter is suspended or sent off.</summary>
        private void EnsureGoalkeepers()
        {
            foreach (var team in new[] { Home, Away })
            {
                if (team.EmptyGoal) continue;
                Player gk = team.Goalkeeper();
                if (gk != null && gk.IsActive) continue;

                foreach (var bench in team.Players)
                {
                    if (!bench.IsGoalkeeper || bench.OnCourt || bench.IsDisqualified) continue;
                    if (bench.SuspensionTimer > 0f) continue;
                    bench.OnCourt = true;
                    int dir = team.Side == Side.Home ? -1 : 1;
                    bench.Position = new Vec3(dir * (CourtGeometry.HalfL - 0.9f), 0f, 0f);
                    if (bench.Stamina < 0.6f) bench.Stamina = 0.6f;
                    State.Log(MatchEventType.Substitution, team.Side, bench, "goalkeeper substitution", bench.Position);
                    break;
                }
            }
        }

        private void AutoSubstitutions()
        {
            EnsureGoalkeepers();
            foreach (var team in new[] { Home, Away })
            {
                if (team.ActiveCourtPlayers() < HandballSpec.PlayersPerSide) continue;
                foreach (var tired in team.OnCourtPlayers())
                {
                    if (tired.IsGoalkeeper || Ball.Holder == tired) continue;

                    // protect a player on two suspensions: a third one disqualifies him for the rest of the
                    // match, so a real coach takes him off while the ball is elsewhere
                    bool atRisk = tired.SuspensionCount >= 2;
                    if (!atRisk && tired.Stamina > 0.45f) continue;
                    if (atRisk && !Rng.Chance(0.6f)) continue;
                    Player fresh = null;
                    foreach (var bench in team.Players)
                    {
                        if (bench.OnCourt || bench.IsDisqualified) continue;
                        if (bench.Role != tired.Role) continue;
                        if (bench.Stamina < 0.75f) continue;
                        fresh = bench;
                        break;
                    }
                    if (fresh == null) continue;
                    tired.OnCourt = false;
                    fresh.OnCourt = true;
                    fresh.Position = tired.Position;
                    fresh.Stamina = Math.Max(fresh.Stamina, 0.85f);
                    State.Log(MatchEventType.Substitution, team.Side, fresh, "substitution", fresh.Position);
                    break;
                }
            }
        }

        private void EndPeriod()
        {
            switch (State.Half)
            {
                case 1:
                    State.Phase = MatchPhase.HalfTime;
                    State.Log(MatchEventType.HalfTime, Side.Home, null,
                        $"half-time {Home.Score}-{Away.Score}", Vec3.Zero);
                    break;

                case 2:
                    if (Home.Score == Away.Score && RequiresWinner)
                    {
                        State.Log(MatchEventType.Info, Side.Home, null, "level after 60 minutes - overtime", Vec3.Zero);
                        StartOvertimePeriod(3);
                    }
                    else Finish();
                    break;

                case 3:
                    StartOvertimePeriod(4);
                    break;

                case 4:
                    if (Home.Score == Away.Score)
                    {
                        State.Log(MatchEventType.Info, Side.Home, null, "level after overtime - 7 m shoot-out", Vec3.Zero);
                        RunSevenMetreShootout();
                    }
                    Finish();
                    break;

                default:
                    Finish();
                    break;
            }
        }

        /// <summary>A league match may end level; a knockout match has to produce a winner.</summary>
        public bool RequiresWinner = true;

        private void Finish()
        {
            State.Phase = MatchPhase.Finished;
            State.Running = false;
            State.Log(MatchEventType.FullTime, Side.Home, null,
                $"full-time {Home.Score}-{Away.Score}", Vec3.Zero);
        }

        private void StartOvertimePeriod(int half)
        {
            State.Half = half;
            State.Overtime = true;
            State.ClockSeconds = HandballSpec.OvertimeHalfDuration;
            State.Phase = MatchPhase.HalfTime;
            foreach (var t in new[] { Home, Away })
            {
                t.ResetPassivePlay();
                foreach (var p in t.Players) p.SuspensionTimer = 0f;
            }
        }

        /// <summary>Rule 2: the shoot-out - five throws each, then sudden death.</summary>
        private void RunSevenMetreShootout()
        {
            int homeGoals = 0, awayGoals = 0;
            for (int round = 0; round < 5; round++)
            {
                homeGoals += ShootoutThrow(Side.Home);
                awayGoals += ShootoutThrow(Side.Away);
            }
            int sudden = 0;
            while (homeGoals == awayGoals && sudden < 10)
            {
                homeGoals += ShootoutThrow(Side.Home);
                awayGoals += ShootoutThrow(Side.Away);
                sudden++;
            }
            if (homeGoals == awayGoals) homeGoals++;   // never leave a knockout level
            Home.Score += homeGoals;
            Away.Score += awayGoals;
            State.ShootoutSummary = $"{homeGoals}-{awayGoals}";
            State.Log(MatchEventType.Info, Side.Home, null,
                $"7 m shoot-out {homeGoals}-{awayGoals}", Vec3.Zero);
        }

        private int ShootoutThrow(Side side)
        {
            Player taker = TeamOf(side).ByRole(PlayerRole.CentreBack) ?? TeamOf(side).ByRole(PlayerRole.LeftBack);
            Player keeper = GoalkeeperOf(Other(side));
            float skill = taker != null ? 0.62f + 0.22f * taker.Accuracy : 0.7f;
            float keeperSkill = keeper != null ? 0.12f * keeper.ReactionAttr : 0f;
            bool scored = Rng.Chance(PlayerMotor.Clamp01(skill - keeperSkill));
            State.Log(MatchEventType.SevenMetre, side, taker, scored ? "7 m scored" : "7 m saved", Vec3.Zero);
            return scored ? 1 : 0;
        }

        /// <summary>Called by the presentation layer when the break is over.</summary>

        /// <summary>Continue from half-time into the second half.</summary>
        public void ResumeFromHalfTime()
        {
            if (State.Phase != MatchPhase.HalfTime) return;
            if (State.Half == 1) { StartSecondHalf(); return; }

            // overtime periods resume with a throw-off
            State.Phase = MatchPhase.ThrowOff;
            SetupThrowOff(State.Half == 3 ? Side.Home : Side.Away, false);
        }
    }
}
