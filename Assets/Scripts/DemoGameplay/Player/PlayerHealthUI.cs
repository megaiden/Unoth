using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    public class PlayerHealthUI : MonoBehaviour
    {
        [SerializeField] private GameObject[] hearts = new GameObject[5];

        private PhotonView ownerView;

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || ownerView == null || ownerView.IsMine;

        private void Awake()
        {
            ownerView = GetComponent<PhotonView>();
            AutoBindHearts();
        }

        public void SetHealth(int currentHealth, int maxHealth)
        {
            AutoBindHearts();

            for (int index = 0; index < hearts.Length; index++)
            {
                if (hearts[index] != null)
                {
                    hearts[index].SetActive(
                        IsLocalPlayer && index < currentHealth && index < maxHealth
                    );
                }
            }
        }

        [ContextMenu("Auto Bind Five Hearts")]
        private void AutoBindHearts()
        {
            List<GameObject> found = new List<GameObject>();
            Transform[] descendants = GetComponentsInChildren<Transform>(true);

            foreach (Transform descendant in descendants)
            {
                if (descendant.name.StartsWith("health_0", StringComparison.Ordinal))
                    found.Add(descendant.gameObject);
            }

            if (found.Count == 0)
                return;

            found.Sort((left, right) =>
                left.transform.localPosition.x.CompareTo(right.transform.localPosition.x));

            hearts = found.ToArray();
        }
    }
}
