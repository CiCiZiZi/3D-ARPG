# 阶段 1 · 移动与基础动画实现规格

适用对象为 Unity 3D 俯视角单机 ARPG 白模主角。架构依据为同目录 `Architecture_v4.0.md` 的 §1.5、§2.3、§3.2、§4.1–4.3、§9.3–9.5、§10.2、§11.3、§12.2。本文中的长度单位为 m，时间为 s，水平平面为世界 XZ，向上为 +Y。参数表中的高精度分数（如 `6553/65536`）均按 `double` 除法转 `float` 作为默认常量，以保持跨平台一致精度。

## 第 1 章　阶段 1 目标、范围与止损边界

交付目标是从一次摇杆/键盘采样得到地面速度、角色朝向、经过碰撞求解的实际位移以及同帧动画参数。主角在白模平地应能稳定达到 `2`、`2.5`、`6 m/s` 三档。在墙前持续推杆时，意图速度可以保持 `6`，但驱动动画的实际速度目标应降至 `0`。走下台沿时，`CharacterMotorComponent` 持续推进重力，同时独立判定何时发布离地和着地事件。

| v4.0 模块切片 | 阶段 1 实施内容 | 留给后续阶段的接口消费者 |
|---|---|---|
| M2 地面意图 | 慢走、走、按住冲刺、潜行、转身、减速、可叠加的当帧约束 | 阶段 2 接同键短按/长按、翻滚、锁定、耐力与动作打断 |
| M2 运动执行 | 静态地形、胶囊体碰撞配置、坡角、下坡贴地、离地宽限、跌落测高与着地事件 | 阶段 3 接击退、受击、角色间软推挤与伤害结算；阶段 4 接水域、爬边、梯子与平台 |
| M8 移动表现 | 原地待机、走跑混合、基础转向、地面/空中切换、动画局部时间 | 阶段 2 接 Action 执行序号；阶段 3 接战斗表现；阶段 4 接装备外观与环境动作 |
| 运行边界 | 单主角、静态场地、一个活动控制器、一套实例状态 | AI、双人动作属于阶段 5；不引入网络预测或回滚插值 |

本文档中第 2–7 章为阶段 1 唯一权威实现标准，第 8 章为开发完成后在 Unity Play Mode 中执行的量化验收规程。

## 第 2 章　主角移动与动画默认参数表

### 2.1 角色、输入与体型

| 参数分类 | 精确值 / 换算后 float 或角度 | 实际作用 | 对应 `MovementConfig` 属性 |
|---|---:|---|---|
| 慢走速度 | `2 m/s` | 低于高阈值的第一移动档 | `SlowWalkSpeed` |
| 常规走速 | `2.5 m/s` | 正常负重、未冲刺的高输入档 | `WalkSpeed` |
| 冲刺速度 | `6 m/s` | 正常负重、允许冲刺时的高输入档 | `RunSpeed` |
| 潜行移速倍率 | `45875 / 65536`（`0.699996948242 ×`） | 处于潜行时乘在选档速度上 | `StealthSpeedMultiplier` |
| 跌落伤害起始高度 | `7.5 m` | 超过此高度才计算非零跌落比例 | `FallDamageStartHeight` |
| 跌落致死高度 | `10 m` | 着地比例达到 1 时进入致死分档；`h > 10` 时原始比例可超过 1 | `FallKillHeight` |
| 跌落伤害倍率 | `0.5 ×` | 只乘低于致死分界的比例 | `FallDamageMultiplier` |
| 角色碰撞缩放 | `1 ×` | 主角碰撞尺寸缩放基线 | `CharacterScale` |
| 移动速度尺寸比例 | `1 ×` | 角色移动尺寸比例，基线为 1 | `MovementSpeedScale` |
| 负重档位移速倍率（阶段 4 预留） | `72088/65536` / `1` / `58981/65536` / `55704/65536`（约 `1.10 / 1.00 / 0.90 / 0.85`） | Fast / Normal / Heavy / Encumbered 四档 | 阶段 1 取 Normal 的 `1`，后续按来源输入 |
| 奔跑折返角阈值 | `120°`（Run 档，左/右双侧） | 冲刺急停折返检测角度阈值 | `HeroTurnAngle` |
| 慢走输入门槛 `T0` | `6553 / 65536`（`0.099990844727`） | 严格大于该值才有慢走 | `SlowWalkInputThreshold` |
| 走/冲刺输入门槛 `T1` | `42596 / 65536`（`0.649963378906`） | 严格大于该值才可选择走或冲刺 | `WalkRunInputThreshold` |

### 2.2 地面与自然下落力学参数

下表中的 `SourceMaxPlanarSpeed` 默认为 0，仅作为预留配置字段；普通地面速度求解器只受当帧 `MaxSpeed`（默认 `-1` 无上限）约束，绝不拿 `SourceMaxPlanarSpeed = 0` 钳制主角速度。空中减速曲线每项按 `(速度平方, 减速倍率)` 排列。

| 参数分类 | 精确值 / 换算后 float 或角度 | 实际作用 | 对应 `MovementConfig` 属性 |
|---|---:|---|---|
| 重力加速度 | `34 m/s²` | 向下加速度的正数幅值 | `Gravity` |
| 最大下落速度 | `25 m/s` | 下落速度的绝对值上限 | `MaxFallingSpeed` |
| 静态最大平面速度（预留） | `0 m/s` | 预留字段；普通地面求解器实际读取帧 `MaxSpeed` | `SourceMaxPlanarSpeed` |
| 地面加速度 | `80 m/s²` | 有目标输入时的加速及降档逼近加速度 | `Acceleration` |
| 地面减速度 | `40 m/s²` | 零目标刹车时逼近零向量的减速度 | `Deceleration` |
| 空中减速度 | `40 m/s²` | 已进入自然下落时乘速度平方曲线 | `AirDeceleration` |
| 最大转向角速度 | `720 °/s` | 最大身体朝向角速度 | `RotationChangeSpeed` |
| 离地起跌射线高度门槛 | `0.5 m` | 确认起跌所需的向下射线最小净空 | `StartFallingMinHeight` |
| 方向平滑阻尼时间 | `0.25 s` | 可选方向平滑阻尼时间 | `DirectionSmoothTime` |
| 方向平滑最大角速度 | `180 rad/s` | 可选方向平滑的 `maxRadSpeed`（直接以弧度/秒传入） | `DirectionSmoothMaxRadSpeed` |
| 最小待机转身角（预留） | `10°` | 预留字段，通用转身判定不读取 | `MinimalIdleTurnAngle` |
| 可行走最大坡角余弦 | `39321 / 65536`（`0.5999908447265625` / `53.130758°`） | 主角常态可行坡上限（实际生效值） | `MovementSlopeCos` |
| 墙面最小倾角余弦 | `0.5`（`60.000000°`） | 墙面判定阈值 | `MovementWallCos` |
| 启用二维向量加速 | `false` | `false` 时默认按速度标量分支推进 | `Use2DAcceleration` |
| 启用输入时间窗均值 | `true` | 开启等效 60 Hz 八槽连续时间窗均值 | `UseInputAveraging` |
| 连续未近地起跌帧数 | `2` | 换算为 `2 / ReferenceHz` 秒作为起跌检测延迟 | `SourceMinUngroundedFrames` |
| 启用速度方向阻尼平滑 | `false` | 标量分支可选的角度阻尼开关 | `UseDirectionSmoothing` |
| 通用转身规则表 | `[]`（空数组） | 预留通用转身规则列表 | `GenericTurns` |
| 空中减速曲线 `Keys[0]` | `(100, 1)` | 横轴 `(m/s)²`，纵轴无量纲倍率 | `AirDecelerationKeys[0]` |
| 空中减速曲线 `Keys[1]` | `(318.3154602050781, 3.3233184814453125)`（`20861122/65536`, `217797/65536`） | 横轴 `(m/s)²`，纵轴无量纲倍率 | `AirDecelerationKeys[1]` |
| 空中减速曲线 `Keys[2]` | `(577.4345703125, 8.923477172851562)`（`37842752/65536`, `584809/65536`） | 横轴 `(m/s)²`，纵轴无量纲倍率 | `AirDecelerationKeys[2]` |
| 空中减速曲线 `Keys[3]` | `(816.8821411132812, 18.936904907226562)`（`53535188/65536`, `1241049/65536`） | 横轴 `(m/s)²`，纵轴无量纲倍率 | `AirDecelerationKeys[3]` |
| 空中减速曲线 `Keys[4]` | `(997.5159301757812, 40.54118347167969)`（`65373204/65536`, `2656907/65536`） | 横轴 `(m/s)²`，纵轴无量纲倍率 | `AirDecelerationKeys[4]` |

### 2.3 控制器碰撞与角色主体形状

`ControllerSlopeCos` / `ControllerWallCos` 保留控制器基础初始化口径（`0.5` / `60°`），主角运行时有效可行坡与墙面阈值一律采用 `MovementSlopeCos`（`39321/65536`，`53.130758°`）与 `MovementWallCos`（`0.5`，`60°`）。

