# Unity 单机 ARPG 角色系统统一架构设计与开发规范

版本：v4.0 · 统一架构基线、组件基类规范与五阶段开发路线  
适用范围：Unity 3D 俯视角单机 ARPG，基于 Component + Action 模式；面向架构设计、分阶段功能落地、编码实现及代码审查。  
边界声明：本文件为唯一权威架构职责与编码约定基线，不包含各玩法脚本内部算法实现，亦不代表已完成编码或通过 Unity Play Mode 测试。

---

## 01 设计原则、整体架构与系统边界

### 1.1 核心设计原则

采用“**Character 负责组织，Controller 负责决策，Component 负责能力，Action 负责行为过程，Presentation 负责表现，HUD View 只读订阅**”的分层结构：

- 不建立覆盖所有角色行为的巨型有限状态机（FSM）。
- `Character` 是通用角色协调器，不是玩家专属脚本；玩家、敌人、Boss 和 NPC 共用同一份 `Character` 类型，但每个角色运行实例都拥有各自独立的 `Character`、组件实例与 Action 执行进度。
- 不同角色通过不同的 Controller、Component 与 Prefab 变体组合形成差异，不在 `Character.cs` 内堆叠角色类型分支。
- 允许组件内部维护简单、持续存在的状态（如 `LocomotionMode`、潜行、锁定）；普通移动、奔跑、潜行、锁定、自然下落、涉水等不单独做成 Action；有明确起止过程和规则占用的行为由 Action 统一组织。
- `CharacterComponentBase` 是**可选的**角色组件基础类，不强制所有 Component 继承；也不强制所有 Component 实现每帧 `Tick()`。
- 不引入反射式自动调度、复杂组件注册框架或巨型继承体系；需要每帧推进的关键组件由 `Character` 按明确阶段和顺序显式调用。
- 逻辑层单向输出给表现层与 UI，表现层和 UI 绝不反向修改玩法权威数据。

### 1.2 核心层次职责边界

| 层次 / 对象 | 职责边界 |
| --- | --- |
| `Character` | 角色根节点通用协调器；管理阵营身份、存活标记、核心组件强类型引用、初始化、必需组件校验、分阶段更新入口、局部顿帧缩放及有序重置/复活入口，不实现具体玩法算法。 |
| `CharacterComponentBase` | 可选的角色组件公共基类；仅提供 `Owner` 引用、初始化标记、事件绑定防竞态钩子与可选重置入口，不负责统一每帧更新。 |
| `CharacterControllerBase` | 控制器抽象基类（继承自 `CharacterComponentBase`）；统一提供控制器 `Tick` 契约，不单独挂载。 |
| `Controller` | 决定角色做什么（将玩家输入、AI 策略或 NPC 交互逻辑转为移动意图与 Action 请求）；不直接修改生命值、Transform 或播放攻击动画。 |
| `Component` | 提供角色持续存在的能力、数据存储与操作接口；按各自真实职责选择持续更新、定时更新、事件驱动或被动调用，保持职责正交，避免互相越权。 |
| `CharacterActionComponent` | 行为调度中枢；管理当前主要 Action 的生命周期、单槽预输入排队、打断校验、实例复用与自增执行序号。 |
| `CharacterAction` | 普通 C# 行为对象（不继承 `MonoBehaviour`）；组织有时间过程与规则占用的行为，通过调用组件完成目标，不重复实现组件能力。 |
| `Presentation` | 挂载在角色表现子节点上的组件，读取逻辑层状态与事件，驱动骨骼动画、装备模型、音效与特效。 |
| `HUD View` | 独立 UI 组件，只读并订阅角色数据与事件，不参与伤害计算、不维护独立玩法状态。 |
| `Manager / System / Coordinator` | 管理全局生命周期、共享资源与跨角色统一结算（伤害队列、双人处决协调、掉落、刷怪），不替代单个组件内部职责。 |

### 1.3 单机架构取舍与核心玩法骨架

本项目定位为纯单机 Unity 3D 俯视角 ARPG，围绕清晰的分层与可控复杂度做以下明确裁剪与保留：

- **刻意裁剪的复杂度（面向单机保持轻量直接）**
  - 不引入定点数、帧堆指针与联机回滚快照序列化，直接使用 `float` 与普通 C# 对象/池化实例。
  - 不引入联机预测回滚误差插值缓冲及三态预测事件复杂度。
  - 不做多实体强拆分（不把控制器、角色主体、受击子实体、双人处决协调体与物品拆成独立 ECS 实体），改为预制体聚合 + 控制器挂载于角色根节点。
  - 不强制将玩家输入拆成十余个细粒度输入插件，在单机 `PlayerController` 中保留“输入消歧 + 意图优先级 + 单槽预输入队列”核心机制即可。
  - 不使用固定双层动作槽（不把地面/涉水/下落等持续运动也做成独立 Action 层），采用“排他 `LocomotionMode` + 单通道主要 Action + 来源修饰器”组合替代。
- **保留的 6 项核心玩法骨架**
  1. **四维核心战斗资源**：生命（Health）、耐力（Stamina）、专注（Focus，攻击/弹反积攒，释放符文消耗）与韧性（Poise）。韧性体系内部区分轻打断阈值与大失衡处决阈值并结合动作霸体等级；初期可先收敛为单条韧性 + 霸体等级，阶段 3 细化两类阈值。
  2. **负重档位 + 武器驱动招式与符文**：装备总重决定轻/中/重负重档位并直接影响翻滚/垫步档位（及轻甲垫步派生翻滚）；主副手武器决定攻击连段模组与镶嵌符文技能。
  3. **元素异常积蓄（Buildup）**：元素攻击累积异常槽，满槽后触发冰冻、燃烧、瘟疫、感电等状态效果。
  4. **伤害结算与双侧受击/反震解耦**：伤害系统只做算伤、削韧、叠异常与扣血；受击方硬直以及攻击方的**弹反反震硬直（`Parried`）与重盾弹刀硬直（`Recoiled`）**，统一通过结算队列与结算结果抢占 `HitReactionAction` 执行。
  5. **俯视角探索与环境交互**：跌落高度与跌落伤害、涉水与溺水、爬边/梯子、食物回血、采集工具交互与双人同步背刺处决。
  6. **主角复用实体复活 + 城镇 NPC 共用骨架**：主角死亡后保留实体并传送回复活点有序重置状态；城镇 NPC、敌人与主角共用角色基础预制体与 `Character` 协调器。
- **按需扩展项（不在阶段 1~3 强绑定，阶段 4 按需决定取舍）**：角色等级与属性加点、虚血回复、装备耐久度、副手火把/盾牌/弓独立切换规则。

### 1.4 角色系统 8 大模块与阶段归属总览

| 编号 | 系统模块 | 核心职责 | 开发阶段归属 |
| --- | --- | --- | --- |
| **M1** | 实体骨架与配置模板 | 实体创建、组件装配、全局每帧调度顺序与死亡/复活总入口 | 架构基线（已完成） |
| **M2** | 移动、物理与环境运动 | 每帧意图重置、走/跑/潜行加减速、转向、重力/斜坡、跌落伤害、游泳/溺水、动作位移曲线 | 阶段 1（核心）+ 阶段 4（涉水/攀爬） |
| **M3** | 玩家控制、输入队列与动作调度 | 短按/长按/双击消歧、预输入缓冲队列、打断窗口、动作生命周期、闪避与锁定 | 阶段 2 |
| **M4** | 战斗判定、伤害/削韧与受击反震 | 时间轴半帧/整帧逻辑判定、伤害/护甲/双槽韧性结算、格挡/弹刀/弹反、受击分级、双人处决 | 阶段 3 + 阶段 5（处决） |
| **M5** | 属性面板、四维资源与元素异常 | 单布尔脏标记触发的五步顺序属性聚合、血/耐/专注/韧性回复、负重档位、异常积蓄与触发 | 阶段 2（耐力）+ 阶段 3（血/韧）+ 阶段 4（全量） |
| **M6** | 装备、背包、符文与场景交互 | 装备槽与武器模组切换、食物/快捷栏、采集工具、符文施放、交互焦点与 NPC 交互 | 阶段 4 |
| **M7** | AI 控制、感知与刷怪体系 | AI 控制器绑定、行为树分帧调度、攻击者配额、寻路避障、刷怪装配 | 阶段 5 |
| **M8** | 表现层视图、动画与换装同步 | 移动动画参数映射、动作表现同步、装备挂点实例化、Foot IK、受击叠加与死亡视图 | 贯穿阶段 1~5（按需落地） |

### 1.5 默认技术方案与零成本演进边界

默认使用 Unity 内置 `CharacterController` 作为碰撞移动基础，阶段 1~2 由 `Character.Update()` 驱动，玩家固定控制单个主角。坚持**不在初期预先堆叠复杂基础设施**，但从阶段 1 起守住 **3 个零成本编码习惯**，确保后期扩展零返工：

1. **只认传入 `dt`**：所有组件与 Action 严禁直接读取 `Time.deltaTime`，统一消费 `Character` 传入的时间增量；严格区分基础时间 `rawDt`（供顿帧计时与输入采样/消歧）与角色局部模拟时间 `simDt`（供动作、运动与资源推进）。
2. **内部 `internal` 阶段拆分**：`Character.Update()` 内部按阶段调用 3 个 `internal` 短方法（`TickControlAndAction` / `TickLocomotionAndResources` / `TickPresentation`）；阶段 3~5 如多人拼刀、弹反出现跨角色同帧帧序竞态，可直接停用 `Character.Update()`，改由单一 `CharacterSimulationManager` 横切遍历并在阶段 A 与阶段 B 之间插入 `DamageSystem.FlushQueue()`，组件内部零改动。
3. **最小运动模式枚举**：`CharacterMotorComponent` 阶段 1 即使用 2 值枚举 `LocomotionMode { Grounded, Airborne }` 替代 `bool IsGrounded`，阶段 4 顺滑扩展 `Swimming / Climbing`，避免布尔组合爆炸。

---

## 02 脚本命名规范、架构红线与 AI 编码硬约束

### 2.1 脚本命名规范

