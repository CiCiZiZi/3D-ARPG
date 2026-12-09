# 3DARPG 代码逻辑审查与回归验证手册

本手册仅用于 Codex **只读逻辑审查**、**分批修复**与**补盲回归测试**，不改变日常开发规范。所有代码正确性以 `Docs/Architecture_v4.0.md` 与 `Docs/Stage1~4_*_Spec.md` 为唯一裁判标准。

## 1. 审核运行铁律

1. **一会话一批次**：每次只审查下方 1 个批次，完成后关闭会话，下一批次新开干净会话，避免上下文膨胀与确认偏误。
2. **查改分离**：审查会话严禁改文件；修复会话只修经人工确认的 P0/P1，禁止顺手大重构；每修完一批跑测试全绿后做一次独立 `git commit`。
3. **按条款倒查，不顺着代码读**：先列规格公式、阈值、状态转换和边界条件，再反查代码实现，专抓 AI “看似优雅实则偷换/简化算法”的隐蔽缺陷。
4. **强制跨帧推演**：对死亡首帧、顿帧 `simDt == 0` 与解冻首帧、全局暂停恢复、动作中途 `OnCancel`、重生传送复位、双角色同场这 6 类场景，必须按现有源码逐帧写出关键变量演化，不能凭直觉判断“应该没问题”。
5. **同源测试不等于无 Bug**：现有 `EditMode`/`PlayMode` 测试与业务代码为同源编写，凡查出 P0/P1 必须同时追问“为什么现有测试没拦住”，记录为 `T-Gap`。

## 2. 问题分级与输出格式

每条发现统一按以下四级归类，并强制包含 `编号 / 级别 / 位置(文件:行号) / 规格依据或推演 / 实际缺陷 / 复现条件 / 建议验证用例`：

- **P0（逻辑错误）**：与规格公式/阈值/等号/顺序不符、状态机死锁或串态、伤害/资源算错、空引用崩溃或 `NaN` 传播。
- **P1（边界与状态残留隐患）**：异常中断/死亡/暂停/重生漏清理字段、单人自驱与 `CharacterSimulationManager` 驱动分叉、多角色共享静态状态污染、配置字段未消费导致假实现。
- **P2（工程坏味道与冗余）**：热路径 GC 分配、静默吞错掩盖装配问题、重复真相源、`Game.Runtime` 内部跨模块 `internal` 越权调用、死代码或过度抽象。
- **T-Gap（测试盲区）**：现有测试未覆盖该逻辑路径、断言过宽、或测试照着错误实现反推了期望值。

## 3. 七批次审查路线（按风险从高到低）

### 批次 0：补充红线静态扫描与工程坏味道普查
- **范围**：全量 `Assets/Scripts/**/*.cs`（剔除 `Editor/` 单独标注），对照 `Assets/Tests/EditMode/ArchitectureRedlineTests.cs`。
- **必查盲区**（`ArchitectureRedlineTests.cs` 当前未覆盖项）：
  1. 非白名单脚本中的 `FixedUpdate()` / `LateUpdate()`；
  2. 不带 `Owner.` 前缀的自身 `transform.position =` / `transform.rotation =` / `Translate` / `SetPositionAndRotation` 写入；
  3. 绕过 `CharacterHealthComponent` / `DamageSystem` 直接修改 HP/SP/Focus 的写点；
  4. 运行时修改 `ScriptableObject` 字段或共享数组/曲线的代码；
  5. 全工程所有 `static` 可变字段（评估 Domain Reload 关闭、场景重载、双实例切换时的残留风险）；
  6. `Tick` 热路径中的 `LINQ`、闭包分配、`new` 集合、`GetComponent*`、未缓存的 Animator 字符串调用；
  7. 各类 `*Config` / `*Definition` 中“已序列化声明但在运行时未被消费或被硬编码覆盖”的字段；
  8. 同一 `Game.Runtime.asmdef` 下的跨模块 `internal` 越权访问（特别是 Presentation / UI 反向写逻辑状态）。

### 批次 1：全局调度、单帧时序与生命周期中枢
- **目标脚本**：`Assets/Scripts/Characters/Core/Character.cs`、`Assets/Scripts/Game/CharacterSimulationManager.cs`、`Assets/Scripts/Game/Stage4World.cs`。
- **对照文档**：`Docs/Architecture_v4.0.md`、`Docs/Stage1_Movement_Spec.md`（§7.3）、`Docs/Stage3_Combat_Spec.md`、`Docs/Stage4_RPG_Exploration_Spec.md`。
- **重点攻击点**：
  1. `Character.Update()` 自驱路径 vs `CharacterSimulationManager.SimulateFrame()` 横切路径是否存在漏步或顺序分叉；
  2. `Character.ResetCharacter(Pose? spawn)` 带重生点分支走 `_motor.PlaceAtRespawn` 跳过 `_motor.ResetComponent()` 时，是否遗漏 Motor 字段复位；
  3. `Character.TickStage4Slice` 中 `StatusEffects.Tick` → `Health.TickRally` / `TickRecovery` → `if (IsAlive)` → `Focus.Tick` 的空安全与当帧致死先后顺序；
  4. `CharacterSimulationManager.SimulateFrame` 在 `World.Paused` 时提前返回跳过 `TickLocomotionAndResources(0f)` 是否会残留挂起步或平台位移；
  5. `HandleDied()`、延迟重置 `DeferReset`、动态 `Register`/`Unregister`、`LifeGeneration` 防旧回调/旧投射物击中、静态 `_collisionOwner` 生命周期。

