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
        [SerializeField] private KeyCode radarKey = KeyCode.R;
        [SerializeField] private KeyCode interactKey = KeyCode.E;
        [SerializeField] private KeyCode useConsumableKey = KeyCode.G;
        [SerializeField] private KeyCode dropSelectedKey = KeyCode.Q;

        [Header("Gamepad")]
        [Tooltip("Face Left: Xbox X / PlayStation Square")]
        [SerializeField] private KeyCode swordButton = KeyCode.JoystickButton2;
        [Tooltip("Face Bottom: Xbox A / PlayStation Cross")]
        [SerializeField] private KeyCode jumpButton = KeyCode.JoystickButton0;
        [Tooltip("Face Top: Xbox Y / PlayStation Triangle")]
        [SerializeField] private KeyCode radarButton = KeyCode.JoystickButton3;
        [Tooltip("Face Right: Xbox B / PlayStation Circle")]
        [SerializeField] private KeyCode interactButton = KeyCode.JoystickButton1;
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

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || photonView.IsMine;

        private void Awake()
        {
            lastMousePosition = Input.mousePosition;
        }

        private void Update()
        {
            if (!IsLocalPlayer)
                return;

            DetectLastActiveDevice();
        }

        public bool WasPressed(GameplayAction action)
        {
            PlayerStatusController statuses = GetComponent<PlayerStatusController>();
            if (statuses != null && statuses.BlocksActions)
                return false;

            switch (action)
            {
                case GameplayAction.Sword:
                    return Input.GetKeyDown(swordKey) ||
                           Input.GetMouseButtonDown(0) ||
                           Input.GetKeyDown(swordButton);
                case GameplayAction.Jump:
                    return Input.GetKeyDown(jumpKey) || Input.GetKeyDown(jumpButton);
                case GameplayAction.Radar:
                    return Input.GetKeyDown(radarKey) || Input.GetKeyDown(radarButton);
                case GameplayAction.Interact:
                    return Input.GetKeyDown(interactKey) || Input.GetKeyDown(interactButton);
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

        public bool WasNumberSlotPressed(int zeroBasedSlot)
        {
            if (zeroBasedSlot < 0 || zeroBasedSlot > 4)
                return false;

            return Input.GetKeyDown(
                (KeyCode)((int)KeyCode.Alpha1 + zeroBasedSlot)
            );
        }

        public int ReadSlotCycleDirection(bool includeMouseWheel)
        {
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

            bool gamepadInput = false;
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

            KeyCode[] keyboardKeys =
            {
                KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D,
                KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
                swordKey, jumpKey, radarKey, interactKey, useConsumableKey,
                dropSelectedKey, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3,
                KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Escape
            };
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
                case GameplayAction.Sword: return KeyLabel(swordKey);
                case GameplayAction.Jump: return "SPACE";
                case GameplayAction.Radar: return KeyLabel(radarKey);
                case GameplayAction.Interact: return KeyLabel(interactKey);
                case GameplayAction.UseSelectedConsumable: return KeyLabel(useConsumableKey);
                case GameplayAction.DropSelected: return KeyLabel(dropSelectedKey);
                default: return string.Empty;
            }
        }

        private static string GetGamepadPrompt(
            GameplayAction action,
            InputDeviceFamily family
        )
        {
            if (family == InputDeviceFamily.GenericGamepad)
            {
                switch (action)
                {
                    case GameplayAction.Sword: return "X";
                    case GameplayAction.Jump: return "A";
                    case GameplayAction.Radar: return "Y";
                    case GameplayAction.Interact: return "B";
                    case GameplayAction.UseSelectedConsumable: return "R3";
                    case GameplayAction.DropSelected: return "L3";
                    default: return string.Empty;
                }
            }

            bool playStation = family == InputDeviceFamily.PlayStation;
            switch (action)
            {
                case GameplayAction.Sword: return playStation ? "□" : "X";
                case GameplayAction.Jump: return playStation ? "×" : "A";
                case GameplayAction.Radar: return playStation ? "△" : "Y";
                case GameplayAction.Interact: return playStation ? "○" : "B";
                case GameplayAction.UseSelectedConsumable: return playStation ? "R3" : "RS";
                case GameplayAction.DropSelected: return playStation ? "L3" : "LS";
                default: return string.Empty;
            }
        }

        private static string KeyLabel(KeyCode key)
        {
            return key.ToString().ToUpperInvariant();
        }
    }
}