| 后缀 / 类型 | 用途 | 示例 |
| --- | --- | --- |
| `Component` | 挂载于 GameObject 的功能组件 | `CharacterMovementComponent` |
| `Action` | 有执行生命周期的普通 C# 行为 | `DodgeAction` |
| `Controller` | 玩家输入转换或 AI / NPC 决策 | `PlayerController` |
| `Coordinator` | 跨角色临时同步协调器（按需） | `PairedActionCoordinator` |
| `Manager` | 全局生命周期或共享资源管理 | `TimeManager` |
| `System` | 公共玩法规则与统一结算 | `DamageSystem` |
| `Definition` | 内容定义、只读可复用资产（`ScriptableObject`） | `WeaponDefinition` |
| `Config` | 功能参数配置资产（`ScriptableObject`） | `MovementConfig` |
| `Data` | 运行数据结构或存档结构 | `CharacterSaveData` |
| `Context` | 执行依赖和只读上下文（按需） | `CharacterActionContext` |
| `Request` / `Result` | 跨组件或跨系统请求与结算结果 | `DamageRequest` / `DamageResult` |
| `Event` | 事件载荷数据（按需） | `CharacterDeathEvent` |
| `View` | UI 显示与数据绑定组件 | `PlayerHUDView` |
| `Utility` | 无状态通用工具 | `MathUtility` |
| `Base` / `I` 前缀 | 抽象基类 / 接口 | `CharacterControllerBase` / `IInteractable` |

### 2.2 编码与命名边界约定

- C# 约定：类型、方法、属性、事件采用 `PascalCase`；参数与局部变量采用 `camelCase`；私有字段（含 `[SerializeField]` 序列化字段）采用 `_camelCase`；常量采用 `PascalCase`。
- 公开类型与文件名严格一致，原则上一个文件一个主要公开类型；命名空间按功能模块划分（如 `Game.Characters.Core`、`Game.Characters.Movement`、`Game.Characters.Combat`）。
- 避免自定义类直接命名为 `CharacterController`（与 Unity 内置类型重名）、`Action`（与 `System.Action` 冲突）或含义模糊的 `Manager`。
- 角色专属组件统一使用 `Character` 前缀；跨实体或跨世界物体复用的通用组件不加 `Character` 前缀（如 `HitboxComponent`、`InteractableComponent`）；具体 Action 无需重复 `Character` 前缀（基类 `CharacterAction` 除外）。

### 2.3 八条架构红线

1. **单一逻辑更新入口与统一 `dt` 传递**：角色关键组件禁止各自实现 `MonoBehaviour.Update()`，统一由 `Character`（或 `CharacterSimulationManager`）显式按阶段调用 `Tick(...)`；组件与 Action 严禁直接读取 `Time.deltaTime`。
2. **唯一物理位移入口**：仅 `CharacterMotorComponent` 允许调用 `CharacterController.Move`；其他组件、Controller、Action（含攀爬吸附、击退、处决对齐）严禁直接修改角色根节点位置，必须走 `Motor` 提供的受控接口。
3. **唯一生命权威源**：仅 `CharacterHealthComponent` 允许修改当前生命值；技能、武器、异常或 UI 均不得绕过它直接改血，伤害须统一经由 `DamageSystem` 结算链路流转。
4. **装备数据与外观严格解耦**：`CharacterEquipmentComponent` 仅负责槽位数据、负重计算与广播事件；模型挂载与显隐完全由 `CharacterModelComponent` 响应事件完成。
5. **时间轴主导判定且禁止 `OnTriggerEnter` 驱动近战命中**：攻击命中窗口、无敌帧、霸体、物品生效点与打断窗口由 Action 时间进度驱动；近战 `HitboxComponent` 必须在生效时间窗内由逻辑 `Tick` 主动执行**帧间扫掠或几何体查询**（支持半帧/整帧双采样防高速穿透，如 `CapsuleCastNonAlloc` / 本地形状检测），严禁依赖挂载在渲染骨骼上的 `OnTriggerEnter` 回调；`AnimationEvent` 仅作脚步声等辅助表现转发。
6. **禁止 `Animator.SetTrigger` 与强制执行序号同步**：`CharacterActionComponent` 每次成功启动 Action 必须递增执行序号，供 `CharacterAnimationComponent` 精准识别同动作重播（如连续受击、三连击复用 `AttackAction`），避免残余 Trigger 串状态。
7. **移动与转向约束防踩踏**：禁止用单字段直接覆盖限速或禁转向。推荐采用双轨治理：**Action 持续期间的临时移动/转向意图采用“每帧重置 + 活跃 Action 当帧写入”**，彻底杜绝异常退出漏清理；**跨帧持久状态（如冰冻/泥沼/Buff 减速）按来源 Key 增删或经 `CharacterStatsComponent` 聚合**，防止喝药、举盾与减速异常互相踩踏。
8. **共享资产绝对只读**：`Definition` / `Config` 资产只保存静态配置，严禁写入当前生命、冷却、连段或 Action 进度等实例运行状态。

### 2.4 给 AI 编码的补充硬约束

后续使用 AI 编程助手（如 Codex、Antigravity 等）生成或修改角色系统代码时，除八条红线外，还必须遵守以下工程约束：

1. 不得为玩家、敌人、Boss 和 NPC 分别复制一套 `Character.cs`。
2. 不得把具体玩法逻辑（移动公式、连段、扣血、读输入、AI 策略、换装等）写入 `Character.cs`，也不得在 `Character.cs` 中出现 `if (isPlayer) / else if (isEnemy) / else if (isNPC)` 的类型分支。
3. 不得强制所有 Component 继承 `CharacterComponentBase`，不得强制所有 Component 实现 `Tick()`。
4. 不得在每帧更新中反复调用 `GetComponent()` 或 `GetComponentInChildren()`。
5. 不得使用反射扫描组件类型来自动决定更新顺序，不得用 `foreach (var c in allComponents) c.Tick(dt)` 替代显式分阶段调用。
6. 必须明确区分当前角色变体的**必需组件**与**可选组件**：必需组件缺失在初始化报错，可选组件缺失保持静默空安全。
7. 不需要每帧推进的组件（如 Health、Equipment、Inventory、Audio、VFX、Model）必须采用事件驱动、请求调用或被动数据访问。
8. 玩家、AI 与 NPC 控制逻辑分别实现在各自继承自 `CharacterControllerBase` 的控制器中，不得互相混入。
9. `CharacterAction` 必须保持普通 C# 行为对象，不得继承 `MonoBehaviour` 或 `CharacterComponentBase`。
10. 新增脚本、基类、接口、Manager 或 System 前，必须先核对现有组件是否已覆盖相同职责，禁止为抽象而抽象。

---

## 03 Character、基础抽象类与组件生命周期规范

### 3.1 `Character.cs` 的职责边界

判断准则：**只要一段代码在实现某个具体玩法，就不应该仅仅因为它属于角色而放进 `Character.cs`。**

| 归类 | 具体内容 |
| --- | --- |
| **Character 应负责** | ① 阵营（`Team / Faction`）与存活状态（`IsAlive`）等公共身份信息；② 缓存核心组件强类型引用与所属组件集合；③ 统一调用组件初始化与必需组件校验；④ 按固定阶段和顺序驱动需要 Tick 的组件；⑤ 管理局部顿帧计时（`_hitstopTimer`）并计算 `simDt` / `_localTimeScale`；⑥ 响应死亡即时收尾与有序复活重置入口（`ResetCharacter`）。 |
| **Character 不应负责** | 计算移动速度与加速度（交 `Movement`）；执行物理碰撞移动（交 `Motor`）；计算旋转朝向（交 `Rotation`）；处理连段与动作时间轴（交 `ActionComponent` / `AttackAction`）；计算伤害/削韧/弹反（交 `DamageSystem` / `Combat`）；扣血回血（交 `Health`）；读取硬件输入（交 `PlayerInputComponent`）；制定 AI 策略（交 `AIController`）；播放动画/音效/特效（交 Presentation 组件）；管理背包装备（交 `Inventory` / `Equipment`）。 |

### 3.2 可选角色组件基类：`CharacterComponentBase`

`CharacterComponentBase` 是**可选的**角色组件公共基类，用于为明确属于某个 `Character`、需要共享 `Owner` 引用与统一初始化/事件绑定防竞态的组件提供轻量底座，不负责统一每帧 Tick。

#### 3.2.1 解决 Unity `Awake` / `OnEnable` 顺序竞态的标准骨架

Unity 在激活预制体时，同一 GameObject 或子节点上各 `MonoBehaviour` 的 `Awake()` 与紧随其后的 `OnEnable()` 顺序并不保证 `Character.Awake()` 一定早于所有子组件的 `OnEnable()`。若子组件在 `OnEnable()` 直接访问 `Owner` 订阅事件，极易出现 `Owner == null` 导致订阅丢失或空引用。

因此，`CharacterComponentBase` 统一提供 `OnInitialize()` 与幂等的 `OnBindEvents()` / `OnUnbindEvents()` 钩子（仅作结构规范示意）：

```csharp
public abstract class CharacterComponentBase : MonoBehaviour
{
    public Character Owner { get; private set; }
    public bool IsInitialized { get; private set; }

    private bool _eventsBound;

    // 由所属 Character.Awake() 统一调用
    internal void Initialize(Character owner)
    {
        if (IsInitialized) return;

        Owner = owner;
        OnInitialize();
        IsInitialized = true;

        // 若本组件的 OnEnable 已抢先执行，此处补齐事件订阅
        if (isActiveAndEnabled)
        {
            BindEventsInternal();
        }
    }

    protected virtual void OnEnable()
    {
        if (IsInitialized)
        {
            BindEventsInternal();
        }
    }

    protected virtual void OnDisable()
    {
        UnbindEventsInternal();
    }

    private void BindEventsInternal()
    {
        if (_eventsBound) return;
        OnBindEvents();
        _eventsBound = true;
    }

    private void UnbindEventsInternal()
    {
        if (!_eventsBound) return;
        OnUnbindEvents();
        _eventsBound = false;
    }

    // 仅放依赖 Owner 或同角色其他组件引用的初始化
    protected virtual void OnInitialize() { }

    // 仅放依赖 Owner 的事件订阅与解绑（保证成对且幂等）
    protected virtual void OnBindEvents() { }
    protected virtual void OnUnbindEvents() { }

    // 仅确实需要重置的组件按需重写（由 Character.ResetCharacter 按固定顺序调用）
    public virtual void ResetComponent() { }
}
```

