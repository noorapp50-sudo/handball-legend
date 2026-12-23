using System;

namespace Handball.Core
{
    /// <summary>One handball player. Pure data plus small helpers; behaviour lives in the AI and the motor.</summary>
    public sealed class Player
    {
        public int Id;
        public Side Side;
        public PlayerRole Role;
        public int Number;
        public string Name = "Player";

        // Kinematics
        public Vec3 Position;
        public Vec3 Velocity;
        public float Facing;                 // yaw, radians; 0 = facing +X
        public float Height = HandballSpec.Tuning.PlayerHeight;

        // State
        public PlayerState State = PlayerState.Idle;
        public float StateTimer;
        public float Stamina = 1f;
        public bool OnCourt;
        public bool IsDisqualified;

        // Rules bookkeeping
        public int StepCount;
        public float StepAccum;
        public float HoldTimer;
        public bool IsDribbling;
        public float DribbleTimer;
        public int Warnings;
        public float SuspensionTimer;
        public bool ServedSuspensionThisSequence;

        // Discipline
        public int SuspensionCount;

        // AI intent, refreshed by the brain every decision interval
        public Vec3 MoveTarget;
        public Vec3 DesiredDirection;
        public float DesiredSpeed;
        public Player MarkTarget;
        public Vec3 HomePosition;

        // Attributes, 0..1 (1 = elite)
        public float SpeedAttr = 0.75f;
        public float AccelAttr = 0.75f;
        public float ThrowPower = 0.75f;
        public float Accuracy = 0.75f;
        public float JumpAttr = 0.75f;
        public float ReactionAttr = 0.75f;
        public float TackleAttr = 0.7f;
        public float DecisionAttr = 0.75f;

        // Match stats
        public int Goals;
        public int Shots;
        public int Assists;
        public int Saves;
        public int Turnovers;
        public int FoulsCommitted;
        public float LastFoulClock = -99f;
        public float DistanceCovered;
        public int Passes;

        public bool IsGoalkeeper => Role == PlayerRole.Goalkeeper;
        public bool IsSuspended => SuspensionTimer > 0f;
        public bool IsActive => OnCourt && !IsDisqualified && !IsSuspended;

        /// <summary>Max ground speed for this player given attributes and fatigue.</summary>
        public float MaxSpeed(PlayerState style)
        {
            float baseSpeed;
            switch (style)
            {
                case PlayerState.Sprint: baseSpeed = HandballSpec.Tuning.SprintSpeed; break;
                case PlayerState.Run: baseSpeed = HandballSpec.Tuning.RunSpeed; break;
                case PlayerState.Shuffle: baseSpeed = HandballSpec.Tuning.ShuffleSpeed; break;
                case PlayerState.Backpedal: baseSpeed = HandballSpec.Tuning.JogSpeed * 0.8f; break;
                default: baseSpeed = HandballSpec.Tuning.JogSpeed; break;
            }
            float fatigue = 0.82f + 0.18f * Stamina;
            return baseSpeed * (0.9f + 0.1f * SpeedAttr) * fatigue;
        }

        public float MaxAcceleration => HandballSpec.Tuning.Acceleration * (0.85f + 0.3f * AccelAttr);

        public void ResetForRestart(Vec3 position, float facing)
        {
            Position = position;
            Velocity = Vec3.Zero;
            Facing = facing;
            StepCount = 0;
            HoldTimer = 0f;
            IsDribbling = false;
            State = PlayerState.Idle;
            StateTimer = 0f;
        }

        public void TickTimers(float dt)
        {
            StateTimer += dt;
            if (SuspensionTimer > 0f)
            {
                SuspensionTimer -= dt;
                if (SuspensionTimer <= 0f)
                {
                    SuspensionTimer = 0f;
                    ServedSuspensionThisSequence = true;
                }
            }
        }

        public override string ToString() => $"{Name} #{Number} ({Role})";
    }
}
