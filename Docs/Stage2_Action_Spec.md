# 阶段 2 · 动作、预输入、闪避、跳跃、耐力与目标锁定实现规格

适用 Unity `6000.1.15f1`、URP `17.1.0`、Input System `1.14.0`。本文件定义阶段 2 开发与验收。阶段 1 常态移动继续按 [Stage1_Movement_Spec.md](Stage1_Movement_Spec.md) 执行，架构按 [Architecture_v4.0.md](Architecture_v4.0.md) §1.3、§2.3、§7.2、§9.3–9.5、§12.2 执行。

## 第 1 章　阶段 2 目标、范围与止损边界

### 1.1 交付目标

同一俯视角主角可完成短按闪避、长按冲刺、轻甲垫步派生、冲刺到缺口自动跳、耐力消耗与恢复、目标锁定及绕步。动作成立后，逻辑时间先决定无敌、入队、打断和位移，表现层再用执行序号同步动画。以阶段 1 白模和已有 Hero 为基线，在新增白模验收装配中覆盖功能；本规格下的开发工作与原版取证分开。

| v4.0 切片 | 阶段 2 实施内容 | 后续边界 |
| --- | --- | --- |
| M3 输入与动作 | 同键消歧、单槽队列、打断窗口、垫步、三档翻滚、跳跃。对动作成功启动递增序号 | 阶段 3 接近战、受击和死亡 Action。现阶段保留强制取消和窗口契约，测试用 Action 仅存在于测试程序集 |
| M2 运动执行 | `LocomotionMode { Grounded, Airborne }`、动作平面速度覆盖、Motor 受控起跳、实际着地配对 | 保留阶段 1 的坡面、陡坡、阶梯、探地、重力及跌高链。水、墙爬、移动平台、角色间软推挤按 v4.0 归属 |
| M5 耐力与负重 | 默认 Normal，运行时四档覆盖。耐力、耗尽冻结、脱战免冲刺费 | 负重源暂由角色实例提供，阶段 4 装备接管。血、韧、专注、属性、物品按各自阶段接入 |
| M3/M8 视图与锁定 | 单目标硬锁优先、软锁、失效重选、战斗横移、跳落表现、纯表现冲刺折返 | 测试靶使用轻量世界标记。敌人 AI、击中目标吸附、倒地翻滚、头部叠加与潜行扩展按后续阶段接入 |

### 1.2 架构红线

1. 排他底盘与单个主 Action 并存。主 Action 是角色实例上的缓存普通 C# 对象。同一时刻至多一个主 Action。普通移动能否并行由动作意图决定。地面、下落和 180° 冲刺折返均保持在各自原有运动或表现通道。
2. 角色 `Update()` 和 `Time.deltaTime` 仅由 `Character` 持有。阶段 A 顶部在生死分支外清理 Movement、Rotation 当帧意图。输入消费 `rawDt`，模拟与资源消费 `simDt`，顿帧期间两者分开。相机在 `LateUpdate()` 运行。
3. 角色根的常规位移全部经 Motor 私有 `MoveWorld(Vector3 delta)` 中唯一的 `CharacterController.Move`。既有 `Motor.Teleport(Vector3)` 继续作为离散传送入口。根 yaw 仅 Rotation 写入。地面支持仍由预分配缓冲的 `SphereCastNonAlloc` 判定，剔除 `hit.distance <= 0` 后分别筛选支撑与陡面。
4. 生命修改权归未来的 `CharacterHealthComponent`，伤害结算归未来的 `DamageSystem`。测试靶的 `IsAlive` 是测试/可锁定状态，不新增角色生命源。装备数据未来归 Equipment，外观归 Model。阶段 2 的负重覆盖只传数据，不驱动网格挂载。
5. 逻辑时间轴主导无敌、入队、打断和动作生效。近战接入时由逻辑扫掠查询。Unity 动画事件仅用于声音等表现。禁止使用 `OnTriggerEnter` 驱动近战命中。
6. Animator 关闭 `applyRootMotion`。禁止 `Animator.SetTrigger`。`CharacterActionComponent` 每次成功启动递增执行序号，表现同步每次启动，包括同名状态重播。
7. 当帧约束重置后由活跃来源重新写入。禁止从一个来源清掉另一个来源的限制。普通速度的持久倍率继续沿用 `SetSpeedMultiplier` 的稳定来源键。Action 结束与取消使用同一幂等清理。
8. 共享 `Config` / `Definition` 只读。初始化缓存组件、查询缓冲和 Animator 哈希。运行帧禁止创建集合/委托、LINQ、层级查找组件和分配式查询。沿用新版 Input System 和测试注入。生成或更新 Unity 序列化资产一律由幂等 Editor API 工具完成。

### 1.3 实现证据与缺口处理

原版实测来源为 [阶段 2 原版证据报告](C:/Users/g2839/.codex/visualizations/2026/12/07/01a24ff3-dff8-7052-80ce-490cb6629fce/stage2-original-evidence.canvas.tsx) 板块 1–7。第 2–3 章把原始资产数值、本轮交叉复核及单机契约分别写明。运行时采用表中的单机默认值。无敌、取消、方向符号、脱锁与 `SkipAheadTime` 以本轮纠偏为准。原版耐力负值门控和耗尽惩罚缺少完整方法体，单机公式由本轮拍板。本文件的全部运动关键点为原创参数化采样，原包总长度与起跳速度只用作取值标定。

## 第 2 章　主角阶段 2 默认参数

### 2.1 输入、负重与队列

| 字段或规则 | 默认值 | 含义 |
| --- | --- | --- |
| `ButtonReleaseWindow` | `0.25 s` | 用 `rawDt` 计时。释放 `<= 0.25` 触发闪避，仍按住 `> 0.25` 才申请冲刺 |
| `EnableQuickStepDoubleTapToRoll` | `true` | 关闭时采用原版新版无双击分支的行为；Fast 再按走普通垫步请求 |
| `ButtonDoubleTapWindow` / `DoubleTapAngleThreshold` | `0.35 s` / `80°` | 双击时间与夹角均为含等号的上限 |
| `UseLastValidMoveInputWindowForQuickstep` | `0.20 s` | 最近有效输入年龄 `< 0.20` 可复用；否则取角色背向 |
| 移动有效阈值 | `m > 6553/65536`（`0.0999908447265625`） | 复用阶段 1 门限；单位圆摇杆。向量零判断平方阈值 `1e-8` |
| 冲刺输入档阈值 | `m > 42596/65536`（`0.64996337890625`） | 保留阶段 1 的严格大于边界 |
| `QuickStepDirections` / `MinDistanceToTargetForFrontStep` | `8` / `3.00 m` | 有目标且平面距离 `< 3.00` 才重选正前向槽 |
| `QueueTtl` | `0.25 s`（模拟秒） | 单机保护值。原版证据未确定独立全局 TTL |
| 动作请求优先级 | 自动跳 `10`、调试主动跳 `20`、普通闪避 `30`、垫步派生轻滚 `40` | 数值大者覆盖；同值用后发生者。死亡及复位清槽，不形成排队请求 |
| 普通移动取消 | 移动输入 `m > 6553/65536` | 在显式移动窗无条件开放本途径，优先尝试已允许启动的动作请求 |
| 停止前进的短按锁定门控 `IsBlockingRun` | 有硬锁或软锁，合用键按住且 `0 < holdTime < 0.25 s` | 分按键时专用闪避按下不挂该计时，也不篡改合用键状态 |

负重比用上限档顺序比较。默认 `Normal`。阶段 2 的速度倍率用下表单机标称值，普通动作费用不再乘负重倍率。

| `WeightClass` | 上限及区间 | `normalLoad` | 自主移速倍率（原版 Raw → 单机） | 回复倍率 | 普通闪避 |
| --- | --- | --- | --- | --- | --- |
| `Fast` | `ratio <= 0.35` | `true` | `72088 → 1.10` | `1.20` | `QuickStep`，符合资格再次触发时派生 `FastRoll` |
| `Normal` | `0.35 < ratio <= 0.60` | `true` | `65536 → 1.00` | `1.00` | `NormalRoll` |
| `Heavy` | `0.60 < ratio <= 1.00` | `true` | `58981 → 0.90` | `0.80` | `FatRoll` |
| `Encumbered` | `ratio > 1.00` | `false` | `55704 → 0.85` | `0.60` | `None` |

`normalLoad` 为真时，慢走/走/冲刺基础速度为 `2.00 / 2.50 / 6.00 m/s`。超重时，慢走维持 `2.00 m/s`，走/冲刺基础速度为 `2.00 / 2.50 m/s`。依次应用阶段 1 潜行倍率、负重倍率和既有持久来源倍率，无其它来源时超重走/冲刺稳态为 `1.70 / 2.125 m/s`。空中减速曲线、输入窗和普通转向继续使用阶段 1 原值。

### 2.2 原始动作时间轴与有效窗口

原版启动跳游标由 `DodgeRollData.Execute` / `QuickStepData.Execute` 应用，并由 `DodgePlayerControllerPlugin.SetupActionBeforeExecution` 决定 `SkipAheadTime`。本批插件的 Min/Max 相同。QuickStep 为 Raw `4364`，即 `0.06658935546875 s`，约 4 个参考帧。翻滚为 Raw `10918`，即 `0.166595458984375 s`，约 10 个参考帧。引用 60 Hz 仅用于换算。Unity 动作时钟以 `0` 开始，执行用右栏有效值，严禁启动时再跳一次模拟游标。

| 单机档位 | 原版动作资产 / QDB GUID | 原始 `Duration` Raw / 秒 | `SkipAheadTime` Raw | 有效总长默认（秒） |
| --- | --- | --- | --- | --- |
| 轻甲垫步 | `heroQuickStepNormalData` / `140676560558208568` | `47489 / 0.724625` | `4364` | `0.658` |
| 轻翻滚 | `heroNeutralFastRollData` / `4448873707991603323` | `76061 / 1.160599` | `10918` | `0.994` |
| 中翻滚 | `heroNeutralNormalRollData` / `4362547932857460516` | `80827 / 1.233322` | `10918` | `1.067` |
| 重翻滚 | `heroNeutralFatRollData` / `4044692298593978561` | `174762 / 2.666656` | `10918` | `2.500` |
| 自动或调试跳跃 | `heroAutoJumpData` / `4502379852983583185` | `167116 / 2.549988` | `0` | `1.250`（原版 `InAir=81920/65536`，单机用作主 Action 上限） |

原始窗口为 `[RawStart/65536, RawEnd/65536)`。换轴公式 `effective(raw) = max(0, (raw − SkipRaw) / 65536)`。末列为本规范明确的运行时 float 字面量，按毫秒落表，窗口均为左闭右开。第三列原始 `Mask` 仅作溯源。**ID 10 入队忽略 Mask**，因此三档翻滚在其入队窗内也接收符合阶段准入的闪避请求。ID 4 使用按位交集；ID 2 同时开放一般动作打断与移动取消。

| 档位 | ID 与含义 | 原 Mask | 原始 Raw 起止 | 原时间轴（s） | 扣跳点后（s） | **单机默认（s）** |
| --- | --- | --- | --- | --- | --- | --- |
| `QuickStep` | 10 预输入 | -1 | 17476–47489 | [0.266663, 0.724625) | [0.200073, 0.658035) | **[0.200, 0.658)** |
| `QuickStep` | 4 指定动作类型取消 | 32 | 36044–47489 | [0.549988, 0.724625) | [0.483398, 0.658035) | **[0.483, 0.658)** |
| `QuickStep` | 4 指定动作类型取消 | 989 | 34952–47489 | [0.533325, 0.724625) | [0.466736, 0.658035) | **[0.467, 0.658)** |
| `QuickStep` | 4 指定动作类型取消 | 2 | 16384–47489 | [0.250000, 0.724625) | [0.183411, 0.658035) | **[0.183, 0.658)** |
| `QuickStep` | 7 无敌 | -1 | 3276–21845 | [0.049988, 0.333328) | [0.000000, 0.266739) | **[0.000, 0.267)** |
| `QuickStep` | 31 垫步中标记 | -1 | 0–47429 | [0.000000, 0.723709) | [0.000000, 0.657120) | **[0.000, 0.657)** |
| `QuickStep` | 2 任意动作及移动取消 | -1 | 44782–47489 | [0.683319, 0.724625) | [0.616730, 0.658035) | **[0.617, 0.658)** |
| `FastRoll` | 35 翻滚中段 | -1 | 12014–31675 | [0.183319, 0.483322) | [0.016724, 0.316727) | **[0.017, 0.317)** |
| `FastRoll` | 10 预输入 | 2 | 17476–76061 | [0.266663, 1.160599) | [0.100067, 0.994003) | **[0.100, 0.994)** |
| `FastRoll` | 4 指定动作类型取消 | 18 | 38229–76061 | [0.583328, 1.160599) | [0.416733, 0.994003) | **[0.417, 0.994)** |
| `FastRoll` | 2 任意动作及移动取消 | -1 | 41506–76061 | [0.633331, 1.160599) | [0.466736, 0.994003) | **[0.467, 0.994)** |
| `FastRoll` | 7 无敌 | -1 | 6553–34952 | [0.099991, 0.533325) | [0.000000, 0.366730) | **[0.000, 0.367)** |
| `NormalRoll` | 35 翻滚中段 | -1 | 15291–32768 | [0.233322, 0.500000) | [0.066727, 0.333405) | **[0.067, 0.333)** |
| `NormalRoll` | 10 预输入 | 2 | 26214–80827 | [0.399994, 1.233322) | [0.233398, 1.066727) | **[0.233, 1.067)** |
| `NormalRoll` | 4 指定动作类型取消 | 18 | 48059–80827 | [0.733322, 1.233322) | [0.566727, 1.066727) | **[0.567, 1.067)** |
| `NormalRoll` | 2 任意动作及移动取消 | -1 | 50244–80827 | [0.766663, 1.233322) | [0.600067, 1.066727) | **[0.600, 1.067)** |
| `NormalRoll` | 7 无敌 | -1 | 7645–33860 | [0.116653, 0.516663) | [0.000000, 0.350067) | **[0.000, 0.350)** |
| `FatRoll` | 35 翻滚中段 | -1 | 20753–32768 | [0.316666, 0.500000) | [0.150070, 0.333405) | **[0.150, 0.333)** |
| `FatRoll` | 10 预输入 | 2 | 25122–174762 | [0.383331, 2.666656) | [0.216736, 2.500061) | **[0.217, 2.500)** |
| `FatRoll` | 4 指定动作类型取消 | 18 | 68812–174762 | [1.049988, 2.666656) | [0.883392, 2.500061) | **[0.883, 2.500)** |
| `FatRoll` | 2 任意动作及移动取消 | -1 | 74274–174762 | [1.133331, 2.666656) | [0.966736, 2.500061) | **[0.967, 2.500)** |
| `FatRoll` | 7 无敌 | -1 | 12014–33860 | [0.183319, 0.516663) | [0.016724, 0.350067) | **[0.017, 0.350)** |

QuickStep、轻滚和中滚自有效 `t=0` 起即无敌，持续 `0.267 / 0.367 / 0.350 s`。重滚在 `0.017 s` 才开始，持续 `0.333 s`，在 `0.350 s` 结束。QuickStep 普通接攻击、接垫步、移动取消分别始于 `0.183 / 0.483 / 0.617 s`；另有 Raw 掩码 989 的类型窗始于 `0.467 s`。轻、中、重滚接攻击/翻滚分别始于 `0.417 / 0.567 / 0.883 s`，自由/移动取消分别始于 `0.467 / 0.600 / 0.967 s`。本批选用的四份资产无 ID 3、9 或 40，普通移动取消由 ID 2 开放，冲刺仅能在普通移动接回后重新评估。

原版 Jump 的 ID 2 是 `[0, 167116/65536)`，ID 36 是 `[0, 81920/65536)`。单机 `JumpAction` 显式声明 `InAir [0, 1.250)`，允许入队窗 `[0, 1.250)`，没有普通移动取消或普通同层打断窗。主 Action 在实落地或离开 `InAir` 时退出，正常请求仍按各自地面准入在后续步处理。