使用约定：
1. 组件自己的 `Awake()` 仅做本地 Unity 引用缓存（如同节点 `Animator`、`CharacterController`），严禁假定 `Owner` 已赋值。
2. 依赖 `Owner` 或获取同角色其他组件的缓存统一放在 `OnInitialize()`。
3. 跨组件事件订阅与退订统一放在 `OnBindEvents()` / `OnUnbindEvents()`，避免手写 `OnEnable` 踩初始化时序坑。
4. 基类**绝不**提供 `Update()` 或通用 `Tick()`。

#### 3.2.2 哪些组件适合继承 vs 不必继承

| 分类 | 组件清单 | 原因 |
| --- | --- | --- |
| **建议继承 `CharacterComponentBase`** | `CharacterMovementComponent`、`CharacterMotorComponent`、`CharacterRotationComponent`、`CharacterActionComponent`、`CharacterHealthComponent`、`CharacterCombatComponent`、`CharacterStaminaComponent`、`CharacterFocusComponent`、`CharacterStatsComponent`、`CharacterStatusEffectComponent`、`CharacterEquipmentComponent`、`CharacterRuneComponent`、`CharacterInventoryComponent`、`CharacterTargetingComponent`、`CharacterInteractionComponent`、`CharacterLootComponent`、`CharacterControllerBase`（及所有具体控制器） | 明确归属于某个 `Character`，需要 `Owner` 引用、统一初始化、事件防竞态或有序重置。 |
| **按需可选继承** | `CharacterAnimationComponent`、`CharacterModelComponent`、`CharacterAudioComponent`、`CharacterVFXComponent` | 属于角色表现层，需要订阅逻辑事件或读取 `Owner` 状态时继承最省心；无共同需求时直接继承 `MonoBehaviour` 亦可。 |
| **不建议继承（直接继承 `MonoBehaviour`）** | `HitboxComponent`、`CharacterHurtboxComponent`、`WeaponComponent`、`InteractableComponent`、`CharacterAnimationEventReceiver` | 跨角色、武器或世界物体复用，通过显式引用、接口或所属绑定协作即可。 |

> 组件是否继承 `CharacterComponentBase` 与其挂载在根节点还是子节点无直接关系，判断标准只看是否归属单一 `Character` 且需要共享 `Owner` 与角色公共生命周期。

### 3.3 Controller、Action 与 Interface 基类约定

1. **Controller 基类**：保留独立抽象基类 `CharacterControllerBase : CharacterComponentBase`，统一声明 `public abstract void Tick(float rawDt, float simDt);`（或按需由 `PlayerController` 消费 `rawDt` 做输入消歧、`AIController` / `NPCInteractionController` 消费 `simDt` 做行为决策）。每个 `Character` 默认只有一个主活动 Controller，避免多个 Controller 争夺控制权。
2. **Action 基类**：`CharacterAction` 为普通 C# 抽象类，不继承 `MonoBehaviour` 也不继承 `CharacterComponentBase`，由 `CharacterActionComponent` 管理生命周期与缓存复用。
3. **Interface 约束**：只在确实需要跨不同类型提供统一能力契约时定义接口，不为每个组件造接口。接口签名必须严格匹配本架构的统一数据链路，**禁止**定义绕过核心系统的简陋接口（例如禁止定义 `IDamageable.TakeDamage(float)` 绕过 `DamageSystem`）。合规接口示例：

```csharp
// 场景物体与城镇 NPC 共用的统一交互契约
public interface IInteractable
{
    bool CanInteract(Character interactor);
    void BeginInteract(Character interactor);
}

// 角色受击盒与可破坏场景物体（如木桶、门）共用的受击入口契约
public interface IDamageReceiver
{
    Character OwnerCharacter { get; } // 场景物体可返回 null
    DamageResult ReceiveDamage(in DamageRequest request);
}
```

### 3.4 组件获取、缓存与双轨引用管理

在 `Character.Awake()` 阶段一次性完成组件收集与缓存，严禁在运行帧中调用 `GetComponent()`：

- **第一轨（强类型核心字段）**：保存需要按严格顺序参与 `Tick`、死亡收尾与有序重置的组件字段（如 `_controller`、`_actions`、`_movement`、`_rotation`、`_motor`、`_statusEffects`、`_stats`、`_stamina`、`_focus`、`_combat`、`_health`、`_targeting`、`_interaction`、`_animation`），可选组件允许为 `null`。
- **第二轨（`CharacterComponentBase[] _ownedComponents`）**：仅用于 `Awake()` 阶段一次性遍历执行 `component.Initialize(this)`，确保所有挂载在根节点或子节点上的角色组件都能完成 `Owner` 注入。**不得**用 `_ownedComponents` 做每帧 `Tick` 遍历，也**不得**仅靠它的 Hierarchy 顺序做有依赖关系的复活重置。

### 3.5 不同角色变体的组合差异

- **玩家（Hero）**：挂载 `PlayerController` + `PlayerInputComponent`，按玩法增加耐力、专注、装备、符文、背包、锁定与交互感知组件。
- **普通敌人 / 精英怪**：挂载 `AIController` + `AIPerceptionComponent` + `AINavigationComponent` + `CharacterLootComponent`；与玩家完全共用移动、Motor、Action、Health、Stats、StatusEffect 与 Combat 基础能力；人形持械怪按需挂 `CharacterEquipmentComponent`，需耐力机制的精英怪按需挂 `CharacterStaminaComponent`（普通敌人默认可不挂耐力与装备组件，按敌人类型按需启用）。
- **Boss**：复用敌人底座，使用 Boss 专属 AI 策略与招式/符文配置资产；只有出现独立数据与生命周期时才新增 Boss 专属组件，不为单个技能建组件。
- **城镇 / 任务 NPC**：挂载 `NPCInteractionController` + `InteractableComponent`；无需战斗时可裁剪受击盒与战斗更新，不强迫执行无用的战斗逻辑。

---

## 04 角色核心与移动组件

### 4.1 脚本清单与职责

| 脚本（.cs） | 职责 |
| --- | --- |
| `Character` | 角色根协调器；持有阵营、存活状态、局部顿帧计时、核心组件引用、初始化、分阶段更新与有序复活重置入口。 |
| `CharacterActionComponent` | 主要行为管理；负责行为请求校验（含 `LocomotionMode` 掩码校验）、单槽预输入排队、启动/推进/结束/中断、冲突处理、实例缓存复用与自增执行序号。 |
| `CharacterAction` | 普通 C# 抽象基类；定义行为生命周期、允许启动的 `LocomotionMode` 掩码及预输入/打断窗口查询接口。 |
| `CharacterActionContext` | 可选；集中封装 Action 所需的角色与组件引用，减少构造/方法参数传递。 |
| `CharacterMovementComponent` | 移动决策；管理普通移动、奔跑、潜行、涉水速度与加减速，维护每帧意图重置与来源限速约束，合成普通输入、Action 位移、击退位移及角色间软推挤分离速度（阶段 3 引入）后提交给 Motor。 |
| `CharacterMotorComponent` | 物理位移执行；唯一调用 `CharacterController.Move`；维护排他状态 `LocomotionMode`（阶段 1：`Grounded / Airborne`；阶段 4 扩展：`Swimming / Climbing`）；负责自定义地面/斜坡检测、离地宽限计时、重力、自然下落高度统计、涉水深度检测、移动平台跟随及攀爬受控位移接口。 |
| `CharacterRotationComponent` | 朝向控制；根据移动方向、锁定目标、攻击前摇软吸附（RTTM）或当前 Action 转向要求计算并应用角色旋转，支持按帧/按来源约束转向。 |

### 4.2 Unity `CharacterController` 实操避坑约定

- **不直接信任 `CharacterController.isGrounded`**：内置属性在下坡与台阶处极易闪烁，阶段 1 即使用自定义底部 `Physics.SphereCastNonAlloc`（多命中过滤并剔除 `hit.distance <= 0` 初始重叠伪法线，防止贴墙/台阶侧壁遮挡脚下地面）+ 下坡贴地吸附力 + 离地宽限计时（约 0.08~0.12s）驱动 `LocomotionMode` 在 `Grounded / Airborne` 间稳定切换。
- **角色间防互顶踩头（阶段 3 引入）**：当场景出现多个战斗角色时，关闭 `Character` 物理层彼此碰撞，改由 `CharacterMovementComponent` 按角色半径叠合一层轻量**软推挤分离速度（Soft Separation）**。
- **移动平台与攀爬（阶段 4 引入）**：移动平台跟随由 `Motor` 追踪当前站立平台并手动叠加位移与旋转增量；爬边/梯子期间通过 `Motor` 暴露的受控接口临时调整胶囊碰撞或忽略局部碰撞，不破坏红线 2。

### 4.3 移动玩法归属约定

| 玩法 | 归属 |
| --- | --- |
| 普通移动、奔跑、潜行、涉水减速、角色软推挤 | `CharacterMovementComponent` |
| 锁定横移与后退移动 | `CharacterTargetingComponent` + `CharacterMovementComponent` + `CharacterRotationComponent` |
| `LocomotionMode` 维护、自然下落、着地、斜坡、跌落高度与涉水深度检测、移动平台 | `CharacterMotorComponent` |
| 垫步/翻滚、主动跳跃、爬边/梯子 | `DodgeAction` / `JumpAction` / `ClimbAction` 组织过程，`Movement` / `Motor` 执行位移 |
| 攻击位移、符文位移、受击击退 | Action 或 `CharacterCombatComponent` 提交位移请求，`Movement` 合成，`Motor` 执行 |

不为每个移动模式拆独立 Component；只有具备独立数据、生命周期和清晰边界时才拆分。

---

## 05 战斗、资源、属性与异常组件