| 参数分类 | 精确值 / 换算后 float 或角度 | 实际作用 | 对应 `MovementConfig` 属性 |
|---|---:|---|---|
| 控制器覆盖半径 | `0 m` | 为 `0` 时自动回退采用体型 `Radius` | `ControllerRadiusOverride` |
| 碰撞皮肤厚度 | `5242 / 65536`（`0.079986572266 m`） | 求解接触与 `CharacterController.skinWidth` | `SkinWidth` |
| 近地检测厚度 | `6553 / 65536`（`0.099990844727 m`） | 近地 `NearGround` 判定与探地抬升高度 | `GroundDetectionSkinWidth` |
| 边缘探测球半径 | `9830 / 65536`（`0.149993896484 m`） | 边缘滑移探测预留球半径 | `EdgeProbeRadius` |
| 最小移动吸附量 | `3276 / 65536`（`0.049987792969 m`） | 独立保留，**严禁**赋给 Unity `CharacterController.minMoveDistance` | `MinMovementSnap` |
| 控制器基础坡余弦 | `0.5`（`60°`） | 控制器基础字段，主角常态以 `MovementSlopeCos` 为准 | `ControllerSlopeCos` |
| 控制器基础墙余弦 | `0.5`（`60°`） | 控制器基础字段 | `ControllerWallCos` |
| 扁平化撞墙选项 | `false` | 预留配置；禁爬时由适配层用水平法线剔除入墙位移 | `FlattenWallCollisions` |
| 碰撞层掩码 | 按项目静态层配置 | 白模绑定 `WorldStatic`、`Terrain` 并排除角色层 | `GroundMask` / `SolidMask` |
| 胶囊体半径 | `26214 / 65536`（`0.399993896484 m`） | 角色主体胶囊半径 | `Radius` |
| 胶囊体总高 | `122552 / 65536`（`1.869995117188 m`） | 角色主体胶囊总高 | `Height` |
| 脚底对齐根节点 | `true` | `CharacterController.center = Vector3.up * (Height * 0.5f)` | `FootAtRoot` |

### 2.4 表现层动画参数

| 参数分类 | 默认值 | 实际作用 | 对应 `MovementConfig` / 实例成员 |
|---|---:|---|---|
| 坡度后处理开关 | `false` | 关闭时跳过坡角骨骼后处理 | `UseSlopePostprocess` |
| 视图层额外 Speed Lerp 开关 | `false` | 关闭时不做额外 Lerp，仅走参数阻尼 | `BlendSpeedParameter` |
| 额外 Speed Lerp 速率 | `2.0 s⁻¹` | 开启 `BlendSpeedParameter` 时的插值速率 | `BlendSpeedParameterSpeed` |
| 最大倾斜角速度基准 | `180.0 °/s` | 将水平速度方向角速度归一化到 `[-1, 1]` | `MaxLeanVelocityAngleChangeSpeed` |
| 实体尺度速度补偿开关 | `false` | 关闭时 Speed 额外尺度除数为 `1` | `CompensateEntityScale` |
| 四通道方向/分量参数开关 | `false` | 阶段 1 预留开关，阶段 2 锁定横移时启用 | `EnableDirectionalParameters` |
| 核心 Animator 参数名 | `Speed` / `Lean` / `Direction` / `Grounded` / `Stealth` | 仅在初始化缓存 Animator 哈希 | `_speedHash` / `_leanHash` / `_directionHash` 等 |
| 参数值域 | `[0, 10]` / `[-1, 1]` / `[-180, 180]` | `Speed`（m/s）/ `Lean`（比例）/ `Direction`（°） | 各通道目标裁剪区间 |
| 参数默认值与环绕角标志 | `0, 0, 0` / `Angular = false, false, true` | `Direction` 采用 `SmoothDampAngle` 环绕平滑 | 参数通道初始化状态 |
| 参数阻尼平滑时间 | `0.20000000298` / `0.15000000596` / `0.10000000149 s` | `Speed` / `Lean` / `Direction` 阻尼时间 | `SpeedSmoothTime` / `LeanSmoothTime` / `AngleSmoothTime` |
| 坡度骨骼后处理预留配置 | 骨骼 0：`-0.75 / 0 / -0.60000002384`；骨骼 2：`0.5 / 0 / 0.60000002384`；`SmoothTime=0.20000000298`；范围 `[-40°, 40°]` | 仅在 `UseSlopePostprocess == true` 时生效 | 可选表现配置 |

## 第 3 章　移动逻辑逐模块公式规格

### 3.1 帧意图重置

每逻辑帧在阶段 A 顶部无条件（在 `IsAlive` 判定前）执行一次 `Movement.BeginFrameIntent()` 与 `Rotation.BeginFrameIntent()`：

- **必须每帧重置的临时意图字段**：
  - `WorldDirection = Vector3.zero`，`Magnitude = 0f`
  - `SprintRequested = false`，`StealthRequested = false`
  - `BlockMove = false`，`HasFacingOverride = false`，`DesiredFacing = Vector3.zero`
  - `MaxSpeed = -1f`（负值表示本帧无速度上限）
  - `ExtraDisplacement = Vector3.zero`
  - `GravityMultiplier = 1f`
  - Rotation 的 `_frameTurnBlocked = false`
- **严禁在每帧重置的持久运行态**：
  - 当前平面速度 `_planarVelocity`、上一帧速度 `_previousVelocity`、垂向速度 `VerticalSpeed`
  - 起跌锁存 `IsSourceFalling`、离地计时 `_offTime`、起跌高程 `_sourceStartY`
  - 方向阻尼角速度 `_directionDampVelocity`、输入滚动时间窗样本
  - 跨帧持久移速倍率表（按 `sourceKey` 维护）

### 3.2 输入、档位与目标速度

设摇杆模长 `m = length(input)`（限制在单位圆 `[0, 1]` 内，保留圆内模拟量），`T0 = 6553 / 65536`，`T1 = 42596 / 65536`，`normalLoad = (LoadRatio <= 1)`（阶段 1 固定 `normalLoad = true`）。比较顺序严格先测 `m > T1`，再测 `m > T0`：

| 输入与门控条件 | 基础速度（m/s） | 额外规则 |
|---|---:|---|
| `m <= T0` | `0` | 包含恰好等于 `T0`，档位为 `Idle` |
| `T0 < m <= T1` | `2` | 包含恰好等于 `T1`，档位为 `SlowWalk`，直接取 `SlowWalkSpeed` |
| `m > T1`，冲刺门关闭 | `normalLoad ? 2.5 : 2` | 档位为 `Walk`（阶段 4 接入面板移速倍率时乘于 Walk/Run 档） |
| `m > T1`，冲刺门开启 | `normalLoad ? 6 : 2.5` | 档位为 `Run`，冲刺获准首帧清除 `IsStealth` 锁存 |

**冲刺门规则**：
- `runDown` 为当前帧奔跑键按住状态；松开奔跑键时清除 `DisableRun`；按住时 `DisableRun = DisableRun || !resourceOK`（阶段 1 `resourceOK = true`，阶段 2 接入耐力条件 `infiniteEnabled || stamina > 0`）。
- 冲刺门成立条件：`!DisableRun && (AutoRun || runDown) && resourceOK && !blockedByAction`（阶段 1 无屏蔽动作，等价于 `runDown`）。
- 不存在独立于 `RunSpeed` 之外的第四个速度档。

**潜行与倍率叠加**：
- 若清除冲刺冲突后仍处于 `IsStealth`，速度乘 `StealthSpeedMultiplier`（`45875 / 65536`）。
- 再对所有档位乘 `MovementWeightMultiplier`（阶段 1 固定为 `1`）。
- 禁止自主移动（`BlockMove`）但有方向输入时，可将 `DesiredFacing = normalize(worldDir)` 供显式朝向覆盖使用，同时将目标速度置零。
- 最终当帧原始目标速度：`rawDesired = worldDirection * speed`。
- 基线（Normal 负重、倍率均为 1）：满杆潜行目标速度为 `2.5 * (45875 / 65536) ≈ 1.75 m/s`；慢走潜行目标速度为 `2.0 * (45875 / 65536) ≈ 1.399994 m/s`。

### 3.3 平面速度求解

以下定义通用二维速度逼近函数 `step2(v, target, accel, dt)`：令 `e = target - v`，若 `|e|² < 656 / 65536` 则直接返回 `target`，否则返回 `v + (e / |e|) * min(|e|, accel * dt)`。

每个正时间步（`simDt > 0`）按以下精确顺序执行：

1. **输入时间窗均值**：
   - 若 `UseInputAveraging == true`，将当帧 `rawDesired` 推入连续时间窗（窗长 `W = 8 / ReferenceHz = 8/60 s`，详见 §5.1），历史不足部分按零填充，求窗口均值向量 `desired`；
   - 若 `UseInputAveraging == false`，直接令 `desired = rawDesired`。
   - 注意：即便角色处于空中，只要本步 `simDt > 0`，输入窗仍照常采样本帧 `rawDesired`。
2. **空中减速优先返回**：
   - 若上一帧 B3 发布的 `Motor.IsSourceFalling == true`，直接执行：
     `v = step2(v, Vector3.zero, AirDeceleration * K(dot(v, v)), simDt)`
     然后**直接返回**（不做空中摇杆转向加速，也不进入地面分支）。
   - `K(speedSq)` 按第 2.2 节 5 个 `(x, y)` 关键点做**严格分段线性插值**，横坐标小于首点取首点纵值、大于末点取末点纵值，数组为空时返回 `0`。**严禁**用带自动切线的 `AnimationCurve` 替代。对于 `6 m/s` 的主角，`36 <= 100`，故 `K(36) = 1`。
3. **地面目标速率裁剪**：
   - 令 `s = length(desired)`；若当帧 `MaxSpeed >= 0`，令 `s = min(s, MaxSpeed)`（严禁用 `SourceMaxPlanarSpeed = 0` 钳制主角）。
4. **零目标地面刹车**：
   - 若 `s < 656 / 65536`：
     - 若 `|v|² < 655 / 65536`，直接置 `v = Vector3.zero`；
     - 否则 `v = step2(v, Vector3.zero, Deceleration, simDt)`（注意地面刹车只用 `Deceleration = 40`，不乘 `K`）。
   - 由于输入时间窗尚未完全归零时仍处于有目标移动分支，松杆刹车过程包含“窗口衰减 + 末段 `40 m/s²` 刹车”两阶段。
5. **有目标加速 — 二维向量分支**（`Use2DAcceleration == true`）：
   - 令 `d = desired / s`，目标向量 `target = d * s`，差值 `e = target - v`；
   - 若 `|e|² <= 655 / 65536` 则 `v = target`；
   - 否则 `v = v + (e / |e|) * min(|e|, Acceleration * simDt)`。
