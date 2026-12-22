using System.Collections.Generic;
using Behaviors;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    public static class PlayerTargetRegistry
    {
        private static readonly HashSet<PlayerHealth> Players =
            new HashSet<PlayerHealth>();

        public static IEnumerable<PlayerHealth> ActivePlayers => Players;

        // Gameplay cameras are explicit prefab references, not MainCamera tags.
        // Orgate also contains tagged room cameras; never use those for a local
        // player's sprite presentation or select a remotely owned player's view.
        public static Camera LocalGameplayCamera
        {
            get
            {
                foreach (PlayerHealth player in Players)
                {
                    if (player == null || !player.isActiveAndEnabled) continue;
                    PhotonView view = player.photonView;
                    if (PhotonNetwork.InRoom && (view == null || !view.IsMine ||
                        view.Owner == null || view.Owner != PhotonNetwork.LocalPlayer)) continue;
                    var movement = player.GetComponent<PlayerActionsBehaviour>();
                    Camera camera = movement != null ? movement.camera : null;
                    if (camera != null && camera.isActiveAndEnabled) return camera;
                }
                return null;
            }
        }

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
