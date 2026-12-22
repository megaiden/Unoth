using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Player;

namespace Unoth.DemoGameplay.Enemies
{
    public class GoblinStaffHealer : MonoBehaviour
    {
        [Min(0.5f)] [SerializeField] private float healRadius = 5f;
        [Min(0.1f)] [SerializeField] private float healCooldown = 2.5f;
        [Min(1)] [SerializeField] private int healAmount = 1;
        [Min(0.05f)] [SerializeField] private float castWindup = .38f;
        [Min(0.05f)] [SerializeField] private float castRecovery = .19f;
        [Header("Offensive ice (healing has priority)")]
        [SerializeField] private string iceResourceName = "Prefabs/Enemies/Projectiles/IceProjectile";
        [SerializeField] private Transform staffVisual;
        [SerializeField] private Vector3 downStaffSocket = new Vector3(-.32f,.92f,0);
        [SerializeField] private Vector3 upStaffSocket = new Vector3(.32f,.95f,0);
        [SerializeField] private Vector3 leftStaffSocket = new Vector3(-.42f,.85f,0);
        [Min(1f)] [SerializeField] private float iceRange = 5f;
        [Min(.1f)] [SerializeField] private float iceCooldown = 2.5f;
        [Min(1)] [SerializeField] private int iceDamage = 1;
        [Min(.1f)] [SerializeField] private float frozenDuration = 2.8f;
        private enum Spell { None, Heal, Ice }
        private Spell selectedSpell;
        private PlayerHealth preparedPlayer;
        private double nextHeal;
        private double releaseAt;
        private NetworkHealth preparedAlly;
        private EnemyAIController ai;

        private void Awake() => ai = GetComponent<EnemyAIController>();
        private void OnDisable() => CancelCast();
        private void CancelCast(){preparedAlly=null;preparedPlayer=null;selectedSpell=Spell.None;}

        private void Update()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;
            double now = PhotonNetwork.InRoom ? PhotonNetwork.Time : Time.timeAsDouble;
            if (ai != null && !ai.IsAlive) { CancelCast(); return; }
            if (selectedSpell != Spell.None)
            {
                if (ai == null || ai.State != EnemyAIState.Attack ||
                    (selectedSpell==Spell.Heal && (preparedAlly==null || preparedAlly.IsDead)) ||
                    (selectedSpell==Spell.Ice && (preparedPlayer==null || preparedPlayer.IsDead)))
                { CancelCast(); return; }
                if (now < releaseAt) return;
                Spell released = selectedSpell;
                NetworkHealth recipient = preparedAlly;
                PlayerHealth player = preparedPlayer;
                CancelCast(); // consume before applying; never heal and shoot together
                nextHeal = now + (released==Spell.Heal ? healCooldown : iceCooldown);
                if (released==Spell.Ice) { ReleaseIce(player); return; }
                if (recipient!=null && Vector3.Distance(transform.position, recipient.transform.position) <= healRadius)
                    recipient.MasterHeal(healAmount);
                return;
            }
            if (now < nextHeal)
                return;

            NetworkHealth best = null;
            float missingMost = 0;
            Collider[] nearby = Physics.OverlapSphere(transform.position, healRadius,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider candidate in nearby)
            {
                NetworkHealth health = candidate.GetComponentInParent<NetworkHealth>();
                if (health == null || health.IsDead || health.gameObject == gameObject)
                    continue;
                float missing = health.EffectiveMaxHealth - health.EffectiveHealth;
                if (missing > missingMost)
                {
                    best = health;
                    missingMost = missing;
                }
            }

            if (best == null)
            {
                PlayerHealth target = ai != null ? ai.CurrentTarget : null;
                if (ai == null || !ai.UsesAuthoredSprites || target == null || target.IsDead ||
                    Vector3.Distance(transform.position,target.transform.position)>iceRange ||
                    Physics.Linecast(transform.position+Vector3.up*.6f,target.transform.position+Vector3.up*.45f,18433,QueryTriggerInteraction.Ignore)) return;
                if (ai.MasterBeginAuthoredAction(target.transform.position-transform.position,castWindup+castRecovery))
                { selectedSpell=Spell.Ice; preparedPlayer=target; releaseAt=now+castWindup; }
                return;
            }
            if (ai != null && ai.UsesAuthoredSprites)
            {
                if (ai.MasterBeginAuthoredAction(best.transform.position-transform.position,castWindup+castRecovery))
                { selectedSpell=Spell.Heal; preparedAlly = best; releaseAt = now + castWindup; }
                return;
            }
            if (best.MasterHeal(healAmount) > 0)
            {
                nextHeal = now + healCooldown;
                GetComponent<EnemyAIController>()?.MasterPlayActionPose(0.75f);
            }
        }

        private void ReleaseIce(PlayerHealth target)
        {
            if (target==null || target.IsDead || staffVisual==null ||
                Vector3.Distance(transform.position,target.transform.position)>iceRange+1.5f) return;
            Vector3 socket=ai.VisualFacing==EnemyFacing.Up?upStaffSocket:
                ai.VisualFacing==EnemyFacing.Down?downStaffSocket:leftStaffSocket;
            if(ai.VisualFacing==EnemyFacing.Right)socket.x=-socket.x;
            Vector3 origin=staffVisual.TransformPoint(socket);
            Vector3 aim=target.transform.position+Vector3.up*.45f;
            if(Physics.Linecast(transform.position+Vector3.up*.3f,origin,18433,QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(origin,aim,18433,QueryTriggerInteraction.Ignore))return;
            Vector3 direction=(aim-origin).normalized;
            if(direction.sqrMagnitude<.001f)return;
            var view=GetComponent<PhotonView>();
            GameObject shot=PhotonNetwork.InRoom?PhotonNetwork.InstantiateRoomObject(iceResourceName,origin,Quaternion.LookRotation(direction),0,new object[]{view!=null?view.ViewID:0}):
                Instantiate(Resources.Load<GameObject>(iceResourceName),origin,Quaternion.LookRotation(direction));
            shot.GetComponent<EnemyProjectile>().MasterLaunch(direction,iceDamage,PlayerStatusType.Frozen,frozenDuration);
        }
    }
}
