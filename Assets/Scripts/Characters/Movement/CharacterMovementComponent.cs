using System;
using System.Collections.Generic;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Stats;

namespace Game.Characters.Movement
{
    [DisallowMultipleComponent]
    public sealed class CharacterMovementComponent : CharacterComponentBase
    {
        private const float TargetEpsilon = 656f / 65536f;

        private const float SmallVelocitySquared = 655f / 65536f;

        [Header("移动配置")]
        [SerializeField] private MovementConfig _config;

        // 速度倍率管理
        private readonly Dictionary<int, float> _speedMultipliers = new Dictionary<int, float>(4);

        private float _sourceMultiplier = 1f;

        private int _actionSpeedSource;

        private float _actionSpeedMultiplier = 1f;

        private float _movementWeightMultiplier = 1f;

        private bool _normalLoad = true;

        private bool _hasVelocityOverride;

        private bool _previousStepOverridden;

        private Vector3 _overrideAverage;

        private Vector3 _overrideEnd;

        // 输入平滑管理
        private readonly List<InputSegment> _inputWindow = new List<InputSegment>(32);

        private int _firstSegment;

        private Vector3 _worldDirection; // 角色想要移动的世界方向

        private float _magnitude; // 输入力度

        private bool _sprintRequested; // 是否要求奔跑

        private bool _stealthRequested; //是否要求潜行

        private bool _blockMove; // 是否阻止本帧的普通水平移动。

        private float _maxSpeed = -1f; // 当前帧允许的最大移动速度。

        private Vector3 _extraDisplacement; // 额外位移。

        private Vector3 _previousVelocity; // 上一帧的水平移动速度。

        private Vector3 _planarVelocity; // 当前计算得到的水平移动速度。

        private float _directionDampVelocity; // 方向平滑算法使用的内部阻尼速度。

        private bool _turnThresholdHeld; // 用于记录特殊大角度转向阈值是否已经触发。

        // 对外提供的属性。
        public Vector3 PlanarVelocity => _planarVelocity; // 当前水平移动速度

        public float MovementWeightMultiplier => _movementWeightMultiplier; // 移动权重倍率

        public Gait Gait { get; private set; } // 当前移动类型。 枚举。Idle、SlowWalk、Walk、Run

        public bool IsStealth { get; private set; } // 当前是否处于潜行移动状态

        public TurnMatch TurnMatch { get; private set; } // 当前转向匹配结果

        public bool HasFacingOverride { get; private set; } // 是否存在强制朝向

        public Vector3 DesiredFacing { get; private set; } // 强制朝向的目标方向

        internal float GravityMultiplier { get; private set; } = 1f; // 重力倍率

        internal MovementConfig Config => _config; // 当前移动配置

        internal Vector3 MeanDesiredVelocity { get; private set; } //   平均后的期望速度

        internal Gait PreviousStepGait { get; private set; }

        internal bool SprintRequestedThisFrame => _sprintRequested;

        internal bool IsOrdinarySprintStep { get; private set; }

        private Vector3 StepStartVelocity => _previousStepOverridden ? Owner.Motor.PlanarActualVelocity : _planarVelocity;

        protected override void OnInitialize()
        {
            ResetComponent();
        }

        public override void ResetComponent()
        {
            BeginFrameIntent();
            _speedMultipliers.Clear();
            _sourceMultiplier = 1f;
            _movementWeightMultiplier = 1f;
            _normalLoad = true;
            _previousStepOverridden = false;
            _inputWindow.Clear();
            _firstSegment = 0;
            _previousVelocity = Vector3.zero;
            _planarVelocity = Vector3.zero;
            _directionDampVelocity = 0f;
            _turnThresholdHeld = false;
            MeanDesiredVelocity = Vector3.zero;
            Gait = Gait.Idle;
            ClearPreviousStepGait();
            IsStealth = false;
        }

