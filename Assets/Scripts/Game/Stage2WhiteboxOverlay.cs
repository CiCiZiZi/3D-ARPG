using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Characters.Movement;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage2WhiteboxOverlay : MonoBehaviour
    {
        private const float StationRange = 12f;

        private const float Margin = 14f;

        private const float Row = 19f;

        private const float StatusWidth = 312f;

        private static readonly Color Panel = new Color(0.035f, 0.065f, 0.085f, 0.92f);

        private static readonly Color Accent = new Color(0.60f, 0.92f, 0.79f);

        private static readonly Color Muted = new Color(0.74f, 0.82f, 0.85f);

        private static readonly string[] Weights = Enum.GetNames(typeof(WeightClass));

        private static readonly string[] Gaits = Enum.GetNames(typeof(Gait));

        private static readonly string[] Modes = Enum.GetNames(typeof(LocomotionMode));

        private static readonly string[] Variants = Enum.GetNames(typeof(DodgeVariant));

        private static readonly string[] Kinds = Enum.GetNames(typeof(ActionRequestKind));

        private static readonly string[] Bands = Enum.GetNames(typeof(FallBand));

        private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        private static readonly string[] GapNames = { "前方有地", "仅缺地", "第一盒阻挡", "第二盒阻挡" };

        [Header("阶段 2 白模")]
        [SerializeField] private Character _hero;

        [SerializeField] private Camera _camera;

        [SerializeField] private Stage2GapTestStation _gapStation;

        [SerializeField] private Vector3 _spawnLocalPosition;

        [SerializeField] private Stage1TestStationMarker[] _stations;

        [SerializeField] private Font _font;

        private readonly byte[] _digits = new byte[20];

        private readonly GUIContent _measure = new GUIContent();

        private CharacterMotorComponent _motor;

        private bool _visible = true;

        private bool? _requestedCombat;

        private bool _hasLanding;

        private LandingSample _landing;

        private ITargetable _previousHard;

        private ITargetable _previousSoft;

        private string _hardCaption;

        private string _softCaption;

        private GUIStyle _heading;

        private GUIStyle _section;

        private GUIStyle _label;

        private GUIStyle _value;

        private GUIStyle _paragraph;

        internal bool Visible => _visible;

        internal bool HasLanding => _hasLanding;

        internal LandingSample LastLanding => _landing;

        private void OnEnable()
        {
            if (_hero != null)
            {
                _motor = _hero.GetComponent<CharacterMotorComponent>();
                _motor.Landed += RememberLanding;
                InputSystem.onAfterUpdate += ReadShortcuts;
            }
        }

        private void OnDisable()
        {
            InputSystem.onAfterUpdate -= ReadShortcuts;
            if (_motor != null)
            {
                _motor.Landed -= RememberLanding;
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !_visible || _motor == null || !_motor.IsInitialized || _camera == null)
            {
                return;
            }

            if (_heading == null)
            {
                CreateStyles();
            }

            Rect viewport = _camera.pixelRect;
            float scale = Mathf.Min(1.5f, Mathf.Min(viewport.width / 1060f, viewport.height / 630f));
            if (scale <= 0f)
            {
                return;
            }

            Matrix4x4 previous = GUI.matrix;
            Vector3 origin = new Vector3(viewport.x, Screen.height - viewport.yMax, 0f);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
            try
            {
                DrawStatus();
                DrawControls(viewport.height / scale);
                Stage1TestStationMarker nearest = FindNearestStation(_hero.transform.position);
                if (nearest != null)
                {
                    DrawCard(nearest, viewport.width / scale);
                }
            }
            finally
            {
                GUI.matrix = previous;
            }
        }

        internal Stage1TestStationMarker FindNearestStation(Vector3 position)
        {
            Stage1TestStationMarker best = null;
            float bestSquared = StationRange * StationRange;
            foreach (Stage1TestStationMarker station in _stations)
            {
                if (station != null && station.isActiveAndEnabled)
                {
                    float squared = (station.transform.position - position).sqrMagnitude;
                    if (squared <= bestSquared)
                    {
                        bestSquared = squared;
                        best = station;
                    }
                }
            }

            return best;
        }

        private void RememberLanding(LandingSample sample)
        {
            _landing = sample;
            _hasLanding = true;
        }

        private void ReadShortcuts()
        {
            InputUpdateType update = InputState.currentUpdateType;
            Keyboard keys = Keyboard.current;
            if (keys == null || !_motor.IsInitialized || (update != InputUpdateType.Dynamic
                && update != InputUpdateType.Fixed && update != InputUpdateType.Manual))
            {
                return;
            }

            if (keys.f1Key.wasPressedThisFrame)
            {
                _visible = !_visible;
            }

            if (keys.f2Key.wasPressedThisFrame)
            {
                WeightClass current = _hero.WeightClass;
                _hero.SetWeightClassOverride(current == WeightClass.Encumbered ? WeightClass.Fast : current + 1);
            }

            if (keys.f3Key.wasPressedThisFrame)
            {
                _hero.Stamina.SetInfiniteStamina(!_hero.Stamina.InfiniteStamina);
            }

            if (keys.f4Key.wasPressedThisFrame)
            {
                _requestedCombat = !_requestedCombat.HasValue ? true : (_requestedCombat.Value ? false : (bool?)null);
                _hero.Stamina.SetCombatOverride(_requestedCombat);
            }

            if (keys.f5Key.wasPressedThisFrame)
            {
                Stage2GapTestStation.Condition current = _gapStation.Current;
                _gapStation.SetCondition(current == Stage2GapTestStation.Condition.FarBox
                    ? Stage2GapTestStation.Condition.GroundAhead : current + 1);
            }

            if (keys.f6Key.wasPressedThisFrame)
            {
                _motor.Teleport(transform.TransformPoint(_spawnLocalPosition));
                _hero.ResetCharacter();
                _hasLanding = false;
                _landing = default;
            }

            if (keys.f7Key.wasPressedThisFrame)
            {
                _hero.HandleDied();
            }
        }

        private void CreateStyles()
        {
            _heading = Style(17, FontStyle.Bold, Color.white);
            _section = Style(13, FontStyle.Bold, Accent);
            _label = Style(14, FontStyle.Normal, Muted);
            _value = Style(14, FontStyle.Normal, Color.white);
            _paragraph = Style(15, FontStyle.Normal, Color.white);
            _paragraph.wordWrap = true;
        }

        private GUIStyle Style(int size, FontStyle weight, Color color)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.font = _font;
            style.fontSize = size;
            style.fontStyle = weight;
            style.normal.textColor = color;
            style.alignment = TextAnchor.MiddleLeft;
            style.clipping = TextClipping.Clip;
            style.padding = new RectOffset(0, 0, 0, 0);
            return style;
        }

        private void DrawStatus()
        {
            const float X = Margin * 2f;
            const float ValueX = X + 104f;
            float y = Margin + 9f;
            Fill(new Rect(Margin, Margin, StatusWidth, 365f), Panel);
            Text(X, y, 170f, "角色状态", _heading);
            Text(ValueX + 54f, y, 100f, _hero.IsAlive ? "存活" : "死亡 · F6 复位", _section);
            y += 28f;
            CharacterStaminaComponent stamina = _hero.Stamina;
            Text(ValueX, Label(ref y, "负重"), 170f, Weights[(int)_hero.WeightClass], _value);
            Pair(ValueX, Label(ref y, "耐力 / 上限"), stamina.CurrentStamina, stamina.MaxStamina, 2, " SP");
            Pair(ValueX, Label(ref y, "普通 / 动作冻结"), stamina.GeneralFreeze, stamina.ActionFreeze, 3, " s");
            Text(ValueX, Label(ref y, "冲刺锁存 / 无限"), 180f, Flags(stamina.DisableRun, stamina.InfiniteStamina), _value);
            float row = Label(ref y, "当前战斗态");
            Text(ValueX, row, 28f, Flag(stamina.IsInCombat), _value);
            Text(ValueX + 33f, row, 120f, !_requestedCombat.HasValue ? "自动" : (_requestedCombat.Value ? "强制进战" : "强制脱战"), _label);
            Section(ref y, "动作与运动");
            ActionPresentationSnapshot action = _hero.Actions.GetPresentationSnapshot();
            row = Label(ref y, "动作 / 耗时");
            string actionName = !action.IsActive ? "空闲" : action.Variant == DodgeVariant.None ? Kinds[(int)action.Kind] : Variants[(int)action.Variant];
            Text(ValueX, row, 94f, actionName, _value);
            if (action.IsActive)
            {
                Text(Number(ValueX + 96f, row, action.Elapsed, 2), row, 22f, " s", _label);
            }

            row = Label(ref y, "执行序号 / 无敌");
            float end = Unsigned(ValueX, row, _hero.Actions.ActiveExecutionId, 0);
            Text(end + 10f, row, 64f, _hero.Actions.IsInvincible ? "无敌" : "普通", _value);
            row = Label(ref y, "步态 / 运动模式");
            Text(ValueX, row, 78f, Gaits[(int)_hero.Movement.Gait], _value);
            Text(ValueX + 83f, row, 90f, Modes[(int)_motor.Mode], _value);
            row = Label(ref y, "实支撑 / 实速");
            Text(ValueX, row, 28f, Flag(_motor.Supported), _value);
            Text(Number(ValueX + 33f, row, _motor.ActualVelocity.magnitude, 2), row, 48f, " m/s", _label);
            Section(ref y, "目标锁定 · 水平距离");
            DrawTarget(Label(ref y, "硬锁"), _hero.Targeting.HardTarget, ref _previousHard, ref _hardCaption);
            DrawTarget(Label(ref y, "软锁"), _hero.Targeting.SoftTarget, ref _previousSoft, ref _softCaption);
            Section(ref y, "最近一次着地");
            if (_hasLanding)
            {
                Pair(ValueX, Label(ref y, "几何 / 来源跌高"), _landing.GeometricDrop, _landing.SourceDrop, 2, " m");
                row = Label(ref y, "跌落档 / 轻重");
                Text(ValueX, row, 105f, Bands[(int)_landing.Band], _value);
                Text(ValueX + 106f, row, 65f, _landing.GeometricDrop > _hero.Actions.JumpConfig.FastJumpFallReactionHeight ? "Heavy" : "Light", _value);
            }
            else
            {
                Text(X, y, 250f, "尚无着地样本", _label);
            }
        }

        private void DrawTarget(float y, ITargetable target, ref ITargetable previous, ref string caption)
        {
            const float X = Margin * 2f + 55f;
            if (!ReferenceEquals(previous, target))
            {
                previous = target;
                if (target != null)
                {
                    string name = target is TargetableMarker marker ? marker.name : target.AimPoint.name;
                    caption = $"{name}  #{target.StableId}";
                }
            }

            Text(X, y, 155f, target == null ? "无" : caption, _value);
            if (target != null)
            {
                Vector3 offset = target.AimPoint.position - _motor.FootPosition;
                offset.y = 0f;
                Text(Number(X + 157f, y, offset.magnitude, 1), y, 25f, " m", _label);
            }
        }

        private void DrawControls(float height)
        {
            const float Width = 354f;
            const float Height = 151f;
            float x = Margin * 2f;
            float y = height - Margin - Height + 9f;
            Fill(new Rect(Margin, height - Margin - Height, Width, Height), Panel);
            Text(x, y, 220f, "操作与调试", _heading);
            Text(x + 224f, y, 100f, "F1  显示 / 隐藏", _section);
            y += 26f;
            Text(x, y, 330f, "WASD 移动     Shift 短按闪避 / 长按冲刺", _value);
            y += Row;
            Text(x, y, 340f, _hero.Actions.JumpConfig.AllowManualJumpKey
                ? "C 潜行    Tab 硬锁    1 / 2 切锁    Space 调试跳"
                : "C 潜行    Tab 硬锁    1 / 2 切锁    Space 调试跳（关）", _value);
            y += Row + 4f;
            Text(x, y, 330f, "F2 负重     F3 无限耐力     F4 战斗态覆盖", _label);
            y += Row;
            Text(x, y, 116f, "F5 切换缺口", _label);
            Text(x + 116f, y, 180f, GapNames[(int)_gapStation.Current], _section);
            y += Row;
            Text(x, y, 330f, "F6 回到起点并复位       F7 测试死亡", _label);
        }

        private void DrawCard(Stage1TestStationMarker station, float width)
        {
            const float Width = 318f;
            const float Inner = Width - 2f * Margin;
            float left = width - Margin - Width;
            float x = left + Margin;
            float how = HeightOf(station.HowToTest, Inner);
            float expected = HeightOf(station.Expected, Inner);
            Rect card = new Rect(left, Margin, Width, 101f + how + expected);
            Fill(card, Panel);
            Fill(new Rect(left, Margin, 3f, card.height), Accent);
            float y = Margin + 9f;
            Text(x, y, 40f, station.Code, _section);
            Text(x + 44f, y, Inner - 44f, station.Title, _heading);
            y += 30f;
            Text(x, y, Inner, "怎么测", _section);
            y += Row;
            GUI.Label(new Rect(x, y, Inner, how), station.HowToTest, _paragraph);
            y += how + 8f;
            Text(x, y, Inner, "预期效果", _section);
            y += Row;
            GUI.Label(new Rect(x, y, Inner, expected), station.Expected, _paragraph);
        }

        private float HeightOf(string text, float width)
        {
            _measure.text = text;
            return Mathf.Ceil(_paragraph.CalcHeight(_measure, width));
        }

        private float Label(ref float y, string label)
        {
            float at = y;
            Text(Margin * 2f, at, 103f, label, _label);
            y += Row;
            return at;
        }

        private void Section(ref float y, string title)
        {
            y += 4f;
            Text(Margin * 2f, y, 260f, title, _section);
            y += Row;
        }

        private void Pair(float x, float y, float first, float second, int places, string unit)
        {
            float end = Number(x, y, first, places);
            Text(end + 3f, y, 12f, "/", _label);
            end = Number(end + 17f, y, second, places);
            Text(end + 2f, y, 45f, unit, _label);
        }

        private float Number(float x, float y, float value, int places)
        {
            double factor = places == 3 ? 1000d : (places == 2 ? 100d : 10d);
            ulong magnitude = (ulong)Math.Round(Math.Abs((double)value) * factor);
            if (value < 0f && magnitude != 0)
            {
                Text(x, y, 10f, "−", _value);
                x += 9f;
            }

            return Unsigned(x, y, magnitude, places);
        }

        private float Unsigned(float x, float y, ulong value, int places)
        {
            // 重用数字缓冲，连续变化的时钟与速度无需逐帧构造格式化字符串。
            int count = 0;
            do
            {
                _digits[count++] = (byte)(value % 10);
                value /= 10;
            }
            while (value != 0 || count <= places);

            for (int index = count - 1; index >= 0; index--)
            {
                if (index == places - 1)
                {
                    Text(x, y, 7f, ".", _value);
                    x += 5f;
                }

                Text(x, y, 11f, Digits[_digits[index]], _value);
                x += 9f;
            }

            return x;
        }

        private static string Flag(bool flag) => flag ? "是" : "否";

        private static string Flags(bool first, bool second)
        {
            return first ? (second ? "是 / 是" : "是 / 否") : (second ? "否 / 是" : "否 / 否");
        }

        private static void Text(float x, float y, float width, string text, GUIStyle style)
        {
            GUI.Label(new Rect(x, y, width, 21f), text, style);
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
