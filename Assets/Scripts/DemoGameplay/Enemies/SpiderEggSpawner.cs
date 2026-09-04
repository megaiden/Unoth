using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Enemies
{
    public class SpiderEggSpawner : MonoBehaviour
    {
        [SerializeField] private string[] childResourceNames =
        {
            "Prefabs/Enemies/Spider_Brown",
            "Prefabs/Enemies/Spider_RedBlack",
            "Prefabs/Enemies/Spider_Green"
        };
        [SerializeField] private float[] spawnWeights = { 0.6f, 0.25f, 0.15f };
        [Min(1f)] [SerializeField] private float eggCooldown = 6f;
        [Min(1)] [SerializeField] private int maximumChildren = 4;
        [Min(0.1f)] [SerializeField] private float hatchDelay = 1.5f;
        private readonly List<GameObject> children = new List<GameObject>();
        private double nextEgg;

        private void Update()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            children.RemoveAll(child => child == null ||
                (child.GetComponent<NetworkHealth>() != null && child.GetComponent<NetworkHealth>().IsDead));
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (children.Count >= maximumChildren || now < nextEgg)
                return;
            nextEgg = now + eggCooldown;
            Vector2 offset = Random.insideUnitCircle * 1.2f;
            Vector3 position = transform.position + new Vector3(offset.x, 0f, offset.y);
            string childResourceName = ChooseChildResource();
            GameObject child = PhotonNetwork.InRoom
                ? PhotonNetwork.InstantiateRoomObject(childResourceName, position, Quaternion.identity,
                    0, new object[] { (double)(now + hatchDelay) })
                : Instantiate(Resources.Load<GameObject>(childResourceName), position, Quaternion.identity);
            if (child != null)
            {
                children.Add(child);
                child.GetComponent<EnemyHatchDelay>()?.Begin(hatchDelay);
            }
        }

        private string ChooseChildResource()
        {
            if (childResourceNames == null || childResourceNames.Length == 0)
                return "Prefabs/Enemies/Spider_Brown";
            float total = 0f;
            for (int i = 0; i < childResourceNames.Length; i++)
                total += spawnWeights != null && i < spawnWeights.Length
                    ? Mathf.Max(0f, spawnWeights[i])
                    : 1f;
            float roll = Random.value * Mathf.Max(0.001f, total);
            for (int i = 0; i < childResourceNames.Length; i++)
            {
                roll -= spawnWeights != null && i < spawnWeights.Length
                    ? Mathf.Max(0f, spawnWeights[i])
                    : 1f;
                if (roll <= 0f)
                    return childResourceNames[i];
            }
            return childResourceNames[0];
        }
    }

}
