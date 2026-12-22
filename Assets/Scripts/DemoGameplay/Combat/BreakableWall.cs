using Photon.Pun;
using UnityEngine;

namespace Unoth.DemoGameplay.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshCollider))]
    public class BreakableWall : MonoBehaviourPun, IPunObservable, ISwordDamageable
    {
        private const string DamagedMesh01Path =
            "BreakableWall/BreakableWall_Damaged_01";
        private const string DamagedMesh02Path =
            "BreakableWall/BreakableWall_Damaged_02";
        private const string BrokenMeshPath =
            "BreakableWall/BreakableWall_Broken";

        [Header("Health")]
        [Min(1)] [SerializeField] private int maxHealth = 3;
        [SerializeField] private int currentHealth = 3;

        [Header("Wall Components")]
        [SerializeField] private MeshFilter wallMeshFilter;
        [SerializeField] private MeshCollider blockingCollider;

        [Header("Wood FX")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip woodHitSound;
        [SerializeField] private AudioClip woodBreakSound;

        private readonly Mesh[] stateMeshes = new Mesh[4];

        public int CurrentHealth => currentHealth;
        public int MaxHealth => maxHealth;
        public bool IsDestroyed => currentHealth <= 0;
        public int DamageTargetId =>
            photonView != null && photonView.ViewID != 0
                ? photonView.ViewID
                : GetInstanceID();
        public Transform DamageTransform => transform;
        public Object DamageDebugContext => this;
        public string DamageDisplayName => gameObject.name;

        private void Awake()
        {
            if (wallMeshFilter == null)
                wallMeshFilter = GetComponent<MeshFilter>();

            if (blockingCollider == null)
                blockingCollider = GetComponent<MeshCollider>();

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            maxHealth = Mathf.Max(1, maxHealth);
            if (currentHealth <= 0 || currentHealth > maxHealth)
                currentHealth = maxHealth;

            stateMeshes[0] = wallMeshFilter != null
                ? wallMeshFilter.sharedMesh
                : null;
            stateMeshes[1] = LoadMesh(DamagedMesh01Path);
            stateMeshes[2] = LoadMesh(DamagedMesh02Path);
            stateMeshes[3] = LoadMesh(BrokenMeshPath);

            ApplyState();
        }

        public void MasterTakeDamage(int damage)
        {
            if (damage <= 0 || IsDestroyed)
                return;

            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            currentHealth = Mathf.Max(0, currentHealth - damage);
            ApplyState();

            bool brokeThisHit = IsDestroyed;
            PlayDamageSound(brokeThisHit);

            if (PhotonNetwork.InRoom && photonView != null && photonView.ViewID != 0)
            {
                PhotonNetwork.RemoveBufferedRPCs(photonView.ViewID, nameof(RPC_SetCurrentHealth));
                photonView.RPC(
                    nameof(RPC_SetCurrentHealth),
                    RpcTarget.OthersBuffered,
                    currentHealth
                );

                photonView.RPC(
                    nameof(RPC_PlayDamageSound),
                    RpcTarget.Others,
                    brokeThisHit
                );
            }

            Debug.Log(
                $"[Sword] BreakableWall received {damage} damage. " +
                $"Health={currentHealth}/{maxHealth}, State={GetStateIndex()}.",
                this
            );
        }

        [ContextMenu("Reset Wall")]
        public void MasterRestoreFullHealth()
        {
            if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
                return;

            currentHealth = maxHealth;
            ApplyState();

            if (PhotonNetwork.InRoom && photonView != null && photonView.ViewID != 0)
            {
                PhotonNetwork.RemoveBufferedRPCs(photonView.ViewID, nameof(RPC_SetCurrentHealth));
                photonView.RPC(
                    nameof(RPC_SetCurrentHealth),
                    RpcTarget.OthersBuffered,
                    currentHealth
                );
            }
        }

        [PunRPC]
        private void RPC_SetCurrentHealth(int synchronizedHealth)
        {
            currentHealth = Mathf.Clamp(synchronizedHealth, 0, maxHealth);
            ApplyState();
        }

        [PunRPC]
        private void RPC_PlayDamageSound(bool brokeThisHit)
        {
            PlayDamageSound(brokeThisHit);
        }

        public void OnPhotonSerializeView(
            PhotonStream stream,
            PhotonMessageInfo info
        )
        {
            if (stream.IsWriting)
            {
                stream.SendNext(currentHealth);
            }
            else
            {
                currentHealth = Mathf.Clamp((int)stream.ReceiveNext(), 0, maxHealth);
                ApplyState();
            }
        }

        private void ApplyState()
        {
            int stateIndex = GetStateIndex();
            Mesh selectedMesh = stateMeshes[stateIndex];

            if (wallMeshFilter != null && selectedMesh != null)
                wallMeshFilter.sharedMesh = selectedMesh;

            if (blockingCollider != null)
                blockingCollider.enabled = !IsDestroyed;
        }

        private int GetStateIndex()
        {
            if (IsDestroyed)
                return 3;

            int damageTaken = maxHealth - currentHealth;
            return Mathf.Clamp(damageTaken, 0, 2);
        }

        private Mesh LoadMesh(string resourcePath)
        {
            Mesh[] loadedMeshes = Resources.LoadAll<Mesh>(resourcePath);
            if (loadedMeshes.Length > 0)
                return loadedMeshes[0];

            Debug.LogError(
                $"BreakableWall could not load mesh resource '{resourcePath}'.",
                this
            );
            return null;
        }

        private void PlayDamageSound(bool brokeThisHit)
        {
            if (audioSource == null)
                return;

            AudioClip clip = brokeThisHit ? woodBreakSound : woodHitSound;
            if (clip != null)
                audioSource.PlayOneShot(clip);
        }
    }
}
