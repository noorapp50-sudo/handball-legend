namespace Handball.Core
{
    public enum Side { Home = 0, Away = 1 }

    /// <summary>How hard the opposition and your own side play.</summary>
    public enum Difficulty { Easy, Normal, Hard }

    public enum PlayerRole { Goalkeeper, LeftWing, LeftBack, CentreBack, RightBack, RightWing, Pivot }

    public enum PlayerState
    {
        Idle, Jog, Run, Sprint, Shuffle, Backpedal,
        Carry, Dribble, WindUp, Airborne, Passing,
        Blocking, Tackling, Fallen, Suspended, Bench, Celebrating
    }

    public enum BallState { Held, Dribbling, InFlight, Loose, Dead }

    public enum MatchPhase
    {
        ThrowOff, InPlay, FreeThrow, SevenMetre, ThrowIn, GoalKeeperThrow,
        GoalScored, TeamTimeout, HalfTime, FullTime, Finished
    }

    public enum ShotType { Standing, Jump, Wing, Pivot, SevenMetre, FastBreak, Lob }

    public enum PassType { Shoulder, Side, Bounce, Lob, HandOff }

    public enum FoulType
    {
        None, Holding, Pushing, Hitting, Tripping, AreaEntry, PassivePlay,
        TooManySteps, ThreeSeconds, DoubleDribble, FootPlay, OutOfBounds, FaultySubstitution
    }

    public enum PunishmentType { None, Warning, Suspension, Disqualification }

    public enum DefenceSystem { SixZero, FiveOne, ThreeTwoOne, FourTwo, ManToMan }

    public enum AttackSystem { ThreeThree, TwoFour, SevenSix, FastBreak }

    public enum ShotOutcome { None, Goal, Save, Miss, Block }

    public enum MatchEventType
    {
        ThrowOff, Goal, Shot, Save, Miss, Post, Foul, Warning, Suspension, Disqualification,
        PassivePlayWarning, PassivePlayCall, FreeThrow, SevenMetre, ThrowIn, GoalKeeperThrow,
        HalfTime, FullTime, Substitution, Timeout, Block, Interception, Steal, Rebound, Info
    }
}