        // 每一帧开始之前，先清空上一帧的临时移动要求。
        internal void BeginFrameIntent()
        {
            _worldDirection = Vector3.zero;
            _magnitude = 0f;
            _sprintRequested = false;
            _stealthRequested = false;
            _blockMove = false;
            _actionSpeedSource = 0;
            _actionSpeedMultiplier = 1f;
            _hasVelocityOverride = false;
            IsOrdinarySprintStep = false;
            _maxSpeed = -1f;
            _extraDisplacement = Vector3.zero;
            HasFacingOverride = false;
            DesiredFacing = Vector3.zero;
            GravityMultiplier = 1f;
            TurnMatch = default;
        }

        // 它负责接收玩家的移动意图。worldDirection : 世界坐标移动方向。 magnitude : 输入力度。 sprint 是否要求奔跑。stealth  是否要求潜行
        internal void SetMoveIntent(Vector3 worldDirection, float magnitude, bool sprint, bool stealth)
        {
            worldDirection.y = 0f;
            _worldDirection = worldDirection.normalized;
            _magnitude = worldDirection.sqrMagnitude <= 1e-8f ? 0f : Mathf.Clamp01(magnitude);
            _sprintRequested = sprint;
            _stealthRequested = stealth;
        }

        // 这个函数用于限制当前帧的最大移动速度。
        internal void SuppressSprintThisFrame() => _sprintRequested = false;

        internal void ClearAutonomousMotion()
        {
            _inputWindow.Clear();
            _firstSegment = 0;
            _previousStepOverridden = false;
            _previousVelocity = _planarVelocity = MeanDesiredVelocity = Vector3.zero;
            _directionDampVelocity = 0f;
            _turnThresholdHeld = false;
            Gait = PreviousStepGait = Gait.Idle;
        }

        internal void ClearStatusMotionIntents()
        {
            ClearAutonomousMotion();
            BlockMoveThisFrame();
            _hasVelocityOverride = false;
            _overrideAverage = _overrideEnd = _extraDisplacement = Vector3.zero;
            HasFacingOverride = false;
        }

        internal void SetActionSpeedMultiplierThisFrame(int sourceKey, float multiplier)
        {
            if (multiplier >= 0f && (multiplier != 1f || sourceKey == _actionSpeedSource))
            {
                _actionSpeedSource = sourceKey;
                _actionSpeedMultiplier = multiplier;
            }
        }

        internal void LimitSpeedThisFrame(float metresPerSecond)
        {
            if (metresPerSecond >= 0f && (_maxSpeed < 0f || metresPerSecond < _maxSpeed))
            {
                _maxSpeed = metresPerSecond;
            }
        }

        // 当前这一帧不进行移动的
        internal void BlockMoveThisFrame()
        {
            _blockMove = true;
        }

        // 指定当前帧角色应该朝向的方向。
        internal void SetFacingThisFrame(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            DesiredFacing = worldDirection.normalized;
            HasFacingOverride = DesiredFacing.sqrMagnitude > 0f;
        }

        // 添加额外位移。
        internal void AddDisplacementThisFrame(Vector3 worldDelta)
        {
            _extraDisplacement += worldDelta;
        }

        internal void SetOverrideVelocityThisFrame(Vector3 averageVelocityXZ, Vector3 endVelocityXZ)
        {
            _overrideAverage = new Vector3(averageVelocityXZ.x, 0f, averageVelocityXZ.z);
            _overrideEnd = new Vector3(endVelocityXZ.x, 0f, endVelocityXZ.z);
            _hasVelocityOverride = true;
        }

        internal void ApplyWeightClass(float speedMultiplier, bool normalLoad)
        {
            _movementWeightMultiplier = speedMultiplier;
            _normalLoad = normalLoad;
        }

        // 添加或者修改某个来源的速度倍率。
        internal void SetSpeedMultiplier(int sourceKey, float multiplier)
        {
            if (multiplier >= 0f)
            {
                _speedMultipliers[sourceKey] = multiplier;
                RecalculateSourceMultiplier();
            }
        }

        // 移除某个来源的速度倍率。
        internal void RemoveSpeedMultiplier(int sourceKey)
        {
            if (_speedMultipliers.Remove(sourceKey))
            {
                RecalculateSourceMultiplier();
            }
        }

        internal void ClearPreviousStepGait()
        {
            PreviousStepGait = Gait.Idle;
        }

