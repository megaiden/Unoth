using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Enemies
{
    public class EnemyHatchDelay : MonoBehaviour
    {
        private EnemyAIController ai;
        private float readyAt;

        private void Awake()
        {
            ai = GetComponent<EnemyAIController>();
            object[] data = GetComponent<PhotonView>()?.InstantiationData;
            if (data != null && data.Length > 0 && data[0] is double networkReady)
            {
                double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
                Begin((float)System.Math.Max(0d, networkReady - now));
            }
            else
            {
                enabled = false;
            }
        }

        public void Begin(float delay)
        {
            readyAt = Time.time + delay;
            enabled = true;
            if (ai != null)
                ai.enabled = false;
        }

        private void Update()
        {
            if (ai != null && Time.time >= readyAt)
            {
                ai.enabled = true;
                enabled = false;
            }
        }
    }
}