6. **有目标加速 — 标量分支**（主角默认：`Use2DAcceleration == false`）：
   - 令 `d = desired / s`；若 `UseDirectionSmoothing == true`，先按 §3.4 方向平滑更新 `d`。
   - 令 `q = s - |v|`；若 `|q| < 656 / 65536` 则 `s' = s`，否则 `s' = |v| + sign(q) * min(|q|, Acceleration * simDt)`；
   - 输出 `v = d * s'`。注意：仍有非零输入但从冲刺降档至走/慢走时，仍使用 `Acceleration = 80`，仅在进入步骤 4 零目标分支时使用 `Deceleration = 40`。
7. **自主位移积分与附加位移**：
   - 本步自主水平位移采用梯形积分：`planarDisplacement = (_previousVelocity + v) * (simDt * 0.5f)`。
   - 外部通过 `AddDisplacementThisFrame(worldDelta)` 注入的瞬时增量放入 `MotionStep.ExtraDisplacement`，本步消费一次并在下一帧清零。

### 3.4 朝向旋转与急停折返

**1. 身体朝向更新（`CharacterRotationComponent`）**：
- 若本帧 `_frameTurnBlocked == true`，或 `Motor.IsSourceFalling == true`（且阶段 1 无允许空中转向的上层 Action），保持当前 `YawDegrees` 不变。
- 决定参考方向向量 `dir`：若存在显式覆盖（`Movement.HasFacingOverride`），取非零 `Movement.DesiredFacing`；否则取未归一化的 `Movement.PlanarVelocity`。
- **速度门限**：仅当 `dir.sqrMagnitude >= 0.5625f`（即速率 `>= 0.75 m/s`）时才允许转动；低于此门限（如 `0.74 m/s`）当帧转角为 `0`。
- **角速度限幅**：单步最大转角 `deltaRad = RotationChangeSpeed * Mathf.Deg2Rad * simDt`（即 `720°/s`）；仅当 `deltaRad > 65f / 65536f` 时才转动。
- **角度约定**：Unity yaw 以 `+Z` 转向 `+X` 为正 `90°`（`forward = (sin yaw, 0, cos yaw)`）。默认 `Any` 模式走最短弧（`Mathf.MoveTowardsAngle`）；若扩展指定 `Clockwise` / `CounterClockwise` 则按单向圆弧推进。

**2. 可选速度方向平滑（`UseDirectionSmoothing`，主角默认 `false`）**：
- 仅在标量加速分支且 `UseDirectionSmoothing == true` 时进入。
- 若旧速度 `|v| < 6555 / 65536`（约 `0.100021 m/s`），当前方向取角色 `Forward`，否则取 `v / |v|`。
- 将当前方向与目标方向 `d` 换算为弧度角，以状态角速度 `_directionDampVelocity` 执行临界阻尼角平滑：
  - `T = max(DirectionSmoothTime, 65 / 65536)`，`omega = 2 / T`，`x = omega * simDt`，`E = 1 / (1 + x + 0.48 * x² + 0.235 * x³)`；
  - 将目标角解包到当前角 `(-π, π]` 邻域内；
  - `c = clamp(current - target, -DirectionSmoothMaxRadSpeed * T, +DirectionSmoothMaxRadSpeed * T)`；
  - `z = (angularVel + omega * c) * simDt`；
  - `output = current - c + (c + z) * E`，`angularVel = (angularVel - omega * z) * E`；
  - 若 `output` 越过 `target`，钳制到 `target` 并清零 `angularVel`；由 `output` 重建单位 XZ 向量作为新 `d`。

**3. 通用转身规则表（`GenericTurns`，主角默认空）**：
- 保留 `TurnRule` 配置结构（`Enabled`、`AngleIdeal`、`AngleFrom`、`AngleTo`、`SpeedFrom`、`SpeedTo`、规则标识）。按数组顺序匹配首个满足 `!Disabled && SpeedFrom <= |v| <= SpeedTo && min(AngleFrom, AngleTo) <= theta <= max(AngleFrom, AngleTo)` 的条目，其中 `theta = signNZ(f.x * d.z - f.z * d.x) * angle(f, d)`（零叉积取 `+1`）。主角默认数组为空，阶段 1 不启动转身 Action。

**4. 主角冲刺 180° 折返判定（`TurnMatch`）**：
- 门槛：非下落，`|v|² >= WalkSpeed² / 4 = 1.5625`，`|rawDesired|² >= 6554 / 65536`，且当前速度方向与角色前向夹角 `<= 20°`。
- 速度档判定：正在奔跑（非零平面速度且处于奔跑状态；阶段 2 接入耐力耗尽时须区分“按住奔跑键意图”与“耐力放行的冲刺门”）取 `Run(2)`；否则若 `|v|² >= (WalkSpeed² + RunSpeed²) / 2 = 21.125` 取 `Jog(1)`，其余取 `Walk(0)`。
- 匹配条件：主角仅配置 `Run` 档双侧 `120°` 折返（普通走路不匹配）；计算旧速度方向到新输入方向的有符号角 `theta`（精确 `180°` 零叉积按确定性规则取正）：`Right` 要求 `theta <= -120°`，`Left` 要求 `theta >= +120°`。
- 边沿触发：越过阈值时仅报告一次匹配开始，待离开阈值或松开奔跑键后重新武装；身体旋转与位移继续按上述规则推进。

### 3.5 重力、离地宽限与自然下落统计

- **重力**：向下加速度 `Gravity = 34 m/s²`，终端速度上限 `MaxFallingSpeed = 25 m/s`。实支撑且 `VerticalSpeed <= 0` 时清零 `VerticalSpeed`；空中按 §5.2 解析积分推进位移与速度。
- **起跌锁存（`IsSourceFalling`）**：
  - 拥有 `NearGround` 时清零 `_offTime`；无 `NearGround` 时 `_offTime += simDt`。
  - 尚未锁存 `IsSourceFalling` 且 `_offTime >= SourceMinUngroundedFrames / ReferenceHz`（即 `2 / 60 s`）时，从移动后脚底向下执行 `10 m` 射线检测；未命中或命中距离 `>= StartFallingMinHeight (0.5 m)` 时，置 `IsSourceFalling = true` 并锁存 `SourceStartY = foot.y`。
  - 起算高程为确认起跌时刻的脚底高度，确认前已损失的高度不回补；另有 `GeometricDrop = max(0, LedgeY - foot.y)` 单独记录离开台沿的几何总高差。
- **着地分档（`LandingSample`）**：
  - 设 `h = SourceDrop = IsSourceFalling ? max(0, SourceStartY - foot.y) : 0`。
  - `h <= 7.5`：`FallBand.Safe`，`RelativeSeverity = 0f`；
  - `7.5 < h < 10`：`FallBand.DamageRange`，`RelativeSeverity = ((h - 7.5f) / (10f - 7.5f)) * 0.5f`（例：`h = 8.75` 时为 `0.25`）；
  - `h >= 10`：`FallBand.Lethal`，`RelativeSeverity = 1f`（事件分档哨兵，精确 `h == 10` 即进入 `Lethal`）。
  - 阶段 1 只计算并随 `Landed` 事件公布高度与分档，不执行扣血。

### 3.6 坡面速度投影、可行坡角与墙面阈值

- **坡面速度投影**：当角色当前有效承重且落脚面可行时，对自主水平位移/速度 `w = (v.x, 0, v.z)` 做坡面投影：
  `p = w - Vector3.Project(w, groundNormal)`，
  `vSurface = normalizeOrZero(p) * |w|`。
  沿坡行走保持总速率不变，世界水平投影相应缩短（例如沿 `30°` 坡向上以 `6 m/s` 冲刺，世界水平速率约 `5.19615 m/s`，垂直速率 `3.0 m/s`）。离开支撑时使用 `Vector3.up`，防止冲出坡顶产生虚假上抛。
- **坡角与墙面三区划分**：设接触面法线竖直分量 `ny = dot(n, Vector3.up)`：
  - **可行支撑面**：`ny >= MovementSlopeCos`（`39321 / 65536 ≈ 0.5999908`，坡角 `<= 53.130758°`），可作为站立支撑（`52°` 可走）；
  - **坡墙中间带**：`MovementWallCos < ny < MovementSlopeCos`（`0.5 < ny < 39321/65536`，坡角在 `53.13°–60°` 之间，如 `54° / 55° / 59°`），既不可站立支撑，也不归类为垂直墙面，触发陡坡禁爬与沿坡滑落；
  - **墙面**：`ny <= MovementWallCos`（`ny <= 0.5`，坡角 `>= 60°`，含 `60° / 61° / 70° / 90°`），按墙面/陡面阻挡处理，保留切向分量。

## 第 4 章　表现层基础移动动画参数规格

### 4.1 20 槽时间加权线速度读数（`CurrentLinearSpeed`）

使用表现模型根节点位置 `p`，维护长度 20 的环形缓冲 `distance[20]`、`time[20]` 与游标 `i`：

- 仅当 `simDt > 0` 且样本与结果均为有限浮点（非 `NaN` / `Infinity`）时写入：`distance[i] = |p - pLast|`（包含 XYZ 三轴），`time[i] = simDt`。
- 计算 `S = Σdistance[k]`、`T = Σtime[k]`；若 `S == 0` 或 `T <= 0`，则 `CurrentLinearSpeed = 0`；否则 `CurrentLinearSpeed = (float)Math.Round(S / T, 1, MidpointRounding.ToEven)`（保留 1 位小数，银行家舍入）。
- 推进游标 `i = (i + 1) % 20`，保存 `pLast = p`。这是按采样时间加权的总路程/总时间，不是 20 个瞬时速率的算术平均。
- 初始化、传送与复位时清空两个数组并重设 `pLast`；正常站立不动时持续填入 0 距离样本。

### 4.2 可选有符号坡角后处理

受 `UseSlopePostprocess` 控制（主角默认 `false`，关闭时直接跳过，不影响 Motor 支撑法线）：