        internal Vector3 PreviewAutonomousFacingDirection(float simDt)
        {
            if (simDt <= 0f || (Owner.Combat != null && !Owner.IsAlive))
            {
                return Vector3.zero;
            }

            if (HasFacingOverride)
            {
                return DesiredFacing;
            }

            if (_hasVelocityOverride)
            {
                return _overrideEnd;
            }

            Vector3 desired = GetRawDesiredVelocity(out Gait gait, out _);
            if (_blockMove)
            {
                return gait != Gait.Idle ? _worldDirection : Vector3.zero;
            }

            if (_config.UseInputAveraging)
            {
                InputSegment newest = BuildInputSegment(desired, simDt, out int index);
                desired = ReadInputWindow(in newest, index, out _, out _);
            }

            float dampVelocity = _directionDampVelocity;
            return SolveVelocity(StepStartVelocity, desired, simDt, Owner.Motor.IsSourceFalling, ref dampVelocity);
        }

        internal void Tick(float simDt)
        {
            IsOrdinarySprintStep = false;
            if (simDt <= 0f)
            {
                _hasVelocityOverride = false;
                _extraDisplacement = Vector3.zero;
                return;
            }

            if (Owner.Combat != null && !Owner.IsAlive)
            {
                ClearAutonomousMotion();
                Owner.Motor.Submit(default);
                return;
            }

            if (Owner.Simulation != null && Owner.Combat != null)
            {
                _extraDisplacement += Owner.Simulation.Separation(Owner);
            }

            _previousVelocity = StepStartVelocity;
            Vector3 rawDesired = GetRawDesiredVelocity(out Gait gait, out bool stealth);
            Gait = gait;
            IsStealth = stealth;
            CommitBlockedFacing(gait);
            MeanDesiredVelocity = SampleInputWindow(rawDesired, simDt);
            Vector3 displacement;
            if (_hasVelocityOverride)
            {
                _planarVelocity = _overrideEnd;
                displacement = _overrideAverage * simDt;
                _directionDampVelocity = 0f;
                _turnThresholdHeld = false;
                TurnMatch = default;
            }
            else
            {
                bool falling = Owner.Motor.IsSourceFalling;
                UpdateTurnMatch(rawDesired, falling);
                _planarVelocity = SolveVelocity(_previousVelocity, MeanDesiredVelocity, simDt, falling, ref _directionDampVelocity);
                displacement = _blockMove ? Vector3.zero : (_previousVelocity + _planarVelocity) * (0.5f * simDt);
                IsOrdinarySprintStep = !_blockMove && Gait == Gait.Run && Owner.Motor.Supported
                    && Owner.Motor.Mode == LocomotionMode.Grounded;
            }

            PreviousStepGait = Gait;
            _previousStepOverridden = _hasVelocityOverride;
            _hasVelocityOverride = false;
            var step = new MotionStep(_planarVelocity, displacement, _extraDisplacement, !_previousStepOverridden && !_blockMove);
            _extraDisplacement = Vector3.zero;
            Owner.Motor.Submit(in step);
        }

        // 计算角色在空中移动时，应该使用多大的水平减速倍率。 这个是没有看懂的。
        internal static float EvaluateAirDeceleration(ReadOnlySpan<Vector2> keys, float speedSquared)
        {
            // 检查传入的减速曲线数据是否为空
            if (keys.IsEmpty)
            {
                return 0f;
            }

            if (speedSquared <= keys[0].x) // 判断当前速度平方是否小于或等于第一个采样点的X值
            {
                return keys[0].y;
            }

            for (int index = 1; index < keys.Length; index++)// // 从第二个采样点开始，依次遍历后面的采样点
            {
                Vector2 right = keys[index]; // 获取当前采样点，作为插值区间的右侧点
                if (speedSquared <= right.x) // 判断当前速度平方是否已经进入当前采样点的范围
                {
                    Vector2 left = keys[index - 1];
                    float fraction = (speedSquared - left.x) / (right.x - left.x);
                    return left.y + (right.y - left.y) * fraction;
                }
            }

            return keys[keys.Length - 1].y;
        }

