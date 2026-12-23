using System;

namespace Handball.Core
{
    /// <summary>Who the person at the screen is controlling.</summary>
    public enum ControlMode
    {
        None,        // AI v AI
        Team,        // the whole team: control follows the ball
        Player,      // one fixed court player
        Goalkeeper   // the goalkeeper
    }

    /// <summary>
    /// Picks the player the human controls, given the mode. In team mode the control follows the ball:
    /// the carrier if he is on your side, otherwise the closest defender to the ball.
    /// </summary>
    public static class ControlSelector
    {
        public static Player Select(MatchEngine engine, Side side, ControlMode mode, Player fixedPlayer)
        {
            Team team = engine.TeamOf(side);

            switch (mode)
            {
                case ControlMode.Goalkeeper:
                    return team.Goalkeeper();

                case ControlMode.Player:
                    if (fixedPlayer != null && fixedPlayer.OnCourt && fixedPlayer.IsActive) return fixedPlayer;

                    // the chosen player is suspended or substituted: hand control to his replacement, the
                    // nearest active player with the same role, so the human keeps a player he recognises
                    if (fixedPlayer != null)
                    {
                        Player sameRole = null; float best = float.MaxValue;
                        foreach (var p in team.OnCourtPlayers())
                        {
                            if (!p.IsActive || p.IsGoalkeeper || p.Role != fixedPlayer.Role) continue;
                            float d = (p.Position - fixedPlayer.Position).LengthXZ;
                            if (d < best) { best = d; sameRole = p; }
                        }
                        if (sameRole != null) return sameRole;
                    }
                    return team.ByRole(PlayerRole.CentreBack) ?? team.Goalkeeper();

                case ControlMode.Team:
                {
                    Player carrier = engine.Ball.Holder;
                    if (carrier != null && carrier.Side == side && carrier.IsActive) return carrier;

                    // otherwise the closest active player to the ball, goalkeeper excluded
                    Player best = null;
                    float bestDist = float.MaxValue;
                    foreach (var p in team.OnCourtPlayers())
                    {
                        if (!p.IsActive || p.IsGoalkeeper) continue;
                        float d = (p.Position - engine.Ball.Position).LengthXZ;
                        if (d < bestDist) { bestDist = d; best = p; }
                    }
                    return best ?? team.Goalkeeper();
                }

                default:
                    return null;
            }
        }
    }
}