### 5.1 脚本清单与职责

| 脚本（.cs） | 挂载范围 | 职责 |
| --- | --- | --- |
| `CharacterHealthComponent` | 全角色 | 生命值、治疗、扣血、死亡判定、复活重置及 `HealthChanged` / `Died` 事件（阶段 4 可按需扩展虚血回复）。 |
| `CharacterStaminaComponent` | 主角必挂 / 敌人按需 | 耐力消耗、回复延迟冻结、自然恢复、耗尽惩罚与变化通知。 |
| `CharacterFocusComponent` | 主角专属（按需） | 专注值获取（命中/弹反积攒）、消耗（释放符文）与变化通知。 |
| `CharacterStatsComponent` | 全角色 | **单布尔脏标记**驱动的最终面板缓存（五步顺序聚合：清空 → 基础属性 → 加点 → 装备词缀 → 状态修正 → 写入转换标志位并在读取时重定向）；**`GetStat()` 读取遇脏即时重算**，避免同帧施加 Buff/Debuff 延迟 1 帧生效。 |
| `CharacterStatusEffectComponent` | 全角色 | 管理 Buff / Debuff 持续时间、叠加、移除与周期效果，以及元素异常积蓄值（冰冻、燃烧、瘟疫、感电满槽触发）。 |
| `CharacterCombatComponent` | 战斗角色 | 战斗协调中枢；管理韧性（Poise）与回复、动作霸体、无敌/格挡/弹反窗口、单次动作命中去重与 `DamageRequest` 组装；消费 `DamageResult` 触发受击方硬直、击退或攻击方反震硬直（`Parried` / `Recoiled`）。 |
| `CharacterTargetingComponent` | 主角专属 | 搜索、选择、切换、解除锁定，维护锁定目标存活与距离有效性。 |
| `HitboxComponent` | 武器或身体攻击部位 | 逻辑主动扫掠/体积判定器（统一空手、爪击与武器判定）；在 `AttackAction` 生效窗内按时间轴用 `TrailStartPoint`/`TrailEndPoint` 扫掠或本地形状查询检测 `CharacterHurtboxComponent`，不依赖 `OnTriggerEnter`。 |
| `CharacterHurtboxComponent` | 骨骼受击碰撞子节点 | 实现受击区域与部位倍率定义，供 `HitboxComponent` 查询命中并转发至所属 `CharacterCombatComponent`。 |
| `CharacterLootComponent` | 敌人专属 | 敌人死亡后向 `LootSystem` 发起战利品掉落请求。 |

### 5.2 伤害、削韧与双侧反震链路

1. `AttackAction` / `CastRuneAction` 在生效时间窗内每帧调用 `HitboxComponent.TickSweep()` 执行主动扫掠或本地形状查询（高速招式可在单帧内补做中点子步采样防穿透）。
2. 检测到目标 `CharacterHurtboxComponent` 后，由攻击方 `CharacterCombatComponent` 做阵营校验、单次动作命中去重并组装 `DamageRequest`（含攻击削韧等级、元素属性、是否可弹反、是否会弹刀、命中方向与攻击方引用）。
3. 请求交由公共 `DamageSystem` 统一结算（若引入 `CharacterSimulationManager` 则统一入队并在阶段 B 前集中 `FlushQueue()`，循环清空衍生载荷，彻底消除跨角色帧序竞态）：校验无敌帧 / 弹反窗 / 格挡角 → 结合双方 `CharacterStatsComponent` 计算伤害、削韧与元素异常积蓄 → 产出带明确结果枚举（`Hit / Blocked / Recoiled / Parried / Invulnerable`）的 `DamageResult`。
4. 目标 `CharacterHealthComponent` 扣血并发布 `HealthChanged` / `Died`；`CharacterStatusEffectComponent` 累加异常积蓄；攻击方 `CharacterFocusComponent` 按命中/弹反规则积攒专注；按需向攻防双方 `Character` 提交局部顿帧（`TriggerHitstop`）。
5. 双方 `CharacterCombatComponent` 消费 `DamageResult`：
   - **受击方**：若致死立即切入 `DeathAction`（非 Boss 角色被冰冻致死可按配置跳过常规死亡受击动作，Boss 仍走常规死亡流程）；若破韧或打断等级高于霸体，抢占 `HitReactionAction` 并提交击退位移。
   - **攻击方**：若结果为 **`Parried`（被弹反）** 或 **`Recoiled`（打中重盾弹刀）**，强制向攻击方发起对应的反震 `HitReactionAction`，立刻中断连招并开放处决或反击窗口。

---

## 06 装备、符文、背包与交互组件

### 6.1 脚本清单与职责

| 脚本（.cs） | 挂载位置 | 职责 |
| --- | --- | --- |
| `CharacterEquipmentComponent` | 主角 / 持械人形敌人（按需） | 纯逻辑装备槽位管理；管理多套主/副手武器槽、4 件防具槽、戒指槽与采集工具槽；计算负重比例与轻/中/重负重档位；提供当前生效的 `WeaponDefinition` 并广播切换事件，不直接操作模型。 |
| `CharacterRuneComponent` | 主角专属 | 符文能力管理（替代传统 CD 技能组件）；汇总当前武器镶嵌符文与主角实用符文，校验 `Focus` 消耗并发起 `CastRuneAction` 请求。 |
| `CharacterInventoryComponent` | 主角专属 | 物品与食物背包管理；负责物品增减、堆叠、数量查询，同时维护快捷栏与食物槽索引（不单独拆分 `QuickSlotComponent`）。 |
| `CharacterInteractionComponent` | 主角专属 | 玩家侧主动交互感知；周期扫描角色附近可用的 `InteractableComponent`，维护当前高亮交互焦点供 `PlayerController` 触发。 |
| `InteractableComponent` | 世界可交互物体 / 城镇 NPC | 挂载于宝箱、低语点、门、梯子、矿脉、采集点或 NPC 身上，实现 `IInteractable`，声明交互条件、提示信息及交互回调（位于 `Scripts/World/`，不属于全局管理器）。 |

### 6.2 职责切分说明

- 背包与装备职责严格分离：`Inventory` 管持有与数量，`Equipment` 管穿戴槽位、负重档位和当前生效武器。
- 敌人不强制挂载背包、符文、专注或交互感知组件；人形持械敌人仅按需挂载 `CharacterEquipmentComponent`。

---

## 07 Action 体系与协作规则

Action 默认为普通 C# 类，不作为 `MonoBehaviour` 挂载于预制体。每个角色拥有独立的 Action 实例与执行进度，绝不跨角色共享正在执行的实例；由 `CharacterActionComponent` 按类型缓存或对象池化复用，每次进入前强制重置临时状态，避免高频 `new` 造成 GC。

### 7.1 Action 脚本清单

| 类别 | 脚本（.cs） | 主要职责 |
| --- | --- | --- |
| 移动与探索 | `DodgeAction` | 闪避过程；按当前装备负重档位执行轻甲垫步、中甲翻滚或重甲翻滚的位移与无敌帧，支持轻甲垫步双击派生翻滚。 |
| 移动与探索 | `JumpAction` | 主动跳跃或助跑起跳过程。 |
| 移动与探索 | `ClimbAction` | 攀爬过程；覆盖低墙爬边、攀爬梯子与爬墙（阶段 4 按需实现，进入/退出同步 `Motor.LocomotionMode`）。 |
| 战斗 | `AttackAction` | 统一近战攻击与蓄力重击；按 `WeaponDefinition` / `AttackDefinition` 驱动连段、蓄力、前摇微转向（RTTM）、冲刺攻击与翻滚攻击。 |
| 战斗 | `BlockAction` | 持续举盾格挡过程；允许限速移动，格挡受击消耗耐力，重盾格挡可反馈弹刀。 |
| 战斗 | `ParryAction` | 弹反过程；开启短暂弹反判定窗口，成功触发攻击方反震与专注回复。 |
| 战斗 | `BowAimAction` | 远程瞄准与蓄力射击过程；允许限速移动并接管瞄准转向。 |
| 战斗 | `CastRuneAction` | 武器符文与实用符文释放过程；消耗专注值并按时间轴执行判定与表现。 |
| 战斗 | `FinisherAction` / `PairedVictimAction` | 双人同步背刺与处决过程（阶段 5）；由轻量 `PairedActionCoordinator` 成对启动、同步对齐双方位置与时间轴，任一方异常终止时双向兜底解锁，避免受害者永久卡死。 |
| 战斗 | `HitReactionAction` | 通用受击与反震反应过程；覆盖轻硬直、重硬直、击飞倒地（及起身）、被弹反硬直与弹刀硬直。 |
| 战斗 | `DeathAction` | 死亡收尾过程；立即屏蔽受击盒、攻击盒与锁定，推进死亡动画与落地收尾，衔接主角复活或敌人回收。 |
| 物品与交互 | `UseItemAction` | 统一消耗品使用过程；按物品定义驱动吃食物回血、喝专注药水、武器附魔涂油或投掷物。 |
| 物品与交互 | `InteractAction` | 有动作过程的场景交互；涵盖开箱、低语祈祷、采矿/伐木/采集（读取工具槽）及发起 NPC 对话。 |

### 7.2 生命周期、队列、模式约束与并行规则

- **最小生命周期**：`CanStart`（含 `AllowedLocomotionModes` 位掩码与资源校验）→ `OnStart`（进入并申请移动/转向/动画占用）→ `Tick(simDt)`（按时间轴推进）→ `OnEnd`（自然完成）或 `OnCancel`（被打断）。完成与中断都必须释放限速、转向锁、Hitbox 与表现占用，且清理逻辑必须幂等（仅执行一次）。
- **单槽预输入队列与双窗口分离**：`CharacterActionComponent` 维护一个带过期时间与优先级覆盖规则的待执行请求槽；`CharacterAction` 提供“何时允许预输入入队”与“何时允许被指定行为或移动打断”的独立判断（按后摇百分比配置预输入窗口与三类打断窗口），保证攻击既不乱断招又能在后摇瞬间无缝衔接连段或翻滚。
- **并行规则**：维持“排他 `LocomotionMode` + 1 个主要 Action + 普通移动按需并行”规则，支持边走边吃食物、举盾和弓箭瞄准，同时避免涉水/攀爬/空中状态下 Action 准入条件散落各处。