### 2.3 运动、费用与回复门控

| 档 | 名义标量位移 × 倍率 | 目标行程（m） | 起手混合时长 | 过程方向限速 | 收尾目标 yaw 限速 | 启动费 / 基础冻结 |
| --- | --- | --- | --- | --- | --- | --- |
| `QuickStep` | `3.7414 × 0.55` | `2.057770` | `0.75 s`，`InitialSpeed = 8.00 m/s` | `250°/s` | `720°/s`（单机上限） | `8 SP / 0.40 s` |
| `FastRoll` | `3.9721 × 1.40` | `5.560940` | `0.15 s` | `250°/s` | `360°/s` | `12 SP / 0.40 s` |
| `NormalRoll` | `3.9996 × 1.40` | `5.599440` | `0.15 s` | `250°/s` | `360°/s` | `8 SP / 0.40 s` |
| `FatRoll` | `5.3013 × 0.80` | `4.241040` | `0.15 s` | `170°/s` | `200°/s` | `8 SP / 0.50 s` |
| `Jump` | 第 3.5 节原创曲线，`1.00` | 无阻挡且完整走到 `1.25 s` 时前向 `6.65` | 初始前向 `6.00 m/s`、垂直 `3.97 m/s` | 固定起跳方向 | 主动作期间锁 yaw | `0 SP / 0 s` |

| `StaminaConfig` 字段或常量 | 默认值 | 判定口径 |
| --- | --- | --- |
| `MaxStamina` / `BaseRecoveryPerSecond` | `50 SP` / `35 SP/s` | 初始及复位充满；回复乘负重档倍率 |
| `RunCostPerSecond` / `FreeRunOutOfCombat` | `10 SP/s` / `true` | 通过地面冲刺和实际位移门控才扣费。扣费帧回复为 0 |
| `RunDisplacementGate` | `6554/65536 = 0.100006103515625 m²/s` | 严格比较全三维 `Δp.sqrMagnitude / simDt > gate` |
| `AllowNegativeStamina` / 角色无限耐力覆盖 | `true` / `false` | 普通耗耐请求需 `CurrentStamina > 0` 或无限；允许扣为负值 |
| `DefaultRecoveryFreeze` | `0.50 s` | 未设置动作专用冻结的耗耐动作默认值，跳跃 0 SP 不启动冻结 |
| `MinimalNoSPPunishmentSeconds` / `MaximalNoSPPunishmentSeconds` | `0.55 / 2.00 s` | 单机插值端点，来源为原版上下限，不将该插值归为实测原版公式 |
| `RunUnlockStamina` | `10 SP` | 持续按住时须 `> 10` 清除 Run 锁存；松开或无限耐力另外清除 |
| 默认战斗态 | 有效敌对锁定，或角色实例测试覆盖 | 阶段 3 可注入显式战斗状态源；阶段 2 无战斗系统依赖 |

### 2.4 自动跳、锁定与表现参数

| 模块与字段 | 默认值或条件 | 数值来源/用途 |
| --- | --- | --- |
| 自动跳输入平方 | 严格 `> 4096/65536 = 0.0625` | 模长严格大于 `0.25` |
| 自动跳上步水平实速 | 严格 `> sqrt(327/65536) × 60 = 4.238236246880889 m/s` | 采用给定的独立速度阈值，非 60 fps 不改变数值 |
| 前探方向 | 位移方向与输入方向点积 `< 0.25` 时改用输入 | 均取归一化 XZ；精确 `0.25` 保留位移方向 |
| `GapZOffset`、`RayStartHeight`、`GapRayLength` | `0.90 / 0.20 / 1.70 m` | 距脚底的偏移 |
| 两盒半尺寸、垂直净空 | `(0.20, 0.85, 0.50) m`，盒底高出脚底 `0.01 m` | 净空是以 Unity 脚底作原点的适配。检测层沿用 `WorldStatic` / `Terrain` |
| `InAirSeconds`、`MinimumLandingAge` | `1.25 / 0.10 s` | 实接地且已下降才可提前完成 |
| `AllowManualJumpKey` | `false` | 测试或 Inspector 配置入口，复用 JumpAction |
| `FastJumpFallReactionHeight` | `4.00 m` | `LandingSample.GeometricDrop <= 4` 为 Light，`> 4` 为 Heavy |
| 硬锁半径、垂直容差和评分全锥角 | `20.00 m`、上/下 `10.00/10.00 m`、`360°` | 平面距离严格大于 20 m 才因为超距清非 Boss 硬锁 |
| 软锁获取、维持半径 | `8.00 / 20.00 m` | 保留当前目标用较大半径 |
| 软锁获取上下容差、维持最大高度 | 上 `4.00 m`、下 `3.00 m`；维持 `20.00 m` | 维护时比较绝对相对高度 |
| 软锁全锥角、黏性、偏置 | `180°`、`0.25`、`0.10` | 黏性与偏置只作用于当前软目标 |
| 目标基础权重、距离/角权重 | `W=1.00`（默认靶）、角常量 `0.25`、角二次系数 `0.75` | 分数公式见 §3.7 |
| 软锁出视锥宽限 | `1.50 s`（模拟秒，到时清） | 非 Boss 硬锁在视锥外立即失效 |
| 切目标输入、同向重触发门槛 | 摇杆死区模长 `0.35`，连续有效方向反向判定 `dot < 0` | 回死区及按键释放可重武装。单机不增加固定秒数冷却 |
| 硬/软锁普通面向限速、LOS 起点 | `720°/s`、脚底上 `1.20 m` | LOS 使用静态遮挡，目标锚点由标记提供，白模默认锚点高 `1.00 m` |
| 防守评分同分容差、目标缓存上限 | `0.000001`、`64` | 先比较得分、再距离、再正的稳定 ID |
| 动作 / 收尾 / 落地切入过渡 | 启动 `0.05 s`、转换收尾 `0.04 s`、落地 `0.06 s` | 均是固定时长，计时和可打断权由逻辑决定 |
| 折返过渡和播放 | 切入 `0.05 s`，播放 `1.00×`，`0.816667 s` 到达尾部；被抢占过渡 `0 s` | 只消费 `TurnMatch.StartedSide` |
| 轻/重落地表现时长 | `0.483500 s` / `1.050000 s` | 轻落地按 `LandingSpeed=0 / 5 m/s` 混合 |
| 横移 Speed 树和角阻尼 | `0 / 1.5 / 3 m/s`；角阻尼 `0.10000000149 s` | 战斗待机/慢/快方向树，冲刺使用阶段 1 Ground 树 |

### 2.5 阶段 3 预留的程序化后摇

以下为当前配置默认值。阶段 2 的闪避与跳跃使用第 2.2 节显式时间段。后摇公式由 `CharacterAction` 提供，只有 `UseProceduralInterrupts` 与攻击类型同时成立时采用。

| 参数 | QDB Raw | 单机 float |
| --- | --- | --- |
| `InputQueueingOffsetRecoveryPercentage` | `0` | `0.00` |
| `AttackInterruptByMovementRecoveryPercentage` | `11796` | `0.18` |
| `AttackInterruptByActionRecoveryPercentage` | `11796` | `0.18` |
| `AttackInterruptByAttackRecoveryPercentage` | `3276` | `0.05` |
| `ComboEndInterruptByMovementRecoveryPercentage` | `32768` | `0.50` |
| `ComboEndInterruptByActionRecoveryPercentage` | `32768` | `0.50` |
| `ComboEndInterruptByAttackRecoveryPercentage` | `32768` | `0.50` |

## 第 3 章　逐模块逻辑与公式规格

### 3.1 输入采样、同键消歧与方向选择

1. `PlayerInputComponent.Sample(rawDt)` 每帧由 Controller 唯一调用。现有 `Player/Sprint` 作为合用键，保留既有键盘 Left Shift、手柄左杆点击绑定。阶段 2 增加 `Player/Dodge` 专用 Button 动作，默认可未绑定，绑定后按下沿触发。若配置中把同一设备控件同时绑定给两动作，合用键拥有该控件，专用边沿不重复派发。专用键没有长按转换。
2. 按键事件只记录顺序和状态，`Sample` 以 `rawDt` 推进输入计时。若上次正时间样本结束时已经按住合用键，先给本段加 `rawDt`，再依输入事件先后结算边沿。新按下从 `0` 开始，采样间隔内完成的按下加释放仍捕获一次短按。释放时曾越过阈值或累计 `> ButtonReleaseWindow` 即判长按段结束。累计 `<= ButtonReleaseWindow` 且本段见过合法按下才发布一次 `TapReleased`。仍按住且累计严格 `> ButtonReleaseWindow` 后置 `HeldOverThreshold`，直到松开。两个来源在同帧都触发时只提交一次闪避请求，较晚的合格边沿提供时间。缓存用初始化分配的固定边沿缓冲，白模容量 `32`，记录溢出诊断并同步硬件基线，不能重复制造按下。测试可直接给同样的有序边沿。局部顿帧照常推进，`rawDt <= 0` 时保持状态且不再次消费同一份边沿。
3. 目标锁定本帧更新后评估 `IsBlockingRun`。合用键需已长按、输入超过阶段 1 高阈值、耐力许可，才把 `sprint=true` 提交给 Movement。按住期间若硬锁或软锁有效且 `0 < holdTime < 0.25`，即使外层请求冲刺也阻挡。当冲刺获准且推杆过高阈值时清潜行锁存。专用闪避按下仅产生请求，有效主 Action 的运动接管压过自主冲刺。
4. 保留 `PlayerInputComponent.ReadMove(InputAction)` 的未处理摇杆值路径、阶段 1 相机平面基和单位圆裁剪。在 A 阶段每个有效移动样本记录世界 XZ 单位向量和原始时钟。闪避请求生成时先取当前有效向量，再取年龄严格小于 `0.20 s` 的历史向量，最后取 `-Rotation.Forward`。原版新版默认分支另有方向调试位。本项目按已拍板的单机规则支持无输入背向回退。
5. QuickStep 以请求接纳时的角色平面前向作为八向基，求绕 `+up` 的带符号角，舍入到最近的 `45°` 槽。正好位于两个槽中间时向绝对角较大的槽舍入，`±180°` 是同一后向。如有效目标平面距离 `< 3.00 m` 且量化结果为正前 `0°`，取未量化角同侧的 `±45°`。未量化角恰为零时取目标相对前向的角符号，仍同轴则取 `+45°`。翻滚横移使用解析出的连续方向，表现树可连续插值。无效向量不进入方向比较。
6. 手动跳使用现有 `Player/Jump`（Space、手柄 South）。`AllowManualJumpKey=false` 时忽略。硬锁新增 `Player/LockTarget`（Tab、手柄右杆点击）；切目标用专用 `Player/TargetSwitchAxis` 值动作绑定手柄右杆，保留 `Player/Previous` / `Player/Next` 的键盘 1/2 和手柄 DPad 左右作为左右键。禁止把 `Player/Look` 的鼠标位移喂给切锁。所有新动作仅在阶段 2 变体启用。

### 3.2 单槽请求、生命周期与序号

阶段 2 请求的动作类型为 `QuickStep: QuickDodge`、翻滚：`Dodge`、跳跃：`Default`。使用 `[Flags] ActionTypeFlags : int`。枚举口径如下，不以优先级替代类型。

| 值 | 标志 |
| --- | --- |
| `0, 1, 2, 4, 8` | `None, Default, Melee, Ranged, Special` |
| `16, 32, 64, 128` | `Dodge, QuickDodge, Block, Parry` |
| `256, 512, 1024, 2048` | `Finisher, MeleeMiss, Turn, Stunt` |
| `-1` | `All`，专用于窗掩码。表现折返不会提交 `Turn` |

例如 `Melee | Dodge = 18`，Raw 989 为 `Default | Ranged | Special | Dodge | Block | Parry | Finisher | MeleeMiss`。只在 ID 4 执行 `(incomingType & mask) != 0`，ID 10 接收任何支持的动作类型。ID 2 为同层动作通用窗，也供移动取消。自然退出发生在有效总时长，不依赖释放帧或 Animator 结束。

**每步仲裁顺序**

1. 一个角色仅一个 `ActionRequest?` 槽。捕获时记录请求种类、方向/输入快照、优先级、输入原始时间、入队模拟时刻、派生的源执行序号。空闲可接收；活跃时在 ID 10、当前可打断窗，或 §3.3 派生快捷路径成立时才接收。局部顿帧仍可按当前冻结住的游标接收请求。入队不扣费、不抢占。
2. 已有有效槽时，新优先级较小即拒绝，相同或较大即覆盖，TTL 从新接纳时的模拟时间起算。同一采样里先提交低优先级再提交高优先级，等值以输入事件次序决定。死亡、复位和全局暂停清空。成功切入带 `ClearQueuedActionOnEnter` 的动作同时清槽，Jump 为 `true`，四档闪避为 `false`。负重档切换只丢弃旧档未执行的闪避请求。当前动作档及费用保持启动快照。
3. A 段使用本步起点 `simClock` 先丢弃已满足 `simClock - queuedAt >= QueueTtl` 的请求，再判定是否可消费。当 `simDt <= 0` 不启动、不打断、不推进 TTL 和动作。普通请求被现有动作暂挡时保留至有效窗口、TTL 或清槽条件。ID 10 只影响新入队，离开入队窗本身不清已存请求。执行机会到达时重新校验缓存世界方向的有效性、档位、模式、耐力和探地条件。入队时的方向结果随请求保存，执行时不因转视角或切锁重新解释；尝试启动时先移出槽，失败不反复每帧试扣。AutoJump 仅在正时间且空槽空动作时生成，进入消费前复查 §3.5 条件。已排队的人手请求优先。
4. 能启动的请求先于普通移动取消。无成功动作启动而输入超过低门槛且 `CanInterruptByMovement(now)` 成立时，调用 `OnCancel(Movement)`，同一步把主动移动交回底盘。该步最多一次启动。失效的派生请求按 §3.3 丢弃。自然结束不丢弃仍有效的普通槽。
5. `CanStart` 是纯检查。所有检查成功后，若有旧动作先确认抢占许可，再调用旧动作 `OnCancel(Replaced)`，结算新启动费，给新实例清零运行字段，赋非零 `ExecutionId`，调用 `OnStart`。启动费用结算与切换是一段主线程提交，中途不调用外部监听者触发第二次仲裁。费用校验与结算使用同一次读取的耐力/模式，派生豁免口径见 §3.3。失败不消耗执行序号。每角色使用 `ulong`，仅成功启动递增，`0` 表示无活动实例，复位不回卷计数。表现读 `ActiveExecutionId`，自然结束变 `0`。
6. `OnStart` 的当前时间为 `0`。每个正步从 `t0` 推进到 `t1 = min(t0 + simDt, Duration)`，动作在 A 就本步提交运动与朝向。按时间戳查询用 `[start,end)`，对跨界步，移动积分和资源切片按实际区间，不把整步当成同一阶段。到 `Duration` 标记自然退出；Motor 完成该步后由协调器结算 `OnEnd`，允许末步请求完整消费。B3 着地通知可将 Jump 标为自然退出；B 段的收口不启动下一动作。没有动作时底盘仍按阶段 1 跑。
7. `OnEnd` 和 `OnCancel` 调用同一幂等清理，按执行序号保证只执行一次。清除动作私有角度、派生资格、临时表现与碰撞意图，并按 §3.6 交接冻结时间。当帧终点快照仍供本次资源步和表现同步。每帧重置的 Movement/Rotation 意图不需跨帧撤销，也不得清掉别人的请求。死亡强制中止动作并清槽，无敌随动作退出同步失效；已结算启动费不返还。暂停清输入与槽，活动 Action 随模拟时钟冻结。