- 开启时，令 `u = normalize(velocity)`、`p = normalize(u.x, 0, u.z)`；当实接地且 `|u| > 6554 / 65536` 时取 `SignedAngle(u, p, characterRight)`（°），否则未接地置 `0`、低速沿用上一坡角。
- 若启用骨骼后处理助手，取 `k = angle >= 0 ? Multi : MultiWhenNegativeParam`（静止取 `MultiForIdle`），`target = k * angle`，按 `SmoothTime` 做 `SmoothDamp` 并钳制到 `[MinAngle, MaxAngle]`。

### 4.3 Animator 核心通道与最小接线

在 `CharacterAnimationComponent.Tick(float simDt, float localTimeScale)` 中，先无条件同步 `Animator.speed = localTimeScale`；仅在 `simDt > 0` 时更新以下目标与阻尼通道：

| 通道 | 目标计算规则 | 主角配置与边界保护 |
|---|---|---|
| `Speed` | 令 `v = Movement.PlanarVelocity`、`a = Motor.ActualVelocity`；若 `Motor.IsSourceFalling || Motor.Mode == LocomotionMode.Airborne`，先置 `a.y = 0`。设 `Mhero = Movement.MovementWeightMultiplier`；若 `Mhero <= 0` 写 `0`，否则 `SpeedTarget = min(v.magnitude, a.magnitude) / Mhero`（若 `CompensateEntityScale` 为真再除以有效尺度）。裁剪到 `[0, 10]` | 贴墙无位移、纯竖直下落、被动陡坡滑落或仅外部推移时 `SpeedTarget` 均归 `0`；Normal 满杆平地冲刺为 `6`。若 `BlendSpeedParameter == true`，额外 Lerp 消费 `simDt` |
| `Lean` | 取上一帧与当前帧平面速度 `previousXZ`、`currentXZ`（分量顺序 `(x, z)`）；若任一向量为零则角差 `theta = 0`，否则 `theta = Vector2.SignedAngle(previousXZ, currentXZ)`。当 `simDt <= 1e-5f` 时置 `LeanTarget = 0f`（防暂停/顿帧恢复瞬间除极小 `dt` 产生尖峰），否则 `LeanTarget = clamp(theta / simDt / MaxLeanVelocityAngleChangeSpeed, -1f, 1f)`；随后保存 `previousXZ = currentXZ` | 使用 `LeanSmoothTime` 做 `SmoothDamp` |
| `Direction` | 普通自由探索与阶段 1 固定写 `0`（阶段 2/3 锁定或定向移动接入 `Vector3.SignedAngle(forward, v, -up)`） | 值域 `[-180, 180]`，使用 `AngleSmoothTime` 做 `SmoothDampAngle` |
| `MoveDirFwd / MoveDirRgt` | `dot(normalizeOrZero(v), forward)` / `dot(normalizeOrZero(v), right)`（`[-1, 1]`） | `EnableDirectionalParameters == false` 时跳过写入，缺参数不报错 |
| `MoveSpeedFwd / MoveSpeedRgt` | `dot(v, forward)` / `dot(v, right)`（m/s，不归一化） | `EnableDirectionalParameters == false` 时跳过写入 |
| `Grounded` | `Motor.Mode == LocomotionMode.Grounded` | Bool 参数，驱动地面/空中状态切换 |
| `Stealth` | `Movement.IsStealth` | Bool 参数，驱动潜行子混合树 |

**最小接线规范**

- `Ground` 使用 `Speed`（m/s）驱动的 1D Blend Tree，手动阈值 `0 / 1.5 / 3 / 6` 分别对应 `idle / walk / Jog Lean / Run Lean`。`Jog Lean` 使用 `Lean` 阈值 `-1 / 0 / +1` 对应 `jogLeanR45 / jog / jogLeanL45`，`Run Lean` 使用 `-0.8 / 0 / +0.8` 对应 `runLeanR45 / run / runLeanL45`。这些阈值只用于动画混合。
- `Stealth` 使用 `Speed` 驱动的 1D Blend Tree，手动阈值 `0 / 1.75` 对应 `sneakIdle / sneakWalk`。接地时按 `Stealth` 在 `Ground` 与 `Stealth` 间切换。
- `Ground` 和 `Stealth` 在 `Grounded == false` 时进入 `AirborneStart`，播放非循环 `loopIn`。若仍未接地，按归一化 `Exit Time = 1` 自动衔接 `AirborneLoop`（循环 `loop`）。两空中态在 `Grounded == true` 时按 `Stealth` 立即切入对应地面态，无需等待 Exit Time。固定过渡时长 `0.10–0.15 s`，默认 `0.12 s`。过渡中检查目标状态的出边，因此进入或衔接空中态时也能及时响应接地。除 `loopIn` 外，阶段 1 其余 11 条片段均循环。
- `Presentation/Model` 使用 Generic Rig，在同节点绑定 `Animator`、Generic Avatar 与 `CharacterAnimationComponent`，保持 `applyRootMotion = false`、局部位置为零、缩放为一，模型脚底对齐角色根节点。`Skeleton_GRP` 和 `model_GRP` 直属此节点。对有根骨平移偏移的原地侧倾与下落片段（`jogLeanL45 / jogLeanR45 / runLeanL45 / runLeanR45 / loopIn / loop`），在工程副本中移除 `Skeleton_GRP/root_JNT` 的三轴 `m_LocalPosition` 曲线，使位置保持为零，保留旋转和下级骨骼姿态。
- 参数目标值与显示平滑值分开存储，使用 §2.4 的 `SmoothTime` 对显示值做一次 `SmoothDamp` / `SmoothDampAngle`。

## 第 5 章　Unity CharacterController 物理适配规格

### 5.1 相机平面输入与时间基准

- **相机正交基**：以世界 `Vector3.up` 为法向，计算 `F = normalize(ProjectOnPlane(camera.forward, up))`、`R = normalize(cross(up, F))`。当接近正俯视、`ProjectOnPlane(camera.forward, up).sqrMagnitude < 1e-8f` 时，依次退回取 `camera.up` 的水平投影、上一次有效 `F`，初次初始化则取世界 `+Z`。
- **输入归一化**：二维输入 `u` 长度 `> 1` 时压到单位圆，保留圆内模长 `m`；世界方向 `worldDir = normalizeOrZero(R * u.x + F * u.y)`。`m <= T0` 提交零向量，`m > T0` 按原始 `m` 比较 `T1`（不做二次死区重映射，确保键盘 `W+D` 对角线速度与直行一致）。相机在 `LateUpdate` 发布平面基快照供下一帧使用。
- **跨帧率一致的连续时间窗**：采用 `ReferenceHz = 60 Hz` 作为时间口径，输入窗长 `W = 8 / ReferenceHz = 8 / 60 s`。将每个正时间步 `(t - simDt, t]` 内提交的 `rawDesired` 视为该区间上的常值向量，求最近 `W` 秒内的分段积分均值 `d_bar = Σ(u_i * overlap_i) / W`（历史总时长不足 `W` 的部分补零；每步裁去超出 `W` 的过期片段，单步可移除多段）。在 `60 fps` 恒步长下与 8 槽固定除数 `/8` 完全一致，在 `30 / 144 fps` 下保持相同的物理时间长度。

### 5.2 胶囊、探地、重力积分与陡坡滑落

1. **胶囊体配置**：根节点 `localScale = (1, 1, 1)`。取 `R = 26214 / 65536`、`H = 122552 / 65536`，配置 `CharacterController`：`radius = R`、`height = H`、`center = (0, H * 0.5f, 0)`、`skinWidth = 5242 / 65536`、`minMoveDistance = 0f`、`slopeLimit = acos(MovementSlopeCos) * Rad2Deg`（`53.130758°`）、`stepOffset = min(2 * GroundDetectionSkinWidth, H - 2 * R)`（`0.199981689453125 m`）。底半球心 `B = TransformPoint(center) - up * (H * 0.5f - R)`。
2. **多命中无 GC 探地**：
   - 令 `skin = SkinWidth`、`gSkin = GroundDetectionSkinWidth`、`r = R - skin`、`lift = gSkin`。
   - 以 `B + up * lift` 为球心、半径 `r` 向下执行 **`Physics.SphereCastNonAlloc`**（复用预分配 `RaycastHit[]` 缓冲，零 GC）。设 `R_eff` 为底半球心到静止支撑面的法向接触距离（初值 `R + skin`），射程为 `lift + max(0, R_eff - r) / min(MovementSlopeCos, 0.2f) + snapBudget`。在 `GroundMask | SolidMask` 内查询，忽略自身和 Trigger，丢弃 `hit.distance <= 0f` 的初始重叠伪命中。
   - 球扫的法向余隙 `gapN = (hit.distance - lift) * ny + r - R_eff`，竖直余隙 `gapY = gapN / ny`。若以同一碰撞体的向下射线复核边缘法线，使用该射线的命中点 `Q` 与法线 `n` 重算 `gapN = dot(B - Q, n) - R_eff`。在 `GroundMask` 的可行面（`ny >= MovementSlopeCos`）中取覆盖支撑投影且 `gapY` 最小的一面。在 `SolidMask` 的非可行面中独立取球扫距离最短的陡面。
   - 验证**安全边与棱线支撑**时，将 `B` 正交投影到命中面，从投影点沿法线两侧各 `ContactEpsilon` 复核同一碰撞体，命中法线点积须 `>= 0.9999`。投影越缘时，仅在向下射线已复核该顶面、`abs(gapN) <= ContactEpsilon` 且投影到球扫命中点的水平距离 `<= EdgeProbeRadius` 时保留支撑。
   - 无实支撑且内球有命中时，取 `edgeLift = gSkin + skin / MovementSlopeCos`，从 `B + up * edgeLift` 以半径 `R_eff` 在 `GroundMask` 下扫 `edgeLift + snapBudget`。棱线的径向法线须可行、`-skin <= gapN <= snapBudget * ny`，且须由可跨步的高侧顶棱或两侧可行凸脊面确认。符合条件时取球扫距离最近的棱线，只有它的 `gapY` 小于现有支撑候选（或没有候选）才替换。
   - **Unity 接触标定**：在目标 Unity `6000.1.15f1` 版本中，先让原生 `Move` 落下至平地受阻后测量 `dot(B - Q, n)` 校准 `R_eff`，再在 `30°`、`52°` 坡独立检查静止残差 `|dot(B - Q, n) - R_eff| <= ContactEpsilon (0.01 m)`。