### 7.3 典型行为协作矩阵

| 行为 | 普通移动输入 | 转向 | 其他主要 Action |
| --- | --- | --- | --- |
| 吃食物 / 用消耗品（`UseItemAction`） | 允许，限速叠加 | 允许 | 默认互斥，可被闪避/受击按规则中断 |
| 举盾（`BlockAction`） | 允许，限速叠加 | 允许 / 朝向锁定目标 | 可按规则切弹反、攻击或闪避 |
| 弹反（`ParryAction`） | 行为接管或禁止 | 受限 | 默认互斥，后摇可按窗口衔接 |
| 弓箭瞄准（`BowAimAction`） | 允许，限速叠加 | 由瞄准方向控制 | 释放或取消后恢复，可被闪避/受击打断 |
| 近战/蓄力攻击（`AttackAction`） | 由招式分段与位移曲线决定 | 前摇允许微调/软吸附，生效期锁定 | 按连段与后摇打断窗口决定，后摇可移动取消 |
| 符文释放（`CastRuneAction`） | 由符文定义决定 | 由符文定义决定 | 按符文打断窗口决定 |
| 垫步 / 翻滚（`DodgeAction`） | 行为接管位移 | 起手定方向，过程锁定 | 默认互斥，收尾窗口可接翻滚攻击或双击垫步接翻滚 |
| 攀爬（`ClimbAction`） | 行为接管位移（`LocomotionMode.Climbing`） | 受限 | 默认互斥，受击打断转为 `Airborne` |
| 背刺 / 处决（`PairedActionCoordinator`） | 双方禁止 | 协调器对齐锁定 | 不可被常规行为打断，任一方异常强退时双向解锁 |
| 受击硬直 / 弹刀 / 死亡 | 禁止（或仅受击退/重力沉降） | 受限 / 禁止 | 高优先级抢占；死亡强制终止一切其他行为 |

### 7.4 关键协作流程示例

- **示例 A（边走边吃食物/使用消耗品）**：`PlayerController` 同时提交移动意图与 `UseItemAction` 请求；`UseItemAction` 校验背包数量后启动，向 `Movement` 提交限速约束并向 `Animation` 请求上半身动作；`Movement` 合成普通移动与限速；到达生效时间点扣除物品并调用 `Health` 治疗（防同次重复生效）；正常结束或被中断时仅释放自身约束，不干扰异常减速。`Character` 全程不参与喝药数值与逻辑。
- **示例 B（同键闪避/冲刺与按负重档位翻滚）**：`PlayerInputComponent` 通过按键释放时长区分“短按松手闪避”与“长按进入冲刺”；触发闪避时 `DodgeAction` 校验耐力与冲突，从 `Equipment` 读取负重档位选择垫步/中翻滚/重翻滚参数与无敌帧；轻甲垫步期间若触发双击窗口，直接衔接派生翻滚；位移曲线交给 `Movement`，由 `Motor` 统一做碰撞求解。
- **示例 C（锁定移动）**：`PlayerController` 请求锁定，`Targeting` 保存目标；`Movement` 按输入与锁定关系输出移动速度，`Rotation` 使角色面向锁定目标，`Animation` 根据相对朝向混合前后左右横移动画；目标死亡或超距时自动解除锁定。
- **示例 D（弹反/重盾弹刀触发攻击方反震）**：玩家处于 `ParryAction` 弹反窗内（或重盾 `BlockAction` 格挡）被敌人命中，`DamageSystem` 返回 `Parried`（或 `Recoiled`）；弹反成功时玩家不掉血并回复专注，同时向攻击方强行提交对应高优先级反震 `HitReactionAction`，立刻中断敌方连招并开放追击/处决窗口。

---

## 08 角色预制体层级、变体与挂载规范

仅在需要独立 Transform、模型渲染、碰撞体或局部显隐时才建子节点；纯角色逻辑组件全部挂载在根节点。骨骼挂载点（`RightHandSocket`、`LeftHandSocket`、`BackSocket`、`ToolSocket`）必须挂在对应实际骨骼下，不可直接挂在 `Armature` 根节点。

- **`Character.prefab`（基础预制体，仅保留全角色共用底座）**
  - **根节点 `Character`**（即预制体根，不再套重复子物体）
    - Unity 内置：`CharacterController`
    - 核心逻辑：`Character`、`CharacterActionComponent`、`CharacterMovementComponent`、`CharacterMotorComponent`、`CharacterRotationComponent`
    - 基础战斗与属性：`CharacterHealthComponent`、`CharacterStatsComponent`、`CharacterStatusEffectComponent`、`CharacterCombatComponent`
  - **子节点 `Presentation`**
    - `Model`：`Animator`、`CharacterAnimationComponent`、`CharacterModelComponent`、`CharacterAnimationEventReceiver`（可选）
      - `Armature / Mesh`（内部对应骨骼下挂 `RightHandSocket`、`LeftHandSocket`、`BackSocket`、`ToolSocket`）
    - `Audio`：`AudioSource`、`CharacterAudioComponent`
    - `VFX`：`CharacterVFXComponent`
  - **子节点 `Hurtboxes`**
    - `BodyHurtbox`（按需拆头部/躯干等部位）：`Collider`、`CharacterHurtboxComponent`
  - **子节点 `Hitboxes`**（按需，供空手或无武器怪物挂逻辑扫掠 `HitboxComponent`）
  - **子节点 `Points`**
    - `TargetPoint`（锁定瞄准点）、`HUDPoint`（头顶 UI 锚点）、`GroundCheckPoint`（按需）

- **`Hero.prefab`（继承自 `Character.prefab` 的 Prefab Variant）**
  - 根节点新增：`PlayerController`、`PlayerInputComponent`、`CharacterStaminaComponent`、`CharacterFocusComponent`、`CharacterEquipmentComponent`、`CharacterRuneComponent`、`CharacterInventoryComponent`、`CharacterTargetingComponent`、`CharacterInteractionComponent`。

- **`Enemy.prefab`（继承自 `Character.prefab`，再派生人形怪/野兽/Boss 变体）**
  - 根节点新增：`AIController`、`AIPerceptionComponent`、`AINavigationComponent`、`CharacterLootComponent`。
  - 按敌人类型按需挂载：`CharacterEquipmentComponent`（持械人形敌人）、`CharacterStaminaComponent`（需要耐力机制的精英/Boss）、`HitboxComponent`（野兽爪击等身体部位）。
  - 可选挂载 `HUD` 节点（若采用世界空间头顶血条方案）。

- **`TownNPC.prefab`（继承自 `Character.prefab` 的城镇/任务 NPC 变体）**
  - 根节点新增：`NPCInteractionController`、`InteractableComponent`。
  - 可按需禁用或裁剪战斗相关受击节点。

- **`Weapon.prefab`（独立武器预制体）**
  - 根节点挂 `WeaponComponent`（绑定 `WeaponDefinition`），下挂武器 `Model`、`HitboxComponent`（读取 `TrailStartPoint` 与 `TrailEndPoint` 做时间轴扫掠查询，不依赖物理 Trigger 回调）。由 `CharacterModelComponent` 实例化挂载到对应骨骼 Socket。

---

## 09 控制器体系、更新顺序与 `Character.cs` 权威结构

### 9.1 控制器脚本清单

固定主角单机项目默认将控制器挂载在角色根节点，不建立独立 Controller 预制体。

| 脚本（.cs） | 职责 |
| --- | --- |
| `CharacterControllerBase` | 抽象基类（继承 `CharacterComponentBase`），统一提供控制器 `Tick` 契约，不单独挂载。 |
| `PlayerController` | 将玩家输入转为移动意图、锁定、交互与各类 Action 请求，负责操作意图优先级过滤。 |
| `PlayerInputComponent` | 采样硬件输入，并作为一等公民提供**短按松手（`TapReleased`）、长按阈值（`HeldOverThreshold`）、双击窗口（`DoubleTap`）**三类语义状态，支撑同键“闪避/冲刺”“轻击/蓄力重击”“垫步接翻滚”。 |
| `AIController` | 将 AI 感知与战斗策略转为与玩家同源的移动意图与 Action 请求。 |
| `AIPerceptionComponent` | 感知目标与声音/视野环境，支持按距离降低检测频率。 |
| `AINavigationComponent` | AI 寻路组件；仅负责 NavMesh 路径计算并生成期望移动方向，不直接移动角色。 |
| `NPCInteractionController` | 城镇/任务 NPC 交互控制器（按需）；管理待机、面向玩家与对话/商店交互状态。 |
| `CharacterControlInput` | 可选普通结构体，保存单帧控制意图快照。 |

### 9.2 组件更新方式分类

不是所有组件都需要 `Character` 每帧更新，必须严格按职责分类：

| 类型 | 典型组件 | 执行方式 |
| --- | --- | --- |
| **持续更新型** | `Movement`、`Rotation`、`Motor`、`ActionComponent`、`Controller` | 由 `Character` 在指定阶段显式调用 `Tick` |
| **定时 / 条件更新型** | `StatusEffect`、`Stats`、`Targeting`、`Interaction`、`Stamina`、`Focus`、`Combat`（Poise 回复） | 按规定阶段显式调用，内部按脏标记、冷却或间隔决定是否工作 |
| **事件驱动型** | `Health`、`Equipment`、`Inventory`、`Rune`、`Loot` | 收到调用请求或事件时执行，不挂每帧 Tick |
| **行为调用型** | `Hitbox`、`Hurtbox` | 由 `Action` 时间轴或战斗结算主动调用 |
| **表现响应型** | `Audio`、`VFX`、`Model` | 响应逻辑事件或表现请求，不做无意义轮询 |
| **表现同步型** | `Animation` | 由 `Character` 在表现阶段显式同步 |

### 9.3 分阶段更新顺序与演进路径