### 批次 2A：运动物理底座（Stage 1 回归与地面/坡墙/跌落）
- **目标脚本**：`Assets/Scripts/Characters/Movement/CharacterMotorComponent.cs`（地面/探地/坡墙/贴地/滑落/离地/跌落部分）、`Assets/Scripts/Characters/Movement/CharacterMovementComponent.cs`、`Assets/Scripts/Characters/Movement/CharacterRotationComponent.cs`。
- **对照文档**：`Docs/Stage1_Movement_Spec.md`、`Docs/Stage2_Action_Spec.md`（§2.1 负重档位联动）。
- **重点攻击点**：
  1. 叠加 Stage 2–4 功能后，Stage 1 的 8 槽时间窗、标量/2D 双加速分支、5 点分段线性空减曲线、720°/s 转向与 `0.5625` 门限、120° 折返是否被改动或绕过；
  2. `LimitSpeedThisFrame`（负值忽略、0 有效、多来源取最小）、`SetSpeedMultiplier`（多 Key 相乘、负重与异常减速防踩踏）、禁移与松杆减速边界；
  3. `SphereCastNonAlloc` 丢弃 `hit.distance <= 0`、坡角/墙角余弦等号归属、陡坡滑落解析积分、`IsSourceFalling` 与公开 `Mode` 宽限解耦、跌落 7.5 m / 10 m 分档边界。

### 批次 2B：运动物理扩展（跳跃、击飞、攀爬与移动平台）
- **目标脚本**：`Assets/Scripts/Characters/Movement/CharacterMotorComponent.cs`（跳跃/击飞/攀爬/平台分支）、`Assets/Scripts/Characters/Movement/Actions/ClimbAction.cs`、`Assets/Scripts/World/MovingPlatformComponent.cs`、`Assets/Scripts/World/LadderComponent.cs`。
- **对照文档**：`Docs/Stage2_Action_Spec.md`、`Docs/Stage4_RPG_Exploration_Spec.md`。
- **重点攻击点**：
  1. 逐一核对 `CharacterMotorComponent` 全部运行态字段在 `ResetComponent`、`PlaceAtRespawn`、`Teleport`、死亡及 `ClimbAction.OnCancel` 时是否完整清零（防 `_preClimbStepOffset` 未恢复、`_knockupAirborne` / `_platformCarry*` / `_pendingJump` 残留）；
  2. 移动平台携带位移与角色自主位移的合成是否保证单步仅 1 次 `MoveWorld`，平台突变/离开/暂停时是否丢速度或瞬移；
  3. 攀爬/爬梯子中途受击、死亡、耗尽耐力或被强制传送时的状态解锁与碰撞恢复。

### 批次 3：输入消歧、预输入队列与动作生命周期
- **目标脚本**：`Assets/Scripts/Characters/Controllers/PlayerInputComponent.cs`、`PlayerController.cs`、`TrainingDummyController.cs`、`Assets/Scripts/Characters/Core/CharacterActionComponent.cs`、`CharacterAction.cs`、`DodgeAction.cs`、`JumpAction.cs`、`UseItemAction.cs`、`InteractAction.cs`、`BowAimAction.cs`、`CastRuneAction.cs`。
- **对照文档**：`Docs/Stage2_Action_Spec.md`、`Docs/Stage4_RPG_Exploration_Spec.md`。
- **重点攻击点**：
  1. 同键短按闪避/长按冲刺（`0.25 s`）、双击垫步接翻滚（`0.35 s / 80°`）、输入系统死区与 `T0 ≈ 0.10` 慢走区间冲突、顿帧期间消费 `rawDt` 与暂停恢复清边沿；
  2. 单槽预输入队列优先级（覆盖规则、TTL 模拟秒过期、死亡/换负重清空）、ID 10 入队窗忽略 Mask vs ID 4/ID 2 取消窗边界（左闭右开）；
  3. 每个 Action 的 `OnEnd` 与 `OnCancel` 幂等清理（移动/转向锁、无敌帧、霸体、物品预留、投射物/交互锁是否绝不泄漏）。

