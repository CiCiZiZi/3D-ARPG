using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using Game.Characters.Combat;
using Game.Characters.Movement;
using EdgeKind = Game.Characters.Controllers.CombatInputFrame.EdgeKind;
using Stage4Buttons = Game.Characters.Controllers.Stage4InputFrame.Buttons;

namespace Game.Characters.Controllers
{
    [DisallowMultipleComponent]
    public sealed class PlayerInputComponent : MonoBehaviour
    {
        internal const Stage4Buttons RuneButtons = Stage4Buttons.Rune0 | Stage4Buttons.Rune1 | Stage4Buttons.Rune2 | Stage4Buttons.Rune3;

        private const int Sprint = 1;

        private const int Dodge = 2;

        private const int Jump = 4;

        private const int Lock = 8;

        private const int Crouch = 16;

        private const int Previous = 32;

        private const int Next = 64;

        private const int Attack = 128;

        private const int Offhand = 256;

        private const int Parry = 512;

        private const int EdgeCapacity = 32;

        private const int Stage4Shift = 10;

        private const int RuneModifierBit = 1 << 23;

        private const int DpadRight = 1 << 24;

        private const int DpadLeft = 1 << 25;

        private const int DpadDown = 1 << 26;

        private const int DpadUp = 1 << 27;

        private const int Stage4Mask = ((DpadUp << 1) - 1) & ~((1 << Stage4Shift) - 1);

        private static readonly string[] Stage4ActionNames =
        {
            "Next", "Previous", "UseFood", "UseQuick", "Interact", "Aim", "OffhandAttack",
            "Rune0", "Rune1", "Rune2", "Rune3", "Inventory", "DebugFocus"
        };

        [Header("玩家动作资产")]
        [SerializeField] private InputActionAsset _actions;

        [Header("阶段 3 副手输入")]
        [SerializeField] private CombatConfig _combatConfig;

        private readonly int[] _edges = new int[EdgeCapacity];

        private readonly double[] _edgeTimes = new double[EdgeCapacity];

        private readonly CombatInputFrame.Edge[] _combatEdges = new CombatInputFrame.Edge[EdgeCapacity * 2];

        private int _combatEdgeCount;

        private EdgeKind _combatKinds;

        private uint _attackPressId;

        private int _injectedCombatButtons;

        private double _offhandDownTime;

        private bool _trackingOffhand;

        private bool _blockHeld;

        private bool _listeningCombatEvents;

        private InputAction _attack;

        private InputAction _offhand;

        private InputAction _parry;

        private InputActionAsset _instance;

        private InputActionMap _map;

        private bool _listening;

        private InputAction _move;

        private InputAction _sprint;

        private InputAction _crouch;

        private InputAction _dodge;

        private InputAction _jump;

        private InputAction _lock;

        private InputAction _switchAxis;

        private InputAction _previous;

        private InputAction _next;

        private DodgeConfig _dodgeConfig;

        private Injection _injection;

        private Stage2InputSnapshot _injected;

        private int _observed;

        private int _suppressed;

        private int _edgeCount;

        private bool _overflow;

        private bool _synchronizeOnSample;

        private bool _suppressSwitchAxis;

        private bool _stealth;

        private bool _trackingSprint;

        private double _holdTime;

        private double _rawClock;

        private float _sprintThreshold = 42596f / 65536f;

        private readonly InputAction[] _stage4Actions = new InputAction[Stage4ActionNames.Length];

        private InputAction _runeModifier;

        private Stage4Buttons _injectedStage4;

        private Vector3 _injectedAim;

        private bool _stage4Enabled;

        private bool _runeModifierHeld;

        private int _runeDpad;

        private Stage4Buttons _directStage4Held;

        private Stage4Buttons _dpadStage4Held;

        private Stage4Buttons _stage4Pressed;

        private Stage4Buttons _stage4Released;

        private uint _aimPressId;

        private uint _itemPressId;

        private int _runeSlot = -1;

        public CharacterControlInput Current { get; private set; }

        internal bool HasInjectedSnapshot => _injection != Injection.None;

        internal int EdgeOverflowCount { get; private set; }