阶段 1~2 由 `Character.Update()` 按序驱动 3 个 `internal` 方法；阶段 3~5 若出现跨角色同帧拼刀/弹反帧序竞态，直接停用 `Character.Update()`，改由全局唯一的 `CharacterSimulationManager.Update()` 横切遍历全部活跃角色，并在阶段 A 与阶段 B 之间插入 `DamageSystem.FlushQueue()`：

| 阶段 | `internal` 方法 | 顺序与职责内容 |
| --- | --- | --- |
| **A. 控制与行为** | `TickControlAndAction(float rawDt, float simDt)` | 0. **全态（含死亡收尾）**：`Movement.BeginFrameIntent()` & `Rotation.BeginFrameIntent()`（每帧先清空当帧移动/转向意图与临时约束，防止残留旧输入或临时限速）→ 1. 存活时：`Controller`（玩家输入采样与消歧用 `rawDt`，防顿帧吞键；AI 决策用 `simDt`）→ 2. 存活时：`StatusEffect.Tick(simDt)` & `Stats.RecalculateIfDirty()` → 3. 存活时：`Interaction` & `Targeting` → 4. **全态（含死亡收尾）**：`ActionComponent.Tick(simDt)`（预输入仲裁、打断校验、推进当前 Action 及时间轴扫掠判定；死亡后继续推进 `DeathAction`）。 |
| **（跨角色边界）** | `DamageSystem.FlushQueue()`（阶段 3 按需） | 统一消费本帧伤害/削韧/弹反载荷，循环清空衍生反震与死亡抢占，避免多角色更新次序依赖。 |
| **B. 运动与资源** | `TickLocomotionAndResources(float simDt)` | 5. `Movement.Tick(simDt)`（存活时合成意图、修饰器、招式/击退与软推挤；死亡时仅允许残留击退衰减与重力下落）→ 6. 存活时：`Rotation.Tick(simDt)` → 7. `Motor.Tick(simDt)`（唯一 `CharacterController.Move`；死亡落地停稳后可由 `DeathAction` 停止位移更新）→ 8. 存活时：`Stamina` / `Focus` / `Combat.TickResources(simDt)`（Poise 回复与窗口计时）。 |
| **C. 表现同步** | `TickPresentation(float simDt, float localTimeScale)` | 9. `Animation.Tick(simDt, localTimeScale)`（按 `Motor` 实际速度、`LocomotionMode`、`ActionComponent` 执行序号同步状态，并同步 `Animator.speed = localTimeScale`）。 |
| **D. 外部后置** | `LateUpdate` | 10. 摄像机跟随、头顶 `CharacterHUDView` 屏幕投影或面向镜头更新。 |

> **调度时序与脏重算边界说明**：本架构把 `StatusEffect + Stats` 置于 `ActionComponent` 之前执行；为避免同帧由 Action 或 `DamageSystem` 新增的 Buff/Debuff 延迟 1 帧生效，`CharacterStatsComponent.GetStat()` 必须支持遇脏即时 `RecalculateIfDirty()`。

### 9.4 时间、顿帧、死亡响应与有序重置约定

- **全局时间、基础时间与局部顿帧三者分离**：
  - `TimeManager` 统一管理全局暂停与慢动作（`Time.timeScale`；暂停 UI 使用 `unscaledDeltaTime`，暂停时清空玩家玩法输入缓冲）。
  - 单角色打击感顿帧通过 `_hitstopTimer` 控制：`_hitstopTimer` 消耗 `rawDt`（即 `Time.deltaTime`），顿帧期间 `_localTimeScale = 0f`、`simDt = 0f`。
  - **关键防坑**：顿帧期间绝不可把 `0f` 传给 `PlayerInputComponent` 的按键消歧与预输入采样，否则命中顿帧瞬间会吞掉玩家连段/闪避输入；同时必须把 `_localTimeScale` 传给 `CharacterAnimationComponent` 以驱动 `Animator.speed`，且严禁在组件内对 `simDt` 二次缩放。`_localTimeScale` 仅用于打击感顿帧（0/1），阶段 4 的冰霜/减速异常严禁复用到 `_localTimeScale` 去缩放 `simDt`（重力、空中减速、离地宽限与输入平滑窗不应随减速异常放慢），应统一走移速倍率与动作/动画速率倍率。
- **死亡即时响应与死亡过程延续**：
  - `CharacterHealthComponent` 归零触发 `Died` 时，`Character` 立即置 `IsAlive = false`，并同步通知 `ActionComponent` 强切 `DeathAction`（同时解除双人处决绑定）、清空当帧移动/转向控制意图、禁用攻击盒与受击盒。
  - **关键防坑**：`Character.Update()` **不得**在入口写 `if (!IsAlive) return;`，否则 `DeathAction`、死亡动画与半空死亡落地会立刻冻结；应由各阶段内部按 `IsAlive` 精细跳过控制/交互/锁定/资源回复，放行 `BeginFrameIntent()`、`DeathAction`、落地沉降与动画同步，待死亡收尾完成后再进入休眠或回收。
- **有序复活重置（`ResetCharacter`）**：
  - 严禁仅靠无序遍历 `_ownedComponents` 做全量重置（否则易出现 `Health` 先于 `Stats` 重置上限、或 `Motor` 先于 `ClimbAction.Cancel` 重置碰撞等依赖错乱）。必须按固定阶段显式重置：
    1. 强制中止运行中 Action（释放临时修饰器与占用）并解除双人处决绑定；
    2. 重置控制器与输入状态（`_controller?.ResetComponent()`，清空潜行锁存、挂起按键边沿、预输入缓冲与 AI 决策状态，并以当前硬件按键重设边沿基线）；
    3. 清理全部异常状态与修饰器，强制重算 `Stats`；
    4. 重置战斗资源（`Health` 满血、`Stamina`、`Focus`、`Combat` 韧性与窗口）；
    5. 重置运动与感知表现（`Targeting`、`Movement`、`Rotation`、`Motor` 传回目标点、`Animation` 重置为待机态）；
    6. 清零 `_hitstopTimer`、恢复受击盒并置 `IsAlive = true`。

### 9.5 `Character.cs` 权威结构示意

以下示意统一了本架构的全部签名、访问级别、顿帧输入分离、死亡延续与有序重置契约（仅作结构规范，非完整可编译脚本）：

```csharp
public class Character : MonoBehaviour
{
    public Faction Faction { get; private set; }
    public bool IsAlive { get; private set; }
    public bool UseInternalUpdate { get; set; } = true; // 接入 CharacterSimulationManager 时置 false

    // 仅用于统一 Initialize(this) 注入 Owner，不用于每帧 Tick 或无序重置
    private CharacterComponentBase[] _ownedComponents;

    // 控制器
    private CharacterControllerBase _controller;

    // 核心逻辑组件（强类型显式控序）
    private CharacterActionComponent _actions;
    private CharacterMovementComponent _movement;
    private CharacterRotationComponent _rotation;
    private CharacterMotorComponent _motor;
    private CharacterStatusEffectComponent _statusEffects;
    private CharacterStatsComponent _stats;
    private CharacterTargetingComponent _targeting;
    private CharacterInteractionComponent _interaction;
    private CharacterHealthComponent _health;
    private CharacterStaminaComponent _stamina;
    private CharacterFocusComponent _focus;
    private CharacterCombatComponent _combat;

    // 表现同步组件
    private CharacterAnimationComponent _animation;

    // 局部顿帧
    private float _hitstopTimer;
    private float _localTimeScale = 1f;

    private void Awake()
    {
        CacheCoreComponents();
        InitializeOwnedComponents();
        ValidateRequiredComponents();

        IsAlive = true;
    }

    private void OnEnable()
    {
        if (_health != null)
        {
            _health.Died += HandleDied;
        }
    }

    private void OnDisable()
    {
        if (_health != null)
        {
            _health.Died -= HandleDied;
        }
    }

    private void CacheCoreComponents()
    {
        _controller = GetComponent<CharacterControllerBase>();

        _actions = GetComponent<CharacterActionComponent>();
        _movement = GetComponent<CharacterMovementComponent>();
        _rotation = GetComponent<CharacterRotationComponent>();
        _motor = GetComponent<CharacterMotorComponent>();
        _statusEffects = GetComponent<CharacterStatusEffectComponent>();
        _stats = GetComponent<CharacterStatsComponent>();
        _targeting = GetComponent<CharacterTargetingComponent>();
        _interaction = GetComponent<CharacterInteractionComponent>();
        _health = GetComponent<CharacterHealthComponent>();
        _stamina = GetComponent<CharacterStaminaComponent>();
        _focus = GetComponent<CharacterFocusComponent>();
        _combat = GetComponent<CharacterCombatComponent>();

        _animation = GetComponentInChildren<CharacterAnimationComponent>(true);
    }

    private void InitializeOwnedComponents()
    {
        _ownedComponents = GetComponentsInChildren<CharacterComponentBase>(true);
        foreach (var component in _ownedComponents)
        {
            component.Initialize(this);
        }
    }

    private void Update()
    {
        if (!UseInternalUpdate) return;

        float rawDt = Time.deltaTime;
        if (rawDt <= 0f) return;

        float simDt = AdvanceLocalTime(rawDt);

        TickControlAndAction(rawDt, simDt);
        TickLocomotionAndResources(simDt);
        TickPresentation(simDt, _localTimeScale);
    }

    internal float AdvanceLocalTime(float rawDt)
    {
        if (_hitstopTimer > 0f)
        {
            _hitstopTimer = Mathf.Max(0f, _hitstopTimer - rawDt);
        }

        _localTimeScale = _hitstopTimer > 0f ? 0f : 1f;
        return rawDt * _localTimeScale;
    }

    internal void TickControlAndAction(float rawDt, float simDt)
    {
        // 全态无条件先清空当帧移动/转向意图与临时约束，防止死亡帧或异常路径残留旧意图
        _movement?.BeginFrameIntent();
        _rotation?.BeginFrameIntent();

        if (IsAlive)
        {
            _controller?.Tick(rawDt, simDt);
            _statusEffects?.Tick(simDt);
            _stats?.RecalculateIfDirty();
            _interaction?.Tick(simDt);
            _targeting?.Tick(simDt);
        }

        // 死亡后仍需推进 DeathAction 完成收尾
        _actions?.Tick(simDt);
    }

    internal void TickLocomotionAndResources(float simDt)
    {
        _movement?.Tick(simDt);

        if (IsAlive)
        {
            _rotation?.Tick(simDt);
        }

        _motor?.Tick(simDt);

        if (IsAlive)
        {
            _stamina?.Tick(simDt);
            _focus?.Tick(simDt);
            _combat?.TickResources(simDt);
        }
    }

    internal void TickPresentation(float simDt, float localTimeScale)
    {
        _animation?.Tick(simDt, localTimeScale);
    }

    public void TriggerHitstop(float duration)
    {
        if (duration > _hitstopTimer)
        {
            _hitstopTimer = duration;
        }
    }

    private void HandleDied()
    {
        if (!IsAlive) return;

        IsAlive = false;
        _hitstopTimer = 0f;
        _localTimeScale = 1f;
        _movement?.BeginFrameIntent(); // 清空本帧阶段 A 可能已写入的自主移动与转向意图
        _rotation?.BeginFrameIntent();
        _targeting?.ClearTarget();
        _combat?.OnOwnerDied();        // 禁用攻击盒、受击盒与处决绑定
        _actions?.ForceEnterDeath();   // 立刻中止当前行为并切入 DeathAction
    }

    public void ResetCharacter()
    {
        // 按严格依赖顺序重置，严禁无序遍历 _ownedComponents
        _actions?.ResetComponent();        // 1. 中止 Action 并归还临时占用
        _controller?.ResetComponent();     // 2. 重置控制器与输入状态（潜行锁存、边沿基线、AI 决策）
        _statusEffects?.ResetComponent();  // 3. 清异常与 Buff/Debuff
        _stats?.RecalculateIfDirty();      // 4. 重算纯净基础面板上限
        _health?.ResetComponent();         // 5. 恢复满血与资源
        _stamina?.ResetComponent();
        _focus?.ResetComponent();
        _combat?.ResetComponent();
        _targeting?.ResetComponent();      // 6. 清锁定、重置移动与物理状态
        _movement?.ResetComponent();
        _rotation?.ResetComponent();
        _motor?.ResetComponent();
        _animation?.ResetComponent();      // 7. 同步表现回到待机

        _hitstopTimer = 0f;
        _localTimeScale = 1f;
        IsAlive = true;
    }

    private void ValidateRequiredComponents()
    {
        // 按当前角色预制体必需清单校验；缺失必需组件输出明确错误，可选组件缺失不报错
    }
}
```