**可复用的程序化后摇扩展**。设 `a` 为首次攻击生效锚点，`b` 为最后生效锚点加本动作 `RecoveryTimeOffset`，`E` 为状态结束，`L = max(0, E - b)`。`GetActionQueueingStartTime` 返回 `(a + b) / 2`。令 `adj` 为末招时的 `L × (ComboEndInterruptByActionRecoveryPercentage - AttackInterruptByActionRecoveryPercentage)`，其它为 `0`，实际入队起点 `clamp((a+b)/2 - L × InputQueueingOffsetRecoveryPercentage + adj, 0, E)`。`t < b` 或无有效生效终点时归一值为 `-1`；若已达后摇且 `L = 0` 则为 `0`，否则 `p = clamp01((t-b)/L)`。从 `p >= 配置比例` 起，分别允许移动、一般动作及攻击取消。末招取各自的末招比例。当前动作类型须与 `Melee | Ranged | Special | MeleeMiss` 有交集且 `UseProceduralInterrupts = true`。后继动作类型与该攻击掩码有交集时走接攻击阈值。显式窗口按第 2 章处理，阶段 3 提供锚点与是否末招即可复用同一基类。

### 3.3 闪避变体、轻甲派生与阶段内转向

- 普通闪避只能在公开模式 `Grounded` 使用，捕获该执行实例的负重档与移动朝向。超重直接拒绝。有效方向解析按 §3.1，QuickStep 的起手 8 向解依 §3.1。
- **派生快捷放行**。当前活跃 `QuickStep` 从 Fast 启动，开关开启，第二次已消歧的闪避触发与第一笔请求的输入原始时间差在 `[0, 0.35 s]`，并且第一次解析出的实际垫步方向与第二次解析的连续 XZ 方向夹角 `<= 80°`，把第二笔请求变为 `FastRollFromQuickStep`。绑定当前垫步的执行序号，当前角色仍为 Fast，垫步仍活跃且地面准入有效才可执行。此路径直接打断垫步，即使尚未进入 ID 4 或 ID 2 窗。消费后该垫步实例不能再派生。任一识别条件不满足时，仍按普通档位入队与打断规则尝试普通请求。已识别的派生在等待中若源执行序号失效就丢弃。
- **派生费用写死**。普通耗耐准入仍是 `InfiniteStamina || CurrentStamina > 0`。派生执行时若尚有正耐，轻滚再按启动费记一笔 `12 SP`，可透支；不会退回垫步的 `8 SP`。若已在同一垫步启动时成功扣过 `8 SP`，且执行派生时 `CurrentStamina <= 0`，这一派生免费放行一回，保留已生效的耗尽惩罚，并提交轻滚自己的 `0.40 s` 动作冻结。无限耐力始终免扣。没有垫步付费凭据、错序号或无正耐时，其他常规请求仍拒绝。原版证实派生会尝试支付且有失败放行；这里把判定与扣费结果固定为单机规则。
- **三段翻滚**。ID 35 中段之前为 Start，窗内为 Mid，其后为 End。启动时以角色水平前向和首次解析的滚动方向锁存 `DirectionFacingAngleDelta = Vector3.SignedAngle(initialForward, initialRollDir, Vector3.up)`。三段位移使用本档 `RootMotionMultiplier` 和 §3.4 的标量。跨段按实际子区间推进，位移取该区间方向弧中点乘标量距离差，直行精确积分 `S(t1)-S(t0)`。身体 yaw 也按各子区间的时长限速，由 Rotation 在 B2 写入。

    - **Start** 固定 `currentRollDir = initialRollDir`，不提交身体转向请求，保持入场 yaw。整步都在 Start 时按 §5.3 禁转，锁定与平速朝向均不能接管。
    - **Mid** 有有效输入时，`currentRollDir` 沿最短弧朝输入转动，最多 `DirectionControl × 子区间时长`。无输入则沿用此前滚向。身体提交 `RotateY(currentRollDir, -DirectionFacingAngleDelta)`（绕世界 Y 轴），同样限速 `DirectionControl`。有无锁定均保持启动时的相对角，§4.2 的 `RollDirection` 随弧线转向仍保持该值。
    - **End** 滚动方向沿用 Mid 的输入与限速规则。有有效锁定目标时身体转向目标，轻/中滚限速 `360°/s`，重滚 `200°/s`。无目标时身体转向 `currentRollDir`，限速 `DirectionControl`。
- **QuickStep** 以八向起手，启动步锁定槽方向，后续按本档 `DirectionControl` 控制移动方向。有目标时身体转向目标，上限 `720°/s`。无目标时提交起手前向，保持入场 yaw。
- **边缘和碰撞**。地面闪避的平面位移按 §5.1 沿用阶段 1 Motor 的坡面投影、下坡贴地吸附、台阶及静态碰撞过滤。起手或过程中被墙挡住时，逻辑时间照常推进且不会为丢失位移补发。离开台沿进入公开 Airborne 或进入 `IsSourceFalling` 时，在当步 B3 后取消地面闪避，交还自然落体。已施加的位移、费用和着地对均保留。阶段 2 中仅按窗口发布 `Invincible`，ID 31 是选择性运动表现读数；主角与测试靶层设置使目标标记不阻挡移动。Stage 2 的这些资产没有 ID 9，保持静态世界碰撞有效。

### 3.4 原创动作位移关键点与混合

下表中的 `P(t)` 是单机创作的局部前向累计位移。每段作**分段线性**，最后一点后保持末值；横向和垂向位移及根旋转均为 `0`，垂向物理由 Motor 独立计算。原包全量位移采样未用于本表。表中 `S(t)` 是平地、无阻挡、方向不变时的最终标量基准，按以下公式计算，不对表中展示四舍五入后的 `S` 再拟合。

三档翻滚的累计位移在视觉 RollEnd 入口（Fast/Normal/Fat 为 0.561/0.633/1.833 s）达到总行程，至动作结束保持水平平台，起身段的解析速度为 0。入场混合、倍率、总时长和 ID 窗继续采用 §2.2 的定义。自然结束且无移动输入时清除覆盖速度的继承，跨过起身段的大步也从静止交还底盘。

| 档位 | 有效时间（s） | 原创 P（m） | 混合后 S 基准（m） |
| --- | --- | --- | --- |
| `QuickStep` | 0.000 | 0.0000 | 0.000000 |
| `QuickStep` | 0.100 | 0.8500 | 0.678655 |
| `QuickStep` | 0.250 | 1.9000 | 1.329790 |
| `QuickStep` | 0.420 | 2.9000 | 1.764103 |
| `QuickStep` | 0.560 | 3.5000 | 1.977115 |
| `QuickStep` | 0.658 | 3.7414 | 2.057770 |
| `FastRoll` | 0.000 | 0.0000 | 0.000000 |
| `FastRoll` | 0.017 | 0.0200 | 0.001726 |
| `FastRoll` | 0.150 | 0.7000 | 0.578159 |
| `FastRoll` | 0.317 | 2.3800 | 3.136477 |
| `FastRoll` | 0.450 | 3.6500 | 5.070443 |
| `FastRoll` | 0.510 | 3.9200 | 5.481602 |
| `FastRoll` | 0.561 | 3.9721 | 5.560940 |
| `FastRoll` | 0.994 | 3.9721 | 5.560940 |
| `NormalRoll` | 0.000 | 0.0000 | 0.000000 |
| `NormalRoll` | 0.067 | 0.1400 | 0.046246 |
| `NormalRoll` | 0.150 | 0.5200 | 0.452799 |
| `NormalRoll` | 0.333 | 2.2000 | 2.937670 |
| `NormalRoll` | 0.500 | 3.6500 | 5.082350 |
| `NormalRoll` | 0.600 | 3.9800 | 5.570450 |
| `NormalRoll` | 0.633 | 3.9996 | 5.599440 |
| `NormalRoll` | 1.067 | 3.9996 | 5.599440 |
| `FatRoll` | 0.000 | 0.0000 | 0.000000 |
| `FatRoll` | 0.150 | 0.2500 | 0.102415 |
| `FatRoll` | 0.333 | 1.0500 | 0.757870 |
| `FatRoll` | 0.600 | 2.0500 | 1.577189 |
| `FatRoll` | 1.000 | 3.4000 | 2.683269 |
| `FatRoll` | 1.550 | 5.0500 | 4.035145 |
| `FatRoll` | 1.720 | 5.2500 | 4.199009 |
| `FatRoll` | 1.833 | 5.3013 | 4.241040 |
| `FatRoll` | 2.500 | 5.3013 | 4.241040 |
| `Jump` | 0.000 | 0.0000 | 0.000000 |
| `Jump` | 0.100 | 0.6000 | 0.600000 |
| `Jump` | 0.250 | 1.5000 | 1.500000 |
| `Jump` | 0.500 | 2.9500 | 2.950000 |
| `Jump` | 0.750 | 4.3000 | 4.300000 |
| `Jump` | 1.000 | 5.5500 | 5.550000 |
| `Jump` | 1.250 | 6.6500 | 6.650000 |

设周期 `T`、混合时长 `B`、原标量倍率 `M`、初速 `v0`。QuickStep 取 `v0 = 8`。翻滚取 `v0 = clamp(dot(上步实测水平速度, 起手方向), 0, 8)`（m/s），此值在启动时锁存，检验基准为静止进入。定义入口权重 `b(t)` 与积分 `U(t)`。其中 `s = clamp(t, 0, B)`。

- QuickStep 用平滑前置混合 `b(t) = (1-s/B)^4`，`U(t) = B/5 × (1-(1-s/B)^5)`，`B = 0.75`。直接用线性权重衰减常量初速，未加入曲线前总行程就超过 `2.057770 m`，所以把前置权重及归一写作明确的单机适配。
- 翻滚用线性权重 `b(t) = 1-s/B`，`U(t) = s-s²/(2B)`，`B = 0.15`。
- Jump 的平面运动直接取 `S(t)=P(t)`，固定起跳方向和表中 `6.00 m/s` 首段速度。

每个原创线性子段 `[l,r]` 的斜率为 `p' = (P_i+1-P_i)/(r-l)`。累计 `R(t) = sum(M × p' × ((z-l) - (U(z)-U(l))))`，其中 `z = min(r,t)` 且只对 `z > l` 的子段求和。启动时锁存 `k = (M × P(T) - v0 × U(T))/R(T)`。最终 `S(t) = v0 × U(t) + k × R(t)`，瞬时速率 `v(t) = v0 × b(t) + k × (1-b(t)) × M × p'`。相邻关键点只保证累计位移连续，取右侧斜率，最后一点的步末自然退出即交还普通移动。本步平均速度 = 各子区间方向和位移增量之和除本步 `simDt`；步末速度用实际最后区间的 `v(t1)` 和指向。最后一步跨越 T 时位移只积分至 T。Editor/初始化校验严格递增时间、单调距离、正 `R(T)`、非负 `k`，将不合法的调参作为配置错误。阶段 1 自主移动的输入时间窗不参与这条曲线。

| 档位 | 基准入口 v0（m/s） | 基准 k（只作验收） | 基准总行程（m） | 基准峰值（m/s） |
| --- | --- | --- | --- | --- |
| `QuickStep` | 8.00 | 0.599232146 | 2.057770 | 8.000000 |
| `FastRoll` | 0.00 | 1.087720099 | 5.560940 | 15.319268 |
| `NormalRoll` | 0.00 | 1.056492798 | 5.599440 | 13.578530 |
| `FatRoll` | 0.00 | 1.024148523 | 4.241040 | 3.581722 |
| `Jump` | 0.00 | 1.000000000 | 6.650000 | 6.000000 |

### 3.5 自动跳、调试跳、受控起跳和落地

1. 自动跳条件同时成立才提交：`simDt > 0`、没有主 Action，`Motor.Mode == Grounded`，已获得本帧冲刺许可，上个有效 B 步 `Movement.Gait == Run`。当前输入平面模长平方严格大于 `0.0625`，Motor 上步实测水平速度严格大于 `4.238236246880889 m/s`。使用实测上步 `PlanarActualVelocity`，初始化、暂停恢复、传送后的无样本帧不得凭推杆替代。判定以固定物理速度阈值执行，帧率改变不重算这一阈值。
2. 取归一化实际上步位移方向 `Vhat` 与当前输入 `Ihat`，点积小于 `0.25` 时改用 `Ihat`，否则用 `Vhat`。设脚底 `p`、前点 `q = p + dir × 0.90`。从 `q + Vector3.up × 0.20` 向下 `Physics.Raycast`，长 `1.70 m`，过滤触发器，命中即拒绝。射线无阻才查询 `p` 与 `q` 的两个 `OverlapBoxNonAlloc`，朝向 `dir`，半尺寸 `(0.20,0.85,0.50)`，中心为对应点加 `0.86 m` 的世界 up，保证在脚底坐标下盒底与支撑面分离。复用 `Collider[16]`，使用 `SolidMask`，任何命中均拒绝，包括缓冲满。三项通过才可自动跳，保持无需预先找到另一端落点的判定口径。
3. 调试手动跳以 `AllowManualJumpKey` 为准，`Grounded` 时可从一次按下请求同一 `JumpAction`，省略冲刺、缺口与阈值条件。取有效世界推杆方向，失效时取角色正前。普通启动与手动均为 `0 SP`，并在 A 调用同一 Motor 起跳请求。原版主角主路径是冲刺条件下自动跳；项目已有 `Jump` 输入槽仅作为本阶段的调试入口。
4. A 中 `JumpAction` 以 §3.4 的平面曲线和固定基向提交覆盖速度，在首步提交 `3.97 m/s` 的受控初始垂速。垂向混合 `w(t)` 为以下原创点之间的分段线性，超过末点保持 `1`。它控制 Stage 1 基础重力 `g=34 m/s²` 的介入。每段从当前 `v_y` 开始，以 `a_y=-g × w(t)` 积分。若在长度 `h` 的子段 `w(t0)=w0`，斜率 `q`，则 `v_y(h)=v_y(0)-g(w0 h+q h²/2)`、`dy=v_y(0)h-g(w0 h²/2+q h³/6)`。精确切在曲线关键点和速度首次达到 `-25 m/s` 的时刻；后续按终端速度推进。终端截断使用该区间内最小非负根，没有加速度时直接保持已有速度。越过 0.25 s 后用现有恒重力积分等价实现。

| 有效时间（s） | 重力混合倍率 w(t) |
| --- | --- |
| 0.000 | 0.00 |
| 0.050 | 0.80 |
| 0.120 | 0.96 |
| 0.250 | 1.00 |
| 1.250 | 1.00 |

无碰撞时达到最高点的解析参考为 `0.156417 s`、高出起跳点 `0.368196 m`；无地面吸附时返回同一标高的参考时间为 `0.304654 s`。空气中保持起跳方向，默认无输入缩放；B3 探地允许被墙或顶挡住。动作模拟时间 `>= 0.10 s` 且下降时实际接触可支撑地面则提前结束，并使用同一对 `LeftGround` / `Landed`。满 `1.25 s` 未着地，结束主动作后继续自然下落，保留速度、起点及空中段配对标志。着地分级依据 `LandingSample.GeometricDrop` 从起跳脚底到落地脚底的高差，4.00 m 恰为 Light。独立原版落地数据及动画在 §4.3。该起跳段的 `SourceDrop` 与 `Band` 按 §5.2 第 3–4 点结算。没有起跳段的自然跌落沿用阶段 1 的来源高度和分级。

### 3.6 耐力、透支与冲刺锁存

