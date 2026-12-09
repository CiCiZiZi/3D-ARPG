# AGENTS.md — 3DARPG Unity 开发硬规则

本项目为原创俯视角单机 3D ARPG（Unity 工程），所有开发严格以本文件与 `Docs/` 中的规格文档为准。本文件优先级高于模型默认编码习惯。

## 1. 工程环境与权威文档

- 引擎版本：Unity `6000.1.15f1`（URP `17.1.0`）
- 输入系统：新版 `com.unity.inputsystem` `1.14.0`（`UnityEngine.InputSystem`），已有 `Assets/InputSystem_Actions.inputactions`
- 测试框架：`com.unity.test-framework` `1.5.1`（EditMode + PlayMode）
- 代码格式配置：根目录 `.editorconfig`（强制生效）
- 架构基线：`Docs/Architecture_v4.0.md`
- 阶段 1–4 实现规格：`Docs/Stage1_Movement_Spec.md`、`Docs/Stage2_Action_Spec.md`、`Docs/Stage3_Combat_Spec.md`、`Docs/Stage4_RPG_Exploration_Spec.md`
- 只读审查手册：`Docs/Audit_Protocol.md`（仅在只读审查会话按需加载）
- 数值、公式、签名、调用顺序一律以上述规格文档为准；严禁静默更改公式、擅自调整参数或放宽验收容差。

## 2. 执行节奏与反空转规则（禁止无谓验证与磨洋工）

1. **一次读取，立刻编码**：同一文件每轮最多读 1 次，拿到必要接口后直接写代码；严禁反复重读刚写完的文件、严禁反复搜索相同关键字。
2. **验证次数封顶（每轮仅 1 次）**：本轮全部目标文件写完后，**只允许在末尾执行 1 次合并静态检查**（用单条命令完成全部红线与格式扫描）；严禁每改一个文件就跑一轮检查。
3. **不假装验证**：若当前环境无法直接运行 Unity 编译器或 Test Runner，直接标注“未在 Unity 中编译/运行”，严禁写临时脚本、造假日志或长篇推演来冒充测试通过。
4. **直接落地，禁止无故暂停反问**：规格文档已明确的内容直接实现，严禁在中途以“为了稳妥请确认”“是否继续”为由停下来反问；仅当规格确实缺失或与 Unity `6000.1.15f1` 实测 API 冲突时才暂停说明。
5. **禁止冗余防御代码与水测试**：
   - 初始化契约已校验的内部引用禁止到处堆砌无意义的 `if (x == null)`、`Debug.LogError` 或 `try/catch` 吞异常；禁止新建无实际业务的 `Validator` 包装类。
   - 单元测试只覆盖规格表要求的精确数值、公式边界和红线扫描；严禁写测属性读写、空测试或 `Assert.Pass()` 的凑数用例。
6. **极简交付汇报（不超过 12 行）**：结束本轮任务时，严禁输出长篇总结、免责声明、风险提醒或自我表扬，只按以下 3 行结构如实汇报：
   - **修改文件**：列出新增/修改的文件路径；
   - **末尾 1 次扫描结果**：红线关键字与格式检查结果（0 违规或具体行号）；
   - **待 Unity 实测项**：列出需在 Unity `6000.1.15f1` Editor/PlayMode 中验证的内容。

## 3. 架构与 Unity 不可违背红线