---

## 10 表现层与角色 HUD

### 10.1 表现层与 HUD 脚本清单

| 脚本（.cs） | 挂载位置 | 职责 |
| --- | --- | --- |
| `CharacterAnimationComponent` | `Presentation/Model` | 管理动画参数、上下身分层、局部顿帧 `Animator.speed` 同步与动作切换；按 `Motor` 实际速度、`LocomotionMode` 驱动移动混合，按 `ActionComponent` 执行序号触发动作切入与重播。 |
| `CharacterAnimationEventReceiver` | `Animator` 所在节点（可选） | 仅转发脚步声、次要粒子等非核心动画事件，不触发扣血或状态解锁。 |
| `CharacterModelComponent` | `Presentation/Model` | 监听 `CharacterEquipmentComponent` 事件，负责武器、4 件防具及工具模型挂载至骨骼 Socket、显隐/收鞘状态切换，以及死亡布娃娃切换。 |
| `CharacterAudioComponent` | `Presentation/Audio` | 播放角色脚步、挥舞、命中、受击及语音音效，支持按当前武器材质切换音效组。 |
| `CharacterVFXComponent` | `Presentation/VFX` | 播放刀光、命中火花、格挡/弹反特效及冰冻/燃烧等持续异常特效。 |
| `CharacterHUDView` | 敌人头顶 World Canvas 或共享 HUD Canvas | 绑定指定敌人，显示生命条、韧性/失衡提示与异常积蓄图标。 |
| `PlayerHUDView` | 独立屏幕 UI Canvas | 绑定当前主角，显示生命、耐力、专注、主副手武器及镶嵌符文、食物与快捷道具槽。 |

### 10.2 动画与 Root Motion 约定

- 默认逻辑驱动位移，关闭 `Animator.applyRootMotion` 对根节点 `Transform` 的直接修改。
- 招式位移优先通过编辑工具从动画采样烘焙为位移曲线放入 `AttackDefinition` / `DodgeConfig`，交由 `Movement` 与 `Motor` 消费并执行碰撞；若个别招式需原生 Root Motion，须通过受控采样将位移增量交给 `Movement` 消费。

### 10.3 HUD 绑定与回收规范

- **唯一权威源**：`CharacterHealthComponent`、`CharacterStaminaComponent`、`CharacterFocusComponent` 分别是对应数值的唯一权威源，HUD 只订阅变化事件与读取只读属性。
- **绑定与刷新**：`Bind(Character)` 时立即同步初始值并注册事件；最大上限变化同样触发刷新；冷却倒计时或血条缓动动画仅在显示层局部插值，不影响玩法数值。
- **位置、显隐与解绑**：敌人头顶血条在 `LateUpdate` 跟随 `HUDPoint` 并按距离、进战或死亡规则显隐；主角复活或敌人销毁/回收入池时，必须调用 `Unbind()` 清理全部事件订阅，杜绝残留血量与重复回调。
- 摄像机、`PlayerController` 与 `PlayerHUDView` 三者独立，不由 `PlayerController` 承担 UI 刷新。

---

## 11 数据资产、全局脚本与工程目录

### 11.1 数据资产分层

- `Definition`（`ScriptableObject`）：静态内容定义，如 `WeaponDefinition`、`AttackDefinition`、`ArmorDefinition`、`RuneDefinition`、`ConsumableDefinition`、`StatusEffectDefinition`、`EnemyDefinition`。
- `Config`（`ScriptableObject`）：系统参数配置，如 `MovementConfig`、`DodgeConfig`（含轻/中/重三档参数）、`CombatConfig`、`AIPerceptionConfig`。
- `Data`（普通 C# 结构）：实例运行态与存档结构，如 `CharacterSaveData`、`InventorySaveData`、`EquipmentSaveData`。

### 11.2 全局脚本与公共系统（按实际阶段逐步建立）

| 脚本（.cs） | 目录 | 职责 |
| --- | --- | --- |
| `GameManager` / `TimeManager` / `SceneLoader` | `Scripts/Game/` | 游戏状态流转、全局暂停与慢动作、场景加载。 |
| `CharacterSimulationManager`（阶段 3~5 按需） | `Scripts/Game/` | 单一 `Update` 横切分阶段驱动全部活跃角色与伤害队列刷新，消除跨角色帧序竞态。 |
| `PairedActionCoordinator`（阶段 5 按需） | `Scripts/Game/` | 双人同步背刺/处决协调器，负责双方位姿对齐、同步推进与异常兜底解锁。 |
| `SaveManager` / `AudioManager` / `UIManager` | `Scripts/Game/` | 存档读写、全局音频总线与音量、界面管理。 |
| `ObjectPoolManager` / `VFXManager` | `Scripts/Game/` | 通用对象池与共享特效池化管理（按需建立）。 |
| `DamageSystem` / `LootSystem` / `SpawnSystem` | `Scripts/Game/` | 公共伤害与削韧/弹刀/弹反结算公式、掉落生成、刷怪与复活点管理。 |
| `CameraController` | `Scripts/Game/` | 俯视角镜头跟随、锁定偏移、微震屏与遮挡处理。 |

### 11.3 推荐工程目录结构

- `Assets/Scripts/Characters/Core/`：`Character`、`CharacterComponentBase`、`CharacterActionComponent`、`CharacterAction`、`CharacterActionContext`
- `Assets/Scripts/Characters/Controllers/`：`CharacterControllerBase`、`PlayerController`、`PlayerInputComponent`、`AIController`、`AIPerceptionComponent`、`AINavigationComponent`、`NPCInteractionController`、`CharacterControlInput`
- `Assets/Scripts/Characters/Movement/`：`CharacterMovementComponent`、`CharacterMotorComponent`、`CharacterRotationComponent` 及 `Actions/`（`DodgeAction`、`JumpAction`、`ClimbAction`）
- `Assets/Scripts/Characters/Combat/`：`CharacterCombatComponent`、`CharacterHealthComponent`、`CharacterStaminaComponent`、`CharacterFocusComponent`、`CharacterStatsComponent`、`CharacterStatusEffectComponent`、`CharacterTargetingComponent`、`HitboxComponent`、`CharacterHurtboxComponent`、`CharacterLootComponent` 及 `Actions/`（`AttackAction`、`BlockAction`、`ParryAction`、`BowAimAction`、`CastRuneAction`、`FinisherAction`、`PairedVictimAction`、`HitReactionAction`、`DeathAction`）
- `Assets/Scripts/Characters/Inventory/`：`CharacterEquipmentComponent`、`CharacterRuneComponent`、`CharacterInventoryComponent`、`CharacterInteractionComponent` 及 `Actions/`（`UseItemAction`、`InteractAction`）
- `Assets/Scripts/Characters/Presentation/`：`CharacterAnimationComponent`、`CharacterAnimationEventReceiver`、`CharacterModelComponent`、`CharacterAudioComponent`、`CharacterVFXComponent`
- `Assets/Scripts/Items/`：武器、防具、符文、消耗品 `Definition` 及 `WeaponComponent`
- `Assets/Scripts/World/`：`InteractableComponent` 及宝箱、低语点、采集点、梯子等场景交互脚本
- `Assets/Scripts/UI/`：`PlayerHUDView`、`CharacterHUDView`
- `Assets/Scripts/Game/`：全局 `Manager`、`System`、`PairedActionCoordinator`、`CharacterSimulationManager`（按需）与 `CameraController`
- `Assets/Prefabs/`：`Characters/`、`Weapons/`、`UI/`
- `Assets/GameData/`：`Definitions/`、`Configs/`

场景根层级建议划分为：`Managers`、`Characters`、`Cameras`、`UI`、`Environment`。