1. 设 `SPmax=50`，步内按 `min(SPmax, SP + recovery)` 封顶。启动费与冲刺费均由 `CharacterStaminaComponent` 唯一写入。取得消费资格的扣费使用 `SP -= cost`，允许负值，不钳零。无限耐力为实例开关，免扣、不产生扣费冻结，`DisableRun` 清除；现有余额与冻结照常随模拟恢复。正费动作只有当前 `SP>0` 或无限才准入，§3.3 的一次派生豁免除外。0 SP 跳跃无需耐力准入。
2. 动作的基础冻结按 §2.3 记入本次执行序号的动作冻结钟 `fAction`。每笔实扣后若 `CurrentStamina <= 0`，取扣后余额 `SP = CurrentStamina`，计算 `NoSPFreeze = Lerp(0.55f, 2.00f, clamp01(-SP / SPmax))`。动作扣费时合入该动作的 `fAction = max(fAction, NoSPFreeze)`，在动作禁止回复期间保持全额。冲刺等非动作持续扣费时合入普通钟 `fGeneral = max(fGeneral, NoSPFreeze)`。恰扣至零也产生 `0.55 s` 惩罚。已获准的分段扣费逐笔按扣后余额重算，负耐时的动作准入仍按第 1 点。此插值为单机规则，原版证据仅确认负值配置与惩罚上下限。
3. 每帧先按物理结果判定实际冲刺。如果 B1 获准的普通地面移动处于 `Gait.Run`、未被 Action 覆盖或禁移、步初有支撑、且 `simDt > 1e-5 s`，则 B4 使用 B3 的实位移 `Δp`。当 `freeRunOutOfCombat=false` 或 `IsInCombat=true`，且 `Δp.sqrMagnitude / simDt > 6554/65536`，扣 `10 × simDt SP`，将本步回复系数置零。脱战免耗默认开启。使用完整三维位移，墙前静止、零时步、被覆盖的 Jump/Dodge 不因持键扣冲刺费。该阈值本身随时间步的实际位移积分换算，帧率对比使用各档均明确远离阈值的测试速度。
4. 回复速率为 `35 × 档位回复倍率 × 动作回复倍率`。闪避的 `IStaminaRecoveryModifyingAction.GetStaminaRecoveryMultiplier(t)` 在 `CanInterruptByMovement(t)` 为真时给 1，其余给 0。跳跃与无动作给 1。`fGeneral` 随模拟时间递减。`fAction` 仅在所属动作允许回复的切片递减。该动作结束或被打断时，执行 `fGeneral = max(fGeneral, fAction)` 并清除该序号的动作钟，此后剩余冻结随普通钟递减。扣费帧回复为零，冻结钟仍按上述规则推进。
5. B4 在窗口边界与动作终点切片。设切片长 `h`，动作允许回复时，可回复时长为 `max(0, h - max(fGeneral, fAction))`，随后两钟各减 `h` 并钳零。动作禁止回复时，仅递减 `fGeneral`，本片回复为零。自然结束的那一步先结算旧动作的末段，再交接冻结，最后处理步内剩余时长。瞬时死亡不推进资源。以下两组均为 Fast 档，两钟初始为零，`QuickStep` 从 `t=0` 自然走完且没有其他扣费。

    - **4 SP 起手**。扣 `8 SP` 后为 `-4 SP`。`NoSPFreeze = 0.666 s` 覆盖 `fAction` 的基础 `0.400 s`。到 `0.617 s` 开放回复窗时 `fAction` 仍为 `0.666 s`，在 `[0.617, 0.658)` 内仅递减 `0.041 s`。`t=0.658 s` 将剩余 `0.625 s` 转入 `fGeneral`，最早从 **`1.283 s`** 起可回复。
    - **50 SP 满耐起手**。同样扣 `8 SP` 后为 `42 SP`，`fAction` 取基础 `0.400 s`。同一窗口递减 `0.041 s`，在 `0.658 s` 转入 `fGeneral` 的余量为 `0.359 s`，最早从 **`1.017 s`** 起可回复。耗尽组实际多冻结 **`0.266 s`**。
6. 合用冲刺键处于物理按住且当前耐力 `<= 0` 时锁存 `DisableRun`。释放键或设置无限耐力立即清锁存。继续按住时仅在实时耐力严格 `> 10 SP` 清除，恰等于 10 保持。松开后重新按住仍检查 `SP>0`。A 读 B 上一步结果做冲刺准入，B4 后更新锁存以备下一步。无输入时扣费路关闭，耐力按相同规则继续回复。全局暂停及复位应清合用键状态；复位耐力回满。

### 3.7 硬锁、软锁、朝向与冲刺

**数据与候选查询**

- `CharacterTargetingComponent` 有硬锁、软锁两个引用槽，`CurrentTarget` 优先使用仍有效的硬锁。软锁在硬锁有效时清空且不刷。世界层测试靶实现 `ITargetable`，包括稳定正整数 ID、阵营、存活、可锁定、Boss、瞄准锚点与基础权重。使用预分配 `TargetableMarker[64]` 的显式注册列表，场景组装器赋初始列表。未来生成/回收可用注册入口。拒绝重复 ID，移除时同帧让现有目标失效。热路径不扫描 GameObject 层级。
- 候选要存活、可锁定、敌对且存在有效锚点，计算 XZ 距离和有符号高度。Hard 获取按 20 m 和上下 10 m，Soft 获取按 8 m 和上 4 / 下 3 m。边界含等号。白模设 `Faction.Enemy` 专供敌对靶，`Neutral` 不参与。用同一相机获取视锥，目标锚点在闭合视锥内才可作为新候选。LOS 从角色脚底上 `1.20 m` 至锚点，按原版多源证据的静态可见性思路，单机使用一条 `Physics.Raycast`，掩码为 `WorldStatic` 与 `Terrain`、忽略触发器。距离为零时跳过射线，不发生遮挡。
- 初次硬锁或自动重选的意图方向采用当前有效移动方向，否则使用角色前向。软锁同样取当前有效移动方向、否则前向。切目标按下述定向规则。半角 `H = ConeAngle / 2`，目标与意图方向夹角 `θ = acos(clamp(dot(unitIntent, unitToTarget), -1, 1))`，以度计。硬锁 `H=180°`，软锁 `H=90°`。共点候选取 `θ=0°`、`d=0`。一般候选只在 `θ <= H` 时有效。令 `D=clamp01(1-d/R)`、`A=clamp01(1-θ/H)`，`Score=W × D × (0.25 + 0.75 × A²)`；硬锁取获取半径 `R = 20 m`，新软锁候选取获取半径 `R = 8 m`。默认测试靶 `W=1`。同分容差 `1e-6` 内先选平面距离较小者，再取稳定 ID 小者。以上是以原版核心评分为基线的单机候选口径。
- 维持旧软锁要求平面距离 `d <= 20 m`、绝对相对高度 `<= 20 m`。旧靶有效且在视锥内时，用维持半径 `R = 20 m` 计算距离权重 `D = clamp01(1 - d / R)`，用 `θ'=min(θ,(1-0.25)H)` 计算 A，再给旧靶得分加 `0.10`。其余软锁候选仍按 `R = 8 m` 筛选和评分。同分优先可落到统一的距离及 ID 比较。软锁 LOS 遮挡时旧靶失去参与资格。软锁出视锥累计 `simDt`，未满 `1.50 s` 且存活、可选、未超维持范围时保留当前软锁，期间暂停更换候选。回到视锥清累计；达到 `1.50 s` 清软锁并按获取规则重选。

**硬锁开关、失效与右杆切换**

1. A 段同帧先读控制器生成的锁定键边沿。手动解锁或 `IsLockonForbidden` 为真时，只清硬/软锁和切换记忆，当帧不重选。后续允许帧可以重新开始软锁。阶段 2 的 `IsLockonForbidden` 取 `!IsAlive` 或场景/测试许可显式禁止；后续可由 Action 状态提供同一许可。
2. 从无硬锁手动开启，选最佳候选。保留阶段的硬锁每个正步复核存活、可锁、敌对、有效锚点。非 Boss 平面距离 `>20.00 m` 或瞄准点离开相机视锥时，**当帧**清硬锁并尝试锁下一个最佳候选，排除刚失效的旧靶。距离恰等于 20 m 且仍在视锥可保留。Boss 保留时免于这两个空间失效条件，仍受其他硬锁资格和禁止状态限制。视线射线用于获取/切换候选。阶段 2 保留的硬锁没有额外的遮挡超时，`1.50 s` 只用于软锁。无候选时硬槽保持空。
3. 硬槽有效时才允许切换。右杆模长 `<= 0.35` 或切换键全部释放将 `WasTargetChangeInputReleased=true`。超过该死区时把杆 X/Y 转成镜头平面世界向量。Previous 与 Next 使用镜头左/右。在有新有效方向且上一请求已释放，或有上次有效方向并且与之点积严格 `< 0` 时尝试一次。每次尝试都写最后方向并置 released=false，失败也不在保持同向时重试。键盘键使用按下边沿，双键同帧时取最后按下。硬锁变更记录模拟时刻，不额外增加固定冷却。
4. 手动切换从其它仍对主角满足初锁要求的目标里选择。把切换方向与「旧目标瞄准点 → 候选瞄准点」的 XZ 向量作半平面筛选，点积须严格大于零；对该向量以 `H=90°` 算 A，D 仍用候选到主角的距离。若无候选保持原硬锁。硬锁自动失效后的重选不用该半平面过滤。
5. 锁定绕步保持第 2 章的速度档位，平移方向继续跟相机平面输入。当前有效目标且未获准冲刺时，A 给 Rotation 提交目标锚点平面朝向；即使角色站定仍可面向目标。按住且获准冲刺进入 Run，本帧停止提交锁定 yaw，普通 Rotation 面向自主平速，硬锁槽继续按资格校验。锁定时仍保留潜行限速，潜行的动画优先级见第 4 章。Stage 2 默认 `IsInCombat = CurrentTarget 有效且为敌对`，测试覆盖可强制开或关，并被 Stamina 与 Animation 同步读取。

## 第 4 章　表现层与动画接线规格

### 4.1 当前接线与阶段 2 状态拥有权

当前 `Assets/GameData/Animations/HeroLocomotion.controller` 为单 Animator 层，状态是 `Ground`、`Stealth`、`AirborneStart`、`AirborneLoop`，参数为 `Speed`、`Lean`、`Direction`、`Grounded`、`Stealth`。`Ground Speed` 阈值仍为 `0 / 1.5 / 3 / 6`，Jog Lean 为 `-1 / 0 / 1`，Run Lean 为 `-0.8 / 0 / 0.8`，Stealth 为 `0 / 1.75`。阶段 1 主角骨架、Avatar 与材质现状见 §7.1。

- 保留 `CharacterAnimationComponent.Tick(float simDt, float localTimeScale)` 和阶段 1 的 `SampleTargets(...)` 测试签名、20 槽时间加权速度、`Speed`、`Lean` 与阻尼。只在阶段 2 有锁定横移意图且无动作覆盖、非冲刺时填非零 `DirectionTarget`。平面实速平方小于 `1e-8` 时目标写零。活跃横移的主要速度口径仍用阶段 1 的 `min(自主平速, 实际速度) / Mhero` 及 `Mhero <= 0` 防护。四个方向/速度分量参数继续由 `EnableDirectionalParameters` 控制，阶段 2 Hero 装配启用该选项，保留旧阶段 1 装配默认值。
- 增加 Float `Combat`（0/1）、Float `QuickStepDirection`、Float `RollDirection`、Float `LandingSpeed`，以及 Bool `CombatLocomotion`。有效敌对目标或 `IsInCombat` 为真时 `Combat=1`。仅当接地、非潜行、非 Run、且符合战斗/锁定姿态时 `CombatLocomotion=true`。位于已有 `Ground` 与新增 `GroundCombat` 的普通状态时，按 `CombatLocomotion` 在二者切换；阶段 1 的 Grounded/Stealth/自然落体过渡继续接线。新增同名参数和状态由初始化缓存全路径哈希，Stage 2 装配校验所需参数的实际类型。
- C 段先同步 `Animator.speed = localTimeScale`，再消费 `ActiveExecutionId` 与动作快照。新序号先设置方向和 Combat，再进对应状态。默认过渡按 §2.4 用 `CrossFadeInFixedTime`。同状态因新序号重播时许可 `Animator.Play` 显式重定位到该动作的起始归一时刻，不能跳过重启。相同序号同一表现段不重复启动。刻度取 §2.2 的模拟游标，表现偏移不反向改变模拟。
- 空窗优先级按「活动主 Action → 离地自然表现 → 本次跳跃着地 → 本次冲刺折返 → 普通地面」决议；跳跃 Action 自己持有离地表现。Action、空中、落地及折返状态由 C 段驱动，禁止用统一 Any State 过渡抢占。有限表现结束按累计正 `simDt` 返回正确底盘状态，碰撞或另起动作时可提前覆盖。冻帧不推进表现的有时长态。失去支撑的同帧发来折返侧向时，丢弃该折返边沿。
- 重播和过渡均以 C 段快照为准。主 Action 退出后，若仍空中，切现有 `AirborneStart` 并保留其至 `AirborneLoop` 的原生衔接；已接地且有同一步起跳段着地快照则转到相应落地。本阶段自然摔落继续走原地面接回，现阶段只为由 JumpAction 开启的空中段添加两类表现落地。

### 4.2 两套角度轴与混合树

| 必须写入的 Float | 公式与范围 | 方向阈值核对 |
| --- | --- | --- |
| 地面 `Direction` | `Vector3.SignedAngle(forward, velocityXZ, -Vector3.up)`，`[-180°,180°]`，阶段 1 `SmoothDampAngle` | **左正、右负**。左横移 `+90°` 取 `*Walk*L90`，右横移 `-90°` 取 `*Walk*R90` |
| `QuickStepDirection` | `Vector3.SignedAngle(forward, dodgeDir, Vector3.up)`，`[-180°,180°]` | **右正、左负**。右 `+90°` 取 `quickStepR`，左 `-90°` 取 `quickStepL` |
| `RollDirection` | `Vector3.SignedAngle(forward, dodgeDir, Vector3.up)`，`[-180°,180°]`；在视觉 `*RollEnd` 入场帧取最后一次相对角并保持至该次翻滚退出 | **右正、左负**。右 `+90°` 取 `combatRollR90`，左 `-90°` 取 `combatRollL90` |

`forward` 始终取本帧 Rotation 提供的角色水平前向。动作方向取本执行实例的平面方向，包括 Start 定向及后续受限方向，直接写 Float。正后 `±180°` 两端引用同一后向片段。横移两棵 Direction 1D 子树均按 `-180/-135/-90/-45/0/+45/+90/+135/+180` 建树，外层 `Speed = 0 / 1.5 / 3` 对应战斗待机/慢速方向树/快速方向树，超过 3 取末项。左右 +45 槽位来自实际空手片段，禁止用垫步/翻滚角域驱动横移。

`QuickStep` 使用 1D 八向树，状态速率 `1.15×`。Fast/Normal 各用 `*RollStart`、`*RollEnd` 两个状态，攻击态/脱战态的正前方向树用 `Combat=0/1` 子树选 `roll / combatRoll` 或 `rollToIdle / combatRollToCombatIdle`。Fast 起手 `1.10×`，Normal 起手 `1.00×`，两个收尾均 `1.00×`。Fat 使用 `FatRollStart`、`FatRollEnd` 独立片段树，全程 `1.00×`。原包轻/中与重翻滚起手、收尾均缺独立 `±45°` 叶子。八向接线在 `±45°` 处由 `0°` 与同侧 `90°` 阈值线性各 50% 得到，树节点使用实际有片源的角，不伪造资产。所有方向树关闭自动阈值。

成功启动时 QuickStep 表现偏移 `4364/65536 s`，三档 RollStart 偏移 `10918/65536 s`，偏移以目标状态的播放时钟（加速前经过的秒数）给 `fixedTimeOffset`。同状态 `Animator.Play` 用归一化开始值 `clamp01(offset × playbackRate / sourceClipLength)`。只在视觉切入应用一次。纯表现的 RollEnd 转换按 `起手片段长 / 状态播放倍率 − SkipAheadTime` 得到设计值，Fast/Normal/Fat 分别为 `0.561 / 0.633 / 1.833 s`，从时间 `0` 播收尾。这些门槛是动画轨的，逻辑三段仍以 §2.2 的 ID 35 为准。逻辑取消可在视觉收尾开始前切出。

闪避覆盖步（含 QuickStep）期间，地面树的 `Speed` 目标取 0，已有步态按原平滑参数衰减。无移动输入的退出帧将目标、平滑值和阻尼速度一并归零。后续地面步使用自主速度，锁定状态和身体朝向仍由各自的逻辑段驱动。