1. **单一逻辑更新入口与 `dt` 传递**：角色关键逻辑脚本中，仅 `Character.cs`（单角色自驱）与 `CharacterSimulationManager.cs`（阶段 3–4 场景调度，与前者注册互斥）允许定义 `Update()` 并采样一次 `Time.deltaTime`；其他组件与 Action 严禁定义 `Update()` / `FixedUpdate()` 或直接读取 `Time.deltaTime` / `Time.unscaledDeltaTime`。`CameraController` 仅使用 `LateUpdate()`。
2. **唯一物理位移入口**：仅 `CharacterMotorComponent` 内部私有方法 `MoveWorld(Vector3 delta)` 允许调用 `CharacterController.Move`；严禁其他脚本修改角色根节点位置，严禁用 `Rigidbody` 驱动主角移动。
3. **关闭 Root Motion 与禁用 `SetTrigger`**：角色 `Animator.applyRootMotion` 必须保持 `false`；严禁调用 `Animator.SetTrigger`。
4. **帧序与复位契约**：
   - `Character.TickControlAndAction` 顶部必须在 `if (IsAlive)` 之外无条件先调用 `_movement?.BeginFrameIntent()` 与 `_rotation?.BeginFrameIntent()`；
   - `HandleDied()` 中同步清空当帧移动/转向意图；
   - `ResetCharacter()` 必须按 `Action → Controller → StatusEffect → Stats → 资源/战斗 → Targeting/Movement/Rotation/Motor → Animation` 显式有序复位，严禁遍历 `_ownedComponents` 无序复位。
5. **输入系统与探地红线**：
   - 严禁使用旧版 `UnityEngine.Input`（`GetAxis` / `GetKey` 等）；`PlayerInputComponent` 必须支持测试输入快照注入（注意新版 Input System 默认摇杆死区 `0.125` 大于 `SlowWalkInputThreshold ≈ 0.10`，实机手柄绑定须显式处理死区，避免吞掉 `0.10–0.125` 慢走区间）。
   - 严禁信任 `CharacterController.isGrounded`；探地必须使用 `Physics.SphereCastNonAlloc`（预分配缓冲，零 GC），丢弃 `hit.distance <= 0` 的初始重叠伪命中，再分离筛选最近可支撑面与陡面。
6. **禁止手改 Unity 序列化资产**：严禁直接手写或修改 `.unity`、`.prefab`、`.controller`、`.asset`、`.meta` 原始 YAML。生成 `MovementConfig.asset`、注册 Layer、拼装 Prefab 或搭建白模测试场景时，一律在 `Assets/Scripts/Editor/` 编写幂等 `[MenuItem]` 工具，通过 Unity Editor API 生成保存。
7. **严格守住阶段边界**：当前工程覆盖阶段 1–4 规格范围；阶段 4 明确裁剪项（涉水/游泳/溺水、经验/升级/加点、装备耐久修理）及阶段 5 类型（AI/寻路、城镇 NPC、双人背刺/处决、跨场景存档）暂不引入；严禁引入 `Singleton<T>`、反射调度、全局事件总线或 DI 容器。
8. **热路径零 GC 与生命周期防竞态**：`Tick` 内严禁 `new` 集合/委托、严禁 LINQ、严禁 `GetComponent` / `GetComponentInChildren`；`SphereCastNonAlloc` 复用预分配数组；`Animator` 参数哈希在初始化缓存；`Awake()` 只缓存自身 Unity 引用，依赖 `Owner` 或同角色组件的逻辑放 `OnInitialize()`，跨组件事件放幂等的 `OnBindEvents()` / `OnUnbindEvents()`。

## 4. 反偷懒硬约束（禁止省略、占位与简化算法）

1. **禁止省略或占位代码**：严禁出现 `// ...`、`// 其余同上`、`// TODO`、`// FIXME`、`throw new NotImplementedException()`、空壳方法体或硬编码假返回值；写入的每个文件都必须是完整、可直接编译的最终代码。
2. **禁止擅自简化算法或私自加平滑**：规格给出的公式与阈值必须逐项完整实现：
   - 严禁用 `Vector3.Lerp` / `SmoothDamp` 替代 `8/60 s` 连续时间窗；
   - 严禁用 Unity `AnimationCurve` 自动切线替代 5 点分段线性空减曲线；
   - 严禁省略二维/标量双加速分支、720°/s 限速、`0.5625` 转向速度平方门限、120° 折返判定、陡坡滑落解析积分、`simDt <= 0` 与 `simDt <= 1e-5f` 保护、`Mhero == 0` 保护、正俯视相机退化回退。