3. **支撑判定与下坡贴地吸附**：
   - 下坡贴地预算 `b = min(stepOffset, gSkin + length(vXZ) * simDt * tan(slopeLimit * Deg2Rad))`，`snapBudget = max(gSkin, b)`。
   - 实支撑 `Supported` 要求合法可行面且 `abs(gapN) <= ContactEpsilon`。`NearGround` 在实支撑、正余隙 `gapN > ContactEpsilon` 且 `gapY <= gSkin`、或 `RecoveryLimited` 时成立。无实支撑时 `GroundNormal = Vector3.up`，陡面法线独立保存。
   - 可行面 `gapN < -ContactEpsilon` 时提交 `up * -gapY`，然后复探。仅当复探仍有可行面且 `-skin <= gapN < -ContactEpsilon` 时标记**受限解穿 `RecoveryLimited`**。此时无向上垂速则跳过垂向推进，清向下垂速、滑速和挂边切速，`Supported` 仍为 `false`。已发布的空中段继续等实接触后结算。没有公开离地事件的静默空中段在撞击垂速 `<= 0` 时静默回到 `Grounded`，清 `IsSourceFalling` 而不发 `Landed`。
   - 当前实支撑时，将自主平面位移投影到支撑平面并保持其长度。用投影位移加附加位移预测落脚位置，只有预探存在可行候选且 `abs(gapY) <= snapBudget` 才采用投影位移。其余情况沿原水平步走出支撑。
   - 水平步后复探。若步前实支撑、`VerticalSpeed <= 0`、附加位移的 `y <= 0`，且可行面 `gapN > ContactEpsilon`、`gapY <= b`，则提交 `-up * gapY` 并复探。已在接触容差内时吸附位移为 `0`。台沿下方无可达面时同帧开始垂向推进。
4. **解析重力积分与实际速度**：
   - 无支撑时取 `v0 = max(vy, -MaxFallingSpeed)`，无向上冲量时设有效重力 `g = Gravity * GravityMultiplier`：
     - 若 `g > 0`，令达到终端速度的剩余时间 `tau = min(dt, max(0, (v0 + MaxFallingSpeed) / g))`，位移 `dy = v0 * tau - 0.5f * g * tau * tau - MaxFallingSpeed * (dt - tau)`，`vy = max(-MaxFallingSpeed, v0 - g * dt)`；
     - 若 `g <= 0`，`dy = v0 * dt`。
   - 理想无阻碍静止下落 `0.5 s`：`vy = -17 m/s`，解析积分下落距离 `4.25 m`；`1.0 s` 末速 `-25 m/s`。
   - 水平步后无实支撑且无受限解穿，或仍有向上垂速时，按接触选择陡面滑落或自由落体积分。实支撑或受限解穿时仅保留 `max(0, vy)`，清滑速和挂边切速。
   - 所有子移动完成后计算 `ActualVelocity = dt > 1e-5f ? (endPos - startPos) / dt : Vector3.zero`，严禁直接取最后一次 `CharacterController.Move` 的 `velocity`。
5. **禁爬、台阶过滤与沿陡坡滑落**：
   - 步前实支撑，或可行面正余隙 `gapY <= stepOffset` 且未锁存起跌，才检查障碍顶面。跨步要求顶面可行、立面处相对支撑高度 `-ContactEpsilon <= rise <= stepOffset` 且上方有胶囊净空。阻挡时先走到截停点。剩余 XZ 位移若违反阻挡法线半平面，则取最贴近请求且满足全部约束的边界切向，无可行切向则停止。承重时的正向坡面升量限于调整后切向在支撑面允许的升量。
   - 在 `up.y >= 0.9999` 的 `BoxCollider` 上，胶囊轴在盒体局部 X、Z 两向同时越界时，选世界尺度越界量较大的一侧立面为法线，保留最近角点。移动方向压向立面（`dot(dir, nH) < 0`），或径向逼近外角（`dot(dir, radial) < 0`，`radial` 从角点指向胶囊轴），均触发阻挡过滤并关闭本步原生 `stepOffset`，即使指令沿立面切向。
   - `KeepCornerClearance` 处理角点与胶囊轴的法向分量大于零、且点到胶囊轴段的竖向余隙绝对值小于 `R_eff` 的接触。若从低于接触点 `ContactEpsilon` 的胶囊轴向内射线未在 `R_eff` 内证实连续陡立面，则沿法线补 `clamp(-dot(offsetXZ, adjusted) / dot(offsetXZ, nH), 0, |tangent|)`，再按全部半平面重裁并限制为剩余步长。
   - 最近陡面在 `abs(gapN) <= ContactEpsilon` 时记为**陡面接触 `SteepContact`**。若 `ny > 0`、`-skin <= gapN < -ContactEpsilon`，且支撑球心在陡面上的正交投影仍由同一真陡面复核，也算皮肤层内接触。水平段在受阻或步前陡面接触时令 `stepOffset = 0`，否则恢复配置值。步末仍有陡面接触也置零。
   - `SteepContact`、`ny > 0`、无实支撑且 `vy <= 0` 时，沿坡下单位方向 `s = normalize(ProjectOnPlane(-up, n))` 解析推进。切向加速度 `aSlide = g * sqrt(max(0f, 1f - ny * ny))`，限速 `V = MaxFallingSpeed`。首次取 `u0 = clamp(dot(lastActualVel, s), 0f, V)`，续滑把上步切向速度投影到新 `s` 后同样裁剪。
     - 若 `aSlide > 0`，`tau = min(dt, (V - u0) / aSlide)`，`ds = u0 * tau + 0.5f * aSlide * tau * tau + V * (dt - tau)`；否则 `ds = u0 * dt`；
     - 提交 `s * ds`，更新 `SlideSpeed = min(V, u0 + aSlide * dt)`、`VerticalSpeed = SlideSpeed * s.y`。
   - 自由落体受截时若无可行接触、剩余行程 `> 1e-5 m` 且已进入陡面皮肤层，只回收不超过本步实际下落行程的 `-steep.gapY`，再复探。离开陡面后的自由落体继承上一垂速，清陡坡滑速。
6. **失去安全边后的挂边释放 `ReleaseHangingEdge`**
   - 自由落体步 `dy < 0`，可行候选不存在或 `gapN > ContactEpsilon`，且无陡面接触时，若实际下降小于理论行程的一半或已有挂边切速，则检查胶囊下方真实棱线。取外球半径 `edgeRadius = R + skin + ContactEpsilon` 和抬高量 `liftEdge = edgeRadius + gSkin`，从 `B + up * liftEdge` 在 `SolidMask` 下扫 `liftEdge + skin`。保留距离为正、点位于底球心下方、在半径内且有水平径向分量的非自身接触。
   - 去重后对各棱线取 `outwardXZ * offset.y / |offset|²`，求均值并按多面约束裁剪。对侧接触抵消时，依次用请求水平向、上一挂边速度、角色前向寻找可行导向。仍无解时按世界轴确定性选择可行切向，幅度沿用接触投影的平均长度。
   - 沿选定方向用上一挂边速度投影与切向重力解析积分，速度受 `MaxFallingSpeed` 限制，有位移时关闭 `stepOffset`。若存在挂边接触，复探并限制垂速为 `clamp(实际下降的有符号位移 / dt, 积分后的 vy, 0)`。无挂边接触时清挂边切速。
   - 同一时间步仅积分一次重力；脱离陡面时先保留该 `VerticalSpeed` 再清 `SlideSpeed`，接着按第 4 步自由落体；获得可行支撑时清 `SlideSpeed` 与向下 `VerticalSpeed`。

### 5.3 两值 `LocomotionMode` 与成对事件

`Supported`、`NearGround` 与位置均取 B3 完成全部子移动、必要吸附及复探后的同一份快照。`Supported` 蕴含 `NearGround`；有 `NearGround` 则 `OffTime = 0`，否则 `OffTime += simDt`。公开模式离地宽限 `UngroundedGraceSeconds = 0.10 s`；内部起跌锁存 `IsSourceFalling` 可在公开模式仍为 `Grounded` 时先变为 `true`（供空中减速、禁转与测高使用），是否受重力只看当前是否实支撑。

| 旧模式 | 本步条件（按表从上到下优先） | 新模式与操作 |
|---|---|---|
| 任意 | `simDt <= 0` | 保持所有状态，不探地、不计时、不发事件 |
| `Airborne` | `Supported` 且碰撞前垂速 `<= 0` | 先用锁存高度生成 `LandingSample`，再转 `Grounded`、清垂速与本段锁存；只向已发 `LeftGround` 的段发布 1 次 `Landed` |
| `Grounded` | `Supported` 或 `NearGround` | 保持 `Grounded`，清临时起跌锁存及待确认段；仅 `Supported` 更新最后支撑脚底 Y 并清向下垂速；事件数为 0 |
| `Grounded` | `!NearGround` 且 `OffTime < 0.10 s` | 保持 `Grounded`，按实际支撑推进重力；达到起跌射线门时可锁存 `IsSourceFalling` 与 `SourceStartY`，不发公开事件 |
| `Grounded` | `!NearGround` 且 `OffTime >= 0.10 s` | 转 `Airborne`，开启公开空中段并发布 1 次 `LeftGround`；保留已锁存的 `SourceStartY` |
| `Airborne` | 其他（含仅 `NearGround`） | 保持 `Airborne`，已锁存的 `SourceStartY` 持续至实落地；不重复发 `LeftGround` |