---

## 12 五阶段分步开发路线

### 12.1 核心工作法：骨架先行 + 垂直切片闭环

按模块分阶段垂直落地，每阶段只实现当前切片对应的脚本、配置与验收测试，在 Unity Play Mode 跑通验收后再进入下一阶段，严禁跨阶段提前堆砌未消费的类型或接口。

### 12.2 五阶段脚本范围、止损边界与验收重点

- **前置第 0 步（已完成）**：架构基线定型（本文档），直接进入阶段 1。

#### 阶段 1：移动与基础动画基线（对应模块 M2 + M8 移动部分）
- **核心范围**：帧意图重置、走/跑/冲刺/潜行档位与加减速、俯视角转向与急停折返、重力/斜坡/陡坡滑落、离地宽限与跌落高度统计、基础移动动画参数同步（详细数值与公式见 `Docs/Stage1_Movement_Spec.md`）。
- **范围止损边界**：**本阶段不实现**游泳/溺水、攀爬、移动平台、Action 调度、耐力、锁定与战斗系统。
- **本阶段引入脚本**：`Character`、`CharacterComponentBase`、`CharacterControllerBase`、`PlayerController`、`PlayerInputComponent`、`CharacterMovementComponent`、`CharacterMotorComponent`（含 2 值 `LocomotionMode`）、`CharacterRotationComponent`、`CharacterAnimationComponent`、`CameraController`、`MovementConfig`、`CharacterControlInput`。
- **验收重点**：俯视角移动、急停、折返转向、斜坡贴地、自然下落稳定；帧率变化时速度一致；零散落 `Update`，组件不直接读 `Time.deltaTime`。

#### 阶段 2：动作核心、输入缓冲与翻滚/锁定手感（对应模块 M3 + M5 耐力部分）
- **核心范围**：同键短按/长按消歧、双击垫步接翻滚、单槽预输入队列与打断窗口、Action 执行序号同步与动作位移曲线注入、耐力消耗与回复冻结、锁定横移与脱锁规则。
- **本阶段引入脚本**：`CharacterActionComponent`、`CharacterAction`、`DodgeAction`、`JumpAction`、`CharacterStaminaComponent`、`CharacterTargetingComponent`。
- **验收重点**：短按闪避/长按冲刺无误触发，预输入与打断窗口手感跟手，锁定横移与失锁恢复正常，动作结束或中断不残留限速与转向锁。

#### 阶段 3：近战战斗闭环（对应模块 M4 + M5 血量/韧性）
- **核心范围**：近战连段、蓄力重击、冲刺/翻滚攻击、前摇微转向（RTTM）、时间轴主动扫掠判定与单次命中去重、伤害/护甲/双槽韧性与霸体、盾牌格挡/弹刀、弹反反震与击退受击分级。
- **本阶段引入脚本**：`CharacterHealthComponent`、`CharacterCombatComponent`、`HitboxComponent`（时间轴主动扫掠）、`CharacterHurtboxComponent`、`DamageSystem`、`AttackAction`、`BlockAction`、`ParryAction`、`HitReactionAction`、`DeathAction`、`CharacterHUDView`、`PlayerHUDView`（同步启用局部顿帧与角色软推挤；按需启用 `CharacterSimulationManager` 与伤害帧内队列）。
- **验收重点**：快刀不漏判、单次挥刀对同一目标不重复扣血；破韧硬直、弹刀/弹反反震攻击者、翻滚无敌帧、顿帧不吞输入且同步 `Animator.speed`、死亡即时屏蔽判定且完整播完 `DeathAction`、HUD 实时响应。

#### 阶段 4：RPG 扩展与环境探索（对应模块 M5 全量 + M6 + M2 剩余 + M8 换装）
- **核心范围**：
  1. 单布尔脏标记与五步顺序属性聚合 + 负重档位切换 + 换装换招；
  2. 专注值积攒/消耗 + 武器符文释放；
  3. 元素异常积蓄、衰减与满槽触发；
  4. 消耗品/食物使用、工具采集、涉水/溺水与爬边/梯子检测（同步扩展 `LocomotionMode`）。
- **本阶段引入脚本**：`CharacterStatsComponent`、`CharacterStatusEffectComponent`、`CharacterFocusComponent`、`CharacterEquipmentComponent`、`CharacterModelComponent`、`CharacterRuneComponent`、`CastRuneAction`、`CharacterInventoryComponent`、`UseItemAction`、`CharacterInteractionComponent`、`InteractableComponent`、`InteractAction`、`ClimbAction`。
- **验收重点**：换武器自动切换攻击模组、模型与符文；轻/中/重负重切换翻滚档位；边走边吃食物不踩踏异常减速；命中攒专注放符文；异常满槽触发效果；涉水/攀爬与战斗切换无卡死。

#### 阶段 5：敌人 AI、城镇 NPC、双人处决与全局闭环（对应模块 M7 + M4 处决）
- **核心范围**：AI 感知/脱战回位/多怪围攻攻击配额、敌人武器装配、双人同步背刺/处决与异常解锁、城镇 NPC 待机与交互、主角复活有序状态重置与存档闭环。
- **本阶段引入脚本**：`AIController`、`AIPerceptionComponent`、`AINavigationComponent`、`CharacterLootComponent`、`NPCInteractionController`、`PairedActionCoordinator`、`FinisherAction`、`PairedVictimAction`、`BowAimAction`、复活与存档管理器。
- **验收重点**：玩家与敌人完全共用动作与战斗能力；多怪围攻不无脑同步出刀；背刺处决中断/死亡不导致任何一方卡死；主角回复活点复用实体有序复活不残留脏状态；敌人销毁或回收时 HUD 与事件解绑干净。

### 12.3 各阶段后续补齐的详细规格

各阶段具体数值与公式将在进入对应阶段时补充独立规格文档（阶段 1 已由 `Docs/Stage1_Movement_Spec.md` 完整给出）：

- 阶段 2 补齐：短按/长按/双击窗口时长、预输入缓冲时长、打断窗口百分比、三档翻滚位移曲线与无敌帧参数。
- 阶段 3 补齐：典型武器招式表与前中后摇比例、护甲减伤/削韧公式（区分打断与失衡阈值）、弹反窗口与受击硬直分级参数。
- 阶段 4 补齐：负重比例阈值、元素异常积蓄阈值与持续效果参数、溺水倒计时、爬边/梯子几何检测与移动平台跟随方案。
- 阶段 5 补齐：敌人视野/追击/仇恨与群怪攻击配额规则、背刺角度与距离阈值、Animator 参数契约（或 Playables 方案）与 Avatar Mask 规范。

---

## 13 统一开发与代码审查验收清单

### Character 与基类边界
- [ ] 玩家、敌人、Boss 和 NPC 共用同一份 `Character.cs`，不含 `isPlayer / isEnemy / isNPC` 玩法分支。
- [ ] 每个角色实例拥有独立的组件实例与 Action 执行状态；`Character` 只负责组织协调，不包含具体玩法算法。
- [ ] 组件引用在 `Awake` 阶段一次性缓存，运行帧中零 `GetComponent()` 调用，无反射调度。
- [ ] 必需组件缺失在初始化阶段输出明确错误，可选组件缺失保持空安全。
- [ ] `CharacterComponentBase` 保持可选，仅提供 `Owner`、初始化、事件防竞态（`OnBindEvents` / `OnUnbindEvents`）和可选重置，不强制每帧 Tick。
- [ ] 通用世界/挂载组件（`HitboxComponent`、`InteractableComponent` 等）直接继承 `MonoBehaviour`；Controller 继承 `CharacterControllerBase`；Action 为普通 C# 类。

### 更新顺序、时间与生命周期
- [ ] 阶段 A（全态先 `BeginFrameIntent`，再控制与行为）、阶段 B（运动与资源）、阶段 C（表现同步）顺序明确且方法为 `internal`，不存在组件私自新增关键逻辑 `Update()`。
- [ ] 事件驱动型组件（Health、Equipment、Inventory、Audio、VFX、Model）不参与无意义的每帧轮询。
- [ ] 组件与 Action 均不直接读取 `Time.deltaTime`；顿帧期间输入采样消费 `rawDt` 不吞键，模拟消费 `simDt`，且 `Animator.speed` 同步 `_localTimeScale` 不重复缩放；冰霜/减速异常不复用 `_localTimeScale`。
- [ ] 角色死亡立即清空控制意图并屏蔽攻击盒、受击盒、锁定与处决绑定，但放行 `BeginFrameIntent`、`DeathAction`、落地沉降与死亡动画推进至收尾。
- [ ] `ResetCharacter()` 按固定依赖顺序显式重置（Action → Controller → StatusEffect → Stats → 资源 → 移动/Motor/表现），不依赖 Hierarchy 遍历顺序；销毁或回收入池时 HUD 与事件解绑干净。

### 战斗、位移与 Action 红线
- [ ] 新增脚本前已确认现有组件或通用 Action 未承担同类职责。
- [ ] 除 `CharacterMotorComponent` 外无任何代码直接改角色位置；除 `CharacterHealthComponent` 外无任何代码直接改生命值。
- [ ] 近战命中完全走 Action 时间轴驱动的主动扫掠/几何查询，未退回 `OnTriggerEnter` 回调；伤害结算走 `DamageRequest / DamageSystem`，未暴露绕过系统的直接扣血接口。
- [ ] 动画状态切换由 `CharacterActionComponent` 自增执行序号驱动，禁用 `Animator.SetTrigger`。
- [ ] 所有 Action 的 `OnEnd` 与 `OnCancel` 均幂等归还临时约束、Hitbox 与表现占用；双人处决具备双方兜底解锁。
- [ ] 共享 `Definition` / `Config` 资产严格只读，未写入任何实例运行态。

### 角色变体与可扩展性
- [ ] 玩家可正常输入、移动、闪避、战斗与交互；敌人通过 `AIController` 驱动同一套角色底座；NPC 仅挂载所需移动与交互组件。
- [ ] 新增敌人、NPC、武器、符文或 Action 时，无需复制或修改 `Character.cs` 的公共协调职责。