        internal Vector2 AimStick { get; private set; }

        internal Vector2 AimScreenPoint { get; private set; }

        internal bool HasAimScreenPoint { get; private set; }

        private bool HasPhysicalTiming => _injection == Injection.Physical || _injection == Injection.Combat
            || (_injection == Injection.None && _dodgeConfig != null);

        private float ReleaseWindow => _dodgeConfig != null ? _dodgeConfig.ButtonReleaseWindow : DodgeConfig.DefaultReleaseWindow;

        private float OffhandHoldThreshold => _combatConfig != null ? _combatConfig.OffhandHoldThreshold
            : CombatConfig.DefaultOffhandHoldThreshold;

        private void OnEnable()
        {
            EnableActions();
            ResetInputState();
        }

        private void OnDisable()
        {
            if (_listeningCombatEvents)
            {
                InputSystem.onEvent -= OnCombatDeviceEvent;
                _listeningCombatEvents = false;
            }

            if (_listening)
            {
                _listening = false;
                _map.actionTriggered -= OnActionChanged;
                _map.Disable();
            }

            RebuildBaseline();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (_attack != null || _injection == Injection.Combat)
            {
                ClearPendingEdges();
            }
        }

        private void OnDestroy()
        {
            if (_instance != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_instance);
                }
                else
                {
                    DestroyImmediate(_instance);
                }
            }
        }

        public CharacterControlInput Sample(float rawDt)
        {
            if (rawDt <= 0f)
            {
                Current = Current.WithoutEdges();
                return Current;
            }

            double frameStart = _rawClock;
            _rawClock += rawDt;
            int buttons = ReadButtons();
            if (_synchronizeOnSample || _overflow)
            {
                Rebase(buttons);
            }
            else
            {
                Observe(buttons);
                if (_overflow)
                {
                    Rebase(buttons);
                }
            }

            if (_trackingSprint)
            {
                _holdTime += rawDt;
            }

            ResetStage4Edges();
            int pressed = ReplayEdges(frameStart, out bool tap, out int lastSwitch);
            int held = _observed & ~_suppressed;
            bool sprintHeld = ((HasPhysicalTiming ? held : _observed) & Sprint) != 0;
            bool longPress = _trackingSprint && _holdTime > ReleaseWindow;
            bool run = HasPhysicalTiming ? longPress : sprintHeld;
            Vector2 axis = Vector2.ClampMagnitude(_injection == Injection.None ? ReadMove(_move) : _injected.MoveAxis, 1f);
            if (!HasPhysicalTiming && _dodgeConfig == null && run && axis.magnitude > _sprintThreshold)
            {
                _stealth = false;
            }

            Vector2 switchAxis = ReadSwitchAxis();
            if (_stage4Enabled)
            {
                SampleAimControls(switchAxis);
            }

            _suppressSwitchAxis &= switchAxis.sqrMagnitude > 0.35f * 0.35f;
            int switchHeld = (held & (Previous | Next)) >> 5;
            var combat = new CombatInputFrame(_attackPressId, (held & Attack) != 0, (held & Offhand) != 0, _blockHeld,
                (held & Parry) != 0, _combatKinds, _combatEdges.AsSpan(0, _combatEdgeCount));
            var stage4 = new Stage4InputFrame(_directStage4Held | _dpadStage4Held, _stage4Pressed, _stage4Released,
                _aimPressId, _itemPressId, _injectedAim, _runeSlot);
            Current = new CharacterControlInput(axis, run, _stealth, sprintHeld, tap, HasPhysicalTiming ? longPress : run,
                (pressed & Dodge) != 0, (pressed & Jump) != 0, (pressed & Lock) != 0,
                _suppressSwitchAxis ? Vector2.zero : switchAxis, lastSwitch, _rawClock, _holdTime, ReleaseWindow, switchHeld, combat, stage4);
            return Current;
        }

        public void ClearPendingEdges()
        {
            RebuildBaseline();
            _synchronizeOnSample = true;
        }

        public void ResetInputState()
        {
            _rawClock = 0d;
            _stealth = false;
            RebuildBaseline();
        }

        internal void RebuildBaseline()
        {
            Rebase(ReadButtons());
            var combat = new CombatInputFrame(_attackPressId, false, false, false, false, default, default);
            Current = new CharacterControlInput(default, false, false, false, false, false, false, false, false,
                default, 0, 0d, 0d, 0f, 0, combat);
        }

        internal void SetSprintThreshold(float threshold)
        {
            _sprintThreshold = threshold;
        }

        internal void ConfigureStage2Input(DodgeConfig dodgeConfig)
        {
            if (_dodgeConfig == dodgeConfig && (!isActiveAndEnabled || _listening || dodgeConfig == null))
            {
                return;
            }

            _dodgeConfig = dodgeConfig;
            if (isActiveAndEnabled)
            {
                EnableActions();
            }

            RebuildBaseline();
        }

        internal void ConfigureStage3Input(CombatConfig config)
        {
            _combatConfig = config;
            if (isActiveAndEnabled)
            {
                EnableActions();
            }

            RebuildBaseline();
        }

        internal void ConfigureStage4Input()
        {
            _stage4Enabled = true;
            if (isActiveAndEnabled)
            {
                EnableActions();
            }

            RebuildBaseline();
        }

        internal void InjectSnapshot(Vector2 axis, bool runHeld, bool crouchHeld)
        {
            BeginInjection(Injection.Semantic);
            _injected = new Stage2InputSnapshot(axis, runHeld, false, false, false, crouchHeld, Vector2.zero, 0);
            Observe(InjectedButtons());
        }

        internal void InjectSnapshot(in Stage2InputSnapshot snapshot)
        {
            BeginInjection(Injection.Physical);
            _injected = snapshot;
            Observe(InjectedButtons());
        }

        internal void InjectSnapshot(in Stage3InputSnapshot snapshot)
        {
            InjectCombat(snapshot, 0, Vector3.zero);
        }

        internal void InjectSnapshot(in Stage4InputSnapshot snapshot)
        {
            InjectCombat(snapshot.Stage3, snapshot.Held, snapshot.AimWorldDirection);
        }

        private void InjectCombat(in Stage3InputSnapshot snapshot, Stage4Buttons stage4, Vector3 aim)
        {
            BeginInjection(Injection.Combat);
            _injected = snapshot.Movement;
            _injectedStage4 = stage4;
            _injectedAim = aim;
            _injectedCombatButtons = (snapshot.AttackHeld ? Attack : 0) | (snapshot.OffhandHeld ? Offhand : 0)
                | (snapshot.DedicatedParryHeld ? Parry : 0);
            Observe(InjectedButtons());
        }

        internal void ReleaseInjectedSnapshot()
        {
            _injection = Injection.None;
            _injectedStage4 = 0;
            _injectedAim = Vector3.zero;
            ResetInputState();
        }

        internal void ConsumeSprintStealthCancel()
        {
            _stealth = false;
            Current = Current.WithoutStealth();
        }

        internal static Vector2 ReadMove(InputAction move)
        {
            if (move == null)
            {
                return Vector2.zero;
            }

            // 摇杆读取未处理值，低端门槛统一交给 MovementConfig。
            Vector2 axis = move.activeControl is StickControl ? Vector2.zero : move.ReadValue<Vector2>();
            foreach (InputControl control in move.controls)
            {
                if (control is StickControl stick)
                {
                    Vector2 raw = stick.ReadUnprocessedValue();
                    if (raw.sqrMagnitude > axis.sqrMagnitude)
                    {
                        axis = raw;
                    }
                }
            }

            return axis;
        }

        private void EnableActions()
        {
            if (_instance == null)
            {
                InputActionAsset source = _actions != null ? _actions : InputSystem.actions;
                if (source == null)
                {
                    return;
                }

                _instance = Instantiate(source);
                _map = _instance.FindActionMap("Player", true);
                _move = _map.FindAction("Move", true);
                _sprint = _map.FindAction("Sprint", true);
                _crouch = _map.FindAction("Crouch", true);
            }

            if (_dodgeConfig != null && _dodge == null)
            {
                _map.Disable();
                BindStage2Actions();
            }

            if (_attack == null && (_combatConfig != null || _map.FindAction("Offhand") != null || _map.FindAction("Parry") != null))
            {
                _map.Disable();
                _attack = BindCombatButton("Attack", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
                _offhand = BindCombatButton("Offhand", "<Mouse>/rightButton", "<Gamepad>/leftShoulder");
                _parry = BindCombatButton("Parry", "<Keyboard>/f", "<Gamepad>/leftTrigger");
            }

            if ((_attack != null || _stage4Enabled) && !_listeningCombatEvents)
            {
                InputSystem.onEvent += OnCombatDeviceEvent;
                _listeningCombatEvents = true;
            }

            if (!_listening)
            {
                _map.actionTriggered += OnActionChanged;
                _listening = true;
            }

            if (_stage4Enabled)
            {
                for (int index = 0; index < _stage4Actions.Length; index++)
                {
                    _stage4Actions[index] = _map.FindAction(Stage4ActionNames[index]);
                }

                _runeModifier = _map.FindAction("RuneModifier");
            }

            _map.Enable();
        }

        private InputAction BindCombatButton(string name, string desktopBinding, string gamepadBinding)
        {
            InputAction action = _map.FindAction(name);
            if (action == null)
            {
                action = _map.AddAction(name, InputActionType.Button, desktopBinding);
                action.AddBinding(gamepadBinding);
            }

            return action;
        }

        private void BindStage2Actions()
        {
            _dodge = _map.FindAction("Dodge") ?? _map.AddAction("Dodge", InputActionType.Button);
            _jump = _map.FindAction("Jump", true);
            _lock = _map.FindAction("LockTarget");
            if (_lock == null)
            {
                _lock = _map.AddAction("LockTarget", InputActionType.Button, "<Keyboard>/tab");
                _lock.AddBinding("<Gamepad>/rightStickPress");
            }

            _switchAxis = _map.FindAction("TargetSwitchAxis") ?? _map.AddAction("TargetSwitchAxis", InputActionType.Value, "<Gamepad>/rightStick");
            _previous = _map.FindAction("Previous", true);
            _next = _map.FindAction("Next", true);
        }

        private void BeginInjection(Injection kind)
        {
            if (_injection != kind)
            {
                _injection = kind;
                _injected = default;
                _injectedCombatButtons = 0;
                _injectedStage4 = 0;
                _injectedAim = Vector3.zero;
                Rebase(0);
            }
        }

        private void Rebase(int buttons)
        {
            _observed = buttons;
            _suppressed = buttons;
            _runeModifierHeld = (buttons & RuneModifierBit) != 0;
            _runeDpad = 0;
            _directStage4Held = _dpadStage4Held = 0;
            ResetStage4Edges();
            _trackingOffhand = false;
            _blockHeld = false;
            _combatKinds = default;
            _combatEdgeCount = 0;
            _edgeCount = 0;
            _overflow = false;
            _synchronizeOnSample = false;
            _suppressSwitchAxis = ReadSwitchAxis().sqrMagnitude > 0.35f * 0.35f;
            _trackingSprint = false;
            _holdTime = 0d;
        }

        private void OnActionChanged(InputAction.CallbackContext context)
        {
            if (_injection != Injection.None || !(context.performed || context.canceled))
            {
                return;
            }

            InputAction action = context.action;
            if (_stage4Enabled && (action == _runeModifier || Array.IndexOf(_stage4Actions, action) >= 0))
            {
                Observe((_observed & ~Stage4Mask) | ReadStage4Buttons(), context.time);
                return;
            }

            int bit;
            if (action == _sprint || action == _crouch)
            {
                bit = action == _sprint ? Sprint : Crouch;
            }
            else if (_dodgeConfig == null)
            {
                return;
            }
            else if (action == _dodge)
            {
                if (OwnsControl(_sprint, context.control))
                {
                    return;
                }

                bit = Dodge;
            }
            else
            {
                bit = action == _jump ? Jump : action == _lock ? Lock : action == _previous ? Previous : action == _next ? Next : 0;
            }

            if (bit != 0)
            {
                Observe(context.performed ? _observed | bit : _observed & ~bit, context.time);
            }
        }

        private void OnCombatDeviceEvent(InputEventPtr inputEvent, InputDevice device)
        {
            if (_injection != Injection.None || !_map.enabled || (!inputEvent.IsA<StateEvent>() && !inputEvent.IsA<DeltaStateEvent>()))
            {
                return;
            }

            // 动作仲裁可能将独立按键藏在更强的同绑控件后。逐物理事件读按钮，并在此确定副手所有权。
            int buttons = _observed & ~(Attack | Offhand | Parry);
            buttons |= ReadEventButton(_attack, device, inputEvent) ? Attack : 0;
            buttons |= ReadEventButton(_offhand, device, inputEvent) ? Offhand : 0;
            buttons |= ReadEventButton(_parry, device, inputEvent, _offhand) ? Parry : 0;
            if (_stage4Enabled)
            {
                // 组合键和方向键从同一个硬件事件取状态，避免动作回调顺序拆开组合输入。
                buttons = (buttons & ~Stage4Mask) | ReadStage4Buttons(device, inputEvent);
            }

            Observe(buttons, inputEvent.time);
        }

        private static bool ReadEventButton(InputAction action, InputDevice device, InputEventPtr inputEvent,
            InputAction excluded = null)
        {
            if (action == null)
            {
                return false;
            }

            foreach (InputControl control in action.controls)
            {
                if (!(control is ButtonControl button) || (excluded != null && OwnsControl(excluded, button)))
                {
                    continue;
                }

                if (IsButtonPressed(button, device, inputEvent))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsButtonPressed(ButtonControl button, InputDevice device, InputEventPtr inputEvent)
        {
            if (button.device == device && button.ReadValueFromEvent(inputEvent, out float value))
            {
                return value >= button.pressPointOrDefault;
            }

            return button.device.added && button.isPressed;
        }

        private int ReadButtons()
        {
            if (_injection != Injection.None)
            {
                return InjectedButtons();
            }

            int buttons = (IsPressed(_sprint) ? Sprint : 0) | (IsPressed(_crouch) ? Crouch : 0);
            if (_dodgeConfig != null)
            {
                buttons |= (IsPressed(_dodge, _sprint) ? Dodge : 0) | (IsPressed(_jump) ? Jump : 0)
                    | (IsPressed(_lock) ? Lock : 0);
                if (!_stage4Enabled)
                {
                    buttons |= (IsPressed(_previous) ? Previous : 0) | (IsPressed(_next) ? Next : 0);
                }
            }

            if (_attack != null)
            {
                buttons |= (IsPressed(_attack) ? Attack : 0) | (IsPressed(_offhand) ? Offhand : 0)
                    | (IsPressed(_parry, _offhand) ? Parry : 0);
            }

            return _stage4Enabled ? buttons | ReadStage4Buttons() : buttons;
        }

        private int ReadStage4Buttons(InputDevice device = null, InputEventPtr inputEvent = default)
        {
            int buttons = ReadEventButton(_runeModifier, device, inputEvent) ? RuneModifierBit : 0;
            for (int index = 0; index < _stage4Actions.Length; index++)
            {
                InputAction action = _stage4Actions[index];
                if (action == null)
                {
                    continue;
                }

                foreach (InputControl control in action.controls)
                {
                    if (control is ButtonControl button && IsButtonPressed(button, device, inputEvent))
                    {
                        buttons |= index < 4 && control.device is Gamepad ? DpadRight << index : 1 << (Stage4Shift + index);
                    }
                }
            }

            return buttons;
        }

        private int InjectedButtons()
        {
            return (_injected.SprintHeld ? Sprint : 0) | (_injected.DodgeHeld ? Dodge : 0)
                | (_injected.JumpHeld ? Jump : 0) | (_injected.LockHeld ? Lock : 0) | (_injected.CrouchHeld ? Crouch : 0)
                | (_stage4Enabled ? (int)_injectedStage4 << Stage4Shift : (_injected.TargetSwitchButtonMask & 3) << 5)
                | _injectedCombatButtons;
        }

        private Vector2 ReadSwitchAxis()
        {
            return _injection == Injection.None ? _switchAxis?.ReadValue<Vector2>() ?? Vector2.zero : _injected.TargetSwitchAxis;
        }

        private static bool IsPressed(InputAction action, InputAction excluded = null)
        {
            if (action == null)
            {
                return false;
            }

            foreach (InputControl control in action.controls)
            {
                if (control is ButtonControl button && button.device.added && button.isPressed
                    && (excluded == null || !OwnsControl(excluded, control)))
                {
                    return true;
                }
            }

            InputControl active = action.activeControl;
            return active?.device.added != false && action.IsPressed() && (excluded == null || !OwnsControl(excluded, active));
        }

        private static bool OwnsControl(InputAction action, InputControl control)
        {
            foreach (InputControl candidate in action.controls)
            {
                if (candidate == control)
                {
                    return true;
                }
            }

            return false;
        }

        private void Observe(int buttons, double eventTime = double.NaN)
        {
            int changed = buttons ^ _observed;
            _observed = buttons;
            for (int bit = Sprint; changed != 0 && bit <= DpadUp; bit <<= 1)
            {
                if ((changed & bit) == 0)
                {
                    continue;
                }

                changed &= ~bit;
                if (_overflow || _synchronizeOnSample)
                {
                    continue;
                }

                if (_edgeCount == _edges.Length)
                {
                    _overflow = true;
                    EdgeOverflowCount++;
                    _edgeCount = 0;
                    return;
                }

                _edgeTimes[_edgeCount] = eventTime;
                _edges[_edgeCount++] = (buttons & bit) != 0 ? bit : -bit;
            }
        }

        private int ReplayEdges(double frameStart, out bool tap, out int lastSwitch)
        {
            _combatKinds = default;
            _combatEdgeCount = 0;
            double hardwareNow = _listeningCombatEvents && _injection == Injection.None ? InputState.currentTime : 0d;
            double previousTime = frameStart;
            tap = false;
            lastSwitch = 0;
            int pressed = 0;
            for (int index = 0; index < _edgeCount; index++)
            {
                int edge = _edges[index];
                int bit = Mathf.Abs(edge);
                if (bit >= (1 << Stage4Shift))
                {
                    if (bit == RuneModifierBit || (_suppressed & bit) == 0)
                    {
                        ReplayStage4Edge(bit, edge > 0);
                    }
                }
                else if (bit >= Attack)
                {
                    double stamp = _edgeTimes[index];
                    double time = double.IsNaN(stamp) ? _rawClock : Math.Min(_rawClock, _rawClock + (stamp - hardwareNow));
                    previousTime = Math.Max(previousTime, time);
                    AdvanceOffhand(previousTime);
                    if ((_suppressed & bit) == 0)
                    {
                        ReplayCombatEdge(edge, previousTime);
                    }
                }

                if (edge < 0)
                {
                    _suppressed &= ~bit;
                    if (bit == Sprint)
                    {
                        tap |= _trackingSprint && _holdTime <= ReleaseWindow;
                        _trackingSprint = false;
                        _holdTime = 0d;
                    }
                }
                else if ((_suppressed & bit) == 0)
                {
                    pressed |= bit;
                    if (bit == Previous || bit == Next)
                    {
                        lastSwitch = bit == Previous ? 1 : 2;
                    }
                    else if (bit == Sprint)
                    {
                        _trackingSprint = HasPhysicalTiming;
                        _holdTime = 0d;
                    }
                    else if (bit == Crouch)
                    {
                        _stealth = !_stealth;
                    }
                }
            }

            AdvanceOffhand(_rawClock);
            _edgeCount = 0;
            return pressed;
        }

        private void SampleAimControls(Vector2 stick)
        {
            AimStick = _injection == Injection.None ? stick : Vector2.zero;
            var mouse = Mouse.current;
            HasAimScreenPoint = _injection == Injection.None && mouse != null
                && _stage4Actions[5]?.activeControl?.device is not Gamepad && _attack?.activeControl?.device is not Gamepad;
            AimScreenPoint = HasAimScreenPoint ? mouse.position.ReadValue() : Vector2.zero;
        }

        private void ResetStage4Edges()
        {
            _stage4Pressed = _stage4Released = 0;
            _runeSlot = -1;
        }

        private void ReplayStage4Edge(int bit, bool down)
        {
            if (bit == RuneModifierBit)
            {
                _runeModifierHeld = down;
                return;
            }

            Stage4Buttons old = _directStage4Held | _dpadStage4Held;
            if (bit >= DpadRight)
            {
                Stage4Buttons button = ResolveDpad(bit, down);
                _dpadStage4Held = down ? _dpadStage4Held | button : _dpadStage4Held & ~button;
            }
            else
            {
                var button = (Stage4Buttons)(bit >> Stage4Shift);
                _directStage4Held = down ? _directStage4Held | button : _directStage4Held & ~button;
            }

            Stage4Buttons current = _directStage4Held | _dpadStage4Held;
            Stage4Buttons pressed = current & ~old;
            _stage4Pressed |= pressed;
            _stage4Released |= old & ~current;
            if ((pressed & Stage4Buttons.Aim) != 0)
            {
                _aimPressId++;
            }

            if ((pressed & Stage4Buttons.UseQuick) != 0)
            {
                _itemPressId++;
            }

            if ((pressed & RuneButtons) != 0)
            {
                for (int index = 0; index < 4; index++)
                {
                    if ((pressed & (Stage4Buttons)((int)Stage4Buttons.Rune0 << index)) != 0)
                    {
                        _runeSlot = index;
                    }
                }
            }
        }

        private Stage4Buttons ResolveDpad(int bit, bool down)
        {
            if (down && _runeModifierHeld)
            {
                _runeDpad |= bit;
            }

            bool rune = (_runeDpad & bit) != 0;
            if (!down)
            {
                _runeDpad &= ~bit;
            }

            return bit switch
            {
                DpadRight => rune ? Stage4Buttons.Rune1 : Stage4Buttons.CycleRight,
                DpadLeft => rune ? Stage4Buttons.Rune0 : Stage4Buttons.CycleLeft,
                DpadDown => rune ? Stage4Buttons.Rune3 : Stage4Buttons.UseFood,
                _ => rune ? Stage4Buttons.Rune2 : Stage4Buttons.UseQuick
            };
        }

        private void AdvanceOffhand(double time)
        {
            double boundary = _offhandDownTime + OffhandHoldThreshold;
            if (_trackingOffhand && !_blockHeld && time > boundary)
            {
                _blockHeld = true;
                AddCombatEdge(EdgeKind.BlockPressed, boundary);
            }
        }

        private void ReplayCombatEdge(int edge, double time)
        {
            EdgeKind kind;
            switch (edge)
            {
                case Attack:
                    _attackPressId = checked(_attackPressId + 1);
                    kind = EdgeKind.AttackPressed;
                    break;
                case -Attack:
                    kind = EdgeKind.AttackReleased;
                    break;
                case Offhand:
                    _trackingOffhand = true;
                    _offhandDownTime = time;
                    kind = EdgeKind.OffhandPressed;
                    break;
                case -Offhand:
                    kind = EdgeKind.OffhandReleased;
                    if (_trackingOffhand)
                    {
                        kind |= _blockHeld ? EdgeKind.BlockReleased : EdgeKind.ParryPressed;
                    }

                    _trackingOffhand = false;
                    _blockHeld = false;
                    break;
                case Parry:
                    kind = EdgeKind.DedicatedParryPressed | EdgeKind.ParryPressed;
                    break;
                default:
                    kind = EdgeKind.DedicatedParryReleased;
                    break;
            }

            AddCombatEdge(kind, time);
        }

        private void AddCombatEdge(EdgeKind kind, double time)
        {
            _combatKinds |= kind;
            _combatEdges[_combatEdgeCount] = new CombatInputFrame.Edge(kind, _attackPressId, time, _combatEdgeCount);
            _combatEdgeCount++;
        }

        private enum Injection
        {
            None,
            Semantic,
            Physical,
            Combat
        }
    }
}