- 首次失去实支撑时记录 `LedgeY`。每个正时间步取移动后脚底 `foot`，用同位置 `NearGround` 更新 `OffTime`。若未锁存、无 `NearGround` 且 `OffTime >= SourceMinUngroundedFrames / ReferenceHz`，从 `foot` 向下射线 `10 m`，未命中或距离 `>= StartFallingMinHeight (0.5 m)` 时置 `SourceStartY = foot.y`、`IsSourceFalling = true`。
- 在 `Grounded` 宽限内恢复 `NearGround` 时丢弃临时起跌锁存，公开事件计数保持为 `0`；已开启的 `Airborne` 段仅在实落地时结算。先计算 `GeometricDrop = max(0, LedgeY - foot.y)` 与 `SourceDrop = IsSourceFalling ? max(0, SourceStartY - foot.y) : 0`，再清锁存标志。
- 初始化、复位或传送时静默探地，清空旧段与事件配对标记；空中出生时以出生脚底初始化 `LedgeY`，初始 `Airborne` 段静默落地，从首次真实 `Grounded -> Airborne` 起开始成对发布事件。

### 5.4 帧约束与跨阶段衔接边界

- 阶段 A 顶部无条件（含死亡收尾态，在 `IsAlive` 判定前）先调用 `Movement.BeginFrameIntent()` 与 `Rotation.BeginFrameIntent()`；死亡回调 `HandleDied()` 同步清空当帧意图。
- 当帧限速取所有非负上限的最小值（无提交为 `-1` 无上限）；禁移/禁转按 OR 合并；增量位移按向量和累加。禁移只抑制自主移动输入，显式附加位移仍按需提交。零 `simDt` 时丢弃瞬时位移，下一帧重新提交。
- 跨帧持久移速倍率按稳定整数 `sourceKey` 存取（同 key 覆写、不同 key 连乘），帧意图重置不修改持久倍率表。
- **阶段 4 衔接边界**：① 后续接入面板移速倍率时，仅作用于 `Walk / Run` 档，`SlowWalk` 仅乘潜行与负重倍率；② 后续冰霜/减速异常一律走 `SetSpeedMultiplier` 与动作/动画速率倍率，严禁复用顿帧 `_localTimeScale` 缩放 `simDt`。

## 第 6 章　`MovementConfig` 与运行数据定义

### 6.1 共享配置（`MovementConfig : ScriptableObject`）

公开属性统一用 `PascalCase`，序列化后备字段用 `[SerializeField] private` + `_camelCase`（例如 `[SerializeField] private float _slowWalkSpeed`）。配置资产绝对只读，运行态计时器与历史样本全部由角色实例持有。

| 属性及类型 | 单位与默认值 | 用途说明 |
|---|---|---|
| `float SlowWalkSpeed, WalkSpeed, RunSpeed` | m/s：`2f`、`2.5f`、`6f` | 三档地面基础速率 |
| `float StealthSpeedMultiplier, MovementSpeedScale, CharacterScale` | 倍率：`45875/65536`、`1f`、`1f` | 潜行倍率与基础缩放 |
| `float SlowWalkInputThreshold, WalkRunInputThreshold` | 摇杆半径：`6553/65536`、`42596/65536` | 输入档位严格阈值 `T0 / T1` |
| `float Acceleration, Deceleration, AirDeceleration` | m/s²：`80f`、`40f`、`40f` | 地面加减速与空中基础减速 |
| `Vector2[] AirDecelerationKeys` | 5 个 `(m²/s², 倍率)` 点（见 §2.2） | 分段线性空减曲线，禁止用自动切线曲线替代 |
| `bool Use2DAcceleration, UseInputAveraging, UseDirectionSmoothing` | `false`、`true`、`false` | 速度求解三项开关 |
| `float DirectionSmoothTime, DirectionSmoothMaxRadSpeed` | `0.25 s`、`180 rad/s` | 方向平滑参数 |
| `float RotationChangeSpeed, HeroTurnAngle` | `720 °/s`、`120°` | 身体转速与冲刺折返角阈值 |
| `float SourceMaxPlanarSpeed, MinimalIdleTurnAngle`；`TurnRule[] GenericTurns` | `0 m/s`、`10°`、空数组 | 预留配置字段与通用规则结构（`Enabled`、`AngleIdeal`、`AngleFrom`、`AngleTo`、`SpeedFrom`、`SpeedTo`、标识） |
| `float Gravity, MaxFallingSpeed, StartFallingMinHeight`；`int SourceMinUngroundedFrames` | `34 m/s²`、`25 m/s`、`0.5 m`、`2` | 重力与起跌锁存参数 |
| `float FallDamageStartHeight, FallKillHeight, FallDamageMultiplier` | `7.5 m`、`10 m`、`0.5` | 跌落分档与严重度参数 |
| `float Radius, Height, ControllerRadiusOverride`；`bool FootAtRoot` | `26214/65536 m`、`122552/65536 m`、`0 m`、`true` | 胶囊体型参数 |
| `float SkinWidth, GroundDetectionSkinWidth, EdgeProbeRadius, MinMovementSnap` | m：`5242`、`6553`、`9830`、`3276` 分别除以 `65536` | 接触皮肤与探地参数；`MinMovementSnap` 不赋给 `minMoveDistance` |
| `float ControllerSlopeCos, ControllerWallCos, MovementSlopeCos, MovementWallCos` | `0.5`、`0.5`、`39321/65536`、`0.5` | 坡角与墙角阈值；主角常态以 `MovementSlopeCos / MovementWallCos` 为准 |
| `bool FlattenWallCollisions` | `false` | 预留配置 |
| `float UngroundedGraceSeconds, ReferenceHz` | `0.10 s`、`60 Hz` | 公开离地宽限与时间窗参照频率 |
| `LayerMask GroundMask, SolidMask` | 绑定 `WorldStatic`、`Terrain` 并排除角色层 | 物理探地层掩码 |
| `bool UseSlopePostprocess, BlendSpeedParameter, CompensateEntityScale, EnableDirectionalParameters` | `false`、`false`、`false`、`false` | 动画表现四项开关 |
| `float BlendSpeedParameterSpeed, MaxLeanVelocityAngleChangeSpeed` | `2 s⁻¹`、`180 °/s` | 表现速率与倾斜基准 |
| `float SpeedSmoothTime, LeanSmoothTime, AngleSmoothTime` | `0.2f`、`0.15f`、`0.1f`（精确值见 §2.4） | Animator 参数阻尼平滑时间 |

**派生量与 `OnValidate` 校验**：
- `InputWindowSeconds = 8f / ReferenceHz`、`SourceFallDelay = SourceMinUngroundedFrames / ReferenceHz`
- `StepOffset = min(2f * GroundDetectionSkinWidth, Height - 2f * Radius)`、`MinMoveDistance = 0f`、`ProbeRadius = Radius - SkinWidth`
- `ContactEpsilon = 0.01f`，`EffectiveContactRadius` 初值 `Radius + SkinWidth`（经 §5.2 平地标定与斜坡核验）
- 校验不变式：`0 <= T0 < T1 <= 1`、`Height >= 2 * Radius > 0`、`0 < SkinWidth < Radius`、`ReferenceHz > 0`、加减速与重力非负、`FallKillHeight > FallDamageStartHeight`、`AirDecelerationKeys` 横坐标严格递增。

### 6.2 单帧意图与实例运行态

| 数据类型 | 完整阶段 1 载荷、单位与初始化 | 生命周期 |
|---|---|---|
| `CharacterControlInput`（`readonly struct`） | `Vector2 MoveAxis`（单位圆，默认 `0`），`bool RunHeld, StealthRequested`（默认 `false`） | `PlayerInputComponent.Sample(rawDt)` 每帧生成；切换型潜行按键仅在新按下边沿翻转，冲刺获准时取消潜行锁存 |
| Movement 帧意图 | `Vector3 WorldDirection`、`float Magnitude`（`0–1`）、`bool SprintRequested, StealthRequested, BlockMove`、`float MaxSpeed`（`-1` 无上限）、`Vector3 ExtraDisplacement`（世界 m） | A 顶部重置；先写自主输入再叠加约束；持久倍率表另按整数 key 维护 |
| `MotionStep`（`readonly struct`） | `Vector3 PlanarVelocity`（步末 XZ，m/s）、`Vector3 PlanarDisplacement`（本步自主 XZ，m）、`Vector3 ExtraDisplacement`（世界 m） | B1 提交一次；B3 仅在实支撑有效时按坡面投影自主位移，附加位移消费一次即清 |
| Movement 实例 | 公开只读 `PlanarVelocity`、`MovementWeightMultiplier`、`Gait`、`IsStealth`、`TurnMatch`；私有 `_previousVelocity`、`_planarVelocity`、`_movementWeightMultiplier = 1f`、`_directionDampVelocity = 0f`、输入时间窗。`Gait` 枚举：`Idle, SlowWalk, Walk, Run` | 每正步先采时间窗再读上步 B3 的 `Motor.IsSourceFalling`；折返边沿报告并重武装；自主平移用梯形积分 `(_previousVelocity + PlanarVelocity) * (simDt * 0.5f)` |
| Rotation 实例 | 公开只读 `Forward`、`YawDegrees`；私有 `_frameTurnBlocked`；显式朝向读取 Movement 的 `HasFacingOverride` / `DesiredFacing` | 检查帧禁转与 `Motor.IsSourceFalling`；对未归一化 `PlanarVelocity` 检 `sqrMagnitude >= 0.5625f` 后更新 yaw |
| Motor 实例 | 公开只读 `Mode`、`Supported`、`NearGround`、`GroundNormal`、`IsSourceFalling`、`ActualVelocity`、`VerticalSpeed`；私有 `_offTime`、`_sourceStartY`、`_ledgeY`、`_lastSupportedFootY`、`_slideSpeed`、`_publicAirEpisodeOpen` 与挂起 `MotionStep` | B3 移动复探后统一提交快照；无支撑时 `GroundNormal = Vector3.up`，陡面法线单独保存 |
| `LandingSample`（`readonly struct`） | `float SourceDrop, GeometricDrop, RelativeSeverity`；`FallBand { Safe, DamageRange, Lethal }` | Safe=0，DamageRange 按 §3.5，Lethal=1；每个由 `LeftGround` 打开的公开空中段结算一次 |
| Animation 实例 | 20 槽 distance/time、游标、`pLast`、上次 XZ、各参数目标/显示/阻尼速度、Animator 参数哈希 | 初始化缓存哈希；复位清缓冲与阻尼；静止持续填零距离样本 |