### 4.3 跳跃、轻重落地和纯表现折返

- Jump 成功启动以 `autoJump` 的 `1.00×` 从头播，位移取原创 §3.5 曲线。提前落地或满 `1.25 s` 退该状态，Animator 片段剩余长度不延长 JumpAction。离开 InAir 未触地接 `AirborneStart` → `AirborneLoop`。
- 跳跃段着地快照带 `LandingSample.GeometricDrop` 及碰撞求解前后可见的本步实际水平速度。落地选择以本步后 `Motor.ActualVelocity` 的 XZ 模长写 `LandingSpeed`，在下一段普通移动改动速度前记录。轻落地 `JumpLandLight` 的 `LandingSpeed` 1D 阈值 `0` 取 `Take 001 (1)`，`5` 取 `landToRun`，中间线性混合。重落地 `JumpLandHeavy` 只取 `Take 001`，均不循环。表现结束或被抢占时可自由移走，落地表现不占用 Action、不修改耐力或位移。
- `TurnMatch.Side.Left` 进 `RunTurnLeft180`，`Right` 进 `RunTurnRight180`。`TurnMatch.StartedSide=None` 时不重复启动。折返只在存活、地面、无主 Action 且没有优先落地表现时播放。任一主 Action 启动或离地，同一 C 段立即以 `0 s` 切换，丢弃折返剩余时间。纯表现不改变普通输入、Rotation 门限、耐力、无敌、Action 序号和队列。
- `CrossFadeInFixedTime` 只同步表现。Root Motion 禁用。既有轴向移动和实际速度仍以 Movement/Motor 为准。

### 4.4 必接动画文件与曲线清理

源路径均相对于 `F:/dsh_workspaces/NoRestfortheWickeds/动画资源提取/WickedAnimationValidation/Assets/Extracted/Animations/`。下表逐条按空手原包引用的 PathID 对齐本地库。它们用于后续工程 Editor 装配，本规格文档不导入文件。Stage 1 现有 `idle/walk/jog/run/lean/sneak/loopIn/loop` 等动画仍按原树接线。

清理列的 `移` 指在工程导入副本移除 `Skeleton_GRP/root_JNT` 的三个 `m_LocalPosition.x/y/z` 绑定并用零位置装配。 `转` 指移除该 root 的相应 Quaternion 或 Euler 旋转绑定，使之回到模型静止绑定，不动下级骨骼。 `保持` 为原无对应变化，保留无变化的旋转；任何已有恒定平移绑定也归零防止模型漂移。 `去 Y` 用 Y 轴 twist 分解去掉局部 yaw，保留非 yaw 旋转。若曲线是 Quaternion，同采样时间合成归一化 `q`，令 `twist = normalize(0,q.y,0,q.w)`，再写全四轴 `q × inverse(twist)`，维持相邻采样半球连续；退化范数 `<= 1e-6` 时取上一有效 twist，首样本取 identity。Euler 路径以同口径转换。禁止仅删除 quaternion 的 y 分量来清 yaw。禁用原生根位移、保持模型脚底对齐。 `ApplyRootMotion=false` 与上述清理独立验证。

**QuickStep 八向**（非循环，原片长约 `0.833333 s`，播放 `1.15×`）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `±180°` | `quickStepBack` | `-373522707168221730` | `shared/quickStepBack_258436e7.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepBack.anim` | 移 |
| `-135°` | `quickStepL135` | `-6419801163462365041` | `shared/quickStepL135_d1145c1d.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepL135.anim` | 移 |
| `-90°` | `quickStepL` | `6289484498832597410` | `shared/quickStepL_ab0720f7.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepL.anim` | 移 |
| `-45°` | `quickStepL45` | `2269867157475253744` | `shared/quickStepL45_ca99f777.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepL45.anim` | 移 |
| `0°` | `quickStepFront` | `3237205480476309061` | `shared/quickStepFront_196c99f4.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepFront.anim` | 移 |
| `+45°` | `quickStepR45` | `-2030883008032424412` | `shared/quickStepR45_21e4c4ad.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepR45.anim` | 移 |
| `+90°` | `quickStepR` | `3155036505219740069` | `shared/quickStepR_fc991f05.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepR.anim` | 移 |
| `+135°` | `quickStepR135` | `7522871171447367035` | `shared/quickStepR135_4be1b864.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/QuickStep/quickStepR135.anim` | 移 |

**Fast / Normal 共用翻滚起手**（非循环，原片长 `0.800000 s`）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `±180°` | `combatRollBack` | `-1230138014101366990` | `shared/combatRollBack_da0fa268.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollBack.anim` | 移 |
| `-135°` | `combatRollL135` | `-1365730071461606833` | `shared/combatRollL135_dff77a40.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollL135.anim` | 移 + 转 |
| `-90°` | `combatRollL90` | `549785799974248969` | `shared/combatRollL90_3fb690d1.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollL90.anim` | 移 |
| `0°` 脱战 | `roll` | `-7541194462070298780` | `shared/roll_ade710c6.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/roll.anim` | 移 |
| `0°` 战斗 | `combatRoll` | `281557207250059166` | `shared/combatRoll_8dc24383.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRoll.anim` | 移 |
| `+90°` | `combatRollR90` | `7139634849675979591` | `shared/combatRollR90_5b5bcf78.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollR90.anim` | 移 |
| `+135°` | `combatRollR135` | `3508630921664210700` | `shared/combatRollR135_b54ab615.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollR135.anim` | 移 + 转 |

**Fast / Normal 共用翻滚收尾**（非循环，原片长 `0.433333 s`）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `±180°` | `combatRollBackToCombatIdle` | `5463302712789276466` | `shared/combatRollBackToCombatIdle_e90a7080.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollBackToCombatIdle.anim` | 移 |
| `-135°` | `combatRollL135ToCombatIdle` | `-8430015169611740593` | `shared/combatRollL135ToCombatIdle_57d550ee.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollL135ToCombatIdle.anim` | 移 |
| `-90°` | `combatRollL90ToCombatIdle` | `-6437491444302967199` | `shared/combatRollL90ToCombatIdle_cbdae520.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollL90ToCombatIdle.anim` | 保持 |
| `0°` 脱战 | `rollToIdle` | `-1030153517669196028` | `shared/rollToIdle_fde6046d.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/rollToIdle.anim` | 保持 |
| `0°` 战斗 | `combatRollToCombatIdle` | `-7316889006648518224` | `shared/combatRollToCombatIdle_2f4f85ac.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollToCombatIdle.anim` | 保持 |
| `+90°` | `combatRollR90ToCombatIdle` | `6882682024929284948` | `shared/combatRollR90ToCombatIdle_8c121190.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollR90ToCombatIdle.anim` | 保持 |
| `+135°` | `combatRollR135ToCombatIdle` | `2868070204821350156` | `shared/combatRollR135ToCombatIdle_5942e59a.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/Roll/combatRollR135ToCombatIdle.anim` | 移 |

**Fat 翻滚起手**（非循环，原片长 `2.000000 s`）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `±180°` | `combatFatRoll180` | `-3996573053515555978` | `shared/combatFatRoll180_2b6e7b27.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRoll180.anim` | 移 |
| `-135°` | `combatFatRollL135` | `-549873304454609685` | `shared/combatFatRollL135_6df7bc60.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollL135.anim` | 移 + 转 |
| `-90°` | `combatFatRollL90` | `2957521596678518347` | `shared/combatFatRollL90_a4905391.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollL90.anim` | 移 |
| `0°` | `combatFatRoll` | `3252032079253328889` | `shared/combatFatRoll_47a5e3bc.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRoll.anim` | 移 |
| `+90°` | `combatFatRollR90` | `-3841146157677300095` | `shared/combatFatRollR90_c811dbc5.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollR90.anim` | 移 |
| `+135°` | `combatFatRollR135` | `2836000462625366037` | `shared/combatFatRollR135_f7383bba.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollR135.anim` | 移 + 转 |

**Fat 翻滚收尾**（非循环，原片长 `0.666667 s`）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `±180°` | `combatFatRoll180ToIdle` | `8200777344860265334` | `shared/combatFatRoll180ToIdle_669ad6a5.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRoll180ToIdle.anim` | 移 |
| `-135°` | `combatFatRollL135ToIdle` | `5289904371969967339` | `shared/combatFatRollL135ToIdle_267ea4bc.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollL135ToIdle.anim` | 移 |
| `-90°` | `combatFatRollL90ToIdle` | `5275441352370599499` | `shared/combatFatRollL90ToIdle_89dfc79c.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollL90ToIdle.anim` | 移 |
| `0°` | `combatFatRollToIdle` | `2579660367436764153` | `shared/combatFatRollToIdle_8e912469.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollToIdle.anim` | 移 |
| `+90°` | `combatFatRollR90ToIdle` | `-212261898613049727` | `shared/combatFatRollR90ToIdle_e0de0a8d.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollR90ToIdle.anim` | 移 |
| `+135°` | `combatFatRollR135ToIdle` | `-7891807148648964075` | `shared/combatFatRollR135ToIdle_92cdbe90.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Dodge/FatRoll/combatFatRollR135ToIdle.anim` | 移 |

**跳跃、落地与折返**（全部非循环）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| 起跳 / 空中 | `autoJump` | `2417016322531261198` | `shared/autoJump_fb91b39c.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Jump/autoJump.anim` | 移 |
| 重落地 | `Take 001` | `767544977867093993` | `shared/Take_001_92553a39.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Jump/Take_001.anim` | 移 |
| 轻落地 0 m/s | `Take 001 (1)` | `3884997851212232681` | `shared/Take_001__1__ab959b8f.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Jump/Take_001__1_.anim` | 移 |
| 轻落地 5 m/s | `landToRun` | `-629214814804963610` | `shared/landToRun_f8d7b032.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Jump/landToRun.anim` | 移 |
| 右折返 | `runToR180` | `-4095467285460244271` | `shared/runToR180_918986a0.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Turn/runToR180.anim` | 移 + 去 Y |
| 左折返 | `runToL180` | `7405416565176364424` | `shared/runToL180_651749ac.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Turn/runToL180.anim` | 移 + 去 Y |

**锁定横移与战斗待机**（全部循环；背向环端使用一个片段）

| 槽位 | 原 Clip | PathID | 本地库相对路径 | 阶段 2 导入目标 | root_JNT 清理 |
| --- | --- | --- | --- | --- | --- |
| `Speed 0` | `combatIdle` | `4633710498359636924` | `combat/unarmed/idle/combatIdle_e178294a.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatIdle.anim` | 保持 |
| `Speed 1.5` `0°` | `combatWalkSlow` | `8798290577802283380` | `combat/unarmed/walk/combatWalkSlow_ce7ee6d6.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlow.anim` | 保持 |
| `Speed 1.5` `±180°` | `combatWalkSlow180` | `-8280599081424215184` | `combat/unarmed/walk/combatWalkSlow180_1cbc7ccc.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlow180.anim` | 保持 |
| `Speed 1.5` `-135°` | `combatWalkSlowR135` | `7629127821068188143` | `combat/unarmed/walk/combatWalkSlowR135_79bd4f72.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowR135.anim` | 保持 |
| `Speed 1.5` `-90°` | `combatWalkSlowR90` | `-9033617735397285798` | `combat/unarmed/walk/combatWalkSlowR90_a2c26de0.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowR90.anim` | 保持 |
| `Speed 1.5` `-45°` | `combatWalkSlowR45` | `2535690694211803453` | `combat/unarmed/walk/combatWalkSlowR45_0e9fce24.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowR45.anim` | 保持 |
| `Speed 1.5` `+45°` | `combatWalkSlowL45` | `3276308892408458202` | `combat/unarmed/walk/combatWalkSlowL45_8b627e5d.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowL45.anim` | 保持 |
| `Speed 1.5` `+90°` | `combatWalkSlowL90` | `3042990670279500745` | `combat/unarmed/walk/combatWalkSlowL90_7514567b.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowL90.anim` | 保持 |
| `Speed 1.5` `+135°` | `combatWalkSlowL135` | `-4805480378584576239` | `combat/unarmed/walk/combatWalkSlowL135_6d5152f9.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkSlowL135.anim` | 保持 |
| `Speed 3.0` `0°` | `combatWalkFast` | `147013871516884696` | `combat/unarmed/walk/combatWalkFast_d75fa04f.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFast.anim` | 保持 |
| `Speed 3.0` `±180°` | `combatWalkFast180` | `-8748113162617769704` | `combat/unarmed/walk/combatWalkFast180_2671f660.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFast180.anim` | 保持 |
| `Speed 3.0` `-135°` | `combatWalkFastR135` | `117667733997353282` | `combat/unarmed/walk/combatWalkFastR135_33de7537.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastR135.anim` | 保持 |
| `Speed 3.0` `-90°` | `combatWalkFastR90` | `3137631575963469580` | `combat/unarmed/walk/combatWalkFastR90_8c4132b1.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastR90.anim` | 保持 |
| `Speed 3.0` `-45°` | `combatWalkFastR45` | `-6048963854828843835` | `combat/unarmed/walk/combatWalkFastR45_1ec106dd.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastR45.anim` | 保持 |
| `Speed 3.0` `+45°` | `combatWalkFastL45` | `-5253482746730117207` | `combat/unarmed/walk/combatWalkFastL45_cc115a16.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastL45.anim` | 保持 |
| `Speed 3.0` `+90°` | `combatWalkFastL90` | `-695711318001789076` | `combat/unarmed/walk/combatWalkFastL90_1cf76bdd.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastL90.anim` | 保持 |
| `Speed 3.0` `+135°` | `combatWalkFastL135` | `-7717366146454851515` | `combat/unarmed/walk/combatWalkFastL135_f6750a42.anim` | `Assets/Art/Characters/Hero/Animations/Stage2/Combat/combatWalkFastL135.anim` | 保持 |

## 第 5 章　Unity 物理、Motor、Rotation 与阶段 1 衔接

### 5.1 当帧速度覆盖和来源协作

B1 的自主移动路径继续按 Stage 1 §3 和 §5 计算，包括 8/60 s 输入时间窗、二维/标量双加速、空气减速 5 点分段线性、负重/速度来源和阶段 1 限速逻辑。无阶段 2 模块集的角色保持现有运行路径。

- `CharacterMovementComponent.SetOverrideVelocityThisFrame(Vector3 averageVelocityXZ, Vector3 endVelocityXZ)` 是新增单写者 Action 通道。A 中由当前主 Action 提交 §3.4 已混合的步平均速和步末瞬时速。B1 不再二次混合或乘负重。用 `averageVelocityXZ × simDt` 作为当步主动平面位移，用 `endVelocityXZ` 作为公开步末平速，再和已有附加位移组装原三参数 `MotionStep`。这使 `RootMotionBlendDuration` 在 Action 内有且仅有一个时钟。
- 地面闪避（`QuickStep` 及三档 `Roll`）将覆盖位移提交到 `MotionStep.PlanarDisplacement`。B3 在有效承重且坡面可行时沿用阶段 1 坡面投影，并按原探地距离和支撑条件执行下坡贴地吸附。`BlockMoveThisFrame()` 压制自主输入时也走这条路径。沿连续可支撑的 30° 坡向下闪避时应保持支撑，越出台沿失去支撑则按 §3.3 处理 `LostGround`。
- `BlockMoveThisFrame()` 仍以 OR 压制自主输入和自主位移，向输入窗推零。Action 覆盖与 `AddDisplacementThisFrame(Vector3)` 独立，前者可在 BlockMove 为真时生效，后者向量相加并且只被消费一次。多来源 `LimitSpeedThisFrame` 继续取非负上限的最小值，该帽作用于自主移动。动作曲线速度由其档位上限和 Motor 碰撞约束，不吃普通限速或持久移速倍率。现阶段正步最多一次 `Submit(in MotionStep)`。
- Action 离开后的首个自主步用上一步**实测水平速度**作为连续起始速度，再走阶段 1 求解。若该步仍在下落，保留阶段 1 空中减速，绝不因清除动作将水平速归零。行动接管期间不发冲刺折返边沿，也不把 Action 速度误认成 `Gait.Run` 的扣费位移。若原来完全没有覆盖，主动输入、Gait、速度和折返边界按原方法保持。
- A 开头清空覆盖及两类朝向通道。 `simDt <= 0` 本步丢弃覆盖和附加请求、不提交 `MotionStep`，Motor 清挂起位移及尚未消费的起跳请求，Rotation 不变。局部顿帧解冻后由尚在活动的 Action 用新 `simDt` 重新生成本步请求。速度除法继续保护 `simDt <= 1e-5f`；仅在这个极小正步内，若动作需要平均速，使用其区间左极限速度替代被保护的除法。

