using Behaviors;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;
using Unoth.DemoGameplay.Combat;

namespace Unoth.DemoGameplay.Player
{
    /// <summary>
    /// Procedural action poses over existing Naika clips. Only the dedicated
    /// visual child is sampled/transformed; the physics root and Animator are not.
    /// Direction arrays: Down, Up, Left, Right. Replace clips with authored art later.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerActionPresentation : MonoBehaviourPun, IPunObservable
    {
        [SerializeField] private SpriteRenderer sourceRenderer;
        [SerializeField] private SpriteRenderer actionRenderer;
        [SerializeField] private PlayerActionsBehaviour movement;
        [SerializeField] private PlayerToolHolder inventory;
        [SerializeField] private AnimationClip[] idlePoses = new AnimationClip[4];
        [SerializeField] private AnimationClip[] swordPoses = new AnimationClip[4];
        [SerializeField] private AnimationClip[] pullSteps = new AnimationClip[4];
        [SerializeField] private AnimationClip[] swordPullSteps = new AnimationClip[4];
        [SerializeField] private AnimationClip[] gripPoses = new AnimationClip[4];
        [SerializeField] private SpriteRenderer gripFeetRenderer;
        [SerializeField] private SpriteRenderer lampRenderer;
        public SpriteRenderer[] CharacterSprites => new[] { sourceRenderer, actionRenderer, gripFeetRenderer, lampRenderer };
        [Min(0.05f)] [SerializeField] private float landingDuration = 0.16f;
        [Range(0f, 12f)] [SerializeField] private float pullLeanDegrees = 7f;
        [Min(0.1f)] [SerializeField] private float pullStepRate = 0.6f;

        private enum Pose { None, Jump, Landing, Grip, Release, Lamp }
        private Pose pose;
        private int facing;
        private float startedAt;
        private float jumpDuration = 1f;
        private float gripSpeed;
        private float gripIntent;
        private float stride;
        private float remotePhase;
        private float receivedAt;
        private bool hasSword;
        private bool hidingSource;
        private bool sourceWasEnabled;
        private const float GrabDuration = .16f, ReleaseDuration = .12f, LampDuration = .36f;
        private PlayerStatusController statuses;
        private PlayerHealth health;
        private PlayerBowCombat bow;
        public bool HasTransientPose => pose != Pose.None;
        public bool OwnsVisual => pose != Pose.None || (bow != null && bow.CanPresent);
        public bool IsUsingLamp => pose == Pose.Lamp;
        public bool BlocksNewActions => pose == Pose.Jump || pose == Pose.Landing || pose == Pose.Lamp;
        private bool IsOwner => !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            if (sourceRenderer == null) sourceRenderer = GetComponent<SpriteRenderer>();
            if (movement == null) movement = GetComponent<PlayerActionsBehaviour>();
            if (inventory == null) inventory = GetComponent<PlayerToolHolder>();
            if (actionRenderer != null) actionRenderer.enabled = false;
            if (gripFeetRenderer != null) gripFeetRenderer.enabled = false;
            if (lampRenderer != null) lampRenderer.enabled = false;
        }

        private void LateUpdate()
        {
            if (bow == null) bow = GetComponent<PlayerBowCombat>();
            if (statuses == null) statuses = GetComponent<PlayerStatusController>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if ((statuses != null && (statuses.IsStunned || statuses.IsWebbed)) || (health != null && health.IsDead)) Cancel();
            if ((pose == Pose.Landing || pose == Pose.Release || pose == Pose.Lamp) && (IsOwner ? Time.time - startedAt >= jumpDuration :
                remotePhase + (Time.time - receivedAt) / jumpDuration >= 1f)) pose = Pose.None;
            if (pose == Pose.None && bow != null && bow.CanPresent && actionRenderer != null && sourceRenderer != null)
            {
                if (!hidingSource) { sourceWasEnabled = sourceRenderer.enabled; hidingSource = true; }
                sourceRenderer.enabled = false;
                actionRenderer.enabled = true;
                CopyStyle(actionRenderer);
                actionRenderer.transform.localPosition = Vector3.zero;
                actionRenderer.transform.localRotation = Quaternion.identity;
                actionRenderer.transform.localScale = Vector3.one;
                if (gripFeetRenderer != null) gripFeetRenderer.enabled = false;
                if (lampRenderer != null) lampRenderer.enabled = false;
                bow.SampleVisual(actionRenderer.gameObject);
                return;
            }
            if (pose == Pose.None || actionRenderer == null || sourceRenderer == null) { Restore(); return; }
            if (!hidingSource) { sourceWasEnabled = sourceRenderer.enabled; hidingSource = true; }
            sourceRenderer.enabled = false;
            actionRenderer.enabled = true;
            actionRenderer.color = sourceRenderer.color;
            actionRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
            actionRenderer.sortingOrder = sourceRenderer.sortingOrder;
            actionRenderer.flipX = actionRenderer.flipY = false;
            if (gripFeetRenderer != null) gripFeetRenderer.enabled = false;
            if (lampRenderer != null) lampRenderer.enabled = false;
            if (IsOwner) hasSword = inventory != null && inventory.HasToolType(ToolType.Sword) && inventory.SelectedTool != ToolType.Bow;
            float elapsed = IsOwner ? Time.time - startedAt : remotePhase * jumpDuration + Time.time - receivedAt;
            bool heavy = pose == Pose.Grip || pose == Pose.Release;
            // Grip and lamp always use weapon-free UseItem frames. Carrying a
            // sword must not replace the outstretched arms with sword idle/walk.
            AnimationClip clip = GetClip(heavy || pose == Pose.Lamp || (pose == Pose.Jump && !hasSword) ? gripPoses : (hasSword ? swordPoses : idlePoses));
            if (clip != null)
            {
                float sample = 0f;
                if (pose == Pose.Jump && !hasSword) sample = clip.length * .4f;
                if (heavy) sample = clip.length * .66f * (pose == Pose.Release ?
                    1f - Mathf.Clamp01(elapsed / ReleaseDuration) : Mathf.Clamp01(elapsed / GrabDuration));
                if (pose == Pose.Lamp) sample = Mathf.Clamp01(elapsed / LampDuration) * clip.length;
                clip.SampleAnimation(actionRenderer.gameObject, sample);
            }
            else actionRenderer.sprite = sourceRenderer.sprite;

            Sprite wholeSprite = actionRenderer.sprite;
            // One complete frame keeps torso, hips and feet on the same pivot.
            // Separate cropped reach/walk frames caused vertical pose desync.
            if (pose == Pose.Grip && gripSpeed > .01f) stride += Time.deltaTime * gripSpeed * pullStepRate;

            float phase = IsOwner ? (Time.time - startedAt) / Mathf.Max(0.05f, jumpDuration) :
                remotePhase + (Time.time - receivedAt) / Mathf.Max(0.05f, jumpDuration);
            Vector3 scale = Vector3.one;
            Vector3 offset = Vector3.zero;
            float tilt = 0f;
            float pitch = 0f;
            if (pose == Pose.Jump)
            {
                phase = Mathf.Clamp01(phase);
                // Physics supplies jump height; the visual stays upright.
                float airborne = Mathf.Sin(phase * Mathf.PI);
                scale = new Vector3(1f - .04f * airborne, 1f + .06f * airborne, 1f);
                offset.y = .025f * airborne;
            }
            else if (pose == Pose.Landing)
            {
                float t = IsOwner ? (Time.time - startedAt) / landingDuration : phase;
                scale = Vector3.Lerp(new Vector3(1.12f, 0.86f, 1f), Vector3.one, Mathf.Clamp01(t));
            }
            else if (heavy)
            {
                float engage = pose == Pose.Release ? 1f - Mathf.Clamp01(elapsed / ReleaseDuration) : Mathf.Clamp01(elapsed / GrabDuration);
                float lean = (gripIntent < -.2f ? -1f : 1f) * pullLeanDegrees * engage;
                if (facing >= 2) tilt = facing == 2 ? lean : -lean;
                else pitch = facing == 1 ? lean : -lean;
                // Subtle coordinated effort only while the complete body moves.
                offset.y = pose == Pose.Grip && gripSpeed > .01f ? Mathf.Abs(Mathf.Sin(stride * 12f)) * .008f : 0f;
            }
            else if (pose == Pose.Lamp)
            {
                float reach = Mathf.Sin(Mathf.Clamp01(elapsed / LampDuration) * Mathf.PI);
                if (facing >= 2) tilt = (facing == 2 ? 1f : -1f) * 6f * reach;
                else pitch = (facing == 1 ? 1f : -1f) * 6f * reach;
            }
            actionRenderer.transform.localScale = scale;
            actionRenderer.transform.localRotation = Quaternion.Euler(pitch, 0f, tilt);
            // Anchor visual adjustments at the feet, never the physics root.
            if (wholeSprite != null)
            {
                Vector3 pivot = new Vector3(wholeSprite.bounds.center.x, wholeSprite.bounds.min.y, 0f);
                offset += pivot - actionRenderer.transform.localRotation * Vector3.Scale(pivot, scale);
            }
            actionRenderer.transform.localPosition = offset;
            if (lampRenderer != null && inventory != null && (pose == Pose.Lamp || inventory.SelectedTool != ToolType.Bow) && inventory.HasToolType(ToolType.Lamp) &&
                (pose == Pose.Lamp || (pose == Pose.Jump && !hasSword)))
            {
                // The assigned existing torch sprite follows the hand and the
                // complete ActionVisual pose. The carried light remains passive.
                float reach = pose == Pose.Lamp ? Mathf.Sin(Mathf.Clamp01(elapsed / LampDuration) * Mathf.PI) : 0f;
                lampRenderer.transform.localRotation = Quaternion.Euler(0, 0, facing == 2 ? 25f : -25f);
                Vector3 hand = new Vector3(facing == 2 ? -.12f - .025f * reach :
                    facing == 3 ? .12f + .025f * reach : facing == 1 ? -.12f : .12f, -.09f, 0f);
                // Existing torch art's handle, not its centered flame, is the attachment point.
                Vector3 handle = new Vector3(-.27f, -.48f, 0f);
                lampRenderer.transform.localPosition = hand - lampRenderer.transform.localRotation *
                    Vector3.Scale(handle, lampRenderer.transform.localScale);
                CopyStyle(lampRenderer);
                lampRenderer.sortingOrder += facing == 1 ? -1 : 1;
                lampRenderer.enabled = true;
            }
        }