3. **禁止半途改一半**：修改任何方法签名、字段或数据结构时，必须同步更新所有调用点与测试文件，不留编译错误或孤儿脚本。

## 5. C# 代码格式与排版硬规范

1. **基础版式**（与 `.editorconfig` 一致）：
   - 文件编码 UTF-8，统一 4 空格缩进（严禁 Tab），无行尾空白，文件末尾保留且仅保留 1 个换行；
   - Allman 大括号风格（类、结构体、枚举、方法及控制流语句的 `{` 独占一行）；
   - **所有 `if`/`else`/`for`/`while` 分支一律使用花括号 `{}`**，禁止单行无括号混写；
   - 成员之间、方法之间严格保留 1 个空行，严禁连续 2 个及以上空行；
   - `using` 置顶按字母排序（`System` 优先，其次 `UnityEngine`，再项目命名空间），严禁保留未使用的 `using`。
2. **文件与命名**：
   - 一个 `.cs` 文件放一个主要公开类型，文件名与类型名严格一致；
   - 命名空间与目录一一对应（`Game.Characters.Core`、`Game.Characters.Controllers`、`Game.Characters.Movement`、`Game.Characters.Presentation`、`Game`）；
   - 类型/方法/属性/事件/常量用 `PascalCase`；私有与 `[SerializeField] private` 字段用 `_camelCase`；参数与局部变量用 `camelCase`；
   - 禁止公开可变字段；`MovementConfig` 用 `[SerializeField] private` 后备字段 + 公开只读属性暴露。
3. **类内成员固定顺序**：
   1. 常量与静态只读字段
   2. `[SerializeField]` 序列化配置字段（按语义分组加 `[Header("...")]`）
   3. 私有运行时字段
   4. 公开事件（`event`）
   5. 公开只读属性
   6. Unity 生命周期方法（`Awake` → `OnEnable` → `OnDisable` → `OnValidate` → `Update`/`LateUpdate`）
   7. `CharacterComponentBase` 覆写钩子（`OnInitialize` → `OnBindEvents` → `OnUnbindEvents` → `ResetComponent`）
   8. 公开与 `internal` 接口及 `Tick` 方法
   9. 私有辅助方法（按调用顺序自顶向下排列）
4. **方法粒度与注释**：
   - 单方法原则上不超过 60 行，复杂逻辑按物理/算法子步骤拆成具名私有方法；
   - 禁止复述代码的废话注释，仅在关键公式口径、常量换算或边界兜底原因处写简明中文注释。

## 6. 只读审查模式覆盖规则

当用户首条消息明确声明“进入只读审查模式”时，本节自动生效并覆盖第 2 节中的开发节奏限制（第 2.1、2.2、2.4、2.6 条暂停适用）：

1. **严禁修改文件**：只允许读取文件与执行只读搜索命令；严禁创建、编辑、删除任何文件，严禁擅自顺手修复问题。
2. **允许深度交叉追踪**：解除“每文件仅读 1 次”与“仅末尾扫 1 次”限制，允许跨文件追完整调用链、字段写点与事件订阅生命周期。
3. **解除 12 行汇报上限**：禁止以简短总结敷衍，每条发现必须提供 `文件路径:行号`、对应规格条款或逐帧推演过程、触发条件与影响评估。
4. **对抗性审查立场**：默认假设代码存在隐蔽逻辑偏差、跨阶段回归或状态残留；严禁输出“整体实现良好/未见明显问题”等空泛评价。无违规的检查项需列出已核对的具体函数名与行号作为证据。
5. **修复与回归测试交由后续独立会话执行**：本模式只产出按 `P0 / P1 / P2 / T-Gap` 分级的问题清单；后续修复或补测时，严禁修改规格预期值或放宽验收容差以迎合现有实现。