## 第 7 章　阶段 1 脚本清单与精确接口契约

### 7.1 文件、装配与依赖

路径前缀为 `Assets/Scripts/`。抽象基类不单独挂载；通用 `Character` 省略表现组件时须保持空安全，带动画的 Hero 验收预制体挂载完整表现组件。

| 文件路径 | 继承及挂载位置 | 更新契约 | 必需依赖与主要只读输出 |
|---|---|---|---|
| `Characters/Core/Character.cs` | `MonoBehaviour`，角色根 | 唯一角色 `Update()`；A/B/C 三个 `internal` 方法 | 本变体需 Controller、Movement、Rotation、Motor；公开 `Faction`、`IsAlive`、`UseInternalUpdate` 及组件只读属性 |
| `Characters/Core/CharacterComponentBase.cs` | `abstract MonoBehaviour` | 初始化、幂等事件绑定、有序 `ResetComponent`；无通用 `Tick` | `Owner`、`IsInitialized`；仅由 `Character` 注入 |
| `Characters/Controllers/CharacterControllerBase.cs` | `abstract CharacterComponentBase` | `public abstract void Tick(float rawDt, float simDt)`，A | `Owner`；每个角色仅一个活动主控制器 |
| `Characters/Controllers/PlayerInputComponent.cs` | `MonoBehaviour`，Hero 根 | `CharacterControlInput Sample(float rawDt)`，仅由 `PlayerController.Tick` 调用 | 新版 Input System 绑定 + 测试快照注入接口；暴露 `ClearPendingEdges()`、`ResetInputState()`、`Current` |
| `Characters/Controllers/PlayerController.cs` | `CharacterControllerBase`，Hero 根 | `public override void Tick(float rawDt, float simDt)`，A | Input、CameraController 平面基、Movement；`ResetComponent()` 委托 Input 复位 |
| `Characters/Movement/CharacterMovementComponent.cs` | `CharacterComponentBase`，角色根 | `internal void Tick(float simDt)`，B1；帧重置在 A 顶部被动调用 | Config、Motor、Owner；公开只读 `PlanarVelocity`、`Gait`、`IsStealth`、`HasFacingOverride`、`DesiredFacing`、`MovementWeightMultiplier`、`TurnMatch` |
| `Characters/Movement/CharacterRotationComponent.cs` | `CharacterComponentBase`，角色根 | `internal void Tick(float simDt)`，B2 | Movement、Motor、根 Transform；公开只读 `Forward`、`YawDegrees`；支持 `BlockTurnThisFrame()`，不改位置 |
| `Characters/Movement/CharacterMotorComponent.cs` | `CharacterComponentBase`，角色根 | `internal void Tick(float simDt)`，B3 | `UnityEngine.CharacterController`、Config、层掩码；公开只读 `Mode`、`Supported`、`NearGround`、`GroundNormal`、`IsSourceFalling`、`ActualVelocity`、`VerticalSpeed`；事件 `LeftGround` / `Landed` |
| `Characters/Presentation/CharacterAnimationComponent.cs` | `CharacterComponentBase`，`Presentation/Model` | `internal void Tick(float simDt, float localTimeScale)`，C | 验收 Hero 需 Animator、Motor、Movement；缺可选参数静默跳过；公开只读 `CurrentLinearSpeed`、`SpeedTarget` |
| `Game/CameraController.cs` | `MonoBehaviour`，场景摄像机 | `LateUpdate()`，D | 绑定 Hero 跟随点，保持俯视旋转与初始偏移；公开只读 `PlanarForward` / `PlanarRight` |
| `Characters/Movement/MovementConfig.cs` | `ScriptableObject` | 共享只读，无 Tick | §6.1 全部只读属性；实例资产放 `Assets/GameData/Configs/MovementConfig.asset` |
| `Characters/Controllers/CharacterControlInput.cs` | `readonly struct` | A 当帧值，无挂载 | §6.2；`LocomotionMode`、`LandingSample`、`MotionStep`、`TurnRule` 等载荷随所属模块定义 |

### 7.2 生命周期与受控接口

`Character.Awake()` 依次缓存强类型引用（含非活动子节点表现组件）、收集 `GetComponentsInChildren<CharacterComponentBase>(true)`、逐个调用 `Initialize(this)`、校验必需组件并置 `IsAlive = true`。`Initialize` 防重入并设置 `Owner` → `OnInitialize()` → `IsInitialized = true` → 若已启用则补 `BindEventsInternal()`；`OnEnable`/`OnDisable` 以独立 `_eventsBound` 保证幂等。组件 `Awake()` 仅缓存自身 Unity 引用，依赖 `Owner` 的逻辑放 `OnInitialize()`，跨组件事件放 `OnBindEvents()` / `OnUnbindEvents()`。

```csharp
// CharacterComponentBase
internal void Initialize(Character owner);
protected virtual void OnInitialize();
protected virtual void OnBindEvents();
protected virtual void OnUnbindEvents();
public virtual void ResetComponent();

// CharacterMovementComponent
internal void BeginFrameIntent();
internal void SetMoveIntent(Vector3 worldDirection, float magnitude, bool sprint, bool stealth);
internal void LimitSpeedThisFrame(float metresPerSecond);
internal void BlockMoveThisFrame();
internal void AddDisplacementThisFrame(Vector3 worldDelta);
internal void SetSpeedMultiplier(int sourceKey, float multiplier);
internal void RemoveSpeedMultiplier(int sourceKey);
internal void Tick(float simDt);

// CharacterRotationComponent
internal void BeginFrameIntent();
internal void BlockTurnThisFrame();
internal void Tick(float simDt);

// CharacterMotorComponent
internal void Submit(in MotionStep step);
internal void Tick(float simDt);
public LocomotionMode Mode { get; }
public bool IsSourceFalling { get; }
public Vector3 ActualVelocity { get; }
public event System.Action LeftGround;
public event System.Action<LandingSample> Landed;

// CharacterAnimationComponent
internal void Tick(float simDt, float localTimeScale);
```

补充契约：
- `LimitSpeedThisFrame` 忽略负值，`0` 为有效限速，多来源取最小值；`SetSpeedMultiplier` 接收非负倍率，同 `sourceKey` 覆写、不同 `sourceKey` 连乘。
- `BlockMoveThisFrame()` 向输入时间窗提交 `0` 并将本帧目标速度硬钳为 `0`，压掉本步自主位移，但不屏蔽 Motor 重力与显式附加位移；普通松杆必须走减速链。
- `Submit` 仅在 `simDt > 0` 时由 Movement 每步调用一次，Motor 在 `Tick` 消费并清空；`simDt <= 0` 时 Movement 丢弃瞬时位移返回，Motor 清挂起步返回；复位同样清挂起步。
- `CharacterMotorComponent` 内部维护唯一私有方法 `MoveWorld(Vector3 delta)` 封装 `CharacterController.Move`，所有水平/贴地/下落/滑落提交一律走该方法。

### 7.3 单帧调用顺序与有序复位

1. `Character.Update()`：若 `!UseInternalUpdate` 返回；仅此处读取 `rawDt = Time.deltaTime`，`rawDt <= 0` 直接返回。全局暂停切入时由暂停入口调用 `PlayerInputComponent.ClearPendingEdges()`，恢复时同步硬件按键基线。
2. `internal float AdvanceLocalTime(float rawDt)`：若 `_hitstopTimer > 0`，先 `_hitstopTimer = max(0, _hitstopTimer - rawDt)`；再取 `_localTimeScale = _hitstopTimer > 0 ? 0f : 1f`，返回 `simDt = rawDt * _localTimeScale`（计时归零当帧即恢复模拟）。`TriggerHitstop(duration)` 取较大值。
3. `internal void TickControlAndAction(float rawDt, float simDt)`：全态顶部无条件先调用 `Movement.BeginFrameIntent()` 与 `Rotation.BeginFrameIntent()`；随后 `IsAlive` 时调用 `PlayerController.Tick(rawDt, simDt)`（内部依次 `Sample(rawDt)`、读镜头平面基、调 `SetMoveIntent`）。局部顿帧期间 `simDt == 0` 但输入仍消费 `rawDt`。
4. `internal void TickLocomotionAndResources(float simDt)`：B1 `Movement.Tick(simDt)` 推进时间窗并按上次 B3 的 `Motor.IsSourceFalling` 求速后 `Submit`；B2 存活时 `Rotation.Tick(simDt)` 按门限更新朝向；B3 `Motor.Tick(simDt)` 执行唯一物理位移、探地、模式切换与配对事件发布（更新后的标志下帧生效）。`simDt <= 0` 时 Movement 跳过 `Submit`，Rotation 保持 yaw，Motor 清挂起步返回。
5. `internal void TickPresentation(float simDt, float localTimeScale)`：调用 `Animation.Tick(simDt, localTimeScale)`，维护 `Animator.speed = localTimeScale`，正时间步同步 Speed/Lean/Direction/Grounded/Stealth 与 20 槽线速度，保持 `applyRootMotion = false`。
6. `CameraController.LateUpdate()`：跟随主角并发布下帧镜头平面基。
7. `ResetCharacter()`：阶段 1 依次执行 `_controller?.ResetComponent()`（委托 `PlayerInputComponent.ResetInputState()` 清潜行锁存、挂起边沿、当帧快照并以当前硬件状态重设基线）→ `Movement` → `Rotation` → `Motor` → `Animation` → 清 `_hitstopTimer`、置 `_localTimeScale = 1f`、`IsAlive = true`。后续按 `Architecture_v4.0.md §9.4–9.5` 顺序扩展为 `Action → Controller → StatusEffect → Stats → Health/Stamina/Focus/Combat → Targeting/Movement/Rotation/Motor → Animation`。

