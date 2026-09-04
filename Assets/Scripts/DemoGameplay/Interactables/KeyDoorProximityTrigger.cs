using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Interactables
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class KeyDoorProximityTrigger : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        private KeyDoorInteractable keyDoor;

        [Header("Debug")]
        [SerializeField]
        private bool debugLogging = true;

        private Collider triggerCollider;

        // A player can have several colliders.
        // This prevents the same player from triggering the door
        // several times on a single entry.
        private readonly Dictionary<int, int> overlapCounts =
            new Dictionary<int, int>();

        public Collider TriggerCollider => triggerCollider;

        private void Awake()
        {
            triggerCollider = GetComponent<Collider>();

            if (triggerCollider != null)
            {
                triggerCollider.isTrigger = true;
            }

            if (keyDoor == null)
            {
                keyDoor =
                    GetComponentInParent<KeyDoorInteractable>();
            }

            if (keyDoor == null)
            {
                Debug.LogError(
                    $"[KeyDoorTrigger] {name} could not find " +
                    "KeyDoorInteractable in its parents."
                );
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            PlayerToolHolder holder =
                other.GetComponentInParent<PlayerToolHolder>();

            if (holder == null)
                return;

            PhotonView playerView =
                holder.GetComponent<PhotonView>();

            // In multiplayer each machine can receive trigger callbacks.
            // Only the owner of this player should submit the request.
            if (PhotonNetwork.InRoom)
            {
                if (
                    playerView == null ||
                    !playerView.IsMine
                )
                {
                    return;
                }
            }

            int playerId =
                playerView != null &&
                playerView.ViewID != 0
                    ? playerView.ViewID
                    : holder.GetInstanceID();

            overlapCounts.TryGetValue(
                playerId,
                out int previousCount
            );

            overlapCounts[playerId] =
                previousCount + 1;

            // The same player may have several colliders.
            // Trigger only on the first one entering.
            if (previousCount > 0)
                return;

            if (debugLogging)
            {
                Debug.Log(
                    $"[KeyDoorTrigger] Player {holder.name} " +
                    $"ENTERED {name}. " +
                    $"PlayerViewId=" +
                    $"{(playerView != null ? playerView.ViewID : 0)}"
                );
            }

            if (keyDoor == null)
            {
                Debug.LogError(
                    $"[KeyDoorTrigger] No KeyDoorInteractable " +
                    $"assigned on {name}."
                );

                return;
            }

            keyDoor.TryProximityInteraction(holder);
        }

        private void OnTriggerExit(Collider other)
        {
            PlayerToolHolder holder =
                other.GetComponentInParent<PlayerToolHolder>();

            if (holder == null)
                return;

            PhotonView playerView =
                holder.GetComponent<PhotonView>();

            int playerId =
                playerView != null &&
                playerView.ViewID != 0
                    ? playerView.ViewID
                    : holder.GetInstanceID();

            if (
                !overlapCounts.TryGetValue(
                    playerId,
                    out int count
                )
            )
            {
                return;
            }

            count--;

            if (count <= 0)
            {
                overlapCounts.Remove(playerId);

                if (debugLogging)
                {
                    Debug.Log(
                        $"[KeyDoorTrigger] Player {holder.name} " +
                        $"EXITED {name}."
                    );
                }
            }
            else
            {
                overlapCounts[playerId] = count;
            }
        }

        private void OnDisable()
        {
            overlapCounts.Clear();
        }
    }
}