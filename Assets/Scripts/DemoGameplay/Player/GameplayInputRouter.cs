using System;
using Photon.Pun;
using UnityEngine;
using Unoth.DemoGameplay.Core;

namespace Unoth.DemoGameplay.Player
{
    public enum InputDeviceFamily
    {
        KeyboardMouse,
        Xbox,
        PlayStation,
        GenericGamepad
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PhotonView))]
    public class GameplayInputRouter : MonoBehaviourPun
    {
        [Header("Keyboard")]
        [SerializeField] private KeyCode swordKey = KeyCode.F;
        [SerializeField] private KeyCode jumpKey = KeyCode.Space;
        [SerializeField] private KeyCode radarKey = KeyCode.T;
        [SerializeField] private KeyCode interactKey = KeyCode.E;
        [SerializeField] private KeyCode gloveKey = KeyCode.E;
        [SerializeField] private KeyCode lampKey = KeyCode.R;
        [SerializeField] private KeyCode useConsumableKey = KeyCode.G;
        [SerializeField] private KeyCode dropSelectedKey = KeyCode.Q;

        [Header("Gamepad")]
        [Tooltip("Face Left: Xbox X / PlayStation Square")]
        [SerializeField] private KeyCode swordButton = KeyCode.JoystickButton2;
        [Tooltip("Face Bottom: Xbox A / PlayStation Cross")]
        [SerializeField] private KeyCode jumpButton = KeyCode.JoystickButton0;
        [Tooltip("Xbox View / PlayStation Share")]
        [SerializeField] private KeyCode radarButton = KeyCode.JoystickButton6;
        [Tooltip("Face Right: Xbox B / PlayStation Circle")]
        [SerializeField] private KeyCode interactButton = KeyCode.JoystickButton1;
        [SerializeField] private KeyCode gloveButton = KeyCode.JoystickButton1;
        [SerializeField] private KeyCode lampButton = KeyCode.JoystickButton3;
        [Tooltip("Right-stick click: Xbox RS / PlayStation R3")]
        [SerializeField] private KeyCode useConsumableButton = KeyCode.JoystickButton9;
        [Tooltip("Left-stick click: Xbox LS / PlayStation L3")]
        [SerializeField] private KeyCode dropSelectedButton = KeyCode.JoystickButton8;
        [SerializeField] private KeyCode previousSlotButton = KeyCode.JoystickButton4;
        [SerializeField] private KeyCode nextSlotButton = KeyCode.JoystickButton5;

        public event Action DeviceChanged;

        public InputDeviceFamily CurrentDevice { get; private set; } =
            InputDeviceFamily.KeyboardMouse;

        private Vector3 lastMousePosition;
        private float lastHorizontal;
        private float lastVertical;
        private KeyCode[] keyboardKeys;
        private PlayerStatusController statuses;
        private Behaviors.PlayerActionsBehaviour movement;
        private Unoth.DemoGameplay.Combat.PlayerSwordCombat sword;
        private PlayerJumpAbility jump;
        private PlayerRadarAbility radar;
        private PlayerHealth health;
        private static readonly GameplayAction[] CarriedActions = { GameplayAction.Sword, GameplayAction.Lamp, GameplayAction.Jump, GameplayAction.Radar, GameplayAction.UseSelectedConsumable };
        private int actionStartedFrame = -1;
        public bool TryPrepareAction(GameplayAction action)
        {
            if (!IsPromptAvailable(action)) return false;
            actionStartedFrame = Time.frameCount;
            if (action != GameplayAction.Bow)
                GetComponent<Unoth.DemoGameplay.Combat.PlayerBowCombat>()?.InterruptForAction();
            return true;
        }
        public bool CarriedActionHasPriority
        {
            get
            {
                if (actionStartedFrame == Time.frameCount) return true;
                foreach (var action in CarriedActions)
                    if (WasPressed(action) && IsPromptAvailable(action)) return true;
                return IsHeld(GameplayAction.Glove) && GetComponent<PlayerInteractor>() != null &&
                    GetComponent<PlayerInteractor>().IsItemInteractionAvailable(ToolType.Glove);
            }
        }
        private readonly System.Collections.Generic.Dictionary<GameplayAction, int> consumedFrames =
            new System.Collections.Generic.Dictionary<GameplayAction, int>();

        public bool TryConsumePress(GameplayAction action)
        {
            if ((consumedFrames.TryGetValue(action, out int frame) && frame == Time.frameCount) || !WasPressed(action)) return false;
            consumedFrames[action] = Time.frameCount;
            return true;
        }

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            lastMousePosition = Input.mousePosition;
            keyboardKeys = new[] { KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D,
                KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
                swordKey, jumpKey, radarKey, interactKey, gloveKey, lampKey, useConsumableKey, dropSelectedKey,
                KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
                KeyCode.Alpha5, KeyCode.Escape };
            movement = GetComponent<Behaviors.PlayerActionsBehaviour>();
            sword = GetComponent<Unoth.DemoGameplay.Combat.PlayerSwordCombat>();
            jump = GetComponent<PlayerJumpAbility>();
            radar = GetComponent<PlayerRadarAbility>();
            health = GetComponent<PlayerHealth>();
        }

        private void Update()
        {
            if (!IsLocalPlayer)
                return;

            DetectLastActiveDevice();
        }

        // Rewired's hardware templates normalize Xbox RT / PlayStation R2 and
        // right-stick axes. No platform-dependent raw axis numbers or BTN labels.
        public Vector2 ReadBowAim()
        {
            if (!IsLocalPlayer || !Rewired.ReInput.isReady) return Vector2.zero;
            foreach (var joystick in Rewired.ReInput.controllers.Joysticks)
            {
                var pad = joystick.GetTemplate<Rewired.IGamepadTemplate>();
                if (pad != null && pad.rightStick.value.sqrMagnitude > .04f) return pad.rightStick.value;
            }
            return Vector2.zero;
        }
        private float ReadBowTrigger()
        {
            if (!IsLocalPlayer || !Rewired.ReInput.isReady) return 0;
            float trigger = 0;
            foreach (var joystick in Rewired.ReInput.controllers.Joysticks)
            {
                var pad = joystick.GetTemplate<Rewired.IGamepadTemplate>();
                if (pad != null) trigger = Mathf.Max(trigger, pad.rightTrigger.value);
            }
            return trigger;
        }
        public bool IsMapOpen => GetComponent<PlayerMapDisplay>()?.IsExpanded == true;
        public bool ReadBowHeld() => IsLocalPlayer && !IsMapOpen && (Input.GetMouseButton(0) || ReadBowTrigger() > .2f);

        private bool MapButtonPressed()
        {
            bool hasTemplate = false;
            if (Rewired.ReInput.isReady)
                foreach (var joystick in Rewired.ReInput.controllers.Joysticks)
                {
                    var pad = joystick.GetTemplate<Rewired.IGamepadTemplate>();
                    if (pad == null) continue;
                    hasTemplate = true;
                    if (pad.center1.justPressed) return true;
                }
            return !hasTemplate && Input.GetKeyDown(radarButton);
        }

        public bool WasPressed(GameplayAction action)
        {
            if (!IsActionAvailable(action))
                return false;

            switch (action)
            {
                case GameplayAction.Sword:
                    return Input.GetKeyDown(swordKey) ||
                           (GetComponent<PlayerToolHolder>()?.HasToolType(ToolType.Bow) != true && Input.GetMouseButtonDown(0)) ||
                           Input.GetKeyDown(swordButton);
                case GameplayAction.Jump:
                    return Input.GetKeyDown(jumpKey) || Input.GetKeyDown(jumpButton);
                case GameplayAction.Radar:
                    return Input.GetKeyDown(radarKey) || MapButtonPressed();
                case GameplayAction.Interact:
                    return Input.GetKeyDown(interactKey) || Input.GetKeyDown(interactButton);
                case GameplayAction.Glove:
                case GameplayAction.Lamp:
                    return Input.GetKeyDown(GetKeyboardBinding(action)) || Input.GetKeyDown(GetGamepadBinding(action));
                case GameplayAction.UseSelectedConsumable:
                    return Input.GetKeyDown(useConsumableKey) ||
                           Input.GetKeyDown(useConsumableButton);
                case GameplayAction.DropSelected:
                    return Input.GetKeyDown(dropSelectedKey) ||
                           Input.GetKeyDown(dropSelectedButton);
                case GameplayAction.PreviousSlot:
                    return Input.GetKeyDown(previousSlotButton);
                case GameplayAction.NextSlot:
                    return Input.GetKeyDown(nextSlotButton);
                default:
                    return false;
            }
        }

        public bool IsActionAvailable(GameplayAction action)
        {
            if (!IsLocalPlayer) return false;
            // Closing is always available, including during a stun applied while reading.
            if (IsMapOpen) return action == GameplayAction.Radar;
            if (statuses == null) statuses = GetComponent<PlayerStatusController>();
            if (statuses != null && statuses.BlocksActions) return false;
            bool gloveCanInterruptLamp = action == GameplayAction.Glove &&
                GetComponent<PlayerActionPresentation>() != null && GetComponent<PlayerActionPresentation>().IsUsingLamp;
            if ((action == GameplayAction.Interact || action == GameplayAction.Glove || action == GameplayAction.Lamp) && movement != null &&
                (movement.IsMovementLocked || (movement.IsActionRecovering && !gloveCanInterruptLamp))) return false;
            var inventory = GetComponent<PlayerToolHolder>();
            if (action == GameplayAction.UseSelectedConsumable && (inventory == null ||
                (inventory.SelectedTool != ToolType.SmallHealthPotion && inventory.SelectedTool != ToolType.LargeHealthPotion))) return false;
            if (action == GameplayAction.Sword && (inventory == null || !inventory.HasToolType(ToolType.Sword))) return false;
            if (action == GameplayAction.Jump && (inventory == null || !inventory.HasToolType(ToolType.Jump))) return false;
            if (action == GameplayAction.Radar && (inventory == null || !inventory.HasToolType(ToolType.Radar))) return false;
            if (action == GameplayAction.Bow)
            {
                var bow = GetComponent<Unoth.DemoGameplay.Combat.PlayerBowCombat>();
                return bow != null && bow.CanStart;
            }
            if (action == GameplayAction.Glove && (inventory == null || !inventory.HasToolType(ToolType.Glove))) return false;
            if (action == GameplayAction.Lamp && (inventory == null || !inventory.HasToolType(ToolType.Lamp))) return false;
            if (movement != null && (movement.IsMovementLocked || movement.IsActionRecovering ||
                (movement.IsGripping && action != GameplayAction.Jump)) &&
                (action == GameplayAction.Sword || action == GameplayAction.Jump ||
                 action == GameplayAction.Radar)) return false;
            return true;
        }

        public bool IsHeld(GameplayAction action)
        {
            if (!IsLocalPlayer || !IsActionAvailable(action)) return false;
            return Input.GetKey(GetKeyboardBinding(action)) ||
                   Input.GetKey(GetGamepadBinding(action));
        }

        // Presentation-only readiness: input still reaches consumables at full
        // health so their existing explanatory message is preserved.
        public bool IsPromptAvailable(GameplayAction action)
        {
            if (!IsActionAvailable(action)) return false;
            switch (action)
            {
                case GameplayAction.Sword: return sword == null || sword.IsCooldownReady;
                case GameplayAction.Jump: return jump == null || jump.IsCooldownReady;
                case GameplayAction.Radar: return true;
                case GameplayAction.UseSelectedConsumable:
                    if (health == null) health = GetComponent<PlayerHealth>();
                    return health == null || (!health.IsDead && !health.IsFullHealth);
                default: return true;
            }
        }

        public bool UsesSpacebar(GameplayAction action) =>
            CurrentDevice == InputDeviceFamily.KeyboardMouse && GetKeyboardBinding(action) == KeyCode.Space;

        private KeyCode GetKeyboardBinding(GameplayAction action)
        {
            switch (action)
            {
                case GameplayAction.Sword: return swordKey;
                case GameplayAction.Jump: return jumpKey;
                case GameplayAction.Radar: return radarKey;
                case GameplayAction.Interact: return interactKey;
                case GameplayAction.Glove: return gloveKey;
                case GameplayAction.Lamp: return lampKey;
                case GameplayAction.UseSelectedConsumable: return useConsumableKey;
                case GameplayAction.DropSelected: return dropSelectedKey;
                default: return KeyCode.None;
            }
        }

        private KeyCode GetGamepadBinding(GameplayAction action)
        {
            switch (action)
            {
                case GameplayAction.Sword: return swordButton;
                case GameplayAction.Jump: return jumpButton;
                case GameplayAction.Radar: return radarButton;
                case GameplayAction.Interact: return interactButton;
                case GameplayAction.Glove: return gloveButton;
                case GameplayAction.Lamp: return lampButton;
                case GameplayAction.UseSelectedConsumable: return useConsumableButton;
                case GameplayAction.DropSelected: return dropSelectedButton;
                case GameplayAction.PreviousSlot: return previousSlotButton;
                case GameplayAction.NextSlot: return nextSlotButton;
                default: return KeyCode.None;
            }
        }

        public bool WasNumberSlotPressed(int zeroBasedSlot)
        {
            if (IsMapOpen) return false;
            if (zeroBasedSlot < 0 || zeroBasedSlot > 4)
                return false;

            return Input.GetKeyDown(
                (KeyCode)((int)KeyCode.Alpha1 + zeroBasedSlot)
            );
        }

        public int ReadSlotCycleDirection(bool includeMouseWheel)
        {
            if (IsMapOpen) return 0;
            if (WasPressed(GameplayAction.PreviousSlot))
                return -1;

            if (WasPressed(GameplayAction.NextSlot))
                return 1;

            if (!includeMouseWheel)
                return 0;

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) < 0.01f)
                return 0;

            return scroll > 0f ? -1 : 1;
        }

        public string GetPrompt(GameplayAction action)
        {
            if (action == GameplayAction.None)
                return string.Empty;

            if (CurrentDevice == InputDeviceFamily.KeyboardMouse)
                return GetKeyboardPrompt(action);

            return GetGamepadPrompt(action, CurrentDevice);
        }

        private void DetectLastActiveDevice()
        {
            Vector3 mousePosition = Input.mousePosition;
            bool keyboardOrMouse = HasKeyboardOrMouseActivity(mousePosition);
            lastMousePosition = mousePosition;

            // Keyboard activity wins when old Input Manager axes combine WASD
            // and a connected controller into the same Horizontal/Vertical names.
            if (keyboardOrMouse)
            {
                SetDevice(InputDeviceFamily.KeyboardMouse);
                CacheMovementAxes();
                return;
            }

            bool gamepadInput = ReadBowAim().sqrMagnitude > .04f || ReadBowTrigger() > .2f;
            for (int button = 0; button <= 19; button++)
            {
                if (Input.GetKeyDown(KeyCode.JoystickButton0 + button))
                {
                    gamepadInput = true;
                    break;
                }
            }

            if (!gamepadInput)
            {
                float horizontal = Input.GetAxisRaw("Horizontal");
                float vertical = Input.GetAxisRaw("Vertical");
                gamepadInput =
                    Input.GetJoystickNames().Length > 0 &&
                    ((Mathf.Abs(horizontal) > 0.35f &&
                      Mathf.Abs(horizontal - lastHorizontal) > 0.05f) ||
                     (Mathf.Abs(vertical) > 0.35f &&
                      Mathf.Abs(vertical - lastVertical) > 0.05f));
            }

            CacheMovementAxes();

            if (gamepadInput)
            {
                SetDevice(DetectGamepadFamily());
                return;
            }

        }

        private bool HasKeyboardOrMouseActivity(Vector3 mousePosition)
        {
            if ((mousePosition - lastMousePosition).sqrMagnitude > 1f ||
                Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) ||
                Mathf.Abs(Input.mouseScrollDelta.y) > 0.01f)
            {
                return true;
            }

            for (int i = 0; i < keyboardKeys.Length; i++)
            {
                if (Input.GetKeyDown(keyboardKeys[i]) || Input.GetKey(keyboardKeys[i]))
                    return true;
            }
            return false;
        }

        private void CacheMovementAxes()
        {
            lastHorizontal = Input.GetAxisRaw("Horizontal");
            lastVertical = Input.GetAxisRaw("Vertical");
        }

        private void SetDevice(InputDeviceFamily device)
        {
            if (CurrentDevice == device)
                return;

            CurrentDevice = device;
            DeviceChanged?.Invoke();
        }

        private static InputDeviceFamily DetectGamepadFamily()
        {
            string[] names = Input.GetJoystickNames();
            foreach (string rawName in names)
            {
                string name = (rawName ?? string.Empty).ToLowerInvariant();
                if (name.Contains("xbox") || name.Contains("xinput"))
                    return InputDeviceFamily.Xbox;
                if (name.Contains("playstation") || name.Contains("dualshock") ||
                    name.Contains("dualsense") || name.Contains("wireless controller"))
                {
                    return InputDeviceFamily.PlayStation;
                }
            }

            return InputDeviceFamily.GenericGamepad;
        }

        private string GetKeyboardPrompt(GameplayAction action)
        {
            switch (action)
            {
                case GameplayAction.Bow: return "LMB";
                case GameplayAction.Sword: return KeyLabel(swordKey);
                case GameplayAction.Jump: return KeyLabel(jumpKey);
                case GameplayAction.Radar: return KeyLabel(radarKey);
                case GameplayAction.Interact: return KeyLabel(interactKey);
                case GameplayAction.Glove: return KeyLabel(gloveKey);
                case GameplayAction.Lamp: return KeyLabel(lampKey);
                case GameplayAction.UseSelectedConsumable: return KeyLabel(useConsumableKey);
                case GameplayAction.DropSelected: return KeyLabel(dropSelectedKey);
                default: return string.Empty;
            }
        }

        private string GetGamepadPrompt(
            GameplayAction action,
            InputDeviceFamily family
        )
        {
            bool playStation = family == InputDeviceFamily.PlayStation;
            if (action == GameplayAction.Bow) return playStation ? "R2" : "RT";
            switch (GetGamepadBinding(action))
            {
                case KeyCode.JoystickButton2: return playStation ? "□" : "X";
                case KeyCode.JoystickButton0: return playStation ? "×" : "A";
                case KeyCode.JoystickButton3: return playStation ? "△" : "Y";
                case KeyCode.JoystickButton1: return playStation ? "○" : "B";
                case KeyCode.JoystickButton9: return playStation ? "R3" : "RS";
                case KeyCode.JoystickButton8: return playStation ? "L3" : "LS";
                case KeyCode.JoystickButton4: return playStation ? "L1" : "LB";
                case KeyCode.JoystickButton5: return playStation ? "R1" : "RB";
                case KeyCode.JoystickButton6: return playStation ? "SHARE" : "VIEW";
                default: return string.Empty;
            }
        }

        private static string KeyLabel(KeyCode key)
        {
            return key.ToString().ToUpperInvariant();
        }
    }
}
