using System;
using System.Collections.Generic;

namespace Handball.Core
{
    public sealed class Team
    {
        public Side Side;
        public string Name = "Team";
        public int Score;
        public int TimeoutsLeft = HandballSpec.TeamTimeouts;
        public int TimeoutsThisHalf;
        public int Warnings;
        public readonly List<Player> Players = new List<Player>();

        public AttackSystem AttackSystem = AttackSystem.ThreeThree;
        public DefenceSystem DefenceSystem = DefenceSystem.SixZero;

        // Passive play (Rule 7:11-12)
        public bool PassiveWarningActive;
        public int PassesSinceWarning;
        public float PassiveClock;
        public int PassesInPossession;
        public float PossessionTime;
        public float TotalPossession;   // whole-match possession, for the full-time statistics
        public DefenceSystem Defence = DefenceSystem.SixZero;
        public AttackSystem Attack = AttackSystem.ThreeThree;
        public bool EmptyGoal;          // goalkeeper pulled for a seventh court player
        public Player EmptyGoalExtra;   // the court player who came on for him
        public Player PulledKeeper;     // the keeper waiting on the bench
        public bool PatientPossession;

        // Team-level stats
        public int Shots;
        public int Goals;
        public int Saves;
        public int Turnovers;
        public int TechnicalFaults;
        public int Suspensions;
        public int FastBreakGoals;

        public int GoalSide => Side == Side.Home ? -1 : 1;
        public int AttackSide => Side == Side.Home ? 1 : -1;

        public IEnumerable<Player> OnCourtPlayers()
        {
            foreach (var p in Players)
                if (p.OnCourt) yield return p;
        }

        public Player Goalkeeper()
        {
            foreach (var p in Players)
                if (p.OnCourt && p.IsGoalkeeper) return p;
            return null;
        }

        public Player GoalkeeperAnywhere()
        {
            foreach (var p in Players)
                if (p.IsGoalkeeper && !p.IsDisqualified) return p;
            return null;
        }

        public int ActiveCourtPlayers()
        {
            int n = 0;
            foreach (var p in Players)
                if (p.OnCourt && !p.IsDisqualified && !p.IsSuspended) n++;
            return n;
        }

        public Player ByRole(PlayerRole role)
        {
            foreach (var p in Players)
                if (p.OnCourt && p.Role == role) return p;
            return null;
        }

        public void ResetPassivePlay()
        {
            PassiveWarningActive = false;
            PassesSinceWarning = 0;
            PassiveClock = 0f;
            PassesInPossession = 0;
            PossessionTime = 0f;
        }
    }
}