### 5.2 Motor 起跳和着地契约

1. `RequestJumpThisFrame(ulong executionId, JumpConfig profile)` 仅缓存请求。B3 在移动、地面投影和 Snap 之前消费。验证请求来自当前启动序号且模式仍为 `Grounded`。以当前脚底 Y 保存起跳基准 `_ledgeY`，把 `_sourceStartY` 归到起跳脚底，并令 `IsSourceFalling=false`。清陡坡/挂边速度与离地宽限，设初始 `VerticalSpeed=3.97`，立刻开公开 `Airborne` 段、置 `Supported=false`、`NearGround=false`、`GroundNormal=Vector3.up`，记录 `JumpEpisodeExecutionId` 和年龄零，并由 Motor 发布且只发布一次 `LeftGround`。保留原事件签名。
2. 仅 `JumpAction` 的起跳使用以下例外。跳跃上升期间或年龄未达 `MinimumLandingAge` 时，禁用下坡贴地吸附（Snap）、地面坡投影和原生 stepOffset 抬升，允许纯几何必要的解穿/墙顶求解。水平与额外位移仍进入现有静态过滤。垂直推进使用 §3.5 的积分，每个子区间一条重力链。碰顶从同一 `MoveWorld` 调用的 `CollisionFlags.Above` 判断，截断向上速度为零，下一子区间继续重力。垂速非正、已到最小年龄后，只有实支撑可触发着地。NearGround、皮肤修正或探地射线单独命中不触发。最小年龄内若已因实碰撞停在支撑面，仅压下行穿透，继续维持空中段直到门槛。地面 `QuickStep` / `Roll` 的 `MotionStep.PlanarDisplacement` 始终沿用 §5.1 的阶段 1 坡面投影与下坡吸附条件。
3. `JumpEpisodeAge` 在 B3 每步只推进一次，正常跳跃在 C 表现为空中。离开 `JumpAction` 时，`StopJumpDrive(executionId)` 释放对应执行的重力混合与起跳控制。若该起跳段仍为 `Airborne`（含满 `1.25 s` 未接地），立即置 `IsSourceFalling = true`，保留起跳脚底 `_sourceStartY`、现速与公开空中段 ID，随后按阶段 1 自然重力和真实支撑检查继续下落。在该起跳段配对着地或静默清段之前，阶段 1 向下射线及近地逻辑均不得覆写 `_sourceStartY`。无起跳段的自然跌落沿用阶段 1 离地宽限、陡面与来源高度锁存规则。
4. Motor 完成子移动和探地后，用着地前垂速确认下降，并先公布本步 `ActualVelocity`、`LastDisplacement`、`LastStepSeconds`、实支撑与模式。对有 `JumpEpisodeExecutionId` 的着地，无论动作内提前接地，还是满 `1.25 s` 后自然下落接地，`LandingSample` 统一取 `GeometricDrop = SourceDrop = max(0, 起跳脚底Y - 落地脚底Y)`。两者的基准分别为 `_ledgeY` 和 `_sourceStartY`，提前着地也直接取此高差。按阶段 1 用 `SourceDrop` 计算相对严重度及 `Band`，默认 `SourceDrop >= 10 m` 时 `LandingSample.Band == FallBand.Lethal`。关闭该公开空中段并只发一次 `Landed(LandingSample)`，回调可读段 ID，发布后清零。ActionComponent 回调只存结算和表现数据，B3 返回后由 `FinishMotionStep` 幂等收口。已退出 Jump 的段仍产生一次着地表现，下个 A 才可激活输入请求。
5. Motor 的 `Teleport(Vector3 position)`、`ResetComponent()` 仍是静默设置初始支撑和清事件段的入口。Stage 2 传送前同步取消旧 Action、清请求与视觉段、释放锁定，Motor 清起跳控制和上步位移快照。角色复位按 §7.4 恢复资源，单独传送不重填耐力。已有空中出生静默落地的配对规则依阶段 1。启动方向、重力倍率或起跳请求都不得调用 `CharacterController.Move` 或直接写 Transform。

### 5.3 Rotation 请求和相机适配

保持 `CharacterRotationComponent.Tick(float simDt)`、`BeginFrameIntent()`、`BlockTurnThisFrame()` 和原有 `CharacterMovementComponent.SetFacingThisFrame(Vector3)`。新增 `RequestFacingThisFrame` 按来源区分锁定与动作意图。B2 顺序为全局禁转或下落锁存优先；随后取 Action 槽，锁定槽，既有 Movement 显式朝向，最后自主平速。在本帧冲刺准入成立时不提交普通目标朝向。任一来源无方向只代表该槽空，不能覆盖其他槽。同来源的最后有效请求胜出。整步只经历翻滚 Start 时，`DodgeAction` 使用 `BlockTurnThisFrame()` 保持入场 yaw，抑制锁定槽与平速回退。跨段时仅 Start 子区间保持 yaw，Mid/End 按各自子区间时长计算步末请求，不能因经过 Start 就禁转整步。水平匀速注入、击退和视觉折返都不直接写角色 yaw。

在有效显式朝向时归一化 XZ，按请求的度/秒限制 `Mathf.MoveTowardsAngle`，且上限为 `720°/s`；目标相同不写多余旋转。无显式朝向时保持阶段 1 的 `PlanarVelocity.sqrMagnitude >= 0.5625` 门限、`65/65536 rad` 极小步门和常规转向速。保持 `Vector3.Angle` 折返判断、`120°` 阈值与阶段 1 对精确反向的确定性符号，表现另消费 `TurnMatch.StartedSide`。Jump 动作提交禁转，受控空中退出后恢复 Stage 1 空中锁存口径。特殊状态仍由 Rotation 一处写根节点 `transform.rotation`。

锁定组件在初始化缓存实际游戏摄像机，也可由白模注入摄像机。每个要求刷新锁定的正步使用预分配的 `Plane[6]` 与 `GeometryUtility.CalculateFrustumPlanes(Camera, Plane[])`。A 段读取最近一次相机 `LateUpdate` 已提交的平面基与投影。目标与方向输入用现有正俯视回退，无需第二个 CameraController 更新入口。

## 第 6 章　Config 与运行数据定义

### 6.1 只读资产与 Inspector 接线

目标位置均为 `Assets/GameData/Configs/Stage2/`。`[SerializeField] private` 字段及其公开/程序集内只读属性组成 Config 契约。曲线存储为严格递增的只读数值键，向调用者暴露 `ReadOnlySpan<T>` 或等效只读视图。Editor 可通过序列化 API 配置共享资产，Play Mode 只改实例运行值。

| 配置类型、资产 | 静态字段与默认数据 | 装配 |
| --- | --- | --- |
| `ActionConfig`、`ActionConfig.asset` | `QueueTtl`、阶段 3 后摇 7 字段、负重档对应移速/normalLoad/回复的表（§2.1、§2.5）。动作请求优先级为代码中的四个具名常量 | ActionComponent 引用，Character 初始化缓存并分发负重数据 |
| `DodgeConfig`、`DodgeConfig.asset` | §2.1 消歧、双击开关、有效输入记忆、8 向和近距离正前阈值；四变体的只读定义包含 Duration、显式窗、P 键、速度倍率、混合、限速、费用、冻结、`ClearQueuedActionOnEnter=false` | ActionComponent 缓存供 DodgeAction 与 PlayerController 读取。两种起步时钟的数值来自 §2.2 与 §3.4 |
| `JumpConfig`、`JumpConfig.asset` | §2.3、§2.4 与 §3.5 的起跳、检测几何、P 与 w 键、InAir、最早着地、手动键开关、反应阈值；`ClearQueuedActionOnEnter=true` | ActionComponent / JumpAction；Motor 引用当次实例的静态 Profile。查询层取现有 MovementConfig |
| `StaminaConfig`、`StaminaConfig.asset` | §2.3 的最大值、基础回复、冲刺费、脱战旗、位移门限、允许负耐、默认冻结、耗尽端点及解除门槛 | StaminaComponent。无限耐力及战斗态测试覆盖为角色实例字段 |
| `TargetingConfig`、`TargetingConfig.asset` | §2.4 与 §3.7 的硬/软锁半径、锥角、垂直容差、当前目标黏性/偏置、视锥宽限、切向死区、LOS 起点、面向限速、评分常量。注册容量 `64`、视锥平面数 `6` 为实现常量 | TargetingComponent；相机及测试靶注册时缓存 |
| 既有 `MovementConfig` | 保留阶段 1 配置资产与字段名。阶段 2 Hero 可由装配工具生成独立的 `MovementConfig_Stage2.asset` 副本，唯一新增装配默认开 `EnableDirectionalParameters` | MovementComponent 绑定。既有阶段 1 Hero 继续使用原配置 |
| 表现时序 | 片段路径、速率、角阈值、固定过渡和表现时长以 §4 表为准。哈希和状态不写入共享运行数据 | Editor 装配到 Stage 2 Hero 使用的 Controller 上 |

`WeightClass` 是实例枚举 `Fast = 0, Normal = 1, Heavy = 2, Encumbered = 3`。Inspector 编辑和 `SetWeightClassOverride` 修改该角色的覆盖字段。默认 Normal；在同一 A 入口一次性更新全部消费者，活动动作使用启动的定义快照，未执行的旧档闪避请求清空。复位保留当前角色覆盖值并重应用。在阶段 4，只更换负重提供者；负重分类及下游字段契约沿用本章。

### 6.2 每角色运行数据

| 数据或实例 | 必须持有的数据、初始化 | 生命周期或唯一所有者 |
| --- | --- | --- |
| `CharacterControlInput`（原 readonly struct 增量） | 保留 `MoveAxis, RunHeld, StealthRequested`，增加 `SprintButtonHeld, TapReleased, HeldOverThreshold, DedicatedDodgePressed, ManualJumpPressed, LockPressed, TargetSwitchAxis, TargetSwitchButtons, InputTime`；边沿仅当帧有效，时钟单位秒 | PlayerInput 采样值，原三参数构造仍可用 |
| `Stage2InputSnapshot`（readonly struct） | `MoveAxis` 加合用/专用/Jump/Lock/Crouch 等物理按键采样、相对切换方向及可排序边沿输入。保留 Stage 1 三参数注入作为预解析跑意图 | 测试所有者注入，无设备依赖；`rawDt` 驱动相同消歧 |
| `ActionRequest`（readonly struct） | Kind、Variant、`ActionTypeFlags`、优先级、XZ 方向、输入原始时刻、派生源执行序号 | A 构造，无 GC；槽另记录入队模拟时刻 |
| 活跃 Action 实例 | 稳定 Config 引用、执行序号、Elapsed、初始向量与后续方向、入口速度、曲线归一系数、时段读数、费用凭据、完成原因、清理锁存 | ActionComponent 每角色只缓存一个 DodgeAction 实例和一个 JumpAction 实例；每次复用清零 |
| `DodgeAction`（翻滚变体） | `DirectionFacingAngleDelta` 为本次启动的水平前向至初始滚向的有符号角（度）。`currentRollDir` 随 §3.3 的输入与限速逐步更新 | 相对角在每次翻滚启动时锁存，Start/Mid 使用同一值，退出或取消时清理 |
| 执行/着地只读快照 | 动作 `ActiveExecutionId`（无动作 0）、Kind、Variant、当前方向、Elapsed、已启动且尚未结束标志。着地（序号、源起跳序号、LandingSample、水平实速） | A 成功提交，B3 收口并由 C 读取。着地序号只增长一次每段。复位清当前快照 |
| Movement 帧覆盖 | 有效位、世界平均/末端平速、上步是否被覆盖。普通 `MotionStep` 为既有三字段 | A 重置；B1 仅消费一次；零时步不留瞬时意图 |
| Rotation 帧槽 | `LockOn`、`Action` 的目标向量与度/秒上限，既有禁转保持 OR | A 重置，B2 提取最高优先级的有效槽 |
| Motor 受控跳状态 | 挂起起跳序号、配置引用；公开段 ID、年龄、是否启用跳跃重力混合、上步实位移与步长。垂向与支撑继续使用现有字段 | B3 消费和发布；仍在空中时按 §5.2 交接自然下落并保留起跳脚底高度，着地或静默复位清段 |
| Stamina | `CurrentStamina`、普通冻结与动作冻结剩余秒数、冻结源序号、`DisableRun`、无限开关、战斗态覆盖、当前负重倍率、是否已扣当步冲刺 | 启动费 A 提交，持续扣费与回复 B4，角色复位回满清锁存与冻钟 |
| Targeting | 两引用、上一切换向量、`WasTargetChangeInputReleased`（初始 true）、硬锁最近变更模拟时刻、软锁出视锥时间、相机与候选缓存 | A；死亡和复位清槽。暂停清切换边沿和当前请求，不推进软锁计时 |
| Animation | 最近消费动作序号/阶段、落地序号、已缓存参数/状态哈希、本段视觉时间、折返侧、既有缓冲与阻尼 | C；初始化和复位恢复地面/空中基线，与角色动作实例隔离 |

## 第 7 章　脚本清单与精确接口契约

### 7.1 工程现状与装配

文件前缀为 `Assets/Scripts/`。运行时程序集为 `Game.Runtime`，根命名空间 `Game`。阶段 1 的角色根挂 `CharacterController`、`Character`、`PlayerInputComponent`、`PlayerController`、`CharacterMovementComponent`、`CharacterRotationComponent`、`CharacterMotorComponent`。`Assets/Prefabs/Characters/Hero.prefab` 碰撞体序列化高度 `1.8699951`、半径 `0.3999939`、中心 Y `0.93499756`。`Presentation/Model` 上的 Generic Avatar、`Animator`、`CharacterAnimationComponent` 已接好，`Animator.applyRootMotion=false`，Model 下能解析 `Skeleton_GRP/root_JNT`。Prefab 的 `PlayerController._camera` 留空，由场景 `Camera.main` 上的 `CameraController` 补齐。

`Assets/Art/Characters/Hero/` 已有 `Animations/`、`Materials/`、`Model/`、`Textures/`。原有 12 条移动片段、`Model/PlayerMale.prefab` 和 `Model/PlayerGenericAvatar.asset` 可直接复用。材质为 `body_MDL`、`eyes_MDL`、`eyeShadows_MDL`、`head_MDL`、`Skirt_MDL`、`teeth_MDL`，其中眼影为透明面。沿用原 Shader/贴图绑定。Stage 1 当前 Editor 入口为 `Stage1HeroSetupMenu.Setup()` 与 `Stage1WhiteboxSetupMenu.Setup()`，白模是 `Assets/Scenes/Stage1_WhiteboxTest.unity`。两项入口的既有行为由阶段 1 验收继续验证。

阶段 2 装配在后续实现时使用幂等菜单工具，从基线生成 `Assets/Prefabs/Characters/Hero_Stage2.prefab`、`Assets/GameData/Animations/HeroLocomotion_Stage2.controller`、第 6 章配置和 `Assets/Scenes/Stage2_WhiteboxTest.unity`。阶段 2 Hero 在角色根增加 Action、Stamina、Targeting 三组件，新增动画副本放 §4.4 目录。沿用 WorldStatic 8、Terrain 9、Character 10 和现有遮罩。`PlayerInputComponent` 总是克隆绑定资产，阶段 2 新输入映射由装配工具按 §3.1 在阶段 2 的 Input Action 资产副本 `Assets/GameData/Configs/Stage2/Stage2InputActions.inputactions` 配好。工具用 Project/Unity API 生成 AssetDatabase 资产和保存场景，不直接编辑序列化文件。旧场景可继续跑阶段 1 测试。装配工具二次执行应将参数、状态、过渡与对象匹配更新，不能复制出第二份同名组件/子资产。

