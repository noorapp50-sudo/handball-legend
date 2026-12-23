namespace Handball.Core
{
    /// <summary>
    /// Every dimension and constant here is taken from the IHF Rules of the Game for Indoor Handball
    /// (edition 1 July 2025, rev. Oct 2026). Units are metres, seconds, kilograms.
    /// Court axes: X = length (-20 .. +20), Y = up, Z = width (-10 .. +10).
    /// The home team defends the goal at X = -20 and attacks X = +20.
    /// </summary>
    public static class HandballSpec
    {
        // ---- Court (Rule 1) -------------------------------------------------
        public const float CourtLength = 40f;          // 1:1
        public const float CourtWidth = 20f;           // 1:1
        public const float HalfLength = CourtLength * 0.5f;   // 20
        public const float HalfWidth = CourtWidth * 0.5f;     // 10

        public const float GoalWidth = 3f;             // 1:2 interior width
        public const float GoalHeight = 2f;            // 1:2 interior height
        public const float PostSize = 0.08f;           // 1:2 8 cm square cross-section
        public const float GoalLineWidth = 0.08f;      // 1:3
        public const float LineWidth = 0.05f;          // 1:3 all other lines
        public const float GoalDepth = 1.0f;           // section V: 0.8-1.0 m deep net

        public const float GoalAreaDepth = 6f;         // 1:4 goal-area line (6 m)
        public const float FreeThrowLineDepth = 9f;    // 1:5 free-throw line (9 m)
        public const float SevenMetreLineDepth = 7f;   // 1:6
        public const float GoalkeeperLineDepth = 4f;   // 1:7
        public const float FreeThrowDashLength = 0.15f;// 1:5 segments and gaps 15 cm
        public const float ThrowOffCircleRadius = 2f;  // 1:9 diameter 4 m
        public const float SubstitutionLineOffset = 0.15f;   // 4:2 15 cm each side of the centre line
        public const float SubstitutionAreaHalfWidth = 4.5f; // 4:2 substitution area ends 4.5 m from centre

        // ---- Ball (Rule 3, size 3, resin) ----------------------------------
        public const float BallCircumference = 0.59f;   // 58-60 cm
        public const float BallRadius = BallCircumference / (2f * 3.14159265f); // ~0.0939 m
        public const float BallMass = 0.45f;            // 425-475 g
        public const float BallGravity = 9.81f;
        public const float BallDrag = 0.008f;           // quadratic drag coefficient per unit mass, tuned

        // ---- Match (Rule 2, 4) ---------------------------------------------
        public const float HalfDuration = 30f * 60f;    // 2 x 30 min
        public const float OvertimeHalfDuration = 5f * 60f;
        public const int PlayersPerSide = 7;            // 6 court players + goalkeeper
        public const int SquadSize = 16;
        public const int TeamTimeouts = 3;
        public const int MaxTeamWarnings = 3;
        public const float SuspensionDuration = 2f * 60f;

        // ---- Playing the ball (Rule 7) --------------------------------------
        public const int MaxSteps = 3;                  // 7:3
        public const float MaxHoldTime = 3f;            // 7:2
        public const int PassiveMaxPasses = 4;          // 7:12 (5th pass = violation)

        // ---- Simulation tuning (derived from the physical-demand research) ---
        public static class Tuning
        {
            public const float TickRate = 60f;                 // fixed simulation step
            public const float TickDelta = 1f / TickRate;

            // Locomotion (elite outfield: sprint 8.5-9.0 m/s, shuffle 2.5-3.5 m/s)
            public const float SprintSpeed = 8.4f;
            public const float RunSpeed = 6.2f;
            public const float JogSpeed = 4.0f;
            public const float ShuffleSpeed = 3.2f;
            public const float Acceleration = 6.0f;
            public const float Deceleration = 9.0f;
            public const float TurnRate = 9.0f;                // rad/s at speed
            public const float PlayerRadius = 0.35f;
            public const float PlayerHeight = 1.90f;
            public const float StrideLength = 1.0f;            // metres per counted step
            public const float GoalkeeperSpeed = 6.4f;

            // Throwing (elite release 20-30 m/s)
            public const float BackShotSpeed = 25f;
            public const float WingShotSpeed = 20f;
            public const float PivotShotSpeed = 15f;
            public const float SevenMetreShotSpeed = 23f;
            public const float PassSpeed = 16f;
            public const float ShortPassSpeed = 12f;
            public const float ShotReleaseHeight = 2.05f;
            public const float ShotAccuracyDegrees = 1.6f;     // elite dispersion at the goal
            public const float WindupTime = 0.42f;
            public const float JumpShotAirtime = 0.55f;

            // Goalkeeper (expert keepers start moving 193 +/- 67 ms before release, 67% interception)
            public const float GkReadDelay = 0.19f;
            public const float GkReactionSpread = 0.07f;
            public const float GkLateralReach = 1.05f;
            public const float GkHighReach = 2.15f;
            public const float GkLowReach = 0.35f;
            public const float GkDiveSpeed = 7.5f;

            // Defending / fouling
            public const float TackleRange = 1.25f;
            public const float TackleBaseFoulChance = 0.35f;
            public const float BlockRange = 1.4f;

            // Stamina: an elite player covers ~1300 m per 15.7 min stint
            public const float StaminaDrainPerMetre = 1f / 2600f;
            public const float StaminaRecoveryPerSecond = 1f / 240f;
        }
    }
}