        private void RecalculateSourceMultiplier()
        {
            _sourceMultiplier = 1f; // 将最终速度倍率重置为1，准备重新计算
            foreach (KeyValuePair<int, float> source in _speedMultipliers)
            {
                _sourceMultiplier *= source.Value; // 将当前来源的倍率乘入最终速度倍率
            }
        }

        private Vector3 GetRawDesiredVelocity(out Gait gait, out bool stealth)
        {
            float speed;
            if (_magnitude > _config.WalkRunInputThreshold)
            {
                gait = _sprintRequested ? Gait.Run : Gait.Walk;
                float walk = _normalLoad ? _config.WalkSpeed : _config.SlowWalkSpeed;
                float run = _normalLoad ? _config.RunSpeed : _config.WalkSpeed;
                speed = _sprintRequested ? run : walk;
            }
            else if (_magnitude > _config.SlowWalkInputThreshold)
            {
                gait = Gait.SlowWalk;
                speed = _config.SlowWalkSpeed;
            }
            else
            {
                gait = Gait.Idle;
                speed = 0f;
            }

            stealth = _stealthRequested && gait != Gait.Run;
            if (_blockMove)
            {
                return Vector3.zero;
            }

            if (stealth)
            {
                speed *= _config.StealthSpeedMultiplier;
            }

            float statMultiplier = Owner?.Stats?.GetStat(StatType.MovementSpeed) ?? 1f;
            return _worldDirection * (speed * _movementWeightMultiplier * _sourceMultiplier * statMultiplier * _actionSpeedMultiplier);
        }

        private void CommitBlockedFacing(Gait gait)
        {
            if (!_blockMove || HasFacingOverride || (Owner.Combat != null && _hasVelocityOverride))
            {
                return;
            }

            if (gait != Gait.Idle)
            {
                SetFacingThisFrame(_worldDirection);
            }
            else if (Owner.Combat != null)
            {
                // 禁移且无方向输入时，余速只参与减速，不驱动自主转身。
                DesiredFacing = Vector3.zero;
                HasFacingOverride = true;
            }
        }

        private Vector3 SampleInputWindow(Vector3 value, float dt)
        {
            if (!_config.UseInputAveraging)
            {
                _inputWindow.Clear();
                _firstSegment = 0;
                return value;
            }

            InputSegment newest = BuildInputSegment(value, dt, out int index);
            Vector3 mean = ReadInputWindow(in newest, index, out int first, out InputSegment oldest);
            if (index == _inputWindow.Count)
            {
                if (_firstSegment > 0 && _inputWindow.Count == _inputWindow.Capacity)
                {
                    _inputWindow.RemoveRange(0, _firstSegment);
                    first -= _firstSegment;
                }

                _inputWindow.Add(newest);
            }
            else
            {
                _inputWindow[index] = newest;
            }

            _firstSegment = first;
            _inputWindow[first] = oldest;
            return mean;
        }

        private InputSegment BuildInputSegment(Vector3 value, float dt, out int index)
        {
            index = _inputWindow.Count;
            double duration = dt;
            if (index > _firstSegment && _inputWindow[index - 1].Value.Equals(value))
            {
                index--;
                duration += _inputWindow[index].Duration;
            }

            return new InputSegment(value, Math.Min(_config.InputWindowSeconds, duration));
        }

        private Vector3 ReadInputWindow(in InputSegment newest, int index, out int first, out InputSegment oldest)
        {
            // A 和 B1 都把本步视为窗口末段。历史不足按零填充，只有 B1 提交裁剪后的首段。
            double window = _config.InputWindowSeconds;
            double remaining = window - newest.Duration;
            double sumX = newest.Value.x * newest.Duration;
            double sumZ = newest.Value.z * newest.Duration;
            first = index;
            oldest = newest;
            while (remaining > 0d && first > _firstSegment)
            {
                first--;
                InputSegment segment = _inputWindow[first];
                double overlap = Math.Min(remaining, segment.Duration);
                sumX += segment.Value.x * overlap;
                sumZ += segment.Value.z * overlap;
                remaining -= overlap;
                oldest = new InputSegment(segment.Value, overlap);
            }

            return new Vector3((float)(sumX / window), 0f, (float)(sumZ / window));
        }