### 7.2 既有脚本增量及兼容处理

| 已有文件与命名空间 | 实际签名或当前行为 | 阶段 2 增量 |
| --- | --- | --- |
| `Characters/Core/Character.cs` · `Game.Characters.Core` | `sealed Character : MonoBehaviour`；`TriggerHitstop(float)`、`ResetCharacter()`、`HandleDied()` 及既有 A/B/C 方法 | 保留现有签名，缓存三模块并驱动 §7.4。控制器统一经 `CharacterControllerBase` 读取本帧数据并调用 `Tick`、`PostTargetingTick`，不引用或判别具体控制器类型（架构 §2.4 第 2 条）。添加运行时负重和全局输入暂停入口。生死分支不包住 A 的帧意图清理 |
| `Characters/Core/CharacterComponentBase.cs` · `Game.Characters.Core` | `internal Initialize(Character)`，`OnInitialize/OnBindEvents/OnUnbindEvents/ResetComponent` | 直接复用 Owner 和幂等生命周期。初始化 Action、Stamina、Targeting 的强类型引用须早于逐组件 Initialize |
| `Characters/Core/Faction.cs` · `Game.Characters.Core` | 目前 `Neutral, Player`（0、1） | 末尾追加 `Enemy = 2` 供测试靶与阶段 2 敌对判定；保留原序列化值 |
| `Characters/Controllers/CharacterControllerBase.cs` · `Game.Characters.Controllers` | `public abstract void Tick(float rawDt, float simDt)` | 保留 Tick。基类向编排层提供本帧 `CurrentInput` 与 `WorldMoveDirection`，新增可选 `internal virtual void PostTargetingTick(float simDt) { }`，默认无操作 |
| `Characters/Controllers/PlayerController.cs` · `Game.Characters.Controllers` | 覆写 Tick，同帧将 Sample 转为 MoveIntent | Tick 采样一次并缓存语义输入与世界移动方向。阶段 2 覆写 `internal override void PostTargetingTick(float simDt)`，用已刷新的目标提交意图。无阶段 2 模块时仍在 Tick 直接提交，后置钩子直接返回 |
| `Characters/Controllers/PlayerInputComponent.cs`、`CharacterControlInput.cs` · `Game.Characters.Controllers` | `Sample(float rawDt)`，`Current`，`ClearPendingEdges()`、`ResetInputState()`、`InjectSnapshot(Vector2,bool,bool)`、`ReleaseInjectedSnapshot()`；三参数 readonly 结构体构造 | 在同名接口上追加 §3.1 语义。**旧三参数注入仍是预解析 `RunHeld`，不经过新长按延迟或制造闪避**；新增物理输入快照入口供阶段 2 测试。保留现有低端死区读取 |
| `Characters/Movement/CharacterMovementComponent.cs` · `Game.Characters.Movement` | 已有 `SetFacingThisFrame(Vector3)`，`MovementWeightMultiplier` 输出，暂无公开负重写通道；内部 `GetRawDesiredVelocity` 使用正常档配置 | 保留接口，加当帧 Action 覆盖与负重档设置。不改变 `SetFacingThisFrame` 的既有低优先级。添加普通冲刺实际提交读数供 Stamina |
| `Characters/Movement/CharacterRotationComponent.cs` · `Game.Characters.Movement` | 已有 `BlockTurnThisFrame()`，Tick 从 Movement.HasFacingOverride/DesiredFacing 读朝向 | 增加两类来源请求，仍保留已有路径和旋转限速/门限 |
| `Characters/Movement/CharacterMotorComponent.cs` · `Game.Characters.Movement` | `Submit(in MotionStep)`、`Tick(float)`、`Teleport(Vector3)`、`event Action LeftGround`、`event Action<LandingSample> Landed`；已提供 `ActualVelocity`，未公开 `Foot` 或正步位移快照 | 加受控起跳、公开脚底只读快照、B3 实位移/步长和起跳段 ID。事件和 `LandingSample` 四参数构造保持 |
| `Characters/Movement/MotionStep.cs`、`LandingSample.cs`、`TurnMatch.cs`、`LocomotionMode.cs`、`Gait.cs`、`TurnRule.cs`、`MovementConfig.cs` · `Game.Characters.Movement` | 均已存在，与 Stage 1 §6/§7 接口一致。`TurnMatch.Side` 是嵌套枚举 | 保留类型与构造，在 §5 以新增通道衔接，无额外 LocomotionMode |
| `Characters/Presentation/CharacterAnimationComponent.cs` · `Game.Characters.Presentation` | `Tick(float simDt,float localTimeScale)`；`SampleTargets(Vector3,Vector3,bool,float,float,float,float)`；目前 `DirectionTarget=0` | 在 C 计算实际的锁定 Direction 与动作状态，保留 SampleTargets 及 Stage 1 路径签名。缓存额外 Animator 哈希 |
| `Game/CameraController.cs`、`Game/Stage1TestStationMarker.cs`、`Game/Stage1WhiteboxOverlay.cs` · `Game` | Camera 只持 `LateUpdate` 和平面基，白模与模式辅助已存在 | 第 2 阶段复用摄像机及测试标记，无第二角色或第二摄像机更新入口 |
| `Editor/Stage1HeroSetupMenu.cs`、`Editor/Stage1WhiteboxSetupMenu.cs`、`Editor/Stage1TestStationGizmos.cs` · `Game.Editor` | 现有幂等入口，管理阶段 1 美术、Animator 与白模 | 复用现有可调用助手及基线产物。阶段 2 菜单独立，确保原菜单及脚本的行为兼容 |

Stage 2 三模块都空的变体仍可用原 Character 测试与 Prefab；若接入阶段 2，三者及各 Config 在组装/初始化时一次校验。不得让每个 Tick 遍布防御性组件查找。当前签名与本规范无须互斥更名或删除，差异为原 Sprint 没有消歧、原朝向选择不识别多来源、Motor 暂无受控起跳、Animator Direction 暂固定零；按上表增量改造。旧输入公开接口和测试装配均保留。

### 7.3 阶段 2 新增文件与核心签名

| 新增路径 | 主要类型与命名空间 | 装配与职责 |
| --- | --- | --- |
| `Characters/Core/CharacterActionComponent.cs` | `CharacterActionComponent : CharacterComponentBase`，`Game.Characters.Core` | Hero 根，A 仲裁并推进，B3 收口，姿态与着地快照供 C |
| `Characters/Core/CharacterAction.cs` | `abstract CharacterAction`，`Game.Characters.Core` | 每角色缓存的普通对象，逻辑计时和窗口 |
| `Characters/Core/ActionTypeFlags.cs`、`Characters/Core/ActionRequest.cs` | `ActionTypeFlags`、`readonly struct ActionRequest`，`Game.Characters.Core` | 位枚举与跨阶段请求数据 |
| `Characters/Core/ActionConfig.cs` | 只读 ScriptableObject，`Game.Characters.Core` | §6.1 的动作通用配置 |
| `Characters/Core/IStaminaRecoveryModifyingAction.cs` | 同名接口，`Game.Characters.Core` | 活跃动作回复门控 |
| `Characters/Movement/Actions/DodgeAction.cs`、`Characters/Movement/Actions/JumpAction.cs` | `DodgeAction`、`JumpAction` 派生自 `CharacterAction`，`Game.Characters.Movement` | 一个 Dodge 实例按变体复用，一个 Jump 实例，均为普通对象 |
| `Characters/Movement/Actions/DodgeConfig.cs`、`Characters/Movement/Actions/JumpConfig.cs` | 同名只读 ScriptableObject，`Game.Characters.Movement` | §6.1 的闪避与起跳配置 |
| `Characters/Combat/CharacterStaminaComponent.cs`、`Characters/Combat/StaminaConfig.cs` | 同名角色组件与只读 ScriptableObject，`Game.Characters.Combat` | 组件继承 `CharacterComponentBase`，挂 Hero 根，A 结算启动费，B4 持续更新 |
| `Characters/Combat/CharacterTargetingComponent.cs`、`Characters/Combat/TargetingConfig.cs`、`Characters/Combat/ITargetable.cs` | 同名角色组件、只读配置及目标接口，`Game.Characters.Combat` | 组件继承 `CharacterComponentBase`，挂 Hero 根，A 更新锁定，颜色/方位或目标数据供测试 |
| `Characters/Movement/WeightClass.cs`、`FacingSource.cs` | 同名枚举，`Game.Characters.Movement` | 负重覆盖与 `FacingSource { LockOn, Action }` |
| `Characters/Controllers/Stage2InputSnapshot.cs` | readonly struct，`Game.Characters.Controllers` | 物理输入测试载荷，兼容旧注入 |
| `Game/TargetableMarker.cs` | `TargetableMarker : MonoBehaviour, ITargetable`，`Game` | 世界层的阶段 2 白模靶及普通可锁定标记，只有实例标签和锚点 |
| `Editor/Stage2HeroSetupMenu.cs`、`Stage2WhiteboxSetupMenu.cs` | 同名静态类，`Game.Editor` | 幂等装配菜单，不参与运行 |
| `Assets/Tests/EditMode/Stage2ActionEditModeTests.cs`、`Assets/Tests/PlayMode/Stage2ActionPlayModeTests.cs` | 延用现有 `Game.EditModeTests`、`Game.PlayModeTests` 及其测试命名空间 | 验收窗口、输入、动作、Motor、资源、锁定与动画。场景与全角色测试只用正常入口 |

下列为签名及访问级别，既有签名继续保留。请求快照、派生标志和事件名以这些契约为准。

| 接口所属 | 签名 |
| --- | --- |
| Character | `public CharacterActionComponent Actions { get; }`，`public CharacterStaminaComponent Stamina { get; }`，`public CharacterTargetingComponent Targeting { get; }`，`public WeightClass WeightClass { get; }` |
| Character | `public void SetWeightClassOverride(WeightClass weightClass)`；`public void SetGameplayPaused(bool paused)`；`internal void HandleDied()` 仍是死亡协调入口 |
| PlayerInputComponent | `internal void ConfigureStage2Input(DodgeConfig dodgeConfig)`（幂等支持 Enable 先后）；`internal void InjectSnapshot(in Stage2InputSnapshot snapshot)`；`internal void ConsumeSprintStealthCancel()` |
| Stage2InputSnapshot | `public Stage2InputSnapshot(Vector2 moveAxis, bool sprintHeld, bool dodgeHeld, bool jumpHeld, bool lockHeld, bool crouchHeld, Vector2 targetSwitchAxis, int targetSwitchButtonMask)`。切换按键掩码左 `1`、右 `2`；正步前可连续注入布尔边沿以重放事件顺序。 |
| CharacterControllerBase | `internal CharacterControlInput CurrentInput { get; private protected set; }`、`internal Vector3 WorldMoveDirection { get; private protected set; }` 供派生控制器写入当帧样本，`internal virtual void PostTargetingTick(float simDt) { }` 为可选后置钩子 |
| PlayerController | `public override void Tick(float rawDt, float simDt)`、`internal override void PostTargetingTick(float simDt)`。前者采样，后者读取同一份样本和刷新后的目标 |
| ActionRequest | 构造 `public ActionRequest(ActionRequestKind kind, DodgeVariant variant, ActionTypeFlags type, int priority, Vector3 direction, double inputTime, ulong sourceExecutionId)`；只读同名属性，未派生的 SourceExecutionId 为 0 |
| CharacterActionComponent | `internal bool TrySubmit(in ActionRequest request)`；`internal void ClearPendingRequest()`；`internal void Tick(float simDt)`；`internal void FinishMotionStep(float simDt)`；`internal void CancelCurrent(ActionCancelReason reason)`；`public override void ResetComponent()` |
| CharacterActionComponent | `public ulong ActiveExecutionId { get; }`；`public bool IsInvincible { get; }`；`internal ActionPresentationSnapshot GetPresentationSnapshot()`；`internal JumpLandingSnapshot GetLandingSnapshot()`（无着地时序号 0） |
| CharacterAction | `protected CharacterAction(Character owner)`；`public bool IsActive { get; }`；`public float Elapsed { get; }`；`public ActionTypeFlags ActionType { get; }`；`public bool AllowsActionQueueing(float actionTime)`；`public bool CanInterruptByAction(ActionTypeFlags incomingType, float actionTime)`；`public bool CanInterruptByMovement(float actionTime)`；`public bool IsInvincibleAt(float actionTime)` |
| CharacterAction | `internal bool CanStart(in ActionRequest request)`（模式、资源及定义门控）；`protected abstract void OnStart(in ActionRequest request)`；`protected abstract void Tick(float simDt)`；`protected virtual void OnEnd()`；`protected virtual void OnCancel(ActionCancelReason reason)`；内部生命周期调用封装，统一收口可防重复。阶段 3 定义覆写其执行/条件节点，基类负责通用公式 |
| 回复契约 | `public interface IStaminaRecoveryModifyingAction` 的 `float GetStaminaRecoveryMultiplier(float actionTime)`；DodgeAction 按移动取消窗求 0 或 1 |
| Movement | `internal void SetOverrideVelocityThisFrame(Vector3 averageVelocityXZ, Vector3 endVelocityXZ)`；`internal void ApplyWeightClass(float speedMultiplier, bool normalLoad)`；`internal bool IsOrdinarySprintStep { get; }`；现有 `SetMoveIntent`、`AddDisplacementThisFrame`、`LimitSpeedThisFrame`、`SetFacingThisFrame` 保留 |
| Rotation | `internal void RequestFacingThisFrame(FacingSource source, Vector3 worldDirection, float maxDegreesPerSecond)`；既有 `BlockTurnThisFrame()` 继续合并 |
| Motor | `internal void RequestJumpThisFrame(ulong executionId, JumpConfig profile)`；`internal void StopJumpDrive(ulong executionId)`；`public Vector3 FootPosition { get; }`；`public Vector3 PlanarActualVelocity { get; }`；`public Vector3 LastDisplacement { get; }`；`public float LastStepSeconds { get; }`；`internal ulong JumpEpisodeExecutionId { get; }`；原 `Submit(in MotionStep)` 和两个无参/带 LandingSample 事件保持 |
| Stamina | `public float CurrentStamina { get; }`，`public float MaxStamina { get; }`，`public bool DisableRun { get; }`，`public bool IsInCombat { get; }`；`public void SetInfiniteStamina(bool enabled)`；`public void SetCombatOverride(bool? inCombat)`（null 恢复目标状态） |
| Stamina | `internal void ApplyWeightClass(float recoveryMultiplier)`；`internal void SetRunButtonHeld(bool held)`；`internal bool CanStartCost(float cost)`；`internal bool TrySpendStartup(float cost, float freezeSeconds, ulong executionId, bool permitDerivedWaiver)`；`internal void ReleaseActionFreeze(ulong executionId)`；`internal void Tick(float simDt)` |
| Targeting | `public ITargetable HardTarget { get; }`，`public ITargetable SoftTarget { get; }`，`public ITargetable CurrentTarget { get; }`；`public bool RegisterTarget(TargetableMarker marker)`；`public void UnregisterTarget(TargetableMarker marker)`；`internal void Tick(in CharacterControlInput input, Vector3 worldMoveDirection, float simDt)`；`internal void SubmitFacingIntent(bool sprintApproved)`；`internal void ClearTargets()` |
| ITargetable | `int StableId { get; }`、`Faction Faction { get; }`、`bool IsAlive { get; }`、`bool IsTargetable { get; }`、`bool IsBoss { get; }`、`Transform AimPoint { get; }`、`float Weight { get; }` |