## 第 8 章　白模测试场景与 Unity Play Mode 量化验收

**场地与采集**：在同一静态层布置带米刻度的 40 m 平直跑道、0° 标定面、30° 上/下坡、52°/54° 临界坡、55°/59° 中间带、60°/61°/70° 墙面阈值测试坡、竖墙与直角墙角、0.15/0.25 m 台阶、两平面接缝、深度 >0.5 m 的窄沟，以及有平坦着陆区的 0.3、2、7.5、8.75、10、12 m 台。坡面长度至少 8 m，台沿有明确脚底标高。使用编程输入快照或恒定回放，同一相机 yaw，正常负重，倍率全为 1，切换测试帧率前关闭 VSync。采集每步 `rawDt`、`simDt`、摇杆模长、档位、原始/平均目标、步末 `v`、请求/实际位移、`gapN/gapY`、支撑法线、`Mode`、`IsSourceFalling`、`vy`、滑速、两种高度、事件计数、Speed 目标/显示值。

| 勾选 | 操作 | 通过条件 |
|---|---|---|
| [ ] 01 | 定向输入 `m = 0`、`T0`、`T0 + 1/65536`、`T1`、`T1 + 1/65536`；松开奔跑键 | 依次 `Idle`、`Idle`、`SlowWalk`、`SlowWalk`、`Walk`。每档稳态保持 `2 s`，实测水平速与 `0`、`0`、`2`、`2`、`2.5` 的误差均 `<= 0.03 m/s` |
| [ ] 02 | 满杆走、按住冲刺、释放冲刺并进入潜行；另在半杆潜行 | 满杆稳定值依次为 `2.5`、`6`、`1.75 m/s`，半杆潜行为 `1.399994 m/s`，误差均 `±0.03`。潜行中允许冲刺的首帧清潜行；无独立第四档速度 |
| [ ] 03 | 同一档对比 W、W+D；镜头绕 Y 转 90° 再按 W | 对角/直线稳态速比 `1 ± 0.005`。W 的世界方向随镜头转 `90° ± 1°`；正俯视回退无 NaN |
| [ ] 04 | 60 Hz，时间窗全零，满杆 Normal 冲刺由静止起步 | 第 1、4、8 个模拟样本的平均目标为 `0.75`、`3`、`6 m/s`（`±0.015`）；基准加速度 `80` 足以令步末速度逐样本达到这些目标 |
| [ ] 05 | 60 Hz，稳定 6 后松杆，检验命令速度和停距 | 第 1 帧平均目标 `5.25`，第 7 帧 `0.75`，第 8 帧目标 `0`、步末速约 `0.08333`，第 9 帧步末为 `0`。梯形积分总停距 `0.40139 ± 0.015 m`；停稳后 `1 s` 漂移 `< 0.005 m`，速度不反号 |
| [ ] 06 | 调试快照单步测试两种加速，`v = (2, 0)`，目标 `= (0, 2)`，`dt = 1/60` | 二维分支输出 `(1.05719, 0.94281) ± 0.002`；标量分支且无方向阻尼输出 `(0, 2) ± 0.002`。帧限速设 `0` 后持续输入，目标必须变零 |
| [ ] 07 | 稳定满速后瞬间反向；分别测试普通走与冲刺 | 原始反向意图当帧可供折返判定；稳定冲刺满足 §3.4 时只报告一次开始匹配，`119°` 不匹配、`121°` 匹配；普通走无 Run 匹配。单步置未归一化速度为 `0.74`、`0.75 m/s` 且与身体相差 `90°`，前者转角为 `0`，后者开始转动。身体每帧转角 `<= 720 * simDt + 0.1°`，转完累计 `180° ± 1°`，不瞬移；精确反向采用确定性符号规则 |
| [ ] 08 | 平地标定后在 30°、52° 坡静置 1 s，从空中落至 30° 坡；沿 30° 上下坡各冲刺 2 s | 直接测 `dot(B - Q, n) - R_eff`，静止时绝对值 `<= 0.01 m`、持续 `Supported`、向下垂速为 `0`、静止吸附位移为 `0`。落坡产生一次配对 `Landed`。沿坡稳态 `6 ± 0.06 m/s`，水平 `5.196 ± 0.08`；下坡模式闪烁 `0` 次，2 m 台沿不提前吸附 |
| [ ] 09 | 从坡底依次向 52°、54°、55°、59°、60°、61°、70° 输入；另试斜撞竖墙、滑离陡面 | `52°` 可走；`54°/55°/59°` 不形成可行支撑且位于中间带，`60°` 起符合墙角阈值。用 `ny = MovementSlopeCos`、`ny = 0.5` 单测等号。对非可行坡持续输入，越过初始皮肤修正后 `1 s` 净上升 `<= 0.02 m`。无支撑时 `GroundNormal = up`，沿陡面滑落时 `abs(VerticalSpeed - SlideSpeed * s.y) <= 0.01 m/s`；离面首步沿用旧垂速积分，实落地后滑速为 `0`。斜撞墙保留切向，脱离墙角后 `0.25 s` 内恢复移动 |
| [ ] 10 | 走过 0.15/0.25 m 台阶；以窄沟或注入接触快照制造 `4/60 s`、`7/60 s` 的连续无 near（射线距离 `> 0.5 m`） | 低阶可上，高阶正面不能爬。短段达到内部起跌门但早于 `0.10 s` 恢复 near，保持 `Grounded`、`LeftGround/Landed` 各 `0`、临时起点清空。长段在首个累计时间 `>= 0.10 s` 的步尾发 1 次 `LeftGround`；恢复实支撑发 1 次 `Landed`，持续接触不重发 |
| [ ] 11 | 无阻碍从 `vy = 0` 自由落体；另以 60 Hz 构造上步已发布 `IsSourceFalling = true`、本步水平速初值 `6`、反向满杆 | `0.5 s` 时 `vy = -17 ± 0.05 m/s`、解析下落位移 `4.25 ± 0.04 m`；`1 s` 末速 `-25 ± 0.05`。空中单步平面速 `5.33333 ± 0.01`，yaw 变化 `0°`，输入窗仍收到反向样本。重复此步时保持公开 `Mode == Grounded`，起跌锁存相同则减速和禁转结果一致 |
| [ ] 12 | 从 2、7.5、8.75、10、12 m 平台离开并实际落地；对高度分档喂精确边界 | 每次正常离地只发 1 次 `LeftGround`、1 次 `Landed`，`GeometricDrop` 对平台高差误差 `<= 0.10 m`。`SourceDrop` 等于确认帧移动后脚底 Y 减落地 Y（误差 `<= 0.02 m`）。对 `SourceDrop = 7.5`、`8.75`、`10` 的分档分别为 `Safe/0`、`DamageRange/0.25`、`Lethal/1`。30 Hz 下首步步后无 near 且射线深度 `>= 0.5 m` 时，`IsSourceFalling` 当步锁存且 `SourceStartY` 为步后 Y；复位/传送取消旧事件段 |
| [ ] 13 | 30 / 60 / 144 fps 各重播：5 s 满速段、急停、0.5 s 自由落体；按模拟时间插值采相同时间点 | 满速段各为 `30 ± 0.05 m`，停距三组差 `<= 0.025 m`（理论对照依次为 `0.40556`、`0.40139`、`0.40017 m`）；下落位移组间差 `<= 0.04 m` |
| [ ] 14 | 固定跑速贴墙记录目标/显示速度；用有支撑相位的行走片段重放 | 碰墙后第一个完整无位移帧 `SpeedTarget <= 0.03`，稳态显示趋零。平地稳态 `SpeedTarget` 与实速误差 `<= 0.03`。令 `PlanarVelocity = 0`，纯竖直自由落体、被动陡坡滑落、单帧 `0.10 m` 外部推移三者 `SpeedTarget` 均须为 `0`。令自主平速为 `6`、实际速度为 `(2, -15, 0)` 且 `IsSourceFalling = true`，Normal 档输出 `2 ± 0.01`。连续 10 步支撑中段脚底滑移 `<= 0.05 m`；关闭/开启 Animator 对根节点 5 s 位移差 `<= 0.01 m` |
| [ ] 15 | 输入同向样本、90° 转向样本；向 20 槽依次注入 10 对 `(0.1 m, 0.1 s)` 和 10 对 `(0.1 m, 0.05 s)` | 稳态同向 `LeanTarget = 0`；90° 的 `1/60 s` 突变归一后绝对值为 `1`。窗口显示 `Round(2 / 1.5, 1) = 1.3 m/s`。普通主角探索 `DirectionTarget = 0`，空绑通道无运行错误 |
| [ ] 16 | A 段两来源依次提交上限 `2`、`1`、额外 `0.10 m`，下一帧全不提交；另在顿帧中采样按键 | 同帧有效帽为 `1`，注入只执行一次；次帧无帽且无额外位移。`simDt = 0` 时位置、转角、均值和宽限不推进，输入消费 `rawDt`，`Animator.speed = 0`；冻结帧 `Submit` 为 `0`，Motor 挂起步清空；解冻首帧只消费本帧位移。全局暂停前积压的边沿恢复触发 `0` 次；潜行时复位，`IsStealth = false` 且已按住的切换键须松开重按才再次翻转 |
| [ ] 17 | 对角色模块做静态扫描并观察调用计数 | 角色关键逻辑 `Update` 定义仅 `Character` 一处；`Time.deltaTime` 直接读取仅 `Character.Update` 一处；所有 `CharacterController.Move` 归 Motor 同一私有入口；Camera 仅 `LateUpdate`；`applyRootMotion = false`；无 `Animator.SetTrigger`、无运行帧 `GetComponent` |

白模通过上述全部容差验收后，再微调动画资源的步幅与接触帧；不得为掩盖滑步擅自修改第 2 章的角色基础速度。