        // 识别角色当前的转向情况，判断是否触发特殊的大角度转向，并查找是否匹配预先配置的通用转向规则。
        private void UpdateTurnMatch(Vector3 rawDesired, bool falling)
        {
            Vector3 forward = Owner.Rotation.Forward;  // 获取角色当前面朝的水平前方方向
            float speedSquared = _previousVelocity.sqrMagnitude;  // 计算上一帧水平移动速度的平方
            float jogThreshold = (_config.WalkSpeed * _config.WalkSpeed + _config.RunSpeed * _config.RunSpeed) / 2f; // 计算行走速度平方与奔跑速度平方之间的平均阈值

            TurnMatch.SpeedBand band = TurnMatch.SpeedBand.Walk; // 默认将当前转向速度档位设置为Walk

            if (Gait == Gait.Run && speedSquared > 0f) // 判断当前是否请求奔跑，并且角色上一帧确实存在水平移动速度
            {
                band = TurnMatch.SpeedBand.Run; // 将转向速度档位设置为Run
            }
            else if (speedSquared >= jogThreshold) // 如果不满足奔跑条件，判断上一帧速度平方是否达到Jog速度档位的阈值
            {
                band = TurnMatch.SpeedBand.Jog; // 将转向速度档位设置为Jog
            }

            float angle = speedSquared > 0f && rawDesired.sqrMagnitude > 0f // 判断上一帧速度和当前原始期望速度是否都存在
                ? SignedPlanarAngle(_previousVelocity, rawDesired) // 如果两个方向都有效，计算上一帧实际移动方向与当前期望移动方向之间的带符号角度
                : 0f; // 如果没有有效的移动方向，则将转向角度设置为0
            if (!_sprintRequested || Mathf.Abs(angle) < _config.HeroTurnAngle) // 如果没有请求奔跑，或者当前转向角度已经小于特殊转向角度阈值
            {
                _turnThresholdHeld = false;
            }

            TurnMatch.Side startedSide = TurnMatch.Side.None; // 默认当前没有开始新的特殊转向
            if (!_turnThresholdHeld && !falling && band == TurnMatch.SpeedBand.Run && speedSquared >= _config.WalkSpeed * _config.WalkSpeed * 0.25f
                && rawDesired.sqrMagnitude >= 6554f / 65536f && Vector3.Angle(_previousVelocity, forward) <= 20f)// 判断是否满足特殊转向条件：尚未触发、没有下落、处于奔跑档位、当前速度足够、期望移动方向有效，并且原有移动方向与角色朝向的夹角不超过20度
            {
                if (angle >= _config.HeroTurnAngle) // 判断当前转向角度是否达到正向的特殊转向阈值
                {
                    startedSide = TurnMatch.Side.Left; // 将本次特殊转向标记为向左开始
                }
                else if (angle <= -_config.HeroTurnAngle) // 判断当前转向角度是否达到负向的特殊转向阈值
                {
                    startedSide = TurnMatch.Side.Right; // 将本次特殊转向标记为向右开始
                }

                _turnThresholdHeld = startedSide != TurnMatch.Side.None; // 如果成功触发了特殊转向，就记录触发标记，避免持续满足条件时重复触发
            }

            TurnRule? rule = !falling && rawDesired.sqrMagnitude > 0f
                ? FindGenericTurn(forward, rawDesired, Mathf.Sqrt(speedSquared))
                : null;
            TurnMatch = new TurnMatch(startedSide, band, rule);// 将特殊转向方向、转向速度档位和匹配到的通用转向规则组合起来，保存为当前转向匹配结果
        }

        // 计算两个方向之间的夹角，并通过正负号区分向左转还是向右转。
        private static float SignedPlanarAngle(Vector3 from, Vector3 to)
        {
            float angle = Vector3.Angle(from, to);
            return from.x * to.z - from.z * to.x < 0f ? -angle : angle;
        }