### 批次 4：战斗判定、伤害队列、双槽韧性与投射物
- **目标脚本**：`Assets/Scripts/Game/DamageSystem.cs`、`Assets/Scripts/Characters/Combat/HitboxComponent.cs`、`CharacterHurtboxComponent.cs`、`CharacterCombatComponent.cs`、`CharacterTargetingComponent.cs`、`AttackAction.cs`、`BlockAction.cs`、`ParryAction.cs`、`HitReactionAction.cs`、`DeathAction.cs`、`Assets/Scripts/World/ProjectileSystem.cs`。
- **对照文档**：`Docs/Stage3_Combat_Spec.md`、`Docs/Stage4_RPG_Exploration_Spec.md`。
- **重点攻击点**：
  1. Windup 轻/蓄力交付窗口（`W = min(Duration, StateEnd)`、单次付费、C2 双轨分窗去重）、时间轴半帧/整帧主动扫掠是否漏判或单挥双判；
  2. 同帧互砍、双杀、格挡扣耐破防、弹反反震与重盾弹刀优先级、`DefenseSnapshot` 捕获时机与 `DamageSystem.FlushQueue` 顺序；
  3. 队列溢出中止 `AbortBatch`、周期伤害与级联伤害 `EnqueueCascade` 的 `LifeGeneration` 校验与递归上限；
  4. 投射物释放、所有者死亡/重生回收 `ReleaseOwner`、池化复用是否残留上一发命中列表。

### 批次 5：属性聚合、元素异常、四维资源与装备背包
- **目标脚本**：`Assets/Scripts/Characters/Stats/CharacterStatsComponent.cs`、`Assets/Scripts/Characters/Status/CharacterStatusEffectComponent.cs`、`Assets/Scripts/Characters/Equipment/CharacterEquipmentComponent.cs`、`Assets/Scripts/Characters/Inventory/CharacterInventoryComponent.cs`、`CharacterHealthComponent.cs`、`CharacterStaminaComponent.cs`、`CharacterFocusComponent.cs`、`CharacterRuneComponent.cs`。
- **对照文档**：`Docs/Stage4_RPG_Exploration_Spec.md`。
- **重点攻击点**：
  1. `StatValue` 单位与 `Final = (Base * Percentage) * CompoundingPercentage`、父子属性单次累加、单布尔脏标记原子重算、`StatsConversionFlags`（如猩红戒指血/专注互换）与资源上限钳制；
  2. 负重四档标称边界（`0.35 / 0.60 / 1.00`、`EquipmentLoad <= 0` 视作 `+∞`）以及换装/主副手遮蔽/火把与盾牌切换时负重和武器模组同步；
  3. 异常积蓄抗性、衰减、满槽触发、冻结减速独立于 `_localTimeScale`、虚血回复上限与到期、消耗品预留 `InventoryReservation` 在打断/死亡时正确归还。

### 批次 6：表现层同步、HUD 绑定与世界交互
- **目标脚本**：`Assets/Scripts/Characters/Presentation/CharacterAnimationComponent.cs`、`Stage4AnimationPlayback.cs`、`CharacterModelComponent.cs`、`Assets/Scripts/Characters/Interaction/CharacterInteractionComponent.cs`、`Assets/Scripts/World/InteractableComponent.cs`、`Assets/Scripts/UI/PlayerHUDView.cs`、`CharacterHUDView.cs`。
- **对照文档**：`Docs/Architecture_v4.0.md`（§10）、`Docs/Stage1~4` 表现与 HUD 章节。
- **重点攻击点**：
  1. 推墙实际速度归零、空中取双模长小值、同动作重播（执行序号递增 + 同号阶段切换）、`Animator.speed` 只跟顿帧/暂停不与状态减速叠乘；
  2. `Model` / `HUD` 是否绝对只读、是否反写玩法数据；
  3. 角色 `ResetCharacter`、禁用、销毁或切换绑定目标时事件订阅与 UI 解绑是否干净无重复回调。

## 4. 修复与盲测闭环规范

1. **修复会话**：新开独立对话，仅传入本批已确认的 P0/P1 清单（每次 1~3 个强相关问题）；修完后必须在 Unity Test Runner 跑通相关 `EditMode` + `PlayMode` 测试再提交一次 `git commit`。
2. **盲写回归测试**：每修复一个 P0/P1，必须在 `Assets/Tests/EditMode/` 或 `Assets/Tests/PlayMode/` 补一条能稳定复现原漏洞的回归用例；批次 0 扫出的新红线盲区应沉淀进 `ArchitectureRedlineTests.cs`。
3. **禁止篡改断言**：任何测试红灯只能修业务代码或修正测试场景搭建错误，严禁修改规格期望值或放宽容差。