        private void CopyStyle(SpriteRenderer renderer)
        {
            renderer.color = sourceRenderer.color;
            renderer.sortingLayerID = sourceRenderer.sortingLayerID;
            renderer.sortingOrder = sourceRenderer.sortingOrder;
            renderer.flipX = renderer.flipY = false;
        }


        private AnimationClip GetClip(AnimationClip[] clips) => clips != null && facing >= 0 && facing < clips.Length ? clips[facing] : null;
        private static int Direction(Vector3 v) => Mathf.Abs(v.x) > Mathf.Abs(v.z) ? (v.x < 0f ? 2 : 3) : (v.z > 0f ? 1 : 0);

        public void BeginJump(Vector3 direction, float duration)
        {
            pose = Pose.Jump; facing = Direction(direction); jumpDuration = duration; startedAt = Time.time;
        }
        public void Land() { pose = Pose.Landing; startedAt = Time.time; jumpDuration = landingDuration; }
        public void SetGrip(Vector3 direction, float speed, float intent = 0f)
        {
            if (BlocksNewActions) return;
            if (pose != Pose.Grip) { stride = 0f; startedAt = Time.time; jumpDuration = GrabDuration; }
            pose = Pose.Grip; facing = Direction(direction); gripSpeed = speed; gripIntent = intent;
        }
        public void EndGrip()
        {
            if (pose == Pose.Grip) { pose = Pose.Release; startedAt = Time.time; jumpDuration = ReleaseDuration; gripSpeed = 0f; }
        }
        public void BeginLampUse(Vector3 direction)
        {
            if (movement != null && (movement.IsGripping || movement.IsMovementLocked)) return;
            pose = Pose.Lamp; facing = Direction(direction); startedAt = Time.time; jumpDuration = LampDuration;
        }
        public void PlayLocalLampUse(Vector3 direction)
        {
            if (!IsOwner) return;
            BeginLampUse(direction);
            if (PhotonNetwork.InRoom) photonView.RPC(nameof(RPC_PlayLampGesture), RpcTarget.Others, direction);
        }
        [PunRPC]
        public void RPC_PlayLampGesture(Vector3 direction, PhotonMessageInfo info)
        {
            if (info.Sender == photonView.Owner && inventory != null && inventory.HasToolType(ToolType.Lamp))
                BeginLampUse(direction);
        }
        public void OnSelectedItemChanged(ToolType selected)
        {
            // Changing items ends only the transient Lamp action lock.
            if (pose == Pose.Lamp && selected != ToolType.Lamp) Cancel();
        }
        public void OnEquipmentIdentityChanged()
        {
            GetComponent<PlayerBowCombat>()?.OnEquipmentChanged();
            // Two pickups of the same type are different equipment lifetimes.
            if (pose == Pose.Lamp) Cancel();
        }
        public void Cancel() { pose = Pose.None; Restore(); }
        private void Restore()
        {
            if (sourceRenderer != null && hidingSource) sourceRenderer.enabled = sourceWasEnabled;
            hidingSource = false;
            if (gripFeetRenderer != null) gripFeetRenderer.enabled = false;
            if (lampRenderer != null) lampRenderer.enabled = false;
            if (actionRenderer == null) return;
            actionRenderer.enabled = false;
            actionRenderer.transform.localPosition = Vector3.zero;
            actionRenderer.transform.localRotation = Quaternion.identity;
            actionRenderer.transform.localScale = Vector3.one;
        }
        private void OnDisable() => Cancel();

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext((byte)pose); stream.SendNext(facing);
                stream.SendNext((Time.time - startedAt) / Mathf.Max(0.05f, jumpDuration));
                stream.SendNext(jumpDuration); stream.SendNext(gripSpeed); stream.SendNext(hasSword);
                stream.SendNext(gripIntent);
            }
            else
            {
                Pose next = (Pose)(byte)stream.ReceiveNext(); int direction = (int)stream.ReceiveNext();
                float phase = (float)stream.ReceiveNext(); float duration = (float)stream.ReceiveNext();
                float speed = (float)stream.ReceiveNext(); bool sword = (bool)stream.ReceiveNext();
                float intent = (float)stream.ReceiveNext();
                if (info.Sender != photonView.Owner) return;
                facing = Mathf.Clamp(direction, 0, 3); remotePhase = phase;
                jumpDuration = Mathf.Max(0.05f, duration); gripSpeed = Mathf.Max(0f, speed); hasSword = sword;
                if (pose != next) stride = 0f;
                pose = next; gripIntent = intent; receivedAt = Time.time;
            }
        }
    }
}
