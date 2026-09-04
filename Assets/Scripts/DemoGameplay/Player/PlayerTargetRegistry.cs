using System.Collections.Generic;

namespace Unoth.DemoGameplay.Player
{
    public static class PlayerTargetRegistry
    {
        private static readonly HashSet<PlayerHealth> Players =
            new HashSet<PlayerHealth>();

        public static IEnumerable<PlayerHealth> ActivePlayers => Players;

        public static void Register(PlayerHealth player)
        {
            if (player != null)
                Players.Add(player);
        }

        public static void Unregister(PlayerHealth player)
        {
            if (player != null)
                Players.Remove(player);
        }
    }
}