        // 根据角色当前的面朝方向、期望移动方向以及当前移动速度，查找 MovementConfig 中是否存在符合条件的通用转向规则
        private TurnRule? FindGenericTurn(Vector3 forward, Vector3 desired, float speed)
        {
            ReadOnlySpan<TurnRule> rules = _config.GenericTurnSpan;
            if (!rules.IsEmpty)
            {
                float theta = SignedPlanarAngle(forward, desired);
                foreach (TurnRule rule in rules)
                {
                    if (rule.Enabled && rule.SpeedFrom <= speed && speed <= rule.SpeedTo
                        && Mathf.Min(rule.AngleFrom, rule.AngleTo) <= theta && theta <= Mathf.Max(rule.AngleFrom, rule.AngleTo))
                    {
                        return rule;
                    }
                }
            }

            return null;
        }

        // 根据角色当前的期望移动速度、上一帧的实际速度、加速度配置以及当前是否处于下落状态，计算角色这一帧应该采用的水平移动速度。
        private Vector3 SolveVelocity(Vector3 previous, Vector3 desired, float dt, bool falling, ref float dampVelocity)
        {
            if (falling)
            {
                float scale = EvaluateAirDeceleration(_config.AirDecelerationKeySpan, previous.sqrMagnitude);
                return StepTowardsZero(previous, _config.AirDeceleration * scale, dt);
            }

            float magnitude = desired.magnitude;
            float speed = _maxSpeed >= 0f ? Mathf.Min(magnitude, _maxSpeed) : magnitude;
            if (_blockMove || speed < TargetEpsilon)
            {
                return previous.sqrMagnitude < SmallVelocitySquared
                    ? Vector3.zero
                    : StepTowardsZero(previous, _config.Deceleration, dt);
            }

            // 限速只裁剪标量，方向始终用裁剪前的长度归一化。
            Vector3 direction = desired / magnitude;
            float maxChange = _config.Acceleration * dt;
            if (_config.Use2DAcceleration)
            {
                Vector3 target = direction * speed;
                return (target - previous).sqrMagnitude <= SmallVelocitySquared
                    ? target
                    : Vector3.MoveTowards(previous, target, maxChange);
            }

            float oldSpeed = previous.magnitude;
            if (_config.UseDirectionSmoothing)
            {
                direction = SmoothDirection(previous, direction, oldSpeed, dt, ref dampVelocity);
            }

            float nextSpeed = Mathf.Abs(speed - oldSpeed) < TargetEpsilon
                ? speed
                : Mathf.MoveTowards(oldSpeed, speed, maxChange);
            return direction * nextSpeed;
        }

        private static Vector3 StepTowardsZero(Vector3 velocity, float acceleration, float dt)
        {
            return velocity.sqrMagnitude < TargetEpsilon
                ? Vector3.zero
                : Vector3.MoveTowards(velocity, Vector3.zero, acceleration * dt);
        }

        private Vector3 SmoothDirection(Vector3 previous, Vector3 desired, float oldSpeed, float dt, ref float dampVelocity)
        {
            Vector3 from = oldSpeed < 6555f / 65536f ? Owner.Rotation.Forward : previous / oldSpeed;
            float current = Mathf.Atan2(from.x, from.z);
            // 角度误差折算到最短旋转弧。
            float delta = Mathf.Repeat(Mathf.Atan2(desired.x, desired.z) - current, 2f * Mathf.PI);
            if (delta > Mathf.PI)
            {
                delta -= 2f * Mathf.PI;
            }

            float time = Mathf.Max(_config.DirectionSmoothTime, 65f / 65536f);
            float omega = 2f / time;
            float x = omega * dt;
            float decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float maxChange = _config.DirectionSmoothMaxRadSpeed * time;
            float change = Mathf.Clamp(-delta, -maxChange, maxChange);
            float z = (dampVelocity + omega * change) * dt;
            float output = current - change + (change + z) * decay;
            dampVelocity = (dampVelocity - omega * z) * decay;
            float target = current + delta;
            if (delta == 0f || (delta > 0f && output > target) || (delta < 0f && output < target))
            {
                output = target;
                dampVelocity = 0f;
            }

            return new Vector3(Mathf.Sin(output), 0f, Mathf.Cos(output));
        }

        private readonly struct InputSegment
        {
            public Vector3 Value { get; }

            public double Duration { get; }

            public InputSegment(Vector3 value, double duration)
            {
                Value = value;
                Duration = duration;
            }
        }
    }
}