请求标签为 `ActionRequestKind { None, AutoJump, ManualJump, Dodge, FastRollFromQuickStep }`。`DodgeVariant { None, QuickStep, FastRoll, NormalRoll, FatRoll }` 用于动画与定义选择。取消原因至少 `Movement, Replaced, LostGround, Died, Reset, Teleport`。被戏剧打断和状态扩展保留整数序号与角色单槽契约。供测试的普通费用路径注入有序、确定数据，直接消费同一角色方法。

### 7.4 单帧顺序、有序复位与事件

1. `Character.Update()` 保留唯一读取 `rawDt`、`UseInternalUpdate` 开关、`AdvanceLocalTime(float rawDt)`、正时步检查。局部顿帧耗时归零当帧恢复模拟。全局暂停通过 `SetGameplayPaused` 执行：进入即清两类输入挂起沿、当前队列及切锁记忆，使已有按键等物理放开后再接收新边沿；恢复重建硬件基线。全局暂停冻结逻辑并维持现有活动 Action。恢复时不得制造 Click / TapReleased。
2. `TickControlAndAction(float rawDt, float simDt)` 顶部在 `if (IsAlive)` 外无条件依次调用 `_movement?.BeginFrameIntent()`、`_rotation?.BeginFrameIntent()`。存活时先应用负重档，调用顺序为 `_controller?.Tick(rawDt, simDt)` → `_targeting?.Tick(input, worldMoveDirection, simDt)` → `_controller?.PostTargetingTick(simDt)` → `_actions?.Tick(simDt)`。两个控制器调用沿用 `isActiveAndEnabled` 门控。Targeting 所用的 `input`、`worldMoveDirection` 取自控制器基类的当帧样本，没有可用控制器时取 `default`、`Vector3.zero`。后置钩子根据已刷新目标和耐力提交冲刺、自主移动、动作请求与目标朝向。末项 `_actions?.Tick(simDt)` 在存活分支外执行，死亡态也能幂等清理。阶段 3+ 的 StatusEffect、Stats、Interaction 保留 v4.0 相对顺序。
3. `TickLocomotionAndResources(float simDt)` 顺序固定为 Movement → 存活时 Rotation → Motor → `ActionComponent.FinishMotionStep(simDt)` → 存活时 Stamina。资源步读该步动作时间切片、先扣持续费、后恢复。B3 本步发布的状态供下步控制使用。C `TickPresentation(float simDt,float localTimeScale)` 同步 Animator 局部时间、读取动作/落地快照和阶段 1 参数。D 摄像机继续 `LateUpdate()` 更新。
4. `HandleDied()` 同步置 `IsAlive=false`，清动作/队列、锁定、当帧移动及转向意图，同时清顿帧并保持必要重力沉降。阶段 2 死亡/复位由白模钩子驱动，后续由 Health 事件连接，不能给本阶段加入完整死亡 Action。
5. `ResetCharacter()` 显式顺序为 Action → Controller（同步输入实际按键基线）→ 预留 StatusEffect → 预留 Stats → Stamina（后续相邻资源/战斗组件）→ Targeting → Movement → Rotation → Motor → Animation。不存在的后续组件跳过。保留负重覆盖，Movement 复位后重应用负重数据并让 Animation 从该状态恢复。Motor 先静默清段，不伪发着地；清局部顿帧，最后置 `IsAlive=true`。不迭代所有组件做无序复位。

## 第 8 章　白模场景与 Unity PlayMode 量化验收规程

**场地与采集**。由 Stage 2 组装器搭建静态 40 m 平跑道、可连续下行闪避的 30° 坡、竖墙和矮顶、两边可落地的窄沟、验证触地阈值的 `3.99 / 4.00 / 4.01 m` 台，以及台沿外直落 `20 m` 的起跳台和实落地点。缺口站提供「前方有地」「只有缺地」「一/二盒任一有阻」可切换几何；出视锥/超距测试使用一组可位移木桩，含 Boss、友方、死亡、不可锁定、遮挡、同分与可切向靶。使用带设备语义的测试快照，自行推进 A/B/C 的 `rawDt/simDt`，稳定段按统一模拟时间采样。实画面 PlayMode 检查关闭 VSync 后分别请求 30/60/144 fps，采同一物理跑道与镜头。记录队列、优先级、动作序号/时钟、曲线位移、Motor 快照、资源/冻结/跑锁、目标、Animator 参数与状态。数值用一致时基比较，窗口端点直接用模拟游标注入验证。

| 编号 | 自动化操作 | 通过条件 |
| --- | --- | --- |
| 01 | 合用键分别在 `0.249 / 0.250 / 0.251 s` 释放，另维持 `0.251 s`，加专用闪避按下沿 | 前两次各一笔闪避且不冲刺；0.251 释放无闪避；超过阈值仍按住才有冲刺候选。有目标且 `0 < t < 0.25` 时 IsBlockingRun=true。专用键只在按下出一道请求，同控件不重复 |
| 02 | hitstop 冻结 `0.40 s`，在其间用正 rawDt 输入短按放开；另插入全局暂停、保持按键穿越解除 | 冻结期间 `simDt=0`、Animator.speed=0、资源和攻击时钟不动；可接纳短按入槽一次，解冻首正步执行一次且 TTL 没被耗光。全局暂停清槽与所有边沿，恢复触发 0 次 |
| 03 | 模拟活动 QuickStep 的合法窗，提交 10、20、30、同级 30、40 后再提 20。另对槽推进模拟 TTL `0.249 / 0.250 s` | 槽计数始终 `<=1`；同级后请求覆盖，低优先级失败不延长 TTL，40 获胜。0.249 仍有效、0.250 清空，ClearQueuedActionOnEnter、死亡、复位也各清一次 |
| 04 | 在四份动作默认窗的精确下界前 `0.001 s`、下界和结束边界时，注入多类型请求及移动；Jump 空中提交常规请求 | ID 10 不按类型掩码拒绝接纳，ID 4 对 18 仅在命中 `Melee \| Dodge` 时允许，ID 2 同时通过移动与一般动作。半开边界正确，Jump 只排队不被普通请求打断或移动取消 |
| 05 | 同种动作连续启动两次，中途放入不符合条件的替换，再分别触发自然完成、替换、死亡与复位 | 两次有效启动的序号相差 1，失败消耗 0；同态表现重播两次。每次执行最多各有一条终结路径；幂等清理一次。B1 探测到每个正步最多一个 MotionStep，重复取消不产生位移或落地 |
| 06 | 切换负重比 `0.35/0.3501/0.60/0.6001/1.00/1.0001`，各走/冲刺 `2 s` 后读稳态，试切档和当前动作 | 依次 Fast/Normal/Normal/Heavy/Heavy/Encumbered。四档冲刺稳态 `6.60/6.00/5.40/2.125 m/s`（`±0.03`），超重走 `1.70 ± 0.03 m/s` 且闪避 0 次。档位对回复倍率同步，已有动作时长及档位保持启动快照 |
| 07 | Fast 首次垫步后在 `0.349/0.350/0.351 s`，以夹角 `79/80/81°` 再触发，测禁用开关和两类费用 | 仅两个含等号条件均满足且开关开、同垫步活跃时立即派生。默认不等 ID 2/4。有正耐扣第二笔 12 SP。首次 4 SP 扣成 −4 后派生，余额不再次扣减，惩罚仍在；成熟费用与序号各记一次 |
| 08 | 在 `t=0`、`0.016/0.017` 与四档无敌结束点前后采样；分别全程推进至 T | Quick/Fast/Normal 0 时刻无敌，结束严格为 `0.267/0.367/0.350 s`。Fat 在 0.016 无敌为假、0.017 为真、0.350 为假。动作自然结束 `0.658/0.994/1.067/2.500 s`，停表误差 `<= 0.001 s`，同一实帧投递不晚于首个越过终点的完整步 |
| 09 | 静止基准验证五份原创曲线；无阻挡同向走完整 QuickStep 和三档 Roll，再对墙重复 | 曲线标量累计与峰值对 §3.4 误差 `<= 0.002 m / 0.01 m/s`。无墙实走总行程误差 `<= 0.05 m`，撞墙不穿透、不补发丢失位移，动作时间照常结束。Fast 实跑按其实际入口速度归一，静止 v0 的峰值用采样函数验收 |
| 10 | 同帧提供普通限速 2、BlockMove、非零 Action 覆盖、`0.10 m` 附加位移与高优先朝向。另分别在有/无锁定时向左、向右侧滚，Mid 转杆形成弧线，记录身体 yaw、滚向和 `RollDirection`，并单独施加帧禁转 | BlockMove 只禁自主，覆盖和附加各一次，次步撤约束回自主。Start 保持入场 yaw。Mid 身体随滚向同步偏转，每个 Start/Mid 样本的 `RollDirection` 都与 `DirectionFacingAngleDelta` 相差 `<=0.1°`（右侧滚 `+90°`、左侧滚 `-90°`）。滚向变化与 Mid 身体转角轻/中 `<=250 × Δt+0.1°`、重 `<=170 × Δt+0.1°`。End 有目标时朝向目标，轻/中 `<=360 × Δt+0.1°`、重 `<=200 × Δt+0.1°`，无目标时按 `DirectionControl` 朝 `currentRollDir` 收敛。`Δt` 取对应阶段子区间，帧禁转仍优先 |
| 11 | 用自动跳入口分别测输入平方 `0.0625`、高一个正增量，水平实速恰为阈值、低/高 `0.01 m/s`；逐一放置射线支撑或两盒阻挡 | 输入/速度条件严格大于，Gait 不是 Run、非 Grounded 或任一检测失败时启动 0 次。无阻分支启动 Jump 一次且耗耐 0 |
| 12 | 测缺口沿、起跳首正步、碰顶、近地未支撑和上下坡，分别开/关手动键。另让地面 `QuickStep` 与 `Roll` 沿连续可支撑的 30° 坡向下通过 | 起跳立即 Airborne、无下坡吸附、LeftGround 一次，上移初始垂速 `3.97 ± 0.01 m/s`。有顶时清正垂速，近地不落。手动开时接地按下启动一次且 0 SP，关闭时相同输入启动 0 次。两种地面闪避的覆盖位移均沿坡投影并下坡贴地，全程保持支撑，`LostGround` 次数为 0 |
| 13 | 采样 Jump 峰高及同高地面提前着地。再从 `20 m` 高台向外起跳，使 `t=1.25 s` 时仍在空中，记录起跳与落地脚底 Y、交接状态和实际 `LandingSample` | 解析峰值对 §3.5 参考的误差 `<= 0.02 m`。同高着地时已下降、年龄 `>=0.10 s`，两项跌高均为 0。高台组在 `1.25 s` 退出 Action 后仍为 `Airborne`，`IsSourceFalling = true` 且 `_sourceStartY` 仍为起跳脚底 Y。自然下落至实支撑时 `SourceDrop = GeometricDrop = max(0, 起跳脚底Y - 落地脚底Y)`，高差 `>= 10 m`，`LandingSample.Band == FallBand.Lethal`。每组各发一次 `LeftGround`、一次 `Landed` |
| 14 | 注入配对着地样本 `3.99/4.00/4.01 m` 和水平实速 `0/2.5/5 m/s` | 前两项 Light、末项 Heavy，Light 在 0、2.5、5 的两片权重分别为 `(1,0)`、`(0.5,0.5)`、`(0,1)`（`±0.01`）；着地快照每段只消费一次，不占主槽 |
| 15 | Normal 空场稳定冲刺作战/脱战各 1 s，另贴墙与位移门槛等号注入 | 作战且合资格时 `50 → 40 ± 0.05 SP`，扣费帧回复 0；脱战维持 50；墙前零位移或严格等号时每帧扣 0。清空冻钟且保留足够的上限余量后，连续回复 0.50 s 的四档增量依次 `21.0/17.5/14.0/10.5 SP`（不触顶，误差 `<=0.05`） |
| 16 | 清空两钟，Fast 档分别用 `4 SP`、满耐 `50 SP` 起手发 `QuickStep`，均耗 `8 SP`、无取消。采样起手、`0.617 s`、`0.658 s` 及首个可回复切片。另测保持冲刺到 10 / 10.01 SP、松开与切无限 | 扣后分别为 `-4 / 42 SP`。耗尽组的 `NoSPFreeze` 覆盖基础 `0.400 s`，两组 `fAction` 在起手至 `0.617 s` 分别保持 `0.666 / 0.400 s`（冻钟误差 `±0.001 s`），`fGeneral` 均为零。随后各递减 `0.041 s`，`0.658 s` 分别将余量 `0.625 / 0.359 s` 转入 `fGeneral`。冻结期间 SP 不变，最早可回复时刻分别为 **`1.283 s`** 和 **`1.017 s`**，实差 **`0.266 s`**（模拟切片 `±0.002 s`）。按住到 10 保持锁存，10.01 解锁，松手或无限当帧清锁 |
| 17 | 重放友方、死亡、射线遮挡、垂直超限、合法靶五种候选。评估新软锁 d=4、R=8、θ=30°、H=90°、W=1。再将同一合法靶放在 `d=12 m`，分别作为新候选与维持中的旧软锁 | 前四种不能获取，4 m 合法靶的未加偏置评分 `7/24 ± 0.00001`。12 m 的新软锁候选超出获取范围，旧软锁按 `R = 20 m` 得 `D = 0.40`，随后才计黏性与偏置。同分和同距取最小稳定 ID，硬锁有效优先软锁 |
| 18 | 保持硬锁靶置于 20 m、20.01 m、视锥外、死亡；试手动解锁及禁止；换 Boss 重做空间测试 | 20 m 视内仍锁；20.01/视锥外/死亡当帧失效并尝试下一个最优目标。Boss 免空间失效，死亡仍失效。手动/禁止只清锁，不当帧重选 |
| 19 | 切目标方向正、持续正、回死区再正、直接反向；软靶出视锥到 `1.49/1.50 s`；用锁定横移和冲刺 | 保持同向只一次；回死区或反向可再次尝试。软靶 1.49 s 保留、1.50 s 清理并重评。锁定时 R/L 地面方向 `-90/+90`，右/左闪避参数 `+90/-90`（误差 `<=1°`）；冲刺面向速度且有效硬锁持续保留 |
| 20 | 使用实际 Controller 检查全部 57 个必接源叶片、八方向阈值、所有动作视图及折返覆盖。地面冲刺分别发 Left、Right，再分别抢占或离地 | 8 向垫步明确命中指定 PathID 副本；轻/中/重滚 `±45°` 分支对预期两邻域各 0.50（`±0.01`）。左/右单次边沿各播对应折返一遍，任何主 Action 或离地同阶段夺取且无 Action 序号、副本根位移变化。去 Y 的折返副本局部 yaw `<= 0.1°` |
| 21 | 30/60/144 fps 在相同时间回放满速、定向闪避、缺口起跳和战斗稳定冲刺，运行既有 Stage 1 EditMode/PlayMode 与白模站位 | 闪避累计实位移组间差 `<=0.05 m`；Jump 峰高组间差 `<=0.02 m`，空中配对事件计数相同。正常满速冲刺 SP 差 `<=0.10`。Stage 1 所有原容差与原测试保持通过，包括 `8/60` 时间窗、双加速、阈值、720°/s、空减曲线、自然陡坡、贴墙、0.15/0.25 m 阶梯和下坡吸附 |
| 22 | 跑构建前静态红线门与 Profiler 抽样，幂等运行 Stage 2 Editor 装配两次，核对两层资产的引用 | 静态逐条校验 §1.2 八条红线与 AGENTS 的额外输入/探地/生命周期限制，新增逻辑无 Trigger/根位移旁路/额外帧入口/运行帧查找/分配。稳态逻辑每角色 `GC.Alloc=0 B/帧`；装配两次组件、状态、转移、片段和参数计数一致，原 Stage 1 资产和预制体引用仍通过基线静态门 |

第 8 章是后续实现的验收规程。实际 Unity 编译与 PlayMode 结果在实现进入 Editor 后填写测试记录；规格交付不会替代实测。
