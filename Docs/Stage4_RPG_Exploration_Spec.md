# 阶段 4 · RPG 扩展与环境探索实现规格

适用环境为 Unity `6000.1.15f1`、URP `17.1.0`、Input System `1.14.0`、Test Framework `1.5.1`。下列运行时、资产与测试条款用于阶段 4 实施。

## 第 1 章　阶段目标、范围、止损边界与八条架构红线

### 1.1 可玩的闭环与封版基线

`Hero_Stage4` 从独立探索小场出发。玩家分别切换三格主手与三格副手，穿脱防具和戒指改变属性与负重，用直剑、巨剑或短弓战斗，获得专注、释放符文、处理异常和收回虚血。玩家可吃食、喝药、涂油、投掷、开箱、登记低语点、使用三类工具，并经过爬边、梯子与移动平台回到起点。训练目标沿用阶段 3 的命令式控制器。

阶段 1 提供输入、重力、探地和位移底座。阶段 2 提供单槽 Action、翻滚、跳跃、耐力和锁定。阶段 3 提供近战、格挡和弹反、伤害队列、双槽韧性、角色场景调度与动画绑定。当前封版记录为 **663/663**，EditMode **365/365**、PlayMode **298/298**，89 个运行时及 Editor 脚本红线与格式 0 违规。测试数字来自封版记录。 [EditMode 封版](../Logs/RollFix-Full-EditMode.xml) · [PlayMode 封版](../Logs/RollFix-Final-PlayMode.xml) · [红线与格式记录](../Logs/RollFix-Verification.txt)

阶段 4 的装配输出为 `Assets/Prefabs/Characters/Hero_Stage4.prefab`、`Assets/Prefabs/Characters/EnemyDummy_Stage4.prefab` 与 `Assets/Scenes/Stage4_WhiteboxTest.unity`。以阶段 3 封版预制体为源另存，使用独立 Controller、输入资产、配置和剪辑副本。Hero 逻辑挂角色根，Model 随 Animator 挂 `Presentation/Model`。阶段 1/2 的 Character 自驱路径与阶段 3 的场景调度活跃路径均保留。新制场景引用阶段 4 场景调度扩展。脚本与资产所有权见第 7 章。

裁剪范围包括涉水、浅水减速、游泳、快速游泳、溺水和 `LocomotionMode.Swimming`，角色经验、升级、加点及装备需求，装备工具火把耐久、损坏和修理，阶段 5 的 AI/寻路、城镇 NPC、双人背刺/处决及跨场景存档。符文样板按 §2.5 冻结六枚。静态模型方案采用拍板 B，主副手遮蔽采用拍板的原版规则，四件防具使用 §6.2 的非蒙皮 HUD 表现。

### 1.2 数值出处与阅读规则

| 标记 | 规格口径 |
| --- | --- |
| 原 | 投产输入来自取证报告中的 QDB、枚举、原包引用或剪辑数据。定点 `Q(n)=n/65536`，原整数优先于显示小数。长度用 m，时间用 s，速度用 m/s，角用 °。表内斜杠分隔并列数值 |
| 复核 | 架构师给出的二次反编译结论。下文按函数名落地，优先于取证报告 §8.6 的早期记录 |
| 既有 | 当前实际源码、封版数据、已公布的签名与回归约束。文档与源码描述有差异时，本章和 §7 按实际接口接线 |
| 单机·拍板 | 本轮用户指定的数值、范围与方案，包括标称阈值、负重 170、6 枚符文、爬边梯子范围和独立切换 |
| 单机·拟定 | 填补取证缺口或 Unity 实装差异的确定规则。第 8 章索引 D01–D14 给出复审入口，每条条件在实施中按正文执行 |

来源入口。 [架构 v4.0](Architecture_v4.0.md) · [阶段 2](Stage2_Action_Spec.md) · [阶段 3](Stage3_Combat_Spec.md) · [阶段 4 资产与动作取证](../Logs/Stage4-OriginalEvidence.md) · [原版 Stats 剖析](<F:/AIWorkSpace/gemini/恶意不息分析/StatsComponent与StatsSystem原版剖析.md>)

### 1.3 八条架构红线

1. **单时钟与帧序。** 每角色只有一个驱动者。`Character.Update()` 与 `CharacterSimulationManager.Update()` 各在已存在的受限路径中采样一次 `Time.deltaTime`，注册互斥。世界件、新组件和 Action 只接收显式步长。相机仍走 `LateUpdate()`。
2. **单物理入口。** 攀爬、平台跟随、前冲、击退及角色步进都经 Motor 管理。`CharacterController.Move` 仅在 `CharacterMotorComponent.MoveWorld(Vector3 delta)` 内调用。平台合成分支每个非零步仅有一次 Move 提交，旧地形分步算法沿原入口。回返和复活使用既有 Motor 边界传送 API。根 yaw 由 Rotation 提交，角色刚体禁止参与驱动。
3. **资源唯一写者。** HP 与虚血由 Health 写，SP 由 Stamina 写，Focus 由 Focus 写。跨实体伤害由 `DamageSystem` 队列结算。UI、物品、Action 和模型仅提交请求或读快照。
4. **数据与表现分离。** Equipment 写槽位与负载数据，Stats 聚合。Model 只响应装备、工具和火把举起事件。模型、光照和 UI 事件均无玩法提交权限。
5. **时间轴与主动查询。** 命中、投射物生成、确认消耗、采集、交互、攀爬与取消以逻辑游标或场景步进为准。用预分配查询，禁止用 `OnTriggerEnter` 驱动命中或 `AnimationEvent` 改资源。探地保持 `SphereCastNonAlloc`、舍弃 `distance<=0` 并分离支撑面与陡面。新版 Input System 保留摇杆死区及快照注入规则。
6. **表现同步。** `Animator.applyRootMotion=false`，禁 `SetTrigger`。按递增的执行号及同号阶段快照切相。所有新增片清根，根骨水平偏移峰值 ≤0.05 m。冻结独立乘速，`_localTimeScale` 只供顿帧及既有暂停输出。
7. **按来源合成意图。** 每次 A 顶部在生死判断外，依次清 `_movement?.BeginFrameIntent()` 与 `_rotation?.BeginFrameIntent()`。死亡和强切同步清旧意图。动作键控倍率、状态乘速、负重和速度上限各自合成。复位按 §7.4 显式排序。
8. **共享配置与生命周期。** SO、Clip、定义及曲线在运行时只读。组件依赖在 `OnInitialize()` 绑定，跨组件监听通过幂等订阅与解绑。热路径无 LINQ、扩容、捕获闭包、逐步取组件或运行时烘焙。Editor 通过幂等 MenuItem 和 Unity API 生成资产与 Layer，序列化文件由 Unity 写入。

`Assets/Tests/EditMode/ArchitectureRedlineTests.cs` 现行对所有 `Assets/Scripts/**/*.cs` 去注释/字面量后扫描 Update、采样时钟、SetTrigger 与 Move 接收器，原文另扫占位和 Tab。继续只放行两个驱动文件的指定 Update 和唯一时钟采样，保留双驱动、SyncCount 和已有 91 个红线用例。新增断言按 §8.3 T01、T39–T42。 [现行红线测试](../Assets/Tests/EditMode/ArchitectureRedlineTests.cs)

## 第 2 章　属性、装备、武器、符文、异常、虚血、消耗品与探索参数

### 2.1 资源、负重与默认输入

| 来源 | 字段 | 生效值 |
| --- | --- | --- |
| 原 / 单机·拍板 | MaxHealth / MaxFocus | `Q(6553600)=100` / `Q(6553600)=100` |
| 原 / 单机·拟定 D01 | MaxStamina / StaminaRegen / RunStaminaCost / RunSPRecoveryMulti | Hero_Stage4 采用 `Q(3276800+655360)=60` / `Q(2293760)=35` / `Q(655360)=10` / `Q(65536)=1`。既有角色继续读取各自配置，阶段 3 主角为 50 SP |
| 单机·拟定 D01 | HealthCap / StaminaCap / FocusCap、资源初值 | cap 均 1。HP/SP 初始有效上限，Focus 初始 0。转换和降上限只钳当前量。空装 HealthRegen/Drain、FocusRegen/Drain 均 0 |
| 原 / 单机·拍板 | EquipmentLoad / EquippedWeight | `Q(4587520+6553600)=170` / 由穿戴聚合。`EquipmentLoad<=0` 视作 +∞ 负重比 |
| 原 / 单机·拟定 D01 | Armor / ElementalArmor / 学校护甲 / BuildupResistance | 裸装各护甲 0，Hero 通用积蓄抗性 `Q(16384)=0.25`，训练靶 0。其他未列 Flat 加成为 0 |
| 原 / 既有 | SlowWalk / Walk / Run / Stealth | 原 `Q(131072/163840/393216/45875)` 对应逐项 2 / 2.5 / 6 / 0.6999969。运行继续使用角色当前 MovementConfig 与阶段 1 输入到速度曲线，负重和属性作为额外乘数 |
| 单机·拟定 D01 | ExpectedHealth / ExpectedDamage、时间常量 | 从 Stage4 角色属性底表的只读平衡标尺读取，白模双方均为 100 HP / 14 伤害。独立于换装和 cap。`Epsilon=1e-5`，负/非有限配置拒绝装配 |
| 复核 / 原 | `StatsConversionFlags`、`StatValue` | `None=1`、`MaxHealth_MaxFocus=2`。累计转换从 0 开始，以结果严格等于 2 作转换，`Final=(Base×Percentage)×CompoundingPercentage` |

| 既有档位编号 | 原阈值 / 移速 / 回复（Q） | 单机·拍板生效边界与倍率 | DodgeConfig 入口 / 冲刺攻击 |
| --- | --- | --- | --- |
| Fast=0 | 22937 / 72088 / 78643 | `r<=0.35`，1.10 / 1.20 | 既有 QuickStep，允许合法二段 FastRoll，允许 RunAttack |
| Normal=1 | 39321 / 65536 / 65536 | `0.35<r<=0.60`，1.00 / 1.00 | NormalRoll，允许 RunAttack |
| Heavy=2 | 65536 / 58981 / 52429 | `0.60<r<=1.00`，0.90 / 0.80 | FatRoll，允许 RunAttack |
| Encumbered=3 | 655360 / 55704 / 39320 | `r>1.00`，0.85 / 0.60，末档覆盖所有更大负重 | 禁用 Dodge/派生 FastRoll/RunAttack，普通攻击保留 |

三条分档边界用标称 float 比较，Epsilon 和验收容差均不参与分档。170 上限的精确分界重量为 59.5 / 102 / 170。白模剥离手部及戒指时，四个样板组合的重量为 10 / 75 / 110 / 185，分别落入四档。

### 2.2 装备、手别与戒指

| 位置 / 原槽号 | 样板（原 GUID） | 原结构与生效数值 |
| --- | --- | --- |
| RightHand 9–11 | `bloodRustedSword` `231897934933291761` | HandType=1，WeaponClass=1，Physical=9。既有伤害 14、P=Q(78643)、起手 13.5 SP、冻结 0.50 s。D02 重量 15 |
| RightHand 9–11 | `shatteredSun` `3959451171090235309`，动作集 `1571423417873438936` | HandType=2，WeaponClass=14，WeaponType=29，Physical=9。伤害 Q(1835008)=28、P=Q(144179)、起手 Q(1327104)=20.25、FocusGainOnHit Q(655360)=10、重量 Q(2949120)=45、独立 Stagger 0。D03 冻结 0.50 s |
| RightHand 9–11 | `shortBow` `4501034379633562415`，动作集 `3019897075473288754` | HandType=5，WeaponClass=21，WeaponType=26。D02 重量 20。射击数值见 §2.4 |
| LeftHand 5–7 | `woodenShield` `716007893309524987` | HandType=3。`lightShieldBlockData` `3789562506794011799`，角度 Q(6553600)，回复 Q(58982)，允许走/跑，松开 0。耐、盾甲、格挡和弹反读现有轻盾定义。D02 重量 10 |
| LeftHand 5–7 | `glacialGreatshield` `4122807307564987065` | HandType=3。`greatShieldBlockData` `2991028267749610182`，角度 Q(9830400)，回复 Q(32768)，禁走/跑，松开 Q(16384)。其余用现有大盾定义。D02 重量 35 |
| LeftHand 5–7 | `simpleTorch` `3915594136724318551` | HandType=4，WeaponClass=26，IsTorch=true，IsShield=false，原引用 lightShieldBlockData。D02 重量 5。D03 火把照明与攻击见 §3.3 |
| Head 0 | `recklessTallbearHelmet` `96598265756979833` | Mesh，原重 Q(1966080)=30。D02 身体护甲 +10，通用元素护甲 +2 |
| Chest 1 | `ashenKnightArmor` `632231188652599481` | Plate，原重 Q(6553600)=100。D02 身体护甲 +40，通用元素护甲 +8 |
| Legs 2 | `heroPrologueCerimPants` `43957430444310135` | Mesh，原重 Q(2949120)=45。D02 身体护甲 +15，通用元素护甲 +3 |
| Hands 3 | `stalkingJaysHands` `36793700634357701` | Leather，原重 Q(655360)=10。D02 身体护甲 +5，通用元素护甲 +1 |
| Ring 12–14 | `agilityRing` `1256686299249783277` | MovementSpeed Percentage Q(6553)，ActionStaminaCost Percentage Q(-13107)，RunStaminaCost Percentage Q(-16384) |
| Ring 12–14 | `scarletRing` `4058128398977305389` | `MaxHealth_MaxFocus=2`，同时交换两个 Max 和两个 cap |
| Ring 12–14 | `solaceRing` `922913861072906047` | 原词缀 `267399036018088661` 的 Flat Q(26214)。单机·拍板生效 `HealthRally=0.40` |
| Tool / 弹药 | 原 Tool 28–33、Arrows=24 | 阶段 4 开放三工具槽，依次为斧、镐、铲。戒指、工具、弹药重量均 0（D02）。Ammo 用库存条数。主/副手徒手原标号 8/4，空槽生效规则见 §3.2 |

原防具重量为 `Q(655360)×槽位×材质`。四件依次取槽位 Q(131072/262144/196608/65536) 和材质 Q(98304/163840/98304/65536)，专属偏移 0、倍率 1。原槽编号用于取证对照。项目槽在 §7.3 明确枚举，三格主手、三格副手、四件防具、三戒指同时开放。

### 2.3 碎阳巨剑 27 招

**原**　普通路由 A3→B3→C3→D3→E3，Run 与 Quickstep 各重复使用 D→F→H，Roll 路由 B2→B1→C1。8 个 Windup 各接轻击与蓄力，另有三条直出，共 27 个不同动作。Blade 半尺寸 Q(8519,65536,6144)，局部中心 Q(0,19005,0)，局部旋转为单位四元数。`ProjectColliderToGround=true`、`ExtendToOwner=true`、延伸 Q(49152)=0.75。数据原键 `shatteredSunColliderData` `2903243790260303332`。

表内时值均为 Q 原整数，`Duration` 与 Clip 长度独立。分段中的 f 是原 RetimingFrames。A/R 是原逻辑 ActiveStart/RecoveryStart，`ID/Mask [起,止]` 是原窗口端点记录。HitTrack 写作 `SubId:[Start,End)/[WindowStart,WindowEnd)`。运行使用哪一列详见 §3.4。全部 27 招原 PowerArmour=0。动画与精确 PathID 逐行见 §6.4。 [逐招原始字段](../Logs/Stage4-OriginalEvidence.md#第二把主手武器样板)

| 动作 / QDB GUID | Duration 与原分段 / Retiming | A / R、ID / Mask 原时窗 | HitTrack |
| --- | --- | --- | --- |
| `greatswordComboA3Windup` `1232920695813781194` | 108134 · Action 65536 / 0f | 0 / 0 · 12/-1 [49152,65536] · 11/-1 [5461,65536] · 10/-1 [0,65536] | 空 |
| `greatswordComboB3Windup` `57733329951321793` | 66628 · Action 66628 / 0f | 0 / 0 · 12/-1 [43690,65536] · 11/-1 [17476,65536] · 10/-1 [0,65536] | 空 |
| `greatswordComboC3Windup` `3663327146321482600` | 66628 · Action 66628 / 0f | 0 / 0 · 12/-1 [43690,65536] · 11/-1 [15291,65536] · 10/-1 [0,65536] | 空 |
| `greatswordComboD3Windup` `3998489849274547317` | 66628 · Action 66628 / 0f | 0 / 0 · 12/-1 [60074,65536] · 11/-1 [9830,65536] · 10/-1 [0,65536] | 空 |
| `greatswordComboE3Windup` `1339147850406081788` | 66628 · Action 66628 / 0f | 0 / 0 · 12/-1 [54613,65536] · 11/-1 [7645,65536] · 10/-1 [0,65536] | 空 |
| `greatswordRunAttackD` `2343555412472074508` | 137625 · Startup 50244 / 10f，Active 32768 / 25f，Recovery 54613 / 0f | 50244 / 66628 · 2/-1 [100488,137625] · 6/-1 [84104,89565] · 4/-1 [99396,137625] · 4/8 [83012,137625] · 10/-1 [66628,137625] | 0:[50244,83012)/[50244,83012) |
| `greatswordRunAttackF` `3359332574081224887` | 113595 · Startup 34952 / 10f，Active 37137 / 0f，Recovery 41506 / 26f | 34952 / 40413 · 2/-1 [105949,113595] · 6/-1 [51336,64443] · 4/-1 [104857,113595] · 4/8 [105949,113595] · 10/-1 [40413,113595] | 0:[34952,72089)/[34952,72089) |
| `greatswordRunAttackH` `1670796518728162060` | 154009 · Startup (Time Scale) 28398 / 0f，Active 101580 / 30f，Recovery 24029 / 0f | 29491 / 78643 · 2/-1 [141994,152917] · 4/-1 [140902,152917] · 4/8 [140902,152917] · 10/-1 [89565,152917] | 0:[28398,49152)/[28398,49152) · 1:[64443,129979)/[64443,129979) |
| `greatswordComboB2Windup` `2002516007257230671` | 109226 · Action 109226 / 0f | 0 / 0 · 12/-1 [61166,109226] · 11/-1 [28398,109226] · 10/-1 [0,109226] | 空 |
| `greatswordComboB1Windup` `3997520965102134028` | 109226 · Action 109226 / 0f | 0 / 0 · 12/-1 [57890,109226] · 11/-1 [25122,109226] · 10/-1 [0,109226] | 空 |
| `greatswordComboC1Windup` `380036264780919907` | 109226 · Action 109226 / 0f | 0 / 0 · 12/-1 [65536,109226] · 11/-1 [32768,109226] · 10/-1 [0,109226] | 空 |
| `greatswordComboA3` `1938494498994957972` | 104857 · Startup 33860 / 0f，Active 34952 / 0f，Recovery 56797 / 0f | 33860 / 43690 · 2/-1 [77550,103765] · 6/-1 [65536,77550] · 4/96 [78643,103765] · 4/-1 [76458,103765] · 4/8 [37137,103765] · 10/-1 [30583,103765] | 0:[33860,68812)/[33860,68812) |
| `greatswordComboA3Charge` `611145737764809844` | 157286 · Startup 31675 / 0f，Active 26214 / 0f，Recovery 45875 / 0f | 31675 / 46967 · 2/-1 [121241,157286] · 4/250 [120149,157286] · 6/-1 [120149,157286] · 10/-1 [50244,103765] | 0:[31675,57890)/[31675,57890) |
| `greatswordComboB3` `3748525371924929426` | 126702 · Startup 32768 / 0f，Active 36044 / 0f，Recovery 57890 / 0f | 32768 / 39321 · 2/-1 [112503,126702] · 6/-1 [55705,72089] · 4/112 [111411,126702] · 4/-1 [111411,126702] · 4/8 [55705,126702] · 10/-1 [39321,126702] | 0:[32768,68812)/[32768,68812) |
| `greatswordComboB3Charge` `3915543990057341662` | 157286 · Startup 33860 / 0f，Active 17476 / 0f，Recovery 105949 / 0f | 56797 / 61166 · 2/-1 [113595,157286] · 4/250 [112503,157286] · 6/-1 [112503,157286] · 10/-1 [51336,126702] | 0:[33860,51336)/[33860,51336) |
| `greatswordComboC3` `1172630243053788450` | 104857 · Startup 22937 / 0f，Active 25122 / 0f，Recovery 56797 / 0f | 22937 / 29491 · 2/-1 [56797,104857] · 4/96 [55705,104857] · 4/8 [40413,104857] · 6/-1 [40413,46967] · 10/-1 [29491,104857] | 0:[22937,48059)/[22937,48059) |
| `greatswordComboC3Charge` `1221852016435780679` | 157286 · Startup 22937 / 0f，Active 14199 / 0f，Recovery 61166 / 0f | 55705 / 62259 · 2/-1 [116872,157286] · 4/250 [115780,157286] · 10/-1 [50244,104857] | 0:[22937,37137)/[22937,37137) |
| `greatswordComboD3` `1530604372867083023` | 185685 · Startup 39321 / 0f，Active 97211 / 0f，Recovery 49152 / 0f | 39321 / 90658 · 2/-1 [164932,185685] · 4/96 [163840,185685] · 4/-1 [163840,185685] · 4/8 [103765,185685] · 6/-1 [99396,109226] · 10/-1 [90658,185685] | 0:[39321,55705)/[39321,55705) · 1:[77550,136533)/[77550,136533) |
| `greatswordComboD3Charge` `632109861867769696` | 185685 · Startup 33860 / 0f，Active 66628 / 0f，Recovery 85196 / 0f | 55705 / 62259 · 2/-1 [116872,157286] · 4/250 [115780,157286] · 10/-1 [50244,185685] | 1:[71853,100488)/[71853,100488) · 0:[33860,62259)/[33860,62259) |
| `greatswordComboE3` `1267562729317138018` | 141994 · Startup 12014 / 0f，Active 86289 / 0f，Active (Split) 14199 / 20f，Recovery 29491 / 30f | 12014 / 66628 · 2/-1 [120149,141994] · 4/96 [114688,141994] · 4/-1 [114688,141994] · 4/8 [110318,141994] · 10/-1 [93934,141994] | 0:[12014,17539)/[12014,17539) · 1:[63351,98304)/[63351,98304) |
| `greatswordComboE3Charge` `1232365533975650406` | 157286 · Startup 55705 / 0f，Active 17476 / 0f，Recovery 54613 / 0f | 55705 / 62259 · 2/-1 [116872,157286] · 4/250 [115780,157286] · 10/-1 [50244,141994] | 0:[55705,73181)/[55705,73181) |
| `greatswordComboB2` `2504459224543102224` | 180224 · Startup 6553 / 0f，Active 26214 / 0f，Recovery 147456 / 0f | 12014 / 17476 · 2/-1 [65536,176947] · 6/-1 [36044,48059] · 4/112 [64443,176947] · 4/-1 [64443,176947] · 4/8 [17476,176947] · 10/-1 [10922,176947] | 0:[6553,32768)/[6553,32768) |
| `greatswordComboB2Charge` `788557115161399282` | 157286 · Startup 56797 / 0f，Active 16384 / 0f，Recovery 84104 / 0f | 56797 / 61166 · 2/-1 [113595,157286] · 4/250 [112503,157286] · 6/-1 [112503,157286] · 10/-1 [51336,157286] | 0:[56797,73181)/[56797,73181) |
| `greatswordComboB1` `1399935019482446579` | 176947 · Startup 13107 / 0f，Active 7645 / 0f，Recovery 156194 / 0f | 13107 / 20753 · 2/-1 [65536,176947] · 6/-1 [43690,49152] · 4/96 [64443,176947] · 4/-1 [64443,176947] · 4/48 [64443,176947] · 4/8 [20753,176947] · 10/-1 [12014,176947] | 0:[13107,20753)/[13107,20753) |
| `greatswordComboB1Charge` `3614999884464966080` | 152917 · Startup 36044 / 0f，Active 15291 / 0f，Recovery 101580 / 0f | 36044 / 51336 · 2/-1 [98304,152917] · 4/-1 [83012,152917] · 4/48 [70997,152917] · 4/8 [51336,152917] · 6/-1 [60074,70997] · 10/-1 [31675,152917] | 0:[36044,51336)/[36044,51336) |
| `greatswordComboC1` `3578875839802838504` | 160563 · Startup 20753 / 0f，Active 18568 / 0f，Recovery 121241 / 0f | 20753 / 28398 · 2/-1 [73181,159470] · 4/64 [72089,159470] · 4/-1 [72089,159470] · 4/48 [72089,159470] · 4/8 [28398,159470] · 10/-1 [18568,159470] | 0:[20753,39321)/[20753,39321) |
| `greatswordComboC1Charge` `845981277898812730` | 149640 · Startup 42598 / 0f，Active 7645 / 0f，Recovery 99396 / 0f | 42598 / 50244 · 2/-1 [98304,149640] · 4/250 [97211,149640] · 4/48 [74274,149640] · 4/8 [50244,149640] · 10/-1 [36044,149640] | 0:[42598,50244)/[42598,50244) |

原 RmCurve 的抽样校验。每行给出键数及首、中、末 `(t,x,y,z,yaw)` 的 Q 值。分量全量曲线由 §6.4 的离线步骤按同一 GUID 读取，表中样本用于验真。

| 动作 | RmCurve 取证键 |
| --- | --- |
| `greatswordComboA3Windup` | 61 键,首/中/末 [0,0,0,0,0]，[32760,0,0,-1368,0]，[65520,0,0,-1570,0] |
| `greatswordComboB3Windup` | 61 键,首/中/末 [0,0,0,0,0]，[32760,0,0,-17082,0]，[65520,0,0,-19609,0] |
| `greatswordComboC3Windup` | 61 键,首/中/末 [0,0,0,0,0]，[32760,0,0,-3816,0]，[65520,0,0,-4381,0] |
| `greatswordComboD3Windup` | 61 键,首/中/末 [0,0,0,0,0]，[32760,0,0,0,0]，[65520,0,0,0,0] |
| `greatswordComboE3Windup` | 61 键,首/中/末 [0,0,0,0,0]，[32760,0,0,0,0]，[65520,0,0,0,0] |
| `greatswordRunAttackD` | 127 键,首/中/末 [0,0,0,0,0]，[68796,-14637,0,334283,0]，[137592,-30283,0,337945,0] |
| `greatswordRunAttackF` | 104 键,首/中/末 [0,0,0,0,0]，[56784,-48718,0,158088,0]，[112476,-15646,0,142284,0] |
| `greatswordRunAttackH` | 141 键,首/中/末 [0,0,0,0,0]，[76440,-55044,0,275861,0]，[152880,-48879,0,256140,0] |
| `greatswordComboB2Windup` | 101 键,首/中/末 [0,0,0,0,0]，[54600,0,0,2349,0]，[109200,0,0,2507,0] |
| `greatswordComboB1Windup` | 101 键,首/中/末 [0,0,0,0,0]，[54600,0,0,85310,0]，[109200,0,0,100106,0] |
| `greatswordComboC1Windup` | 101 键,首/中/末 [0,0,0,0,0]，[54600,0,0,82194,0]，[109200,0,0,119619,0] |
| `greatswordComboA3` | 96 键,首/中/末 [0,0,0,0,0]，[52416,10213,0,151371,0]，[103740,4477,0,201656,0] |
| `greatswordComboA3Charge` | 96 键,首/中/末 [0,0,0,0,0]，[52416,9775,0,153872,0]，[103740,4481,0,200980,0] |
| `greatswordComboB3` | 117 键,首/中/末 [0,0,0,0,0]，[63336,-21030,0,83718,0]，[126672,-31352,0,79131,0] |
| `greatswordComboB3Charge` | 117 键,首/中/末 [0,0,0,0,0]，[63336,-21030,0,94398,0]，[126672,-31352,0,89848,0] |
| `greatswordComboC3` | 97 键,首/中/末 [0,0,0,0,0]，[52416,14715,0,147862,0]，[104832,-1980,0,146910,0] |
| `greatswordComboC3Charge` | 97 键,首/中/末 [0,0,0,0,0]，[52416,14715,0,147862,0]，[104832,-1980,0,146910,0] |
| `greatswordComboD3` | 171 键,首/中/末 [0,0,0,0,0]，[92820,-18308,0,66398,0]，[185640,-16695,0,154122,0] |
| `greatswordComboD3Charge` | 171 键,首/中/末 [0,0,0,0,0]，[92820,-18308,0,66398,0]，[185640,-16695,0,154122,0] |
| `greatswordComboE3` | 131 键,首/中/末 [0,0,0,0,0]，[70980,31524,0,135111,0]，[141960,1553,0,149635,0] |
| `greatswordComboE3Charge` | 131 键,首/中/末 [0,0,0,0,0]，[70980,31524,0,135111,0]，[141960,1553,0,149635,0] |
| `greatswordComboB2` | 163 键,首/中/末 [0,0,0,0,0]，[88452,0,0,53726,0]，[176904,0,0,44808,0] |
| `greatswordComboB2Charge` | 145 键,首/中/末 [0,0,0,0,0]，[78624,0,0,195620,0]，[157248,0,0,195596,0] |
| `greatswordComboB1` | 163 键,首/中/末 [0,0,0,0,0]，[88452,0,0,62911,0]，[176904,0,0,30672,0] |
| `greatswordComboB1Charge` | 141 键,首/中/末 [0,0,0,0,0]，[76440,0,0,172205,0]，[152880,0,-126,172271,0] |
| `greatswordComboC1` | 147 键,首/中/末 [0,0,0,0,0]，[79716,0,0,5634,0]，[159432,0,0,11919,0] |
| `greatswordComboC1Charge` | 138 键,首/中/末 [0,0,0,0,0]，[75348,0,0,179765,0]，[149604,0,0,190337,0] |

### 2.4 短弓、标准箭与副手火把

| 来源 / 样板 | 配置与有效锚点 |
| --- | --- |
| 原 `quickshot` `4589993735134201146` / `bowAttackFollowUp` `599631242680665525` | 释放 Q(32768)=0.5 / Q(24029)≈0.366653。D03 逻辑总长 80/60 s 与 51/60 s。Cost 与 AdditionalCost 均为空，CostType=5 |
| 原 `arrow` `2220987705956115817` | 目标平滑 Q(9830)、朝向平滑 Q(18350)、最大角速 Q(98304000)=1500。Windup 速度上限 Q(131072)=2，根位移倍率 0。Resolve 上限 Q(98304)=1.5，原根倍率 1。ChargedResolve 上限 0 |
| 原 `arrow` 时间轴 | Windup/Resolve/ChargedResolve 段长 Q(141994/87381/80827)。普通轨开始/释放 Q(162696/163840)、Charge=-1。蓄满轨开始/释放 Q(255865/256246)、Charge=1。D03 分支局部生效点 Q(21846/26871) |
| 原 `standardArrowData` `832599945761315742` | 速度 Q(1966080)=30、寿命 Q(196608)=3、重力 0、质量 1、ChargeSpeed Q(196608)=3。ChargeThreshold 0/1 对应相关 PowerLevel 0/2、速度 30/60，BreaksBlock 均 false |
| 单机·拟定 D03 | 短弓 Physical=9，普通 14 HP/削韧 P=1，满蓄 28 HP/P=2，箭半径 0.05 m。每次起手 0 SP，实际发箭扣 1 支。`InfiniteArrows` 普通预置 false、白模可切换。满蓄时间严格 Q(141994)。短弓首发动作是快射/续射与蓄力，空闲冲刺时仍取快射 |
| 单机·拟定 D03 | 火把模式 `HeldDown/HeldUp/Attack`，沿轻盾的 Warmup、Hold 与 Release 提交方式，举起阈值严格 >0.20 s，点光源由 0→1.5 强度、6 m 范围、3000 K。点亮需处于已举起并有效可见，失去资格当步关灯 |
| 单机·拟定 D03 | 火把 A/B 逻辑时长 69/60 s 与 127/60 s，命中轨 [0.35,0.50) / [0.60,0.78) s，Heat、8 基伤、P=1、6 SP、冻结 0.50 s，标准起手每命中可回 10 Focus。体积半尺寸 (0.08,0.35,0.08) m、中心 (0,0.20,0) m |

### 2.5 专注与 6 枚符文

**原 / 复核**　基础命中获取和弹反分别 Q(655360)=10 和 Q(3276800)=50。全局命中、格挡获取额外百分比原值为 0。`Continuous=0x1`、`SpecialAttack=0x1000`、`EnforceFocusGain=0x40000`。弹反固定 +50，除上限外独立于药水增益。敌对 NPC、有实际 HP 扣除且结果为 Taken 的命中才可回 Focus，判断见 §4.1。

| 符文 / 兼容来源 | HeroRuneData / ActionData GUID | Focus | 原 Duration / A / R / 霸体（Q） | 伤害学校、修饰与轨道（Q） |
| --- | --- | ---: | --- | --- |
| `chargeStrike` / 血锈直剑 | `2831857259389369472 / 2850007405527742631` | 100 | 109226 / 49152 / 56797 / 65536 | Physical 9，Compounding delta 196608，额外 P 65536，Kickback 131072，Sub0 [57747,74274) |
| `fireDash` / 血锈直剑 | `282563936940270555 / 1591008568901619122` | 100 | 109226 / 49152 / 56797 / 65536 | Heat 4，delta 163840，额外 P 131072，Kickback 131072，Sub0 [49152,56797) |
| `breakerThrust` / 碎阳巨剑 | `4036179364219279753 / 1053255283706221834` | 50 | 123424 / 43690 / 61166 / 65536 | Physical 9，delta 65536，额外 P 65536，Kickback 131072，Sub0 [36044,88473)，击倒 |
| `fireSlam` / 碎阳巨剑 | `4061366242536873511 / 3303620357872515269` | 100 | 251221 / 63351 / 145271 / 131072 | Heat 4，delta 65536，额外 P 65536，Kickback 131072，Sub0 [63351,85196)、Sub1 [86486,145271)，任一轨击倒 |
| `return` / 实用 | `448234635234904088 / 1056422177069690553` | 0 D04 | 316629 / 0 / 0 / 0 | 原费用列表为空。原退出相关 ID42 [160425,192050]、ID43 [160563,190054]、ID4 [264328,354986]。四段绑定 §6.5 |
| `heal` / 实用 | `4384702748080131279 / 2452854199486692768` | 0 D04 | 76458 / 13107 / 17476 / 0 | 原费用列表为空。锚点 Q(54613)≈0.833328 s，直接治疗 Q(2621440)=40 HP，经 Healing。精确覆盖键 6 |

前四枚的 Focus 费用原整数为 6553600 / 6553600 / 3276800 / 6553600。四枚战斗符文的 BaseDamage、DamagePercentageModifier、FocusGainOnHitPercentageModifier 和 BaseStaggerOffset 均 0。原打断窗保留作资产审计。阶段 4 的简化取消与费用契约见 §4.2、§5.2。

| 符文 | 原窗口 ID / Mask [起,止]（Q） | 原 RmCurve 键数及起始至末端趋势 |
| --- | --- | --- |
| chargeStrike、fireDash | 4/10 [78643,109226]、4/240 [57890,109226]、2/-1 [78643,109226]、10/-1 [0,109226] | 各 101 键。Z 起 0，中 397326 / t=54600，末 444972 / t=109200 |
| breakerThrust | 10/-1 [21845,123426]、6/-1 [67720,123426]、4/-1 [70997,123426]、2/-1 [88473,123426] | 103 键。Z 起 0，中 67247 / t=55692，末 53855 / t=111384 |
| fireSlam | 4/-1 [184593,251221]、2/-1 [197700,251221]、10/-1 [122333,251221] | 231 键。Z 起 0，中 266321 / t=125580，末 206808 / t=251160 |
| heal | 2/4/6 的 -1 窗均 [85196,112503]、10/-1 [54613,76458]、43/0 [54613,76458] | 71 键。Z 起 0，中 73285 / t=38220，末 52906 / t=76440。单机施法固定足点 |

### 2.6 学校、异常与虚血

| 学校（原枚举） | 生效护甲 | 相关异常 |
| --- | --- | --- |
| Physical=9 / Bleed=1 | Armor 与 PhysicalArmor 合并 | 可触发 Frost 碎冰。Bleed 学校保留取值，阶段 4 没有出血槽 |
| Heat=4 | `GetStat(FireArmor)`，合并 Armor、ElementalArmor 与 FireArmor | Burn，且可触发 Infection 易燃 |
| Cold=5 | `GetStat(IceArmor)`，合并 Armor、ElementalArmor 与 IceArmor | Frost |
| Electric=6 | `GetStat(LightningArmor)`，合并 Armor、ElementalArmor 与 LightningArmor | Shock，且可引爆已有 Burn |
| Plague=7 | `GetStat(PlagueArmor)`，合并 Armor、ElementalArmor 与 PlagueArmor | Infection |
| None=0 | 无学校护甲 | 队列纯反应或明确无学校伤害 |

| 类型 | 原阈值 / 积蓄延迟 / 主阶段速率（Q） | 原激活速率（Q）及活跃时重积蓄 | 原载荷与 Stage4 取值 |
| --- | --- | --- | --- |
| Burn=0 | 26214 / 196608 / 6553 | 13107，允许。激活延迟 0 | 1 s DOT，积蓄时端值 Q(655)→Q(2621)，满槽 Q(3277)。雷击引爆并清槽，原清除 -Q(6553600)。D05 单机脉冲见下表 |
| Frost=1 | 32768 / 196608 / 6553 | 13107，忽略。激活延迟 0 | SlowDown +Q(6553600)，ElementalDamageTaken 加算 Q(-32768)，StaggerTaken 乘算增量 Q(-65536)，Immobilized=128。物理/流血触发半径 Q(262144)=4 的碎冰，原乘数 1。FrostGrace 原刷新间隔 Q(6554)、持续 Q(1966080)=30 |
| Shock=2 | 26214 / 196608 / 6554 | 65536，忽略。激活延迟 0 | 级联原偏移 Y=Q(393216)=6，1 支 / 1 实例、半径和持续各 1、延迟 0。阶段 4 保留单次脉冲 |
| Infection=3 | 32768 / 196608 / 6553 | 3277，允许。激活延迟 0 | Healing 按积蓄端值 Q(-3276)→Q(-19660)，激活 Q(-32768)。受 Heat 刷新 FireDamageTaken Q(16384)=+25%，Q(983040)=15 s |
| 实槽阈值 | 复核 `ExpectedHealth×GetStat(BuildupThresholdCoefficient, thresholdCoefficient)` | 拍板标称系数 .40/.50/.40/.50 | 100 HP 标尺依序 40/50/40/50。Q 速率直接使用本表原整数 |

| 来源 | 额外抗性、级联与虚血参数 |
| --- | --- |
| 单机·拟定 D05 | 元素直伤原始积蓄 = 攻方伤害抗性前的最终裸伤 × 1.00。积蓄抗性用加算后的 0–1，格挡积蓄系数 0。Burst 继承父来源，Burn/Electric 引爆 2 m、基伤 6% ExpectedHealth，Frost 碎冰 4 m、5%，Shock 1 m、8%。百分比以每个实际目标为基数 |
| 单机·拟定 D05 | FrostGrace 生效时 FrostBuildupResistance +1，最多一个活动计时器。级联一层，同次触发每个目标一笔、最多四个目标，按距中心平方与 StableId 排序。Shock 中心是被激活受方，原 Y=6 为表现偏移 |
| 原 / 复核 / 单机·拍板 | `HealthRally` 入账为 `AmountTaken×HealthRally`，空装 0，solaceRing 0.40。`ExtinctionRateOverTimeCurve` 原 Q 键 (65536,0)→(262144,0)→(327680,13107)→(393216,65536)，单机标称 fraction 为 (1,0)→(4,0)→(5,0.2)→(6,1)。兑现系数原 Q(2621)，单机标称 0.04。LifestealCoefficient 原 Q(13107) 独立，阶段 4 无该结算 |
| 单机·拟定 D06 | 虚血衰减固定 60 Hz，保留余步，规格见 §4.5。复活、休息和死亡清虚血。HUD 以缺失生命区间截断显示，台账余额按入账公式存储 |

### 2.7 背包与消耗品

| 物品 / 原 GUID | 动作 / 原 GUID | 总时长与生效 Q | 原载荷 | 单机移动与提交 |
| --- | --- | --- | --- | --- |
| `mushroomSoup` `1105444068888595260` | `genericCookedFoodEatData` `1488528741805633815` | 133988 / 70997（≈1.083） | 直接治疗 Q(4587520)=70 HP，原四份初装 | 食物通道。允许移动，×0.65 |
| `rancidMeatJerky` `8413964534772711` | 同食物动作 | 133988 / 70997 | HealthRegen +Q(131072)=2 HP/s、Q(655360)=10 s | 食物通道。允许移动，×0.65 |
| `smallVialOfFocus` `3723253211931617654` | `consumeVialOfFocusAction` `4424309050214935688` | 196608 / 69905 | 原 FocusGain Percentage Q(6553/13107/19660) 三档。拍板固定 +20% / 180 s（Q(11796480)） | 物品通道。允许移动，×0.65 |
| `flamescaleOil` `3500315572454028651` | `oilFlameApplyActionData` `4095698400473238499` | 109226 / 45875（≈0.700） | WeaponOil=1，RemoveOnDeath=1，Heat=4，FireDamage Percentage 原 Q(13107) / Q(3932160)=60 s，拍板 +20% | 物品通道。AllowMovement=false |
| `concussiveBomb` `1048477527323084533` | `bombAimThrowData` `3404310439337815317` | 162805 / 100487（≈1.533，事件 1） | `concussiveBombProjectileData` `1129826760721954915`，初速 Q(1310720)=20，寿命 Q(196608)=3，重力 Q(2621440)=40，爆径为半径 Q(131072)=2 m | Aim 速度上限 Q(655360)=10，Throw 为 0。D08 按 §5.1 锁方向释放 |

五件原堆叠上限均 99，食品/焦点药/火油原回复倍率 Q(32768)=0.5。D07 单机对五件均用 0.50，FoodOnCooldown 共用 8 模拟秒/1 次，食品快捷格 1、道具快捷格 3、背包 24 格，初装汤 4、肉干 2、药 2、油 2、炸弹 3、箭 24。恢复/增益效果仅在锚点生效，帽值见 §3.1。

### 2.8 交互、三类工具与资源点

| 样板 / 原 GUID | 检测形状与全锥角（Q） | 独立锚点和参数 |
| --- | --- | --- |
| `smallChestData` `1419899727325947293` | Box 半尺寸 Q(65536,32768,98304)，全锥角 Q(4307111) | Open `2173493875093083819` 进入/退出 Q(120149/32768)，Grab `4203726131430273645` 进入/退出 Q(57890/55705)。D09 清单为汤×2、箭×6，开箱锚为 Open EnterEnd，取物锚为 Grab EnterEnd |
| `cerimWhisperData` `1479905012100353295` | Sphere Q(98304)，角 Q(23592960)=360 | 冷却 Q(98304)=1.5，附近敌人门控 false、原距离 H/V 7/3。Activate `993443886435664276`、Interact `2737112896304659430` 均总长 Q(129979)，登记锚 Q(115780)。拍板休息回血回耐、清负面，复活清专注 |
| `dynamicCuttableTreeResourceData` `3319835514594988374` | Sphere Q(98304)，角 Q(5898240) | Axe=2，IgnoreNonToolDamage=false，原 HP Q(196608)=3、武器倍率 Q(131)。掉落 `generatedTreeResourceDrop` `744262182051946793` |
| `dynamicCopperOreResourceData` `227709213972051142` | Sphere Q(131072)，角 Q(3932160) | Pickaxe=3，IgnoreNonToolDamage=true。原 HP、倍率同树。掉落 `generatedOreResourceDrop` `4371613911986629154` |
| `dynamicDigSpotResourceData` `2560356024964030969` | Sphere Q(131072)，角 Q(5898240) | Shovel=4，IgnoreNonToolDamage=true。原 HP、倍率同树。掉落 `generatedItemDrop` `2871052376534478560` |

五个样板的原 InteractionPriority 均 0。互动后的禁冲刺 Q(32768)=0.5 s。D09 扫描调度每次 A、粗筛 3 m，查询等优先级稳定保留现焦点，离开后按场景 StableId 初选。拾取样板半径 1 m、360°、优先级 1，拾取锚 0.50 s、总长 1 s。D09 节点有效 HP 4（原 3×Q(87381) 取最近整数），标准一挥 2，节点耗尽各掉 1 份对应材料。

| 工具 / 原 GUID | 原动作 / GUID | FarmToolType | 原持续 / 命中 / 完美点（Q） | 使用 |
| --- | --- | ---: | --- | --- |
| `copperWoodcuttersAxe` `3384353366787423874` | `axeToolUseActionAData` `2437575754586532913` | 2 | 162747 / 62259 / 62259 | OneShot，锁交互点，D09 起手 5 SP |
| `copperPickaxe` `3809816377762620217` | `pickaxeToolUseAData` `3968194177673414694` | 3 | 163840 / 64443 / 64364 | OneShot，锁交互点，D09 起手 5 SP |
| `copperShovel` `4035307286508899593` | `shovelToolUseBData` `961129547229460709` | 4 | 177020 / 169301 / 68812 | OneShot，锁交互点，D09 起手 5 SP |

原 `DamageDealtPerHit=Q(131072)=2`，用普通 DamageActionTime 交付。矿镐另有 finisher 原 Q(163840/40457)，本项目两挥复用同一动作，PerfectHit 原值仅存证（D09）。

### 2.9 爬边、梯子与移动平台

| 来源 | 参数 | 值 |
| --- | --- | --- |
| 原 / 单机·拍板 | Edge Min/MaxHeight、MaxDistance、ForwardAngleThreshold、MinimalClearance、AutoHeight | Q(19660/163840/65536/3276800/65536/53084)，运行含端点用 0.30/2.50/1.0/50/1.0/0.81 |
| 原 / 复核 | Edge 动作采样 | 三个 IdealHeight 为 Q(32768/65536/131072) 即 0.5/1/2。同距取较低档（D10），巨剑选中 1 m 后覆写动作/片，不改变匹配高度 |
| 原 | 爬边 0.5 / 1 / 2 / 巨剑 1 m | Duration Q(29928/98304/115780/96119)，InterruptibleTime Q(22937/45875/77550/27306)，垂升段末 Q(13107/24029/45875/25122)，Rotation Q(47185920)=720，前冲倍率 1，原平衡木倍率 0.5 |
| 原 | 梯子门槛、挂距 | 交互 Q(3932160)=60°、踢下 Q(5242880)=80°、入口高差 Q(16384)=0.25、离梯 Q(45875)≈0.70 |
| 原 / 单机·拍板 | 梯子爬速、加速度、滑降 | ClimbSpeedMultiplier Q(58982)、ClimbingAccelerationSpeed Q(458752)=7。加速上爬拍板 ×1.35（原 Q(88473)）。滑降最大 Q(393216)=6、加速度 Q(1310720)=20 |
| 原 | 梯子对齐与资源 | 顶/底接近速度 Q(262144)=4，踢梯转向 Q(23592960)=360，回复倍率 0 |
| 单机·拟定 D10 | 攀爬意图 | 左摇杆/键控前向输入门槛 0.50，松脚步相位阈值 0.50，脚距实测误差 ≤0.02 m。常规与加速共享清根爬升，慢下爬片正播，运行曲线见 §5.4 |
| 原 / 复核 | 平台类型 | Playable PingPong=5、AutomaticLooping=3，绕 Y 的循环/往返支持平移混合。原旋转循环枚举 AutomaticLooping360=4，对照输入独立的 yaw 路径 |
| 单机·拟定 D11 | 平台白模行程 | PingPong 单程 4 m / 2 s，Loop 矩形闭环 4×3 m / 8 s，旋转周期 4 s（360°），允许嵌套。离台速度最多继承本步平面和有符号 Y 速度各一份，公式 §5.5 |

### 2.10 运行选项与附加预算

| 来源 | 参数 | 运行值 |
| --- | --- | --- |
| 单机·拟定 D03/D04 | 巨剑普通 / 直出 / 蓄力伤害倍率、额外 P | 1 / 1.25 / 1.50，额外 P 0 / 0.50 / 1。Kickback 1 / 1 / 1.5，起手冻结 0.50 s，最优距 0.25 m。武器符文最优距 0.25 m，实用符文 0 费 |
| 单机·拟定 D03/D08 | 弓与投掷逻辑出点、采样频率 | 足点上方 1.35 m、前方 0.35 m。弹道最大扫掠子步 1/120 s。Arrow 48 格、Bomb 16 格，炸弹半径 0.12 m、45°、Physical 25、P=3、Kickback=1、击倒。最长 Aim 1.25 s，最短 19/60 s |
| 单机·拟定 D06/D07 | Modifier、生效点与食物 | Duration 钳 600 s。Rally 固定 60 Hz。食物/药当帧移动倍率 0.65，油/Throw=0，五件耐力回复倍率 0.50 |
| 单机·拟定 D09 | 感知、背包满与工具 | 粗筛 3 m、视线起高 0.90 m，掉落抓取 1 m/360°。工具 5 SP，冻结 0.50 s。缺包分配失败完整回滚待提交状态 |
| 单机·拟定 D10/D11 | 梯子与冻结/平台保护 | 梯档 0.28 m，每爬步循环两档。0.60 s 部署踢梯，登攀 0 SP。平台小步 ≤1e-5 s 无速度交接，稳定位置误差 0.02 m。碎裂表现 0.35 s（D13） |
| 单机·拟定 D12/D14 | Action 预算与场景容量 | 请求 TTL 沿封版 0.25 s。输入队列保留 32 个沿，资源与世界池、伤害预算见 §8.2 |

## 第 3 章　属性、装备、静态表现与短弓

### 3.1 五步重算、读取语义与资源同步

**原 / 复核**　每角色预分配定长 `StatValue[]`。唯一的重算闸门为 `IsDirty`。初始化、穿脱、有效主/副手切换或隐藏变化、属性底表实例替换、活跃 Modifier 增删/取阶变化标脏。读取脏快照时同步重算，同一批变更在读取前只重算一次。有效快照提交前禁止发事件。公布回调如标脏，由下一次读取发起下一笔提交，禁止在同一通知递归写装备。

1. 所有槽复位为 `(0,1,1)`，清转换累计值为 0。
2. 按 `StatType` 下标填角色基础 Flat 增量与倍率修饰，cap 与回复倍率的默认单位值在 `StatClass` 查询时注入。阶段 4 无升级/加点层。
3. 以 §3.2 顺序汇总穿戴物和戒指。StatValue 合并时加算项扣回对方单位元，`Percentage += other.Percentage - 1`，独立倍率直接相乘。StatModification 为增量，`Base += flat`、`Percentage += additive`、`CompoundingPercentage *= (1+compoundingDelta)`。
4. 按 Modifier 稳定序（定义 ID、添加序号）累加活跃词缀，实例时长按 §4.4。火油的伤害输出见 §4.3 的 FireDamage 通道。
5. 对有效转换来源 OR，严格等于 `MaxHealth_MaxFocus` 时，在读取的映射处将 `MaxHealth↔MaxFocus`、`HealthCap↔FocusCap` 配对交换。原缓存不物理换位。其它 StatType 原样读取，双来源的相同标志仍只换一次。无转换的常规来源提交零值，保留带 `None=1` 的组合夹具供严格相等断言。

**StatClass 默认底值与依赖父项**　每个 `StatType` 有一条只读 `StatClass` 规则。表中列出读取时应合并的全部父项，含传递项。角色基础、装备与修饰器提供各项自己的缓存增量，`StatClass` 默认底值只在发起查询时应用一次。

| StatType | 默认底值 | 依赖父项（含传递项） |
| --- | ---: | --- |
| `HealthCap`、`StaminaCap`、`FocusCap`、`RunSPRecoveryMulti`、`MovementSpeed`、`Healing`、`FocusGain`、`OverallDamageDealt`、`FireDamageOverTime`、`DamageTaken`、`StaggerTaken` | 1 | 无 |
| `PhysicalDamageTaken`、`ElementalDamageTaken`、`BleedDamageTaken` | 1 | `DamageTaken` |
| `FireDamageTaken`、`IceDamageTaken`、`LightningDamageTaken`、`PlagueDamageTaken` | 1 | `DamageTaken`、`ElementalDamageTaken` |
| `BuildupThresholdCoefficient`、`BuildupDealt`、`BuildupRecoveryRate` | 1 | 无 |
| `BurnBuildupDealt`、`FrostBuildupDealt`、`ShockBuildupDealt`、`InfectionBuildupDealt` | 1 | `BuildupDealt` |
| `BurnBuildupRecoveryRate`、`FrostBuildupRecoveryRate`、`ShockBuildupRecoveryRate`、`InfectionBuildupRecoveryRate` | 1 | `BuildupRecoveryRate` |
| `MaxHealth`、`HealthRegen`、`HealthDrain`、`HealthRally`、`MaxStamina`、`StaminaRegen`、`MaxFocus`、`FocusRegen`、`FocusDrain`、`FocusGainOnHit` | 0 | 无 |
| `EquipmentLoad`、`EquippedWeight`、`SlowDown`、`Armor`、`ShieldArmor`、`PoiseDefense`、`StaminaCost`、`BuildupResistance` | 0 | 无 |
| `PhysicalArmor`、`ElementalArmor` | 0 | `Armor` |
| `FireArmor`、`IceArmor`、`LightningArmor`、`PlagueArmor` | 0 | `Armor`、`ElementalArmor` |
| `ActionStaminaCost`、`RunStaminaCost` | 0 | `StaminaCost` |
| `AttackStaminaCost` | 0 | `StaminaCost`、`ActionStaminaCost` |
| `Damage` | 0 | `OverallDamageDealt` |
| `AttackDamage`、`RuneDamage` | 0 | `OverallDamageDealt`、`Damage` |
| `NormalAttackDamage`、`ChargedAttackDamage` | 0 | `OverallDamageDealt`、`Damage`、`AttackDamage` |
| `FireDamage`、`IceDamage`、`LightningDamage`、`PlagueDamage` | 0 | 无。按 §4.3 与本次直伤类别的缓存值合并 |
| `BurnBuildupResistance`、`FrostBuildupResistance`、`ShockBuildupResistance`、`InfectionBuildupResistance` | 0 | `BuildupResistance` |

`GetStat(type)` 以所查询 `StatClass` 的默认底值初始化 `StatValue.Base`。`GetStat(type, baseValue)` 以调用方给出的 `baseValue` **替代**该默认底值。两者均以 `Percentage=1`、`CompoundingPercentage=1` 起算，将转换后的自身缓存值和表列父项的缓存值各合并一次，再求 `Final` 并应用该属性的钳制。父项只贡献缓存值。`ExpectedHealth/ExpectedDamage` 继续读取独立的平衡标尺。

**单机·拟定 D01**　Health/Stamina/Focus cap 夹 [0,1]，Health 的有效上限为 `max(1,MaxHealth×HealthCap)`，Stamina 的有效上限为 `max(0,MaxStamina×StaminaCap)`，MaxFocus 下限 0，Focus 的 Max 先用 `floor(MaxFocus+0.5)` 取整数，再乘 cap。护甲、Healing、费用与输入倍率取非负，BuildupResistance 夹 [0,1]。SlowDown 用 §4.4 的专用公式，超载比保留 +∞。结算者读实际资源当前/有效上限，属性重算最多钳当前余额一次，涨上限不注入当前量。常规属性变动不得因 cap 变化触发假死亡。Health 原 `BaseMaxHP` 输入使用原配置或实例值，阶段 4 Stats 只接一次该输入。Stamina 的 Stage4 底表或既有配置也只读一份。用 H/F 原底值 100/120、cap 0.80/0.50 验证戴戒前上限 80/60、戴戒后 60/80。

### 3.2 装备槽事务、负载与隐藏

**单机·拍板 / 复核**　主、副槽各从自己的当前索引开始向后模 3，包含空格且互不修改对方索引。有效左手按 `LeftHandHiddenByRightHand_92759840.c` 判定。左手 `QuiverType!=0` 时仅 `RightHand.WeaponType==26` 显示。其它左手在右手 HandType 2 或 5 时隐去槽当前物品。隐藏同时撤销盾的格挡/弹反、火把动作/点光源。回到 HandType 1 或空右手时恢复已选物件，旧举盾/举火把持有资格须释放并重新按下。箭袋分支为数据契约，阶段 4 样板只有箭库存。

**单机·拟定 D02**　`ExtractEquipmentStats` 按右手当前、有效左手当前、头、胸、腿、手、戒指 1→3 的顺序提取。备用手槽、被遮蔽左手、工具和背包重量均不计。武器基础伤害、P 与费用来自其定义，通过 Stat 查询叠加一次，不能写入属性后再当入参叠加。空主手取消绑定攻击和武器符文。防具和戒指叠加 Flat 与词缀，戒指按 ItemId 去重，唯一装备自身只持一件跨类型不混槽。换装、移除和索引变更均为单次事务，校验有效槽、持有数量、死亡、动作占用和当前武器版本。落下的槽位只归还到可用存储，满包时事务无变化。初装见 §8.2。

切换的提交点在 A 的普通请求仲裁前。没有活跃主动作且实接地时提交，同帧双切按主手再副手处理，在同一发布前计算最终有效左右手。把装备换出的物品完整归还或交换，支持将一件已持有装备在合法槽间换位，整笔失败时槽和重量版本均不变。输入在受理窗之外给 HUD 拒绝原因，不推迟到未来自行切换。成功递增 `LoadoutVersion`，立即清旧武器、旧符文、旧防具派生请求，Dodge 只按负重重新判定。已启动的 Action 持有该执行期武器定义和烘焙轨快照。零步可采输入，正步才提交变更。默认接线与测试注入见 §5.2。

Stats 发布完毕后，Equipment 读 `EquippedWeight` 与 `EquipmentLoad`，计算 `LoadRatio` 与档位，用既有 `Character.SetWeightClassOverride(WeightClass)` 的内部路径更新缓存并用 `ActionConfig.GetWeightProfile(WeightClass)` 应用移动/耐力倍率。Equipment 拥有角色的生产档位，既有外部训练覆盖仅作用无 Equipment 的旧角色。Stage4 白模的覆盖通过换装与临时属性样本完成。清理 `DiscardOldWeightRequest()` 时保留仍匹配的新档位请求。翻滚定向、派生窗口、距离、无敌窗与取消语义保留阶段 2 封版。

Encumbered 在普通翻滚、派生以及 `SubmitAttack()` 的 Run 路由入口和启动点双重校验。已重装导致新运行请求失效时，当前普通输入重新解析为 Normal，队列里先前已记录的 Run 请求丢弃。其它路由与既有耐力、冲刺门控一致。

### 3.3 事件驱动模型、盾与火把

`CharacterModelComponent` 初始化时缓存武器视图与骨架 Socket，每个装备/工具一份呈现实例。`EquipmentChanged` 发布已提交快照，`ToolVisualChanged` 携带工具、执行号和显示状态，`TorchRaisedChanged` 携带有效举起状态。模型订阅后重放快照，切换只改子节点的 active/本地 pose，死亡、动作终止与复位立即收回临时覆盖。工具使用时暂隐手部战斗模型并挂 ToolSocket，收尾后重新读取当前装备。`CharacterCombatComponent` 按同一版本同步缓存当前 Weapon/Shield 与预绑定逻辑 Hitbox。Hitbox 使用逻辑数据和烘焙刀轨，视觉开关不改变判定缓冲。

**复核**　`UpdateTorch_92995248.c` 只做耐久，本阶段采用 `UpdateOffHandFunction / HandleOffHandCommandOn` 的通路。`BlockAction` 对火把共享轻盾举起时序、移动规则与恢复倍率，持有时使用 `torchLift`/`torchLiftIdle`。火把保持 `Shield==null`，防御快照不把火把计作盾，短放和专用 Parry 均不触发弹反。副手攻击走 `OffhandAttack` 请求和同一缓存的 `AttackAction`，响应该专用键的有效按下沿，A→B 跟随合法连段窗，超窗回 A。火把隐藏、未装备、换武器过期或非地面禁止起动。举起中取消交给副手攻击时先撤灯，攻击结束须重新按持以举起。 [副手结论与源标识](../Logs/Stage4-OriginalEvidence.md#火把盾弓的手别与动作)

### 3.4 碎阳巨剑动作解析与既有近战衔接

每次按下仍按 §2/3 的 `SubmitAttack` 路由选择和执行号判定。普通取 A3–E3，轻垫步取 D/F/H，地面冲刺也取 D/F/H，任一合法滚后取 B2/B1/C1。各路线只有最后一招标记 `IsComboEnd`。同一实际出招只扣 `GetStat(AttackStaminaCost,20.25)`，依赖 ActionStaminaCost，含 agilityRing 时为 `20.25×(1+Q(-13107))`。Windup 沿用阶段 3 的 PressId、同号交付与一次费用。操作上限 `W=min(Duration,Action 段长)`，11 前松手锁存，`[11,12)` 交付普通，`[12,W)` 松手或抵达 W 交付蓄力。终止时刻半开窗，最终到 W 的自动交付执行一次。RetimingFrames 作为原片取证字段，运行逻辑使用表列秒轴与独立均匀展示对时。

**单机·拟定 D03**　阶段 A/R 分段直接读原 A/R。命中由轨的两窗交集，命中与程序后摇分别以首个交集起点 `a` 和最晚交集终点 `b` 计算。原 2/4/10 保存但不覆盖阶段 3 程序化公式，RTTM 与目标停距沿阶段 3 §3.2–3.4。直出 D/F/H 与 Quickstep 路线使用阶段 3 的 Run RTTM 预算。追击从实测 `RmCurve` 分段线性取差并以当前逻辑朝向变换局部 x/z，先做既有停距与静态阻挡裁剪。Windup 的负 Z 回摆保留曲线，零或极小步使用既有保护。曲线末键以后保持末值。动作一般最优距 0.25 m。普通/直出/蓄力的伤害 Compounding delta 为 0 / 0.25 / 0.50、额外 P 0 / 0.50 / 1、Kickback 1 / 1 / 1.5，继承可弹反且不强破盾。每条 SubDamageId 使用其快照数据独立提交，D3 普通/蓄力、E3 普通和 H 的双轨间隙无命中。 [既有近战实现](Stage3_Combat_Spec.md#第-3-章逐模块逻辑与公式规格)

### 3.5 弓瞄准、蓄力及场景投射物

**D03 / D08**　Attack 在弓上发快射，当前快射过其释放点 +0.10 s 后的第二个合法新按压进入续射，后续重新起手取 quickshot。按住 Aim 进入 `BowAimAction`，使用硬锁点，其次右摇杆或鼠标在射手胸水平平面的方向，其次最后非零瞄准方向和本体前向。瞄准的目标 yaw 与当前 yaw 依序按两个 Q 平滑时常取 `1-exp(-dt/τ)`、用最短角差，并将当前角预算钳至 `1500×dt`，提交给 Rotation 的动作朝向。屏幕射线与瞄准平面平行时回退最后方向。右手箭口高度以 `footY+1.35` 作为逻辑出生点，沿当前瞄准方向前送 0.35 m，先查询到箭口的遮挡。有效锁定时俯仰取目标点，非锁定用水平。展示由同号 Aim/Windup/Release 观察状态驱动。

Aim 持有并有正动作步时累计 Windup，时间 `t` 的蓄力值 `c=clamp01(3×max(0,t-(W-1/3)))`，`W=Q(141994)`，到 W 硬设为 1。松 Aim 开始本次释放，`t<W` 选普通，否则蓄满。普通/满蓄子段分别在 Q(21846)/Q(26871) 跨点发箭一次，逻辑段长 Q(87381)/Q(80827)。按攻击键不生成第二支。零正步锁存松键并在下一正步处理。保持原移动绝对上限，不以视觉根运动推人。动作被取消且未发射时归还池租约和箭预留，已发出的箭继续飞行，不随武器切换和源角色死亡撤销。按 §4.3 校验生命代次，源实体注销或复位时回收该代次投射物。

箭与炸弹共用场景池。`ProjectileSystem` 初始化分配 48 支箭和 16 枚炸弹、各自独立租约环。Do/Commit 分离，先占一格和必要耗材，在锚点确认后生成，失败立即撤销未提交的两笔预留。池满给 HUD，资源不扣。提交顺序为检查租约与耗材、同一主线程事务确认两者、最后发送库存和池事件。所有命中通过队列及 Hurtbox 表。世界步用 rawDt，生效点在 A 切片，出生首帧从其对应 raw 帧内偏移推进余量。`p(t)=p0+v0×t+g×t²/2`，以 ≤1/120 s 的子段用固定缓冲 SphereCast 主动扫掠。排序按接触时刻、静态遮挡优先、实体 StableId、收击部位 ID。箭遇第一个有效敌对受击盒或障碍即回收，禁止穿墙。自身与友方受击盒跳过。炸弹的路径和爆炸见 §5.1。清场、禁用、代次切换释放池的实例与预留，并清零所有临时状态，池槽标记序号防晚到释放覆盖新租约。

## 第 4 章　专注、符文、元素异常、修饰器与虚血

### 4.1 专注唯一权威与事务

`CharacterFocusComponent` 拥有 `CurrentFocus`、有效上限、预扣校验和 `FocusChanged(current,max)`。每个正 `simDt` 积分 `(FocusRegen-FocusDrain)×simDt`，按修饰器到期切片并钳 [0,max]。消耗与恢复只通过 Focus。新角色与 `ResetCharacter()` 后为 0，普通低语休息保留当前量。测试补给用 `AddFocus(MaxFocus)` 正常钳位。零花费可开始，负值或非有限请求拒绝，付费门槛比较当前值 `>= cost`。

**复核**　`FocusSystem.OnDamageResolved_96329824.c` 的 `Taken` 在现有队列映射为 `DamageResult.Outcome.Hit`。只对有有效攻方代次、`target.Faction==Faction.Enemy`且敌对的有效命中记账。受方是否因本笔而死不影响记账。没有攻击代理、格挡、无敌、弹反、回弹载荷均零命中专注。通过后，若 `Flags & (Continuous|SpecialAttack)` 非零并且没有 `EnforceFocusGain`，记 0。其余取 `GetStat(FocusGain, GetStat(FocusGainOnHit, hit.FocusOnHitBase))`，按本笔分开提交。`FocusGainOnHit` 无依赖父项，`FocusGain` 只在外层求值一次，药水增益也只应用一次。既有命中去重只挡同轨同角色重复接触，两个目标或两个有效 SubId 各得一笔。带药水的双靶各回 12，合计 24。单位回 10 取自该执行期攻击源的定义快照，抵达时的全局 Focus 增益按当前属性读取。Focus 消耗用正向需求与有效余额比较，扣费信号不参与伤害回专注。

订阅 `Combat.ParrySucceeded`，仅确认本角色作 Defender 的成功号，按唯一 `(LifeGeneration,ExecutionId)` 固定加 50，读取 `BaseFocusReward` 只用于兼容旧监听者。空闲自然增长缺省 0。资源事件在同步更新后发布，期间 HUD 只读，不触发换装/资源操作。

### 4.2 六枚符文的请求、费用与退出

`CharacterRuneComponent` 固定两武器槽、两实用槽。读当前有效右手时，直剑槽 0/1 为 chargeStrike/fireDash，巨剑为 breakerThrust/fireSlam，短弓与空手无武器符文。实用槽为 return/heal。请求保存符文定义、方向、有效武器版本与关卡内低语登记 ID。武器符文只要请求版本不匹配就丢弃，实用符文不依赖武器版本。准入还须正输入、实接地、角色存活、登记点存在或战斗方向有效，并通过 Focus 校验。落点胶囊在提交时再验。被中断、排队或准入失败遵守下面的费用规则。

**单机·拟定 D04**　资源支付在缓存的 `CastRuneAction` 真正启动前原子确认一次，紧邻既有 Stamina 启动费/序号事务，符文扣 Focus、起手 0 SP。先进行所有可失败校验，随后取消旧动作、提交费用和递增执行号。排队、资源不足、无登记点、死亡等拒绝不扣。开演后中断费用保留。无额外冷却。前四枚以 §2.5 的绝对轨切片，走逻辑刀轨和 P/Kickback，保持原 A/R、霸体与原 `RmCurve` 的 XZ 取差。四个符文的 DamageCompoundingPercentageModifier 按增量解释，分别为 ×4 / ×3.5 / ×2 / ×2。伤害学校由符文定义固定，油只改普通近战。四个符文请求均置 `SpecialAttack`，既有无敌/弹反和敌我顺序生效。武器符文使用该武器的基础削韧加表列偏移，普通追击最优距 0.25 m，冻结移动键控，根场景位移由 Motor 提交。

`heal` 到 Q(54613) 只执行一次 `Heal(GetStat(Healing,40))`，保留 HP 上限。`return` 的 Start 从 0 到 1.50 s，Loop 持续至 Q(160563)≈2.45 s 的未中断提交点，Success 逻辑末点 Q(316629)。提交前重验最近登记点的有效场景、代次和落脚胶囊净空。有效时在 Manager 边界排入既有 Motor Teleport，清入队意图且保留同一 Return 执行的 Success 段，保留 HP、SP、Focus、异常及虚血。登记点在施法期间失效或施法被非致命打断时，取消传送并进入 0.50 s 的精确 Fail 段。普通取消直接同号进 Fail，受击强切先进入既有受击动作，同时将旧号的 Fail 单次交给表现过渡层，过渡权重 1→0、上身表现锁定 0.50 s，受击判定和 Motor 已归新执行号。死亡、复位取消该表现令牌。已提交的传送不会被之后的失败分支重复触发。 `return` 无登记点时显示 `NoWhisperRegistered`。 [符文源视图与时间轴](../Logs/Stage4-OriginalEvidence.md#武器与实用符文样板)

### 4.3 伤害学校、抗性与队列

`DamageRequest` 与 `DamageResult` 保持 readonly 值语义，旧构造、旧名称与枚举编号保留。新增完整签名见 §7。来源包括 `DamageSchool`、`DamageFlags`、`DamageDelivery` 和快照 `RpgStrikeSnapshot`。`HpSpent` 仍是 Health 实扣值，`AmountTaken=>HpSpent`。旧结算分支沿用原 EvaluateDamage。阶段 4 中 Stage4 攻方请求在入队时固化攻方武器/费用无关的伤害、学校、术式修饰、积蓄基量、回 Focus 基量、来向/出手位置、双方代次、帧内接触秒和轨号。目标防御窗与姿态仍用 A 末快照，目标属性（含本批即时写入效果）按排序逐载荷在 Flush 读取。

主载荷按既有 `(SampleTime,Attacker.StableId,ExecutionId,SubDamageId,Target.StableId)` 排序，异物环境命中走世界资源队列。存活目标、敌对、同调度器及双方代次的检查先于处理。攻方同代次的合法载荷在其死亡后仍可结算。再过无敌→弹反→格挡。普通近战/武器符文复用阶段 3 的双槽、盾、派生、角度和顿帧。箭可被原角度格挡，仍记该盾 SP。因箭不回传近战反震且 Arrows 不可弹反，远程没有近战弹刀。炸弹爆炸按无敌门控、无盾、不可弹反，仍按 P 和 Knockdown 选反应。周期伤害和异常级联不触发护盾、弹反、闪避无敌、削韧、追加顿帧、子级联或积蓄。只在活着且代次匹配的已登记受方身上结算。既有反向载荷继续只处理原来的韧性与反应。

**单机·拟定 D05**　直伤的抗性前伤害 `raw = max(0,(WeaponBaseDamage+Flat)×PAdd×PMul×(1+MoveCompoundingMod))`。普通攻击、蓄力攻击、武器符文分别以 `NormalAttackDamage`、`ChargedAttackDamage`、`RuneDamage` 为主项，其它直伤用 `Damage`。按 §3.1 合并主项及父项的缓存值，再合并本次学校伤害词缀的缓存值，从同一合成结果取 `Flat/PAdd/PMul`。油生效的普通近战将学校改为 Heat，合并 FireDamage 加算 +0.20，当前武器不符则排除，符文保留自身学校。护甲直接取 §2.6 对应学校的 `GetStat` 结果，再进入阶段 3 穿甲与分段抗性曲线。盾甲入 A 末快照，Stage4 用 `GetStat(ShieldArmor, definition.BaseShieldArmor)`。盾项 `rShield` 按既有 `clamp01(ArmorCurve(shieldArmor)+0.20)`。`v = raw×(1-rSchool)×(1-rShield)×TakenMultiplier`，`TakenMultiplier` 取学校对应的 `GetStat(*DamageTaken)` 非负结果，None 学校取 `GetStat(DamageTaken)`，其中 Frost -50% 只影响四元素。普通直伤保留 `v>0?max(1,v):0`，周期和级联不抬底。正向关闭 `BreaksBlock` 仅代表该载荷不主动破防，零耐破防仍按既有处理。

**积蓄和周期**　元素直伤正中时，`buildup = max(0,raw×sourceBuildupMultiplier×(1-resistance))`。sourceBuildupMultiplier 为通用加学派，抗性由目标通用与学派合并后夹 0–1。格挡、无敌、弹反、派生、周期、级联或 `AmountTaken==0` 不入槽。伤害与积蓄分别使用受伤倍率与积蓄抗性。Burn DOT 使用 `ExpectedHealth(target)×fraction×sourceFireDotMultiplier×(1-rFireArmor)×targetFireTakenMultiplier`，源 FireDamage 不重复放大基础 DOT，防御盾与 BuildupResistance 不参与该乘法。负乘数取零，先求 DOT 基量与源乘数，再应用学校护甲和受方乘数，最后由 HP 封顶。

每笔事件在 `DamageSystem` 依序执行。锁存受击前状态和可触发级联 → 扣耐/HP 与即刻死亡 → 受击虚血 → 受方仍活才触发旧状态级联并处理新积蓄/Modifier → 攻方同代次且仍活才兑现 HP 和 Focus→ 收集本笔反应。若攻方已死，已合法入队的伤害仍执行，资源无写入。没有该组件则跳过其资源事务。下次请求读取已提交的槽与新属性。Freeze lethal 以受击前 Frost 活跃状态和 `IsBoss` 决定，标志传入 Health 的扣 HP 事务，在发布 Died 前存入死亡表现状态。同一笔致死物理命中仍可按冻结死亡分支碎裂，不等普通倒地动画。此时只产生碎裂表现事件，不从尸体派发伤害级联。Boss 走常规 DeathAction。常规反应仍按 Flush 末稳定收口。

### 4.4 元素状态、通用修饰器与冻结乘速

**复核**　`GetThreshold_95638544.c` 与 `ApplyDelayedDrain_95639392.c` 确认阈值及延迟衰减。各槽用绝对量和当前 `RealThreshold`，储存 `Level`、积蓄源快照、最近入账计时、周期游标与是否激活。`RealThreshold = ExpectedHealth(target) × GetStat(BuildupThresholdCoefficient, base=Coefficient)`。当值 ≤0 时该槽清除。重算阈值导致槽满立即走一次激活，槽值保留绝对量并钳到新范围。先累加并钳至阈值，达到即激活、写载荷和激活段控制。不存在溢出继承。Burn/Infection 激活期可补槽到满，不重发进入事件。Frost/Shock 拒绝追加积蓄且不推迟排空。

积蓄阶段只有 `elapsedSinceAdd>=DrainDelay` 的子区间扣量，`decay=activeSeconds×RecoveryRate×RealThreshold`。跨延迟边界只扣边界之后的正步。例如 20/40 Burn，计时 2.98 s，本步 0.05 s，只扣 `0.03×Q(6553)×40`。激活后用激活速率与延迟。在积蓄、激活与清除边界切片，排空清积蓄源、相应 Modifier、周期余数和活跃标记。Burn 从每个阶段的开始每 1 s 结一笔，端点与归零重合时先清后结，周期不会遗留到下一次激活。Burn 每次周期按该时刻的槽量取当前的分数。Infection 积蓄 Healing 按 `Level/Threshold` 在两端线性插值，以当前归一量实时查询，同帧确定写入，空槽无减益。Shock 既无持续 DOT 也无速度下修。

**单机·拟定 D05**　Burn Active 遇 Electric 的非连续正生命伤害，先清 Burn，再排一次 Heat 脉冲。Frost Active 遇 Physical 或 Bleed 正生命伤害且存活时先清 Frost、保留 FrostGrace，再排一次 Cold 脉冲。Infection Active 遇 Heat 直接正生命伤害则刷新目标 +25% FireDamageTaken，后继同帧击可读取该加成。本笔自己不追溯。Shock 首次满槽排一道 Electric 脉冲到中心及半径内合法敌对目标。三个级联都使用同一次当前 A 选区或 Flush 固定角色快照，按 §2.6 半径/上限，目标必须存活、与源敌对并可通过静态遮挡校验。主载荷可派生的最大笔数为既有一个反震加四个级联目标。给次级载荷 `PayloadKind.StatusCascade`、`ParentSequence` 与 `SpecialAttack`，周期则独立在下次 Flush 前入队，标 `Continuous`。DOT/级联的施加者取该槽最近的一次合法积蓄来源或本次触发者（Burn/Frost 取当前触发伤害攻方，Shock 取触发累满的攻方）。死亡时按代次规则持有。施加者注销或换代后余额仍按现值衰减，该来源的未来伤害不入队。队列设 §8.2 容量，保留 `FlushLimit` 报错与中止机制，派生不再次派生。

**Modifier**　`ModifierDefinition` 为只读，实例键 `(definitionId,sourceItem/zero)`。`RefreshDuration` 取新定义整时长，`AddDuration` 取 `remaining+duration`，统一钳 600 s（D06）。同键刷新不增加实例数，保持原序号。同互斥组先替换再发布脏标记，油组全角色至多一份，绑定已选直剑/巨剑的 ItemId。切换时还在计时，只给匹配武器生效。所用输入条件在提交锚点复核。Frost 进入当步施加 FrostGrace，再每 Q(6554) 刷新，停止冻结后从最后一次刷新起保留 30 s。D06 油、肉干、专注药、FrostGrace、Infection 易燃均 `RemoveOnDeath`。死亡立即移除这些及所有异常，刷新属性。Rest 仅清负面槽、负面计时 Modifier 以及 FrostGrace，保留正面药、油和肉干。Reset 清全部运行修饰器，装备常驻词缀从装备重新重建。时长到期在同一步重算，负面、Key 变化不清其它来源。

**复核**　`TimeScaleMulti_96423104.c`、`UpdateFrostBuildupDamage_95653552.c` 与 `SkipDeathReactionWhenFrozen_94429856.c` 对应速率、激活与冻结死亡。`TimeScaleMulti = Has(Immobilized) ? Epsilon : Max(Epsilon, 1-GetStat(SlowDown)×0.01)`。Frost 激活 +100 SlowDown，同步清即时自主移动速度、滑动意图与当前动作残留主动位移，保留重力/外部平台位姿。以下三个接点是唯一乘速通路。

1. Movement 的持续键 `StatusMovementKey` 乘状态速率，释放只移除这一个键。负重、活跃 UseItem 的当帧键、绝对速度上限与状态速率独立。Rotation 的主动 yaw 预算用同一正动作步，冻结不强拽朝向。
2. 当前动作的 `Advance` 使用 `actionDt=simDt×TimeScaleMulti`。控制采样、队列 TTL、HP/SP/Focus、异常时间与 Motor 重力继续用各自基线，保留 `simDt<=0` 的旧门槛。B3 的 `PrepareActionRecovery(CharacterAction action, float start, float end, float actionRate, float simDt)` 以真实步长 `simDt` 为积分总时长。若 `[start,end)` 内无恢复倍率切点，按起点阶段倍率计入完整 `simDt`，即使 `float` 的 ULP 截断使 `end==start`。仅在跨越 `NextRecoveryBoundary` 返回的内部切点 `tBoundary` 时，以 `actionDt=(double)simDt×actionRate` 为分母，用 `(tBoundary-cursor)/actionDt×simDt` 计算子段真实时长，钳到 [0, 剩余 simDt]，按游标左端的倍率积分。游标从 `start` 推到切点，最后一段用剩余真实时长，确保子段总和为 `simDt`。禁止使用 `(end-start)/actionRate` 反推真实步长。受击强切从其执行号接管。Flush 才发生的冻结在当前 B 清自主/行动残差，A 已经合法投递的载荷保留。
3. C 写 `Animator.speed = localTimeScale×TimeScaleMulti`，在该帧仍允许切到冻结/碎裂姿态。`ActionSpeed` 继续表示 Clip 对逻辑段长的倍率。Frost 清除时速度恢复至其它来源合成值。死亡前移除持续键。仅当 `Health.FrozenShatter == true` 时，`DeathAction` 采用 `0.35 s` 的逻辑收尾时长，快照提交碎裂事件和末姿。`Health.FrozenShatter == false` 时，常规死亡使用既有 `1.50 s`。两条路径均沿用既有沉降、实支撑停稳和收尾语义。`_localTimeScale` 仅受既有顿帧计时，不参与上述状态写入。

### 4.5 虚血记账、等价衰减与兑现

**复核**　入账、衰减、兑现分别对应 `UpdateHealthRallyOnDamageResolved_96351280.c`、`UpdateHealthRally_96343408.c`、`ProcessDamageDealt_96352704.c`。Health 的 `RallyAmount`、`RallyTime` 和已处理的 60 Hz 步数均按角色保存。

1. 受方存活、来源有效且结果为 `Hit` 或 `Blocked` 时，覆写 `RallyAmount=GetStat(HealthRally)×AmountTaken`，清时钟与步数。公式直接使用实扣 HP，连续有效受击替换旧值。正余额存储不加最大生命比例帽。格挡的实扣量为 0 时也按公式覆写为 0、重置时钟。匿名来源、反震、无敌与死亡无此入账。
2. **单机·拟定 D06 等价步进**　取 §2.6 曲线分段线性，t≤4 s 分数 0，t≥6 s 为 1。自最后一次清时钟起，以 double 累加正的 simDt，得到 `N=floor((RallyTime+1e-7)×60)`。对所有新增整数 k 按顺序执行 `amount *= 1-fraction(k/60)`，k≤240 跳过乘法但记步数，k≥360 清余额、时钟及步数。未满一步的时间留至下一帧，乘数顺序与步数独立于渲染率。HP 仍用 float，余额内部用 double 直到发布，避免尾段提前浮点归零。正步推进在 A 资源阶段，Flush 内新入账与兑现清时钟后从下一步开始。
3. 攻方对敌对目标有效正生命伤害命中且仍有余额，用自身 `ExpectedHealth / ExpectedDamage`。`candidate=min(RallyAmount, AmountTaken×ExpectedHealth/ExpectedDamage×0.04)`。`ExpectedDamage<=0` 时跳过。`recovery=GetStat(Healing, base=candidate)`，按非负求值，调用 `Heal(recovery)`，以这个 Healing 求值 `RallyAmount=max(0,RallyAmount-recovery)` 并清时钟。实际 HP 受有效上限约束，账上仍扣本次 Healing 求值。符文和多段能逐笔收回，无额外去重，正伤受击的台账与本次自己出手的兑现按队列稳定时序处理。 [原伤害入账与兑现](../Logs/Stage4-OriginalEvidence.md#受伤记账衰减与命中收回)

例。solaceRing 使 25 实伤留下 10，随后 14 实伤的候选为 4。Healing×0.5 时，HP 回 2、余额 8、时钟归零。未受新伤且未兑现时，4 s 仍为 10，5 s 的余额精确基准为 `10×∏(k=241..300)(1-0.2×(k/60-4))`，6 s 为 0。实际时间容差见 T24。

### 4.6 HUD 与回收

`PlayerHUDView` 原 HP/SP 绑定、解绑与武器/盾字段继续可读。新增 Focus 当前/有效上限、`FocusFill`、`RallyStartFill` 与 `RallyEndFill`、四异常条/活跃位、有效装备与隐藏提示、四防具已穿的图标、两符文组、食品冷却、投射物或交互反馈。虚血区间从 `clamp01(HP/MaxHP)` 到 `clamp01((HP+RallyAmount)/MaxHP)`，上限为 0 时整条隐藏。HUD 不改变实际台账。绑定后主动读取一次完整快照，后续只接组件同步事件。禁用/重绑/死亡切换清掉旧快照引用。计时与数值用数值条及预建标签，热路径免分配与拼字符串。未安装 Stage4 组件的对象保留旧显示路径。

## 第 5 章　背包、消耗品、交互采集与环境运动

### 5.1 背包事务、食物门控与投掷

**单机·拟定 D07**　背包为 24 格固定阵列。存储实例为 ItemId 和非负数量，默认项为空。按槽序先补相同 ItemId 未满的堆，再填第一个空格，组装投放、胸箱和装备归还均可先验容量后原子写入。一笔放不下全量时保持原包/地面/容器。有效装备实例处于各自槽的持有字段，装备与卸下以交换或回包单事务处理。库存与装备均可按 ItemId 查询，由来源区分数量。弹药、消耗品、工具和采集材料使用同一袋。快捷格保存 ItemId 和版本，快捷格指向数量为零时仍显示选中图标和零计数。饮食格 1、通用格 3，装备面板可设置格与当前通用格。没有快捷条独立组件。

请求从快捷格读取 ItemId 和槽修订号。启动复核持有、接地、阶段 4 模式与费用。单格预留一份，状态有 Free/Reserved/Committed，取消或重置只返还 Reserved，提交只允许对应执行号。在锚点消耗并应用载荷，提交与效果不可拆分。开新用途时按相同顺序先确认包容量及 Status/Projectile 租约，再更改计数。背包满、冷却、火油目标非法或资源不足均发布类型化反馈。会导致负数量或写坏老存档字段的命令在入口拒绝。结算失败不重复扣除。

食物共享一枚 `FoodOnCooldown` 计时器，锚点启动 8 模拟秒。在 `remaining>0` 时所有食物拒绝进入，≤0 时可开始，每次锚点至多用一份。药、油、炸弹不占食物窗口。汤与 heal 的直接治疗都使用 `Healing` 修饰，肉干在有效 10 s 内按时间切片向 Health 提交属性回复，基础总量 20。正 HealthRegen 先合成 Healing 百分比再积分，HealthDrain 独立负向积分并由 Health 写余额。默认 HP 回复/汲取都为 0。药水只给 FocusGain，不直接加专注。白模的补专注站使用 Focus API。

动作倍率按源合成，`keyedSpeed = Stage1DesiredSpeed×WeightSpeed×GetStat(MovementSpeed,1)×StatusMovementKey×ItemMovementKey`，再与绝对速度上限取小。边走边吃使用 ItemMovementKey=0.65，同步禁止冲刺，油与投掷 Throw 的当帧键为 0 并阻断自主移动，外部继承位移独立。动作退出只清当帧 ItemMovementKey。Food/Buff/休息的时钟默认用 simDt，暂停与顿帧不推进。食品无需跑停后重新起步。

**单机·拟定 D08**　炸弹在 `UseItemAction` 的 Start 播 19/60 s，保持道具键继续进入 Aim Loop。收到同次按键的释放后进 Throw，最短 Aim 截止 19/60 s，长按自动在 1.25 s 交付。记 `a=clamp(releaseTime,19/60,1.25)`，常规时轴中 `spawn=Q(100487)+a-19/60`、`end=Q(162805)+a-19/60`。投影瞄准方向在 Throw 进入时封存。初速向上 45°、以 §3.5 的逻辑出生点，重力 (0,-40,0) m/s²，碰撞半径 0.12 m。首个有效障碍或敌对收击盒接触即在接触点爆炸，寿命到 3 s 时在当前位置爆炸。中心检测半径包含边界（目标逻辑足点加半个有效胶囊高度为距离锚），同目标只处理一次，需有中心至锚的可见线，按接触时刻/稳定 ID 入队。Physical 25 HP、P=3、Kickback=1、击倒，爆炸标 `SpecialAttack`，无近战反震。效果与扣包通过同一锚点提交。 [原消耗品和锚点](../Logs/Stage4-OriginalEvidence.md#6-背包消耗品和快捷栏)

### 5.2 输入、优先级与取消矩阵

`Stage4AssetSetupMenu` 从 `Stage3InputActions.inputactions` 复制生成 `Stage4InputActions.inputactions` 时，将新副本的 `Player/Interact` 动作级 `interactions` 从 `"Hold"` 清空为 `""`，阶段 3 源资产只读。副本保留动作 ID、绑定组和校验处理。短按 `E` 或 `buttonNorth` 时，按下沿在同帧提交可用场景交互。没有可用的交互焦点且爬边探测合格时，同一按下沿提交手动爬边。`PlayerInputComponent.Sample(float rawDt)` 单次采样。固定 32 格保序边沿继续支持同帧按放，一次边沿仅消费一次。Stage4 快照由既有 Stage3InputSnapshot、Stage4 按键位与固定瞄准值构成。路线和版本按提交时快照。Stage4 场景在 A 先计算交互意图和 Sprint 抑制，再调用现有 PostTargetingTick 仲裁。空闲时调用自动爬边检测，自动跳行为沿旧门槛。

| D12 输入 | 键盘/鼠标 | 手柄（Input System 控件） |
| --- | --- | --- |
| 主手循环 / 副手循环 | 原 Next 2 / Previous 1 | dpad/right / dpad/left |
| Interact / 瞄准 | 原 E / R 持有 | 原 buttonNorth / rightTrigger 持有 |
| 副手攻击 | V | rightShoulder |
| 食物使用 / 当前道具 | H / G | dpad/down / dpad/up |
| 武器符文 0/1、实用符文 0/1 | 3/4、5/6 | select 按住时 dpad 左/右、上/下。该组合独占同帧 dpad 沿，释放修饰键不合成一次槽换或消耗 |
| 背包装备面板 / 白模专注 | I / F8（测试站范围内） | start / 测试站 Interact |
| 梯子方向、加速、顶部踢梯 | 现有移动轴前后、Sprint、Sprint+Interact | 同名现有绑定，攀爬时取本地前后轴 |
| 手动爬边 | Interact 且没有可用交互焦点 | 同名绑定 |

面板按钮操作装备、快捷格和恢复显示。面板打开时拦截新的主 Action 输入并抑制自主移动，世界与资源时钟仍推进。死亡、复位、取消面板返回布尔初值。场景自带手柄死区显式配置，允许慢走区间 0.10–0.125。绑定 Stage4 后兼容三种旧注入。新注入清空所有未提供的 Stage4 边沿和持有，避免场景重载触发幽灵输入。

| 普通请求 | Type / 优先级 | 启动条件与占用 |
| --- | --- | --- |
| 既有 AutoJump / Attack / ManualJump / Parry / Dodge / 派生 / Block / 训练破盾 | 沿用各自 Type / 10、15、20、25、30、40、45、50 | 单槽、TTL 0.25 s、同级后输入覆盖。强制反应走独立入口 |
| `OffhandAttack=11` | Melee / 15 | 可用火把，起手绑定当前左手。D03 见 §3.3 |
| `BowAim=10` | Ranged / 16 | 有短弓与剩余箭/池格。快射仍用 BowAimKind 并以 Command 区分快射/续射 |
| `Interact=14` | Default / 18 | 目标可继续交互且身份/代次/版本有效。含采集、拾取、箱与低语 |
| `UseItem=13` | Default / 19 | 持有、可用且可提交资源，需地面 |
| `CastRune=12` | Special / 24 | 正常地面、有效符文与可花 Focus |
| `Climb=15` | Stunt / 27 手动、11 自动 | 相交且探测合法，进入 Climbing。自动只在空动作/无更高意图时发一次候选 |

| 当前动作 | 主动取消/入队 | 外部中断、地形与提交 |
| --- | --- | --- |
| BowAim | Aim/Quickshot/释放均可被合规 Dodge 立即取消。快射续射见 §3.5，末 0.10 s 接普通预输入 | 受击抢占/落地失效/传送按既有取消理由，释放前保留库存，释放后不撤销投射物 |
| OffhandAttack | 延续阶段 3 非末招后摇门槛，B 为末招。火把持有转攻击依 §3.3 | 受击/失地/死亡按阶段 3 路径，结束灯保持关闭，等待下一有效持键 |
| UseItem | Dodge 全程可取消，其余普通仅在末 0.10 s 入队，移动本身不取消。AllowMovement=false 时自主位移为零 | 受击/失地/传送/死亡随强制动作。锚点前返预留，锚点后载荷只交付一次且不退 |
| CastRune | 战斗符文从 `max(lastTrackEnd,原 ID2 起点)` 接 Dodge，从 `max(lastTrackEnd,原最早 ID4 起点)` 接其它动作，末 0.10 s 开预输入。实用符文全程锁自主移动，重复按 return 或合法 Dodge 在提交前取消至 Fail，Fail 后消费已准入的 Dodge。heal 仅在锚点后接 Dodge | 受击/失地/死亡/传送复用强制入口，return 的 Fail 和传送保留令牌见 §4.2。成功付费即不退 |
| Interact | 只在生效点后开放末 0.10 s 的预输入与 Dodge 替换，持有流程已改变的世界状态留存。采集无连续持键自动重复 | 受击、离开形状/失地、传送、死亡释放工具与预留，锚点已成功提交保留结果 |
| Climb：爬边 / 梯子 | 爬边过 `InterruptibleTime` 可入队，安全到顶后下一正步排队启动。梯子只有离梯过渡末 0.10 s 可入队，无普通动作可抢占 | 活跃攀爬受强制受击/死亡/传送或挂点失效时同步退出 Mode、清登攀意图和约束。非传送的脱离进入 Airborne |

强制 `HitReaction / Death` 优先于本表。死亡优先于所有其他抢占。Climb期间仅接受该执行号的方向、加速/滑降与退出意图。队列是否受理与能否当前替换仍分别判。只有已通过启动校验的新执行能扣费用。 `ActionCancelReason` 的旧值保留。

### 5.3 交互选择、开箱、低语与工具

以逻辑脚点为感知者，取世界注册表与 Layer 仲裁。单次 A 用预分配 64 的 `Physics.OverlapSphereNonAlloc` 做 §2.8 的粗筛，按 Collider→Interactable 映射去重后逐个检查自有形状（定向 Box 局部半尺寸逐轴比较或世界 Sphere 距平方包含边界）、指向其锚的平面全锥角 `dot>=cos(fullAngle/2)`、通行性与有效标志。锚点同位置时视为朝向有效。交互需要视线时， 射线来自 `foot+0.9m up`，命中其它 Solid 则拒绝，排除自己和目标的交互触发体。只在更高优先级候选出现或旧对象失效时替换，等优先级保留现焦点。无旧目标且同分按 StableId 最小开始。聚焦事件只在实际更换时发布。交互请求持有目标版本至提交，动作锚再次检查可用性和交互形状。开始后全程压制普通冲刺，执行结束或取消时从该时刻起额外禁 Sprint 0.5 模拟秒，其他持键通道独立。镜头/受击不重启计时器。

**小宝箱**　状态 `Closed → OpenHasLoot → Empty`，由 Interactable 持有。Open EnterEnd 点首次开盖写状态，接 Loop 一次以同一执行号接 Grab，Grab EnterEnd 原子转移清单。成功后播 Grab Exit。袋满、锚前中断、重开 HUD 均不会重放开盖。如果袋满，播 Exit 并显示 `InventoryFull`，保留整份清单，下一次 Interact 从 Grab 开始。Empty 的位置可再显示已取完的普通提示，不能产生物品。Open 已提交后最迟 0.50 s 内需退出时可用 Open Exit。

**低语**　登记的稳定 ID、出生姿态在角色 Interact 组件保存，场景卸载失效。首次 Activate 与重复 Rest 用各自的表现相，锚 Q(115780) 终止合格后更新最近 ID。`ApplyRestEffects()` 先清负面、清 Rally，再刷新属性并回满当前有效 HP/SP，普通 Rest 保留 Focus。休息后每点有 1.50 模拟秒冷却。复活按钮仅在死亡收尾且已登记时向同 Manager 提交 Reset 和既有 Motor Teleport，按 §7.4 排序。没有登记点用白模的初始 Spawn 进行训练复位，玩家 Return 仍只允许登记点。边界重验胶囊和同场景，失败时复活/传送无半提交。重置只清角色临时状态，低语登记、包、装备、宝箱、地面掉落与节点耐受保留。禁止跨场景查找。

**工具**　Interacting 时取匹配 FarmToolType 的已装工具，空时按最低库存槽找可用的对应铜工具。该执行占用工具显示，不把背包工具擅自永久写到槽。缺工具给 `ToolRequired(Axe/Pickaxe/Shovel)`，槽/耐力/节点无变化。接地且位置有效后每挥按既有正耐/透支规则扣 5 SP，冻结 0.50 s（D09），动画在 §2.8 时刻调用 `TryCommit`。动作打断前的已付耐力不退，节点只有成功锚掉血。两挥 4→2→0 并只生成一次可拾取材料。内部节点 ID / generation 防重复载荷。矿和挖掘点过滤任何非对应工具伤害。近战武器通过世界主动查询命中树时，按去重的 `(attackerId,executionId,subId,nodeId,generation)` 交世界影响队列，Flush 后与采集影响按帧内接触时刻和稳定键处理。树的伤害 = `抗性前近战 raw×Q(131)`，不抬伤害下限。其它非工具载荷不会毁坏节点。拾取动作只有锚点才转移物品，失败保留掉落物。 [资源与交互动作](../Logs/Stage4-OriginalEvidence.md#7-场景交互采集工具宝箱与低语点)

### 5.4 爬边与梯子

**复核 / 单机·拟定 D10**　`TryClimbUp_93031664.c` 给出法向与动作选优，`Update_93545136.c` / `UpdateClimbingState_93552752.c` 给出梯子阶段。爬边使用最近的本步/上步墙接触外法线，取其 XZ 后反向作为探测方向。缺有效接触时取角色前向。实地胶囊朝向前探，取 1 m 内最近的可爬面。从碰撞点沿探测向前送 `EffectiveContactRadius+skinWidth` 后，从 `footY+2.50+1.0` 向下探顶，过滤初始重叠、陡面及本体。顶面高度以脚点差算，前向夹角相对角色前向包含 50°，水平量为脚到边最近点。检测顶面净空 ≥1.0 m，同时验证着陆完整胶囊预留和进入路径。自动入口还要求已接地、有向墙推进的自主输入（前向分量 ≥0.50）、高 ≤0.81 m、动作空闲且无更高候选。手动只在接地且没有普通交互焦点时从 Interact 边沿提交，超过自动高度仍可手动。坡面、材质和 Layer 筛选沿 Motor 实支撑，禁止用 isGrounded。

按 `min(abs(IdealHeight-edgeHeight))` 选 0.5/1/2 m，同距取低。选中 1 m 时，如巨剑在手，换 `greatSwordsClimb1m` 的时间及 Clip。起手记录脚点和入顶位置。`t<=tY` 时累计 Y = `(topY+skinWidth-startY)×Smooth01(t/tY)`，XZ 不推进。`t>tY` 时保持该高度，XZ = `(landingXZ-startXZ)×Smooth01((t-tY)/(E-tY))`。`Smooth01(x)=u²×(3-2u), u=clamp01(x)`。按时间轴取差，跨 tY 分段只在 Motor 内经 MoveWorld 提交，最终探地回收 skinWidth 高差。旋转预算 720°/s 面向墙。进入 `LocomotionMode.Climbing` 的第一步由 Motor 保存当前 `CharacterController.stepOffset` 并暂置 `0`，适用于爬边与梯子。攀爬期间关闭重力、步阶、落地动画与自主跑步。正常完成、取消（含受击、死亡、传送、挂点失效）或复位均恢复保存值一次。净空或挂点失效可在任意阶段中止。实际脚点与预定轨迹的偏差 `>0.02 m` 仅在完工前（`t < E`）触发中止，终帧的 `skinWidth` 落顶回收沉降排除在偏差判定之外。中止后清攀爬驱动并转 Airborne。成功到顶有有效支撑则转 Grounded。攀爬整个执行 `StaminaRegenerationMultiplier=0`。D10 动作起手 0 SP。

**梯子阶段与配姿**　梯子具备 Bottom、Top、ExitBottom、ExitTop、朝外法向以及梯身局部 Right，挂点位于静态场景几何。交互轴取摇杆/键盘的前后分量，含端点 0.50。顶侧按 `dot(foot-top, ladderRight)>=0` 取右侧上梯，否则左侧。入口先验证该高度差 ≤0.25 m、全锥内（从梯子朝外法线评估靠近方）、挂点横距 ≤0.70 m、胶囊可达。目标角色脚点是轴上高度 + `outerNormal×0.70`。有限的当前姿态向入点按最大 4 m/s 步进，横向误差不足 0.02 m 且段尾抵达后才进入爬行。

| 原枚举与状态 | 进入/退出和表现 |
| --- | --- |
| Inactive=-1 | 正常 Motor 模式。底部可 GetOnBottom，顶部按左右到对应入口 |
| GetOnTopFromRight=0 / GetOnTopFromLeft=1 / GetOnBottom=2 | 正播对应原段。阶段长度分别 79/60、79/60、28/60 s，向该侧挂点对齐 |
| GetOffTop=3 / GetOffBottom=4 | 轴高到顶并继续向上，或到底并继续向下时自动转各自出口。用 72/60、22/60 s 从梯身到出口净空位，待实探地才作 Grounded |
| Climbing=5 | 前推上爬，Sprint+前推加速。后推慢下爬，Sprint+后推触发 SlidingDown，松回按脚相位作 Idle |
| IdleRightFootDown=6 / IdleLeftFootDown=7 | 保存停驻轴高及循环相位。`frac(Phase)<0.5` 取右，其余左。恢复输入从保存相位继续 |
| SlidingDown=8 | 先播 climbToSlide 10/60 s，滑降按 20 m/s² 积分至 6 m/s。松 Sprint 但还按后立即切慢下，松方向按相位走对应 SlideToIdle 40/60 s 再保持 |
| KickDown=9 | 仅可踢实例的顶端，按 Sprint+Interact、80° 门槛，锁 360°/s。时长 74/60 s，D10 在 0.60 s 兑现一次快捷梯部署，底端碰撞与交互随部署开启。此支不瞬移角色，默认场景普通梯子禁用、快捷梯开启 |

慢速下爬的逻辑位移来自 `ClimbDownSlowRootMotionCurve`，展示固定 `shared/climbDown_9eb66110.anim` 正播并在副本设 Loop。常规上爬与快爬使用 `ClimbRootMotionCurve / ClimbFastRootMotionCurve`，同一清根 climbUp 片按相位播放。离线从原 QDB 烘焙三条曲线并验有正净程，有符号下降曲线取向下正幅值。设归一累计 `F(u)=(curve(u)-curve(0))/(curve(1)-curve(0))`，循环累计 `C(p)=floor(p)+F(frac(p))`。普通标称均速读原普通曲线的净程/周期 ×Q(58982)。快爬用独立曲线形状与普通均速×1.35，慢下用原慢下净程/周期 ×Q(58982)。两档 0.56 m 为一个循环的物理净程。将推进的有符号均速积分成距离 `s`，相位增量等于 `abs(s)/0.56`。加速度 7 即每秒向目标有符号均速逼近限值，分段解析积分至目标速，换向时从零速分段。轴向位移为 `sign(s)×0.56×(C(p1)-C(p0))`，切换曲线保留相位且只取新曲线的本区间差。滑降对加速到 6 的交点分两段积分。钳梯轴有效高度，只消费到达端点的位移并进入退出，停驻不滑动。动作被强切时同步放开梯挂点，已有外部位移、重力和命中关系交回 Motor。 [原始爬边与梯子参数](../Logs/Stage4-OriginalEvidence.md#82-爬边与梯子)

### 5.5 平台驱动、跟随与速度交接

**复核**　`MoveEntityWithMovingPlatform_94799680.c` 确认刚体位姿增量。平台场景步先更新自己的世界位姿，再让角色做同一步逻辑。轨迹支持端点 PingPong、闭合 AutomaticLooping 与两者可叠加的 yaw。在场景步的边界快照 `P0/R0` 和 `P1/R1`，嵌套按父先子组合世界矩阵。前一帧已站稳的角色记录平台 StableId、平台本地支撑点 `q=Inverse(P0,R0)×Foot0`。跟随位移 `deltaPos = P1+R1×q-(P0+R0×q)`，`deltaYaw` 取两个世界前向投影的最短角差。单角色只读取最内层支撑平台的世界差，一次完成父子贡献。站立碰撞体通过探地真实支撑与 Layer 命中识别。

**单机·拟定 D11**　单程曲线取 `Smooth01` 端到端往返。闭合轨在首尾相同的关键位置与速度上按时间段插值，白模 Loop 用 (0,0)→(4,0)→(4,3)→(0,3)→(0,0) 的 XZ，每段 2 s、每段 Smooth01，闭环端点连续。纯旋转常速 `yaw=360×frac(t/4)`。混合驱动把此 yaw 与中心平移组合。局部轨非有限、时长≤0、循环首尾位置不等或父子循环引用在装配时拒绝。平台可有 Kinematic Rigidbody 作为环境接触体，角色无 Rigidbody。用场景驱动提交环境 pose，随后每帧一次物理同步，再进行 A 查询。平台与投射物用场景 rawDt，角色局部 hitstop 期间平台仍推进。场景全暂停时 world 和角色均取零逻辑步。姿态和支撑不由 OnTrigger 响应。

平台支撑步使用专用的 Motor 融合分支。前探先用平台拟跟随足点与已提交平台 pose，求普通地面步、碰撞安全的水平/垂直修正与本步外力，算一个世界步进 `delta = deltaPos + ordinaryDelta + extraDelta`。碰撞预览使用胶囊/球形非分配查询与实支撑判定，静态挡面裁剪整步。该分支禁止走额外的 step-up、snap 或重叠纠正 Move。旋转将 `deltaYaw` 与本步角色朝向意图合成，B2 提交一次最终 yaw，Motor 在 B3 只走一次 MoveWorld。步末探地只查询，确认新支撑或清支撑，障碍引起的位置损失以实脚点作下一帧的 q。步阶等旧分支不因场景装了平台而改写。平台的纯跟随不计入 `LastOrdinaryDisplacement` 与跑耐门槛，报告该值用预览裁剪后本体自主分量在实位移方向上可证的分量，其他平台、强制位移与击退剔除。

离台检测在本步消费完平台差后发生。跳跃/击飞、已离边缘、当前支撑无法确认，均只取前平台所存这一帧的点速度 `vCarry=deltaPos/rawDt`（`rawDt<=1e-5f` 无有效速度交接）。下一次正角色步将该速度作为独立外部量并入同一 Motor 处理，保留平面速度至首次新实支撑/传送/攀爬，垂直只并入速度一次，之后由既有重力积分。跳台时把平台速度加到既有跳跃/击飞首步速度、不重复加本步已消费的位移。落到另一台或同台时用新足点重建 q，不沿用旧继承。上下运动可使原支撑离开探测距离，但只要角色随动拟位姿还命中同台可行面就保持跟随。平台禁用/注销用最近一次有效样本交接，复位、传送或死亡清掉台引用与速度样本。 [原始平台配置](../Logs/Stage4-OriginalEvidence.md#83-移动平台)

## 第 6 章　静态模型、动画清单与根骨清洗
### 6.1 一次性静态模型提取与导入
**单机·拍板 B / 单机·拟定 D13**　导入工具的原包检索根是 `NoRestForTheWicked_Data\StreamingAssets\aa\StandaloneWindows64\`，候选族依次 `pooled_prefabs_assets_all`、`duplicateassetisolation_assets_all`、`world_assets_all`、`qdb_assets_all`。`quantumDatabase.bin`、报告中的 Address、CAB、signed64 PathID 与源哈希共同识别对象。源报告还记录 QDB 的长度 553259090 和 SHA-256 `3f18f00326afb71fb94cd70eeb52176f3f54ebf35bae56210ad86c806da198f0`。使用项目已有本地取证索引作输入，无需运行或修改原工程。
1. `Tools/Stage4/extract_static_models.py` 接收 `--bundle-root`、`--qdb`、`--animation-root`、`--extractor` 与 `--output`，只运行于 Editor 外的离线准备。`--extractor unitypy` 使用 `F:\Tools\UnityPy`，`--extractor assetstudio` 使用已安装的 AssetStudioModCLI。读取相同静态对象键，按原 Prefab/容器引用向 Mesh/Texture2D 解析。用 Address/资源名解析一次唯一 PPtr，记录每个子 Mesh/纹理 (CAB, signed PathID, SHA-256)。跨 Bundle 依赖走 PPtr，重复对象优先按资产引用目标。同一键解析为多个不同源时不猜选。
2. 输出到 `Library/Stage4Import/` 的导入对应关系与中间数据。`static-models.json` 每行含 Schema=1、StableAssetKey、SourceFamily、PrefabAddress、Mesh/Texture 对象键与哈希、Mesh 子材质序号、单位/轴、Socket 对齐、FallbackCode。网格导出为受控的 FBX 或 Unity Editor 可读的顶点流 JSON，每顶点包含位置、法线、切线、UV、三角索引及每子网格材料映射，统一米制与 Unity 左手坐标。纹理为无损 PNG，BaseColor 标 sRGB，Normal/Mask 标线性。颜色、金属、平滑和法线通道按源类别保留映射，导出报告记录实际用到的通道。图标按独立 Texture2D 转 Sprite。离线输出包含素材缺口和稳定键，本地缓存不进入运行产物。
3. `Stage4AssetSetupMenu.Setup()` 先校验 Schema、引用、格式和可用键，再按稳定路径通过 Unity Editor API 创建 Mesh、Texture importer、材质、Sprite、Prefab、动作配置与动画。静态素材输出 `Assets/Art/Stage4/Static/{StableAssetKey}/`，文件名固定 `Mesh.asset`、`Albedo.png`、`Normal.png`、`Mask.png`、`Material.mat`（多子网格以稳定索引后缀）、`View.prefab`，图标统一 `Assets/Art/Stage4/Icons/{StableAssetKey}.png`。纹理缺通道时用材质常量。项目材质使用 `Shader.Find("Universal Render Pipeline/Lit")`，BaseColor 白乘 albedo、Metallic 0、Smoothness 0.35 为无该贴图时的默认。无完整网格时按下一节生成白模。Collider/逻辑 Hitbox 从独立的游戏定义建，不使用渲染 Mesh 推导战斗数据。
4. 设置 importer 指纹并按路径装配。稳定路径已有资产直接更新同实例/同子资产 localId，使用 `AssetDatabase`、`EditorUtility.CopySerialized`、`PrefabUtility`、`AnimationUtility`、序列化属性和 Unity TagManager API。第二次相同输入跳过写入，要求路径、GUID、localId、子层级稳定与单次引用。缺原包、源对象或纹理在导入报告记 `MissingSource / MissingMesh / MissingTexture / AmbiguousSource`，对应静态视图在同一路径按白模规则创建，运行继续验证。精确符文片及 27 招原片属于运动验收必接项，清单验证失败时资产菜单在写入前停止并报具体对象键，静态白模不会替代这些动画。
静态清单必须包含 bloodRustedSword、shatteredSun、shortBow、woodenShield、glacialGreatshield、simpleTorch、copperPickaxe、copperWoodcuttersAxe、copperShovel、smallChest、cerimWhisper、ladder、copperOre、cuttableTree、digSpot 与基础图标（六手持、四防具、三戒指、五消耗品、三工具、三材料、箭）。每类写记录与唯一稳定键。原图标找不到时生成纯色形状和项目短标签。白模硬尺寸用下一表，保持同类型 Collider 与 Socket 的测试信号。
| 素材类别 | 白模 (X,Y,Z) m 或定义 |
| --- | --- |
| 直剑 / 巨剑 / 弓 | 柄上方杆体 (0.10,0.95,0.04) / (0.18,1.55,0.07) / (0.08,1.15,0.26) |
| 木盾 / 大盾 / 火把 | (0.55,0.70,0.09) / (0.78,1.15,0.12) / (0.09,0.55,0.09)，火把使用相同 Light 节点 |
| 镐 / 斧 / 铲 | 工具轴与头部合成外包围分别 (0.42,0.85,0.12) / (0.34,0.75,0.11) / (0.30,0.90,0.10) |
| 小宝箱 / 低语 / 梯子 | (0.80,0.55,0.60) / (0.65,1.10,0.65) / (0.80,挂点差,0.18)，梯子每格 0.28 m |
| 铜矿 / 树 / 挖掘点 | (0.85,0.70,0.80) / 树干 (0.40,3.00,0.40) / (0.80,0.10,0.80)。交互尺寸按 §2.8 |
### 6.2 骨骼挂点、初始偏移与防具
**既有**　`Stage3CombatSetupMenu` 使用 `armR1_hand_weapon_socket/RightHandWeaponSocket` 和 `armL1_forearm_shield_socket/LeftHandShieldSocket`。保留这两个子点的布局，补背与工具节点。模具轴统一在资源导入时校正，手持握点为 Mesh 原点，长轴 +Y，弓出箭与盾面 +Z。挂点 Pose 使用下表本地坐标/欧拉角（XYZ 度），Scale=(1,1,1)，武器定义的逻辑范围/投射物出点不读渲染 Transform。
| Socket / 父骨骼 | 样板 | 本地 Position / Euler |
| --- | --- | --- |
| RightHandWeaponSocket / armR1_hand_weapon_socket | 直剑 / 巨剑 | (0,0,0) / (0,0,0)，(0,0,0) / (0,0,0) |
| RightHandWeaponSocket / armR1_hand_weapon_socket | 短弓 | (0,0.015,-0.010) / (0,0,0) |
| LeftHandShieldSocket / armL1_forearm_shield_socket | 木盾 / 大盾 | (0,0,0) / (0,0,0)，(0,0,0) / (0,0,0) |
| LeftHandShieldSocket / armL1_forearm_shield_socket | 火把 | (0,-0.025,0.040) / (0,0,-12)，Light 位于柄尖局部 (0,0.45,0) |
| ToolSocket / armR1_hand_weapon_socket | 铜镐 / 铜斧 / 铜铲 | (0,0,0) / (0,0,0)，(0,0,0) / (0,0,0)，(0,0.020,0) / (0,0,0) |
| BackSocket / spineC1_backR_weapon_socket | 工具动作临时收起的可见右手武器 | (0,0,0) / (0,0,0)，重入/死亡/复位关临时视图 |
导入后验握点与指定挂点世界转换误差 ≤0.005 m、轴向 ≤1°。袒露及隐藏仅使用呈现预制实例。四件防具一律发 HUD 四槽独立图标加在身勾标，用 Stone、Steel、Cloth、Leather 四种底色区分，改属性和负重但不实例化任何角色蒙皮、色片或盔甲表面网格。其它场景物件原型服从第 5 章的节点大小和交互数据。
### 6.3 表现接线、清根与验证
阶段 4 Controller 从封版 `Assets/GameData/Animations/HeroCombat_Stage3.controller` 另存为 `Assets/GameData/Animations/HeroRpg_Stage4.controller`。底层状态按武器姿态选，巨剑有空闲、潜行、走/慢跑/冲刺含 L/R Lean、战斗空闲、慢/快两组完整八向。沿既有 Speed 0/1.5/3/6 和 Direction 左正的规则，模型变化只刷新表现快照。盾上身层沿现有 `ShieldUpper`。Stage4 新增 UpperItem（Spine、双上臂、手，不含根/腿）、TorchUpper（左手链）、ReturnFail（上半身覆盖，用 §4.2 的失败令牌），各自使用独立 Mask 资产。回返 Success/失败整段表现、攀爬、涂油和投掷为全身（强制受击时回返失败才用上身令牌）。Ice/Shatter 复用清过根的阶段 3 受击增量姿态和粒子提示，冻结碎裂 0.35 s（D13），常规死亡逻辑从 `DeathAction` 执行。既有动画未复制到 Stage4 的可只读引用。阶段 4 Controller 不覆盖封版资产或状态哈希。
清单每行以下一段中的真实相对路径加载，库根为 `F:/dsh_workspaces/NoRestfortheWickeds/动画资源提取/WickedAnimationValidation/Assets/Extracted/Animations/`。先验证 extraction/source inventory 的 CAB 与有符号 PathID，以及原片 SHA-256/时长/绑定。生成路径在 `Assets/Art/Characters/Hero/Animations/Stage4/` 保留相对路径。源与目标 Clips 分离。先从原片采逻辑刀轨（120 Hz，复用 Stage3AttackBaker 的姿态与 hit 结构，阶段 4 扩展其可传入路径和时间轴），逻辑根运动另行按 QDB Asset GUID 从 `TimelineData.RmCurve` 和 Ladder 三曲线转 float keys，保存本地累计 x/y/z/yaw。原数据末键/时长与报告独立核对，写入独立 Stage4 配置。重定时按逻辑游标映射 Clip 时刻。逻辑运动不读已清洗后的 Clip 平移。
| RootRule | 工程 Clip 的约束 |
| --- | --- |
| Keep | 仅静态或无根位置轨，保留绑定位置偏移。常量零位归绑定原点。原出处已静止才可声明 Keep |
| XZ | 还原根 localPosition X/Z 到绑定值，Y 的姿态保持。逻辑地面位移由 Motor 计算 |
| XYZ | 根三轴平移均还原绑定值，适用于爬边/梯子/显著 Y 的动作。逻辑升降由 Motor 消费 |
全部规则对 `Skeleton_GRP/root_JNT` 统一剥离旋转四元数的 Y Twist，保留 swing、骨盆与下游骨骼曲线。用统一采样和半球连续性处理四元数/欧拉绑定，避免把局部 Y 平移与 yaw 混用。清洗保留源长度，Loop 按清单，新状态按 ClipLength/逻辑段长写 ActionSpeed，循环按表播放，按同一执行的相位 ID 切相。无 AnimationEvent 提交玩法。检查 XZ 相对于绑定位置（已知根为零）的峰值，逐帧含所有 X/Z 键并集以及每个插值段的平方半径 extrema。导入器对 Keep 静止曲线拒绝非有限插值和未知权重的动态根轨，XZ/XYZ 输出常数平移。所有新增片含特殊表现逐条断言 `max(sqrt(x²+z²))<=0.05 m`。XYZ 的 Y 漂移还须 ≤0.001 m。非一致时立即报路径、CAB、PathID 和命中时刻。 [既有根清洗实现](../Assets/Scripts/Editor/Stage3AnimationClips.cs)
| CAB 键 | 源 CAB |
| --- | --- |
| Q | CAB-23b29681441dac8ddd1bbf0ad4506e14 |
| D | CAB-c96cdae22def2c264391645ea79e4d4c |
| P | CAB-fdc51b115548f0b7186d2c250b087e8d |
| W | CAB-166c03b3fc235a799e9dc7ffb7e6f8bd |
下表原长/原根位移为取证对照，Loop 为工程副本设置。动作命名即状态选择器或逻辑视图槽，精确指针优先。本项目为候选资产选定的表现接线统一标 D13。 [来源路径、哈希与原长](../Logs/Stage4-OriginalEvidence.md#84-本地提取动画曲线清单)

### 6.4 碎阳巨剑近战与完整持械移动

| 使用位 | 本地库相对路径 | CAB / PathID | 原长 / Root XZ/Y（m） | Loop / RootRule |
| --- | --- | --- | --- | --- |
| greatswordComboA3Windup | `combat/greatswords/attacks/attackA3Windup_bdce730b.anim` | Q / `7352429992097875421` | 1.000000 / 0.023961 / 0.000000 | 否 / XZ |
| greatswordComboB3Windup | `combat/greatswords/attacks/attackB3Windup_cea0c145.anim` | Q / `-4548082504085460756` | 1.000000 / 0.299204 / 0.000000 | 否 / XZ |
| greatswordComboC3Windup | `combat/greatswords/attacks/attackC3Windup_2f6d0b9e.anim` | Q / `274374674647260435` | 1.000001 / 0.066847 / 0.000000 | 否 / XZ |
| greatswordComboD3Windup | `combat/greatswords/attacks/attackD3Windup_5a2e2b5b.anim` | Q / `6107791309560379865` | 1.000000 / 0.000000 / 0.000000 | 否 / XZ |
| greatswordComboE3Windup | `combat/greatswords/attacks/attackE3Windup_114f5522.anim` | Q / `-5942593384775779179` | 1.000002 / 0.000000 / 0.000000 | 否 / XZ |
| greatswordRunAttackD | `combat/greatswords/attacks/attackFromRunA2_dec4085e.anim` | Q / `-2423552255483832150` | 2.100000 / 5.854275 / 0.000000 | 否 / XZ |
| greatswordRunAttackF | `combat/greatswords/attacks/attackFromRunB2_290f93dd.anim` | Q / `-8461680003479179299` | 1.716667 / 2.550600 / 0.000000 | 否 / XZ |
| greatswordRunAttackH | `combat/greatswords/attacks/attackFromRunC2_92a6cdaf.anim` | Q / `-2021087466578776180` | 2.333334 / 4.787127 / 0.000000 | 否 / XZ |
| greatswordComboB2Windup | `combat/greatswords/attacks/attackB2WindUp_ca8b2bd8.anim` | Q / `8245795917861998189` | 1.666667 / 0.038375 / 0.000000 | 否 / XZ |
| greatswordComboB1Windup | `combat/greatswords/attacks/attackB1WindUp_b7276317.anim` | Q / `-4787694369224449470` | 1.666667 / 1.528703 / 0.000000 | 否 / XZ |
| greatswordComboC1Windup | `combat/greatswords/attacks/attackC1WindUp_0925a0b4.anim` | Q / `7327140694855913619` | 1.666667 / 1.826633 / 0.000000 | 否 / XZ |
| greatswordComboA3 | `combat/greatswords/attacks/attackA3_f6117a8d.anim` | Q / `2826929178829725071` | 1.916667 / 3.421744 / 0.000000 | 否 / XZ |
| greatswordComboA3Charge | `combat/greatswords/attacks/attackA3Charged_704b5e2d.anim` | Q / `-6880220057273104121` | 1.583333 / 3.114657 / 0.000000 | 否 / XZ |
| greatswordComboB3 | `combat/greatswords/attacks/attackB3_de233412.anim` | Q / `8373343980012234946` | 1.933334 / 1.896625 / 0.000000 | 否 / XZ |
| greatswordComboB3Charge | `combat/greatswords/attacks/attackB3Charged_aa35cc5b.anim` | Q / `-7654159149505414732` | 1.933333 / 1.521204 / 0.000000 | 否 / XZ |
| greatswordComboC3 | `combat/greatswords/attacks/attackC3_ec7cae4a.anim` | Q / `1705893540100758913` | 1.600001 / 2.812845 / 0.000000 | 否 / XZ |
| greatswordComboC3Charge | `combat/greatswords/attacks/attackC3Charged_68bd5531.anim` | Q / `-7357938976498193125` | 1.600001 / 2.473300 / 0.000000 | 否 / XZ |
| greatswordComboD3 | `combat/greatswords/attacks/attackD3_a8c14bd1.anim` | Q / `-9207548098926979493` | 2.833334 / 2.820506 / 0.000000 | 否 / XZ |
| greatswordComboD3Charge | `combat/greatswords/attacks/attackD3Charged_5fd0f876.anim` | Q / `-5195394999138499926` | 2.833334 / 2.822613 / 0.000000 | 否 / XZ |
| greatswordComboE3 | `combat/greatswords/attacks/attackE3_b178c475.anim` | Q / `-6172578950064097414` | 2.166668 / 2.408168 / 0.000000 | 否 / XZ |
| greatswordComboE3Charge | `combat/greatswords/attacks/attackE3Charged_ef22657f.anim` | Q / `-6589238792711496275` | 2.166668 / 2.283243 / 0.000000 | 否 / XZ |
| greatswordComboB2 | `combat/greatswords/attacks/attackB2_6b25f64e.anim` | Q / `-6106024428368364616` | 2.700000 / 1.101916 / 0.000000 | 否 / XZ |
| greatswordComboB2Charge | `combat/greatswords/attacks/chargeAlt_6fd5e89c.anim` | Q / `7308453676189419031` | 2.400001 / 2.984572 / 0.000000 | 否 / XZ |
| greatswordComboB1 | `combat/greatswords/attacks/attackB1_f7c15e85.anim` | Q / `863262060337602603` | 2.700000 / 1.062438 / 0.000000 | 否 / XZ |
| greatswordComboB1Charge | `combat/greatswords/attacks/charge1AttackB_6f376895.anim` | D / `1958528837768547452` | 2.333334 / 3.016064 / 0.001924 | 否 / XYZ |
| greatswordComboC1 | `combat/greatswords/attacks/attackC1_de40f750.anim` | Q / `-4178947458566101684` | 2.433333 / 0.203816 / 0.000000 | 否 / XZ |
| greatswordComboC1Charge | `combat/greatswords/attacks/charge1AttackC_c3b3857b.anim` | Q / `-5859075480586995346` | 2.283333 / 2.904758 / 0.000000 | 否 / XZ |
| run | `combat/greatswords/run/run_c8bdd7f4.anim` | D / `8229669119609747346` | 0.600000 / 0.000000 / 0.000000 | 是 / Keep |
| idle | `combat/greatswords/idle/idle_26d6f0c8.anim` | D / `4439042055792015099` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowL45 | `combat/greatswords/walk/combatWalkSlowL45_f2027b23.anim` | D / `-4589420094688586750` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| combatIdle | `combat/greatswords/idle/combatIdle_4460d04e.anim` | D / `2328127129298000392` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFast180 | `combat/greatswords/walk/combatWalkFast180_19a16d96.anim` | D / `-5927185733337294988` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowL90 | `combat/greatswords/walk/combatWalkSlowL90_50f9742f.anim` | D / `-1750587648092762760` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| runLeanL45 | `combat/greatswords/run/runLeanL45_901f9e80.anim` | D / `-531243140930898537` | 0.600000 / 3.029409 / 0.000000 | 是 / XZ |
| combatWalkFast | `combat/greatswords/walk/combatWalkFast_71a06786.anim` | D / `1090173358265595268` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowR45 | `combat/greatswords/walk/combatWalkSlowR45_4fc6d1ef.anim` | D / `3385788341235699604` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| walk | `combat/greatswords/walk/walk_cc441757.anim` | D / `4976957985021394746` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| jogLeanR45 | `combat/greatswords/jog/jogLeanR45_764fdcc9.anim` | D / `7189091487620948667` | 0.833333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowR90 | `combat/greatswords/walk/combatWalkSlowR90_2622cf43.anim` | D / `2626179543497407790` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| sneakWalk | `combat/greatswords/walk/sneakWalk_b7ae049d.anim` | D / `-8639489984213248235` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastL90 | `combat/greatswords/walk/combatWalkFastL90_56d44a87.anim` | D / `-3652017019603692211` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastR45 | `combat/greatswords/walk/combatWalkFastR45_e2d906ca.anim` | D / `5479392021876382054` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| jogLeanL45 | `combat/greatswords/jog/jogLeanL45_4c2fe5a8.anim` | D / `-556913537221081178` | 0.833333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastR90 | `combat/greatswords/walk/combatWalkFastR90_5f632fb8.anim` | D / `-1677342285265130334` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| jog | `combat/greatswords/jog/jog_2ad22fe3.anim` | D / `5118930560205716805` | 0.833333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastL135 | `combat/greatswords/walk/combatWalkFastL135_15e0be7f.anim` | D / `-4681854102495824744` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastR135 | `combat/greatswords/walk/combatWalkFastR135_2d53dbd0.anim` | D / `9138264908133487320` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowL135 | `combat/greatswords/walk/combatWalkSlowL135_ed70fb8f.anim` | D / `-3946071211119599100` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkFastL45 | `combat/greatswords/walk/combatWalkFastL45_13b3fd39.anim` | D / `-5790196363967881754` | 0.933333 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlowR135 | `combat/greatswords/walk/combatWalkSlowR135_b9dd68c9.anim` | D / `5762531110885729919` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlow180 | `combat/greatswords/walk/combatWalkSlow180_7cd56b47.anim` | D / `5062297245691159645` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| sneakIdle | `combat/greatswords/idle/sneakIdle_699c747b.anim` | D / `4195921540757578801` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| combatWalkSlow | `combat/greatswords/walk/combatWalkSlow_f4dd1893.anim` | D / `2053789308523102419` | 1.166667 / 0.000000 / 0.000000 | 是 / Keep |
| runLeanR45 | `combat/greatswords/run/runLeanR45_160bdcf9.anim` | D / `2103878177508614447` | 0.600000 / 3.093406 / 0.000000 | 是 / XZ |

### 6.5 火把、短弓和精确符文片

| 使用位 | 本地库相对路径 | CAB / PathID | 原长 / Root XZ/Y（m） | Loop / RootRule |
| --- | --- | --- | --- | --- |
| TorchIdle | `shared/torchIdle_eb21d219.anim` | Q / `-8956098770685736981` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| TorchWarmup | `shared/torchLift_0c920834.anim` | P / `-2334572411693800684` | 0.766667 / 0.187683 / 0.000000 | 否 / XZ |
| TorchHeld | `shared/torchLiftIdle_97b322db.anim` | P / `-7325420342749897348` | 1.500000 / 0.036862 / 0.000000 | 是 / XZ |
| TorchAttackA | `combat/offhands/torch/torchAttackA_f3fbfe7d.anim` | Q / `-4946919328039283131` | 1.150000 / 0.768096 / 0.000000 | 否 / XZ |
| TorchAttackB | `combat/offhands/torch/torchAttackB_b823f80f.anim` | Q / `8950999543745832399` | 2.116667 / 1.120468 / 0.000000 | 否 / XZ |
| TorchRunLeft180 | `shared/torchRunToL180_0108a888.anim` | P / `6574250198775790485` | 0.716667 / 0.409621 / 0.000000 | 否 / XZ |
| TorchRunRight180 | `shared/torchRunToR180_c43268c2.anim` | P / `-3792146150170531117` | 0.716667 / 0.409621 / 0.000000 | 否 / XZ |
| BowIdle | `combat/bows/idle/combatIdle_07d6b780.anim` | D / `-4936060610502567818` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| BowAimIdle | `combat/bows/idle/combatIdleAim_117bcfca.anim` | D / `3727297133616900852` | 1.483334 / 0.000000 / 0.000000 | 是 / Keep |
| BowAimEnter | `combat/bows/attacks/attackAIn_266cbf20.anim` | D / `-8248357810980633487` | 0.166667 / 0.000000 / 0.000000 | 否 / Keep |
| Quickshot | `combat/bows/attacks/attackA_a899ac76.anim` | Q / `2769519941345053620` | 1.333333 / 0.000000 / 0.000000 | 否 / Keep |
| BowFollowUp | `combat/bows/attacks/Take_001_33a91478.anim` | Q / `-4262112205795289708` | 0.850000 / 0.000000 / 0.000000 | 否 / Keep |
| ArrowWindup | `combat/bows/attacks/attackAtoChargeIn_fd0d4185.anim` | D / `8938875681223409977` | 2.166667 / 0.000000 / 0.000000 | 否 / Keep |
| ArrowResolve | `combat/bows/attacks/Take_001_65a3f00a.anim` | D / `6855539041912010910` | 1.333333 / 0.000000 / 0.000000 | 否 / Keep |
| ArrowFullHold | `combat/bows/attacks/chargeLoop_c2887b60.anim` | Q / `-4566907438835384688` | 1.000000 / 0.000000 / 0.000000 | 是 / Keep |
| ArrowChargedResolve | `combat/bows/attacks/attackAtoChargeFire_d4076f88.anim` | Q / `6728116830285083429` | 1.233334 / 2.460839 / 0.000000 | 否 / XZ |
| chargeStrike | `combat/axes/attacks/specialDash_0afd3dce.anim` | Q / `1484533467174975185` | 2.100000 / 5.369422 / 0.000000 | 否 / XZ |
| fireDash | `combat/straightswords/attacks/specialDash_0010b1ae.anim` | D / `-5366242758141110695` | 1.666667 / 6.789761 / 0.000000 | 否 / XZ |
| breakerThrust | `combat/battlemage/attacks/specialThrustCharged_a877d929.anim` | Q / `-5315520763389571589` | 2.533333 / 3.162098 / 0.000000 | 否 / XZ |
| fireSlam | `combat/greatswords/attacks/specialErupt_513e89e9.anim` | Q / `-1367152073488613202` | 3.833334 / 4.294819 / 0.000000 | 否 / XZ |
| Return Start | `combat/wands/attacks/specialReturnStart_d1cf58c7.anim` | Q / `-4550944431584209948` | 1.500000 / 0.080647 / 0.000000 | 否 / XZ |
| Return Loop | `combat/wands/attacks/specialReturnLoop_e9072483.anim` | Q / `-8281572522592800993` | 0.500000 / 0.000000 / 0.000000 | 是 / Keep |
| Return Success | `combat/wands/attacks/specialReturnEndSuccess_3dee85f4.anim` | Q / `435925937297707727` | 2.333334 / 0.000000 / 0.000000 | 否 / Keep |
| Return Fail | `combat/wands/attacks/specialReturnEndFail_1c453987.anim` | Q / `7652524905830982394` | 0.500000 / 0.000000 / 0.000000 | 否 / Keep |
| Heal，覆盖键 6 | `shared/specialBuff_8221d7a7.anim` | Q / `-2924334758848379803` | 2.083334 / 0.000000 / 0.000000 | 否 / Keep |

### 6.6 物品、交互与攀爬

| 使用位 | 本地库相对路径 | CAB / PathID | 原长 / Root XZ/Y（m） | Loop / RootRule |
| --- | --- | --- | --- | --- |
| 汤与肉干（UpperItem） | `interaction/consumables/eatFullBody_7f08c70d.anim` | Q / `6744072119473272349` | 2.483334 / 0.000000 / 0.000000 | 否 / Keep |
| 药水：一手 | `shared/drinkPotionOneHandShared_4edf3cae.anim` | P / `-2680572182758763723` | 2.833334 / 0.000000 / 0.000000 | 否 / Keep |
| 药水：一手+火把 | `shared/drinkPotionOneHandSharedTorch_1060a5ea.anim` | P / `-3983295840733111231` | 2.833334 / 0.000000 / 0.000000 | 否 / Keep |
| 药水：巨剑 | `shared/drinkPotionGreatSword_58020fe8.anim` | P / `3561632977956510422` | 2.833334 / 0.000000 / 0.000000 | 否 / Keep |
| 药水：弓或空手 | `interaction/consumables/drinkPotion_2c326be0.anim` | Q / `-4958007302899840090` | 2.833334 / 0.000000 / 0.000000 | 否 / Keep |
| 火油 | `combat/onehandshared/attacks/specialBladeOil_ca44142c.anim` | D / `-8991079150070270700` | 1.666667 / 0.000000 / 0.000000 | 否 / Keep |
| Bomb Start | `interaction/throw/itemThrowIn_9782d8ec.anim` | D / `-3211192983650209319` | 0.316667 / 0.000000 / 0.000000 | 否 / Keep |
| Bomb Aim | `interaction/throw/itemThrowLoop_3f722436.anim` | D / `1031893742329282291` | 0.800000 / 0.000000 / 0.000000 | 是 / Keep |
| Bomb Throw | `interaction/throw/itemThrowEnd_a8205ae9.anim` | D / `5406810003585310466` | 1.366667 / 0.000000 / 0.000000 | 否 / Keep |
| 伐木 | `shared/chopTreeA_54193cda.anim` | P / `-549748339756603970` | 2.483334 / 0.000000 / 0.000000 | 否 / Keep |
| 采矿 | `shared/Take_001__1__722399d9.anim` | P / `724132314495254268` | 2.500000 / 0.000000 / 0.000000 | 否 / Keep |
| 挖掘 | `shared/digAltB_b76d29f4.anim` | P / `-6653280740528981965` | 2.683333 / 0.000000 / 0.000000 | 否 / Keep |
| 拾取 | `shared/pickup_4df4b7e6.anim` | P / `-6712356307372984077` | 1.000000 / 0.000000 / 0.000000 | 否 / Keep |
| Chest Open | `interaction/chestsmall/enter_f77addd5.anim` | D / `6149535764664537447` | 1.850000 / 0.000000 / 0.000000 | 否 / Keep |
| Chest Grab | `interaction/chestsmall/enter_3128edf4.anim` | D / `7309620597782804154` | 0.883333 / 0.000000 / 0.000000 | 否 / Keep |
| Chest Loop | `interaction/chestsmall/grabLoop_7d27bda2.anim` | D / `-1600614832531610504` | 4.700000 / 0.000000 / 0.000000 | 是 / Keep |
| Chest Exit | `interaction/chestsmall/exit_443d76d3.anim` | D / `989234073429688586` | 0.883333 / 0.000000 / 0.000000 | 否 / Keep |
| Whisper Activate/Rest | `shared/interactionWhisper_e846ec59.anim` | Q / `-8272851006436947088` | 1.983334 / 0.000000 / 0.000000 | 否 / Keep |
| Edge 0.5 m | `shared/up0_5M_3984abf4.anim` | W / `-7356873729724319143` | 0.456667 / 0.976964 / 0.465643 | 否 / XYZ |
| Edge 1 m | `shared/up1M_b238b3e2.anim` | W / `3155509687476851484` | 1.483334 / 0.883028 / 1.020925 | 否 / XYZ |
| Edge 2 m | `shared/up2M_08643402.anim` | W / `8789601714803314990` | 1.766667 / 0.904157 / 2.517670 | 否 / XYZ |
| Edge 巨剑 1 m | `combat/greatswords/climb/up1M_c6b58fb4.anim` | D / `-2907178415063080329` | 1.466667 / 0.983165 / 1.000123 | 否 / XYZ |
| Ladder IdleL | `movement/ladder/idleLFoot_a577ed1c.anim` | D / `5286200926167874180` | 1.650000 / 0.000000 / 0.000000 | 是 / XYZ |
| Ladder IdleR | `movement/ladder/idleRFoot_a97b0c56.anim` | D / `8266437188260118308` | 1.650000 / 0.000000 / 0.000000 | 是 / XYZ |
| Ladder Slide | `movement/ladder/slideDown_7eb08b0e.anim` | D / `-3348832363347508244` | 1.233334 / 0.000000 / 0.000000 | 是 / XYZ |
| Ladder Up/FastUp | `movement/ladder/climbUp_e19a3e3e.anim` | D / `-1583469872925121363` | 0.666667 / 0.000000 / 1.671173 | 是 / XYZ |
| Ladder OffTop | `movement/ladder/getOffTop_268702a2.anim` | D / `-9091599289997982440` | 1.200000 / 1.500304 / 1.700000 | 否 / XYZ |
| Ladder OffBottom | `movement/ladder/getOffBottom_d70cf4df.anim` | D / `206611605536772059` | 0.366667 / 0.289268 / 0.538409 | 否 / XYZ |
| Ladder OnBottom | `movement/ladder/getOnBottom_31bf2647.anim` | D / `1613554221919877285` | 0.466667 / 0.259209 / 0.097767 | 否 / XYZ |
| Ladder OnTopRight | `movement/ladder/getOnTopSideStep_29d21fbd.anim` | D / `2157916873439846312` | 1.316667 / 1.875762 / 2.380516 | 否 / XYZ |
| Ladder OnTopLeft | `movement/ladder/getOnTopSideStepL_3c0cc54d.anim` | D / `-7795749212005273221` | 1.316667 / 1.873834 / 2.389416 | 否 / XYZ |
| Ladder Kick | `movement/ladder/kick_4c1881fe.anim` | D / `-2691430221077488388` | 1.233334 / 0.000000 / 0.000000 | 否 / XYZ |
| Ladder SlideToIdleR | `movement/ladder/slideDownToIdleRFoot_49385c34.anim` | D / `-7971969534597647429` | 0.666667 / 0.000000 / 0.000000 | 否 / XYZ |
| Ladder SlideEnter | `movement/ladder/climbToSlide_7935ca5b.anim` | D / `-5079333169948868019` | 0.166667 / 0.129613 / 0.423812 | 否 / XYZ |
| Ladder SlideToIdleL | `movement/ladder/slideDownToIdleLFoot_bda23708.anim` | D / `8061462572170815501` | 0.666667 / 0.000000 / 0.000000 | 否 / XYZ |
| Ladder SlowDown（正播） | `shared/climbDown_9eb66110.anim` | P / `273802978029527192` | 0.833333 / 0.000000 / 0.000000 | 是 / XYZ |

短弓收弓使用返回 BowIdle 的 0.10 s 交叉淡入。上半身持火把回落使用 TorchIdle 淡入。冻结与碎裂沿用阶段 3 已清洗方向增量片，从回收后的表现骨架取姿，无阶段 4 独立候选冰冻片。

## 第 7 章　脚本目录、精确接口、复位与兼容

### 7.1 既有文件的增量

下表脚本以 `Assets/Scripts/` 为根，`internal` 是运行写接口。所有旧重载继续存在并沿用旧默认行为。新增成员按本章签名接线。若某阶段 4 只读组件未绑定，旧分支不读取新增数据。

| 既有文件 | 已有入口与阶段 4 增量 |
| --- | --- |
| `Characters/Core/Character.cs` | 保留 `public void ResetCharacter()`、`public void SetWeightClassOverride(WeightClass weightClass)`、`internal float AdvanceLocalTime(float rawDt)`、`internal void TickControlAndAction(float rawDt,float simDt)`、`internal void TickLocomotionAndResources(float simDt)`、`internal void TickPresentation(float simDt,float localTimeScale)`、`internal void HandleDied()`。新增只读 `public CharacterStatsComponent Stats`、`public CharacterEquipmentComponent Equipment`、`public CharacterFocusComponent Focus`、`public CharacterRuneComponent Runes`、`public CharacterStatusEffectComponent StatusEffects`、`public CharacterInventoryComponent Inventory`、`public CharacterInteractionComponent Interaction`、`public bool IsBoss`、`internal float StatusTimeScale`。根逻辑一次获取，Model 在子层初始化。新增 `internal void TickStage4Temporal(float simDt)`，派发 §7.4 的正步计时，`_localTimeScale` 无新增写入入口 |
| `Characters/Core/CharacterActionComponent.cs` | 既有 `internal bool TrySubmit(in ActionRequest request)`、`Tick(float simDt)`、`FinishMotionStep(float simDt)`、`CancelCurrent(ActionCancelReason reason)`、`DiscardOldWeightRequest()`、`ForceEnterHitReaction(in HitReactionRequest reaction)`、`ForceEnterDeath()`。动作表扩到 Climb，以具体 Kind 分派准入。现行 `Kind>=Attack` 的条件只对旧战斗种类应用原校验。新增 `internal void DiscardEquipmentRequests(uint loadoutVersion)` 和 `internal bool CanPreserveReturn(ulong executionId)`。启动校验在替换旧 Action 前完成，A 记原/缩放步长，B3 使用同号结算。OffhandAttack 复用同一 AttackAction 实例，不可与主手攻击并行 |
| `Characters/Core/CharacterAction.cs` | 保留 `internal void Advance(float simDt)`、`internal bool CanStart(in ActionRequest request)`、`internal void StartExecution(in ActionRequest request,ulong executionId,bool paid)`。新增 `internal virtual bool TryReserveStartup(in ActionRequest request,ulong executionId)` 与 `internal virtual void CommitStartup(ulong executionId)`、`internal virtual void ReleaseStartup(ulong executionId)`。旧动作沿已有费用和启动流程。新增仅用 Stamina 的动作沿用旧准备流程，持有额外可预留资源的动作覆写事务方法。失败释放已占额度且不推进序号。新增 `internal virtual RpgPresentationSnapshot RpgPresentation { get; }`。复用 `PrepareStep(float simDt)` 与基类单调游标 |
| `Characters/Core/ActionRequest.cs` | 当前构造分别 7 参数、尾随 `in AttackCommand attack` 的 8 参数，保留 `SkipWarmup` 与 `ResumeBlock(Vector3,double,ulong)`。新增 `internal ActionRequest(ActionRequestKind kind,DodgeVariant variant,ActionTypeFlags type,int priority,Vector3 direction,double inputTime,ulong sourceExecutionId,in AttackCommand attack,in Stage4ActionCommand stage4)` 与 `internal Stage4ActionCommand Stage4 { get; }`。追加枚举号见 §5.2。现有表现快照保留 6 参数公有构造和 7 参数内部构造，另增带末尾 `in RpgPresentationSnapshot rpg` 的内部重载与 `internal RpgPresentationSnapshot Rpg { get; }` |
| `Characters/Core/ActionConfig.cs` | `public WeightProfile GetWeightProfile(WeightClass weightClass)`、10/15/20/25/30/40/45/50 常量和 QueueTtl 保留。增加 `public const int AutoClimbPriority=11, BowAimPriority=16, InteractPriority=18, UseItemPriority=19, CastRunePriority=24, ClimbPriority=27` |
| `Characters/Controllers/PlayerInputComponent.cs` | `public CharacterControlInput Sample(float rawDt)` 和三种旧快照入口保留。新增 `internal void ConfigureStage4Input()`、`internal void InjectSnapshot(in Stage4InputSnapshot snapshot)`。使用现有持有/沿读法和缓冲，保留阶段 3 的副手释放沿与连续持有基线 |
| `Characters/Controllers/CharacterControlInput.cs`、`PlayerController.cs` | 给 CharacterControlInput 追加 `internal Stage4InputFrame Stage4 { get; }`，现有构造的完整参数原样委托到尾随 `in Stage4InputFrame stage4` 的重载。`WithoutEdges()` 清 Stage4 边沿但保留持有与瞄准，`WithoutStealth()` 保留 Stage4。Controller 沿用 `public override void Tick(float rawDt,float simDt)`、`internal override void PostTargetingTick(float simDt)`。新增 `public void SetInventoryOpen(bool open)`。采样/位移意图、选择、请求提交按 §5.2 |
| `Characters/Movement/CharacterMovementComponent.cs` | 保留 `BeginFrameIntent()`、`LimitSpeedThisFrame(float metresPerSecond)`、`BlockMoveThisFrame()`、`SetSpeedMultiplier(int sourceKey,float multiplier)`、`RemoveSpeedMultiplier(int sourceKey)`、`SuppressSprintThisFrame()`、`SetOverrideVelocityThisFrame(Vector3 averageVelocityXZ,Vector3 endVelocityXZ)`、`AddDisplacementThisFrame(Vector3 worldDelta)`。新增 `internal void SetActionSpeedMultiplierThisFrame(int sourceKey,float multiplier)`，当帧键在 BeginFrameIntent 清零回单位元，速度先乘后限 |
| `Characters/Movement/CharacterRotationComponent.cs` | 新增 `internal void RequestPlatformYawThisFrame(float deltaYaw)`，被动平台 yaw 与本次最终动作或自主角在根定义合成。普通 720°/s 与既有 RTTM 预算保留 |
| `Characters/Movement/LocomotionMode.cs`、`CharacterMotorComponent.cs` | 保留 Grounded=0、Airborne=1 并追加 `Climbing=2`。沿用 `Submit(in MotionStep step)`、`Tick(float simDt)`、`StopJumpDrive(ulong executionId)`、`public void Teleport(Vector3 position)`。新增 `internal void Teleport(Vector3 position,ulong preserveReturnExecutionId)`、`internal bool TryGetWallDirection(out Vector3 worldDirection)`、`internal bool TryFindClimbEdge(Vector3 direction,out ClimbPlan plan)`、`internal bool TryEnterClimbing(ulong executionId,in ClimbPlan plan)`、`internal void SubmitClimb(ulong executionId,in ClimbPlan plan,Vector3 delta,bool complete)`、`internal void ExitClimbing(ulong executionId,bool tryGrounded)`、`internal void SetPlatformStep(in PlatformMotionSample sample,float rawDt)`。持久 ID 与生命代次校验，原探地结果仍为实支撑 |
| `Characters/Combat/CharacterHealthComponent.cs` | 既有 `public float CurrentHP`、`MaxHP`、`BodyArmor`、事件 `HealthChanged` 与 `Died`、`internal float ApplyDamage(float amount)`、`internal void PublishCurrent()`。新增只读 `public float RallyAmount`、`public double RallyTime`、`internal bool FrozenShatter`、`public event Action<float> RallyChanged`。新增 `internal float ApplyDamage(float amount,bool shatterOnLethal)`、`internal float Heal(float amount)`、`internal void ApplyRallyFromImpact(float amountTaken)`、`internal float RecoverRally(float amountTaken)`、`internal void TickRally(float simDt)`、`internal void TickRecovery(float simDt)`、`internal void ClearRally()`、`internal void RestoreForRest()`、`internal void ReconcileStatLimits()`。有效上限读取注册的 Stats |
| `Characters/Combat/CharacterStaminaComponent.cs` | 保留 `CanStartCost(float cost)`、`TrySpendStartup(float cost,float freezeSeconds,ulong executionId,bool permitDerivedWaiver)`、`FreezeRecovery(float seconds)` 与 `SpendBlockImpact(float cost)`。新增 `internal void PrepareActionRecovery(CharacterAction action,float start,float end,float actionRate,float simDt)`，以 `simDt` 为积分总步长，无内部切点时计入完整步长，跨切点时按 §4.4 用理论 `actionDt` 切分并给末段分配余量。旧三参走旧逻辑。新增 `internal void RestoreForRest()`、`internal void ReconcileStatLimits()`，Stage4 读 MaxStamina/StaminaCap/StaminaRegen/RunStaminaCost 及动作费用，档位倍率与动作回复时长分别算 |
| `Characters/Combat/CharacterCombatComponent.cs`、`DefenseSnapshot.cs` | 保留 `Weapon`、`Shield`、`ParrySucceeded`、`BeginAttack(ulong executionId)`、`TryQueueHit(in DamageRequest request)`、`CaptureDefense()` 与 `ApplyResult(in DamageResult result)`。新增 `internal ShieldDefinition OffhandHoldProfile { get; }`、`internal void ApplyEquipment(in EquipmentSnapshot snapshot)`、`internal event Action<bool> TorchRaisedChanged`、`internal void SetTorchRaised(bool raised)`、`internal RpgStrikeSnapshot CaptureStrike(ItemId sourceItem,DamageDelivery delivery,DamageSchool school,DamageFlags flags,bool isCharged,float focusOnHitBase)`。可选武器的反震时长回退仍由原 WeaponDef 或有效共享配置取得，空手训练变体无无效引用。防御捕获只在有效 Shield 实体上读取 IsBlocking，TorchHeld 单独表现 |
| `Characters/Combat/DamageRequest.cs`、`DamageResult.cs`、`Game/DamageSystem.cs` | 保留 §7.3 的旧构造。`DamageSystem.Enqueue(in DamageRequest request)`、`FlushQueue()` 仍是场景结算入口，扩展主/次载荷，新增 `internal bool EnqueueStatus(in DamageRequest request)` 供状态，经同一个排序/容量保护。结果归档学校、Flags、应用积蓄与冻结致死型 |
| `Characters/Combat/Actions/AttackAction.cs`、`BlockAction.cs`、`ParryAction.cs`、`DeathAction.cs` | Attack 保留 `internal AttackAction(Character owner)`、费用、恢复和表现接口，新增 `internal WeaponDefinition ActiveWeapon { get; }`，Offhand 固化火把快照。Block 读 OffhandHoldProfile 走原持键/回复/移动，Parry 启动仍需有效 Shield，死亡消费 Health.FrozenShatter 选择快照，原构造和恢复接口保持 |
| `Characters/Combat/HitboxComponent.cs`、`Items/WeaponDefinition.cs`、`Items/AttackDefinition.cs` | 保留 `internal void TickSweep(AttackDefinition attack,ulong executionId,float t0,float t1)`，新增 `internal void TickSweep(AttackDefinition attack,ulong executionId,float t0,float t1,in RpgStrikeSnapshot strike)`。Stage4 在同时间片增加资源碰撞查询。WeaponDefinition 保留 `public int DamageSchool` 与 `public AttackDefinition GetAttack(AttackRoute route,int index)`，旧枚举旧路线数据有效。AttackDefinition 公开既有 `TryGetTrack(int index,out HitTrack track)`，新增 `internal Vector3 EvaluateLogicRoot(float time)` 与 `internal bool HasLogicRoot { get; }`，读取对应 §6.3 的四个 QDB 分量，旧攻击沿原 EvaluateLunge 路径 |
| `Characters/Presentation/CharacterAnimationComponent.cs`、`UI/PlayerHUDView.cs` | 保留 `internal void Tick(float simDt,float localTimeScale)`。先写全局 Animator.speed，序号同相变化按同一路径处理，阶段 4 的请求种类优先，旧分派保持。HUD 原 `public void Bind(Character character)` / `Unbind()` 与 Source、HealthFill、StaminaFill、Weapon、Shield 保留，新增 `public float FocusFill`、`public float RallyStartFill`、`public float RallyEndFill`、`public Stage4Feedback LastFeedback` 与背包面板绑定 |
| `Game/CharacterSimulationManager.cs` | 保留 `public bool Register(Character character)`、`public void Unregister(Character character)`、`public bool ManualDrive`、`internal void SimulateFrame(float rawDt)`、`internal DamageSystem Damage`、`internal bool TryGetHurtbox(int colliderInstanceId,out CharacterHurtboxComponent hurtbox)`。新增 `internal Stage4World World { get; }`、`internal void ConfigureStage4(Stage4World world)`、`internal bool QueueReturnTeleport(Character character,Vector3 destination,ulong executionId)` 和 `internal bool QueueRespawn(Character character,Vector3 destination)`。World 投射物、平台、时序与角色处理见 §7.4，旧 World 空路径只有原帧序与 SyncCount |
| `Editor/Stage3AttackBaker.cs` | 保留现有阶段 3 烘焙入口，不写原 Asset。新增 `internal static void BakeStage4(Transform model,Transform socket,AttackDefinition target,AnimationClip rawClip,WeaponDefinition weapon)`，用目标时间轴与碰撞定义烘焙 |
| `Assets/Tests/EditMode/ArchitectureRedlineTests.cs` | 保留全 Scripts 扫描、两个 Update 放行与所有旧 TestCase 名。新增向 §1.3 的阶段 4 断言，不允许目录豁免 |

`DodgeConfig.cs` 的 `public Definition GetDefinition(DodgeVariant variant)`、`DodgeAction(Character owner,DodgeConfig config)`、`CanDerive(Vector3 direction,double inputTime)` 及原动作类签名不需要变更。新负载通过 ActionComponent 选择旧定义。`Stage3AnimationClips.cs` 与 `Stage3CombatSetupMenu.cs` 为只读源和命名基准，Stage4 的生成写入口独立。

### 7.2 新增文件清单与公开/内部入口

除表列 API，跨系统的运行期写接口用 internal。声明为角色组件的类型继承 `CharacterComponentBase`。初始化与绑定遵循该基类的 `OnInitialize()`、`OnBindEvents()`、`OnUnbindEvents()` 和 `public override void ResetComponent()` 契约。每个 Action 为一个缓存的普通 C# 类，五个动作均覆写 `protected void OnStart(in ActionRequest request)`、`protected void Tick(float simDt)`、`protected void OnEnd()`、`protected void OnCancel(ActionCancelReason reason)` 及基类 Duration。仅有预留事务的动作覆写相应预留钩子。

| 新文件（相对 Assets/Scripts）与命名空间 | 类型与签名 |
| --- | --- |
| `Characters/Stats/CharacterStatsComponent.cs` · Game.Characters.Stats | `public sealed CharacterStatsComponent`。`public bool IsDirty { get; }`、`public float ExpectedHealth { get; }`、`public float ExpectedDamage { get; }`、`public event Action StatsChanged`、`public float GetStat(StatType type)`、`public float GetStat(StatType type,float baseValue)`。`internal void MarkDirty()`、`internal void RebuildIfDirty()` |
| `Characters/Stats/Stage4StatsConfig.cs`、`StatType.cs`、`StatValue.cs`、`StatModification.cs`、`StatsConversionFlags.cs` · Game.Characters.Stats | `public sealed Stage4StatsConfig : ScriptableObject` 暴露 `public ReadOnlySpan<StatModification> BaseStats`、`public float ExpectedHealth`、`ExpectedDamage`、`public bool IsBoss` 只读项。其余枚举/值类型见 §7.3 |
| `Characters/Equipment/CharacterEquipmentComponent.cs`、`EquipmentSlot.cs`、`EquipmentSnapshot.cs` · Game.Characters.Equipment | `public sealed CharacterEquipmentComponent`。`public EquipmentSnapshot Current { get; }`、`public ItemDefinition GetEquipped(EquipmentSlot slot)`、`public event Action<EquipmentSnapshot> EquipmentChanged`。`public bool TryEquip(EquipmentSlot slot,ItemId item)`、`public bool TryUnequip(EquipmentSlot slot)`。`internal bool TryCycle(bool mainHand,bool offHand)`、`internal void ReconcileLoad()`、`internal void PublishCurrent()`，内部读取初装表和当前有效项 |
| `Items/ItemDefinition.cs`、`ItemId.cs`、`HandType.cs`、`FarmToolType.cs` · Game.Items | `public sealed ItemDefinition : ScriptableObject`，只读 Id、Kind、HandType、WeaponClass、WeaponType、QuiverType、Weight、MaxItemsInStack、Weapon、Shield、Glow/HoldProfile、CollectionTool、View、Icon、Use/BowProfile、Modifiers、Conversion。精确类型见 §7.3。`public bool Accepts(EquipmentSlot slot)`。其余同名枚举见 §7.3 |
| `Characters/Combat/CharacterFocusComponent.cs` · Game.Characters.Combat | `public sealed CharacterFocusComponent`。`public float CurrentFocus { get; }`、`public float MaxFocus { get; }`、`public event Action<float,float> FocusChanged`、`public bool CanSpend(float amount)`，`internal bool TrySpend(float amount)`、`internal float AddFocus(float amount)`、`internal void Tick(float simDt)`、`internal void ReconcileStatLimits()`、`internal void PublishCurrent()` |
| `Characters/Combat/CharacterRuneComponent.cs`、`RuneDefinition.cs` · Game.Characters.Combat | `public sealed CharacterRuneComponent`。`public RuneDefinition GetRune(int slot)`，索引前二武器、后二实用。`internal bool TrySubmit(int slot,Vector3 direction,double inputTime)`。`public sealed RuneDefinition : ScriptableObject`，公开只读 `RuneKind Kind`、`ItemId RequiredWeapon`、`float FocusCost`、`float Duration`、`float Anchor`、`AttackDefinition Attack`、`DamageSchool School`。嵌套 `RuneKind` 的编号依 §2.5 行序 0–5 |
| `Characters/Combat/DamageSchool.cs`、`DamageFlags.cs`、`DamageDelivery.cs`、`RpgStrikeSnapshot.cs` · Game.Characters.Combat | 枚举及 readonly struct 的字段和构造见 §7.3 |
| `Characters/Combat/Actions/BowAimAction.cs`、`CastRuneAction.cs` · Game.Characters.Combat.Actions | `sealed BowAimAction : CharacterAction`、`sealed CastRuneAction : CharacterAction`。构造为 `internal BowAimAction(Character owner)` 与 `internal CastRuneAction(Character owner)`，Bow 提供 `internal bool CanQueueFollowUp(uint pressId)`，Rune 提供 `internal bool IsReturnSuccess { get; }`、`internal bool TryCancelReturn()` 与 `internal void NotifyReturnCommitted(ulong executionId)` |
| `Characters/Status/CharacterStatusEffectComponent.cs` · Game.Characters.Status | `public sealed CharacterStatusEffectComponent`。`public float TimeScaleMulti { get; }`、`public bool IsFrozen { get; }`、`public StatusSnapshot GetStatus(DamageBuildupType type)`、`public event Action<StatusSnapshot> StatusChanged`、`internal float ApplyBuildup(DamageBuildupType type,float amount,in DamageRequest source)`、`internal bool TryApply(ModifierDefinition definition,ItemId sourceItem)`、`internal void Tick(float simDt)`、`internal void ClearNegative()`、`internal void OnOwnerDied()`、`internal void PublishCurrent()`。积蓄返回该笔实加量，合成因素从实例状态读取 |
| `Characters/Status/StatusEffectConfig.cs`、`DamageBuildupType.cs`、`StatusSnapshot.cs`、`ModifierDefinition.cs`、`ModifierExclusiveGroup.cs` · Game.Characters.Status | `public sealed StatusEffectConfig : ScriptableObject` 的 `public BuildupProfile GetProfile(DamageBuildupType type)` 返回嵌套只读配置，字段 `float Coefficient, DrainDelay, AccumulatingRate, ActiveRate` 与 `bool IgnoreWhenActive`。`public sealed ModifierDefinition : ScriptableObject` 有 `public int StableId`、`public float Duration`、`public DurationStacking Stacking`、`public ModifierExclusiveGroup Group`、`public bool RemoveOnDeath`、`public bool IsNegative`、`public ReadOnlySpan<StatModification> Stats`，枚举与快照见 §7.3 |
| `Characters/Inventory/CharacterInventoryComponent.cs`、`ItemStack.cs`、`InventoryReservation.cs` · Game.Characters.Inventory | `public sealed CharacterInventoryComponent`，`public int Capacity`、`public float FoodCooldownRemaining`、`public ItemId FoodSlot`、`public int SelectedQuickIndex`、`public event Action InventoryChanged`、`public event Action<float> FoodCooldownChanged`。`public ItemStack GetSlot(int index)`、`public int Count(ItemId item)`、`public ItemId GetQuickSlot(int index)`、`public bool SetQuickSlot(int index,ItemId item)`、`public bool SelectQuickSlot(int index)`、`public bool SetFoodSlot(ItemId item)`、`internal bool TryAddAll(ReadOnlySpan<ItemStack> items)`、`internal bool TryReserve(ItemId item,ulong executionId,out InventoryReservation reservation)`、`internal bool Commit(in InventoryReservation reservation)`、`internal void Release(in InventoryReservation reservation)`、`internal void Tick(float simDt)`、`internal void StartFoodCooldown()`、`internal void PublishCurrent()` |
| `Characters/Interaction/CharacterInteractionComponent.cs`、`Stage4Feedback.cs` · Game.Characters.Interaction | `public sealed CharacterInteractionComponent`，`public InteractableComponent Current { get; }`、`public InteractableComponent RegisteredWhisper { get; }`、`public event Action<InteractableComponent> FocusChanged`、`public event Action<Stage4Feedback> Feedback`、`public event Action<ItemId,ulong,bool> ToolVisualChanged`。`internal void Tick(float simDt)`、`internal bool TrySubmit(double inputTime)`、`internal void ApplyRestEffects(InteractableComponent whisper)`、`internal void SuppressSprint()`、`public bool TryRespawn()` |
| `Characters/Inventory/Actions/UseItemAction.cs`、`Characters/Interaction/Actions/InteractAction.cs` | 对应 Game.Characters.Inventory.Actions 与 Game.Characters.Interaction.Actions，普通 sealed Action，构造为 `internal UseItemAction(Character owner)` 与 `internal InteractAction(Character owner)`，UseItem 实现 `IStaminaRecoveryModifyingAction` 和 `public float GetStaminaRecoveryMultiplier(float actionTime)`。Interact 的工具及形状身份来自请求快照 |
| `Characters/Movement/ClimbConfig.cs`、`ClimbPlan.cs`、`Characters/Movement/Actions/ClimbAction.cs` | ClimbConfig 为 `public sealed ScriptableObject`，`public EdgeProfile GetEdge(int index,bool greatsword)`、`internal double EvaluateLadderCurve(LadderState state,bool fast,double phase)`。嵌套 `EdgeProfile` 暴露 `IdealHeight/Duration/InterruptibleTime/ScalableYEnd/RotationSpeed`（float）与 `AnimationClip Clip`。`ClimbPlan` 见 §7.3。动作在 Game.Characters.Movement.Actions，`internal ClimbAction(Character owner)`、`public float GetStaminaRecoveryMultiplier(float actionTime)` |
| `World/IInteractable.cs`、`InteractableComponent.cs`、`LadderComponent.cs`、`MovingPlatformComponent.cs`、`PlatformMotionSample.cs` · Game.World | `public interface IInteractable` 读 `int StableId`、`int InteractionPriority`、`Vector3 Anchor`，`bool CanInteract(Character actor)`。`public sealed InteractableComponent : MonoBehaviour,IInteractable` 附 `public uint StateVersion`、`public InteractionKind Kind`、`public float ResourceHp`、`internal bool Contains(Vector3 foot,Vector3 forward)`、`internal bool TryCommit(Character actor,uint version,ulong executionId,int phase)`、`internal bool TryApplyResourceDamage(in ResourceImpactRequest request)`。`public sealed LadderComponent : MonoBehaviour` 提供只读 `Vector3 Bottom/Top/ExitBottom/ExitTop/Outward`、`public bool CanKickDown`、`internal bool TryPlan(Character actor,bool kick,out ClimbPlan plan)`、`internal bool Deploy(ulong executionId)`。`public sealed MovingPlatformComponent : MonoBehaviour`，`public int StableId`、`internal void Advance(float rawDt)`、`internal PlatformMotionSample Sample(Vector3 previousFoot)` |
| `World/ProjectileSystem.cs`、`ProjectileLease.cs`、`ProjectileLaunch.cs`、`ResourceImpactRequest.cs` · Game.World | `internal sealed class ProjectileSystem`，`internal ProjectileSystem(Stage4World world,int arrowCapacity,int bombCapacity)`、`internal bool TryReserve(ProjectileKind kind,Character owner,ulong executionId,out ProjectileLease lease)`、`internal bool TryLaunch(in ProjectileLease lease,in ProjectileLaunch launch)`、`internal void Release(in ProjectileLease lease)`、`internal void Tick(float rawDt)`、`internal void ReleaseOwner(Character owner,uint lifeGeneration)`、`internal void Reset()`。另三个只读值类型见 §7.3 |
| `Game/Stage4World.cs`、`Stage4WhiteboxStation.cs` · Game | `public sealed Stage4World : MonoBehaviour`，内部配 ProjectileSystem、稳定注册表、统一暂停与受击/休息锚。`public void SetPaused(bool paused)`、`internal void AdvancePlatforms(float rawDt)`、`internal bool TryGetInteractable(int colliderId,out InteractableComponent target)`、`internal bool TryGetPlatform(int colliderId,out MovingPlatformComponent platform)`、`internal bool TryQueueResourceImpact(in ResourceImpactRequest request)`、`internal void CommitResourceImpacts()`。`public sealed Stage4WhiteboxStation : MonoBehaviour`，`public bool Perform(Character hero,StationCommand command)`，嵌套 StationCommand 为 Focus、EquipmentKit、ResetActor、ToggleInfiniteArrows、ResetWorldFixture |
| `Characters/Presentation/CharacterModelComponent.cs`、`RpgPresentationSnapshot.cs` · Game.Characters.Presentation | Model 为角色组件，`public bool TorchLit { get; }`、`internal void PublishModel()`，Unity 初始化缓存四 Socket 和预建视图。`RpgPresentationSnapshot` 只读值见 §7.3 |
| `Characters/Core/Stage4ActionCommand.cs`、`Characters/Controllers/Stage4InputFrame.cs`、`Stage4InputSnapshot.cs` | 对应 Core/Controllers 命名空间。readonly 请求、解析帧及测试输入见 §7.3 |
| `Editor/Stage4AssetSetupMenu.cs`、`Stage4AnimationClips.cs`、`Stage4Animator.cs`、`Stage4WhiteboxSetupMenu.cs` · Game.Editor | 两菜单均 `public static void Setup()` 加独立 MenuItem。路径 `Tools/3DARPG/Stage 4/Assemble RPG Assets` 与 `Tools/3DARPG/Stage 4/Assemble Exploration Whitebox`。Clips 为 `internal sealed Stage4AnimationClips : IDisposable`，`internal void CleanCopies()`、`internal AnimationClip Get(string key)`、`internal AnimationClip GetRaw(string key)`、`public void Dispose()`。Animator 为 `internal static class Stage4Animator`，`internal static AnimatorController Build(Transform model,Stage4AnimationClips clips)` |
| `Tools/Stage4/extract_static_models.py`（仓库根相对） | §6.1 的离线 CLI。独立输出导入 JSON、材质/纹理、原始数据曲线与校验报告。运行时无 Python 依赖 |
| `Assets/Tests/EditMode/Stage4RpgEditModeTests.cs`、`Assets/Tests/PlayMode/Stage4RpgPlayModeTests.cs`（仓库根相对） | 使用现有 EditMode/PlayMode 测试程序集及 InternalsVisibleTo。TestCase 按 §8.3 唯一 ID 与子例命名 |

### 7.3 值类型、枚举与兼容构造

值类型均为 `readonly struct`，只读属性按表列顺序。没有值的请求/快照以 `default` 表示，无所关联的角色、定义和租约不得解引用。输入命令只包含值和场景内只读引用，缓存时保留生命代次和版本。SO 的序列化字段用私有后备字段与可序列化记录，装配/初始化构成只读值视图。禁止每次 Get 或 Tick 临时构建数组。

| 类型 | 状态、字段与精确构造 |
| --- | --- |
| `StatType : int`、`StatsConversionFlags : int` | 项目 `StatType` 按下列分组的声明顺序连续从 0 编号，末尾 Count。转换标志为 [Flags]，None=1、MaxHealth_MaxFocus=2，零值为单次聚合初值 |
| `public StatValue`、`public StatModification` | `StatValue(float baseValue,float percentage,float compoundingPercentage)`，只读 float Base、Percentage、CompoundingPercentage、Final，`public static StatValue Identity` 为 (0,1,1)。`public StatValue Add(in StatValue other)` 与 `public StatValue Add(in StatModification other)` 返回新值。`StatModification(StatType type,float flat,float additive,float compoundingDelta)`，只读 Type、Flat、Additive、CompoundingDelta。默认零仅适用 StatModification |
| `public enum EquipmentSlot` / `public EquipmentSnapshot` | 槽值 Head=0、Chest=1、Legs=2、Hands=3、LeftHand0=5、LeftHand1=6、LeftHand2=7、RightHand0=9、RightHand1=10、RightHand2=11、Ring0=12、Ring1=13、Ring2=14、ToolAxe=28、ToolPickaxe=29、ToolShovel=30。快照 `internal EquipmentSnapshot(uint version,int rightIndex,int leftIndex,ItemDefinition right,ItemDefinition selectedLeft,ItemDefinition effectiveLeft,bool leftHidden,float equippedWeight,float loadRatio,WeightClass weightClass)`，只读属性按同名首大写输出 |
| `public enum ItemId`、`HandType`、`FarmToolType` | ItemId 的 None=0。依 §2.2 六手持行顺序 Sword=1、Greatsword=2、ShortBow=3、WoodenShield=4、GlacialGreatshield=5、Torch=6，Helmet/Armor/Pants/Gloves=7–10，AgilityRing/ScarletRing/SolaceRing=11–13，CopperAxe/CopperPickaxe/CopperShovel=14–16，MushroomSoup/Jerky/FocusVial/FlamescaleOil/ConcussiveBomb=17–21，StandardArrow/CopperOre/Wood/ExcavatedLoot=22–25。HandType 依 §2.2 为 None=0、OneHandedMeleeWeapon=1、TwoHandedMeleeWeapon=2、Shield=3、OffHandWeapon=4、RangedMainHandWeapon=5、Quiver=6。FarmToolType=NoTool(-1)、Hoe(0)、WateringCan(1)、Axe(2)、Pickaxe(3)、Shovel(4)、FishingRod(5) |
| `ItemDefinition` 只读数据 | `ItemId Id`、`ItemKind Kind`（Equipment、Tool、Food、Consumable、Ammo、Resource，依次 0–5）、`HandType HandType`、`int WeaponClass/WeaponType/QuiverType/MaxItemsInStack`、`float Weight`、`WeaponDefinition Weapon`、`ShieldDefinition Shield/HoldProfile`、`bool Glow`、`FarmToolType CollectionTool`、`GameObject View`、`Sprite Icon`、`UseProfile Use`、`BowProfile Bow`、`ReadOnlySpan<StatModification> Modifiers`、`StatsConversionFlags Conversion`。UseProfile 含 `float Duration/Anchor/MovementMultiplier/RecoveryMultiplier/DirectHeal`、`bool AllowMovement`、`ModifierDefinition Modifier`、`ProjectileKind Projectile`。BowProfile 含 §2.4 对应只读 `float Windup/Resolve/ChargedResolve/Release/ChargedRelease/QuickDuration/QuickRelease/FollowDuration/FollowRelease/TargetSmoothTime/SmoothTime/MaxYawSpeed/ChargeSpeed` 与 `ProjectileKind Projectile` |
| `public ItemStack`、`internal InventoryReservation` | `ItemStack(ItemId item,int count)`，只读 Item/Count。`InventoryReservation(int slot,ItemId item,ulong executionId,uint lifeGeneration,uint revision)`，含 Slot、Item、ExecutionId、LifeGeneration、Revision。整份预留生效前占据可用计数但不改公开数量 |
| `public enum DamageSchool` / `DamageFlags` / `DamageDelivery` | DamageSchool 枚举按 §2.6 原编号。DamageFlags 为 [Flags]，None=0，Continuous=0x1，SpecialAttack=0x1000，EnforceFocusGain=0x40000。DamageDelivery 顺序 Legacy=0、Melee、WeaponRune、Arrow、Explosion、Periodic、Cascade |
| `internal RpgStrikeSnapshot` | `RpgStrikeSnapshot(ItemId sourceItem,DamageSchool school,DamageDelivery delivery,DamageFlags flags,float damageFlat,float additiveMultiplier,float compoundingMultiplier,float buildupMultiplier,float focusOnHitBase,float fireDotMultiplier)`。同名只读属性，WeaponBaseDamage 和 MoveCompoundingMod 仍由 DamageRequest 原字段承载。Legacy 的乘数归既有分支 |
| `public enum DamageBuildupType / ModifierExclusiveGroup`、`public StatusSnapshot` | 类型 Burn=0、Frost=1、Shock=2、Infection=3。组选 None=0、WeaponOil=1。`ModifierDefinition.DurationStacking` 含 RefreshDuration=0、AddDuration=1。`StatusSnapshot(DamageBuildupType type,float level,float threshold,bool active,float sinceLastAdd)`。只读 Type、Level、Threshold、Active、SinceLastAdd。另读 Normalized=Threshold>0?Clamp01(Level/Threshold):0 |
| `public Stage4Feedback` | `Stage4Feedback(Reason code,ItemId item,FarmToolType tool,float remaining)`，只读 Code/Item/Tool/Remaining。嵌套 Reason 截面为 None=0、InventoryFull、FoodOnCooldown、NoAmmo、PoolFull、ToolRequired、NoWhisperRegistered、BlockedDestination、IncompatibleSlot、ActionBusy、NoFocus、WrongWeapon。缺省字段 Item/Tool 无值，Remaining 为剩余冷却秒 |
| `internal Stage4ActionCommand` | `Stage4ActionCommand(ItemId item,int runeSlot,InteractableComponent target,uint targetVersion,uint loadoutVersion,uint pressId,BowMode bowMode,in ClimbPlan climb)`。只读 Item、RuneSlot、Target、TargetVersion、LoadoutVersion、PressId、Mode（BowMode 类型）、Climb。嵌套 BowMode 依次 None、Quickshot、FollowUp、Aim。请求种类决定哪些字段必填 |
| `internal Stage4InputFrame`、`internal Stage4InputSnapshot` | 前者 `Stage4InputFrame(Stage4InputFrame.Buttons held,Stage4InputFrame.Buttons pressed,Stage4InputFrame.Buttons released,uint aimPressId,uint itemPressId,Vector3 aimWorldDirection,int runeSlot)`，只读 Held/Pressed/Released/AimPressId/ItemPressId/AimWorldDirection/RuneSlot。Buttons 为 [Flags]，顺序从 1 左移的位为 CycleRight、CycleLeft、UseFood、UseQuick、Interact、Aim、OffhandAttack、Rune0、Rune1、Rune2、Rune3、Inventory、DebugFocus。无符文沿时 RuneSlot=-1。快照 `Stage4InputSnapshot(in Stage3InputSnapshot stage3,Stage4InputFrame.Buttons held,Vector3 aimWorldDirection)`，注入边沿由相邻 held 帧和原始时钟生成，不接受与旧输入相互矛盾的离散沿 |
| `internal ClimbPlan`、`public LadderState : int` | `ClimbPlan(Vector3 startFoot,Vector3 targetFoot,Vector3 outward,LadderComponent ladder,LadderState entryState,int edgeIndex,uint version)`，只读字段同名首大写。EdgeIndex=-1 表示梯子。LadderState 在 `World/LadderState.cs`，枚举编号按 §5.4 |
| `internal PlatformMotionSample` | `PlatformMotionSample(int stableId,Pose previous,Pose current,Vector3 footDelta,float yawDelta)`，只读 StableId、Previous、Current、FootDelta、YawDelta。StableId=0 为空样本。脚点步速度独立传 rawDt |
| `internal ProjectileLease / ProjectileLaunch / ResourceImpactRequest` | `ProjectileLease(ProjectileKind kind,int slot,uint token,Character owner,uint generation,ulong executionId)`。`ProjectileLaunch(Vector3 position,Vector3 initialVelocity,float radius,float lifetime,float gravity,float frameOffset,in RpgStrikeSnapshot strike,float baseDamage,float poiseDamage,bool knockdown)`。`ResourceImpactRequest(InteractableComponent target,uint generation,Character actor,uint actorGeneration,ulong executionId,int subDamageId,float sampleTime,ItemId tool,float rawDamage)`。各属性同名首大写。`World/ProjectileKind.cs` 的公开枚举 None=0、Arrow=1、Bomb=2。失效租约不能提交或释放别人的槽 |
| `internal RpgPresentationSnapshot` | `RpgPresentationSnapshot(ulong executionId,PhaseKind phase,ItemId item,float time,float duration,float progress,ulong failureExecutionId,bool shatter)`，固定属性 ExecutionId、Phase、Item、Time、Duration、Progress、FailureExecutionId、Shatter。嵌套 PhaseKind 包含 Idle、TorchWarmup、TorchHeld、TorchAttack、BowAim、BowWindup、BowFullHold、BowRelease、RuneCast、ReturnStart、ReturnLoop、ReturnSuccess、ReturnFail、ItemStart、ItemAim、ItemCommit、InteractEnter、InteractLoop、InteractExit、Edge、Ladder、FrozenShatter。数据结合 ItemId、逻辑 ActionRequest.Kind 和梯子状态路由至 §6 |

Stage4 的 `StatType` 分组按以下顺序合并成单一枚举。括号中的通用项与子项在查询时合并。

- 资源。MaxHealth、HealthCap、HealthRegen、HealthDrain、Healing、HealthRally、MaxStamina、StaminaCap、StaminaRegen、RunSPRecoveryMulti、StaminaCost、ActionStaminaCost、AttackStaminaCost、RunStaminaCost、MaxFocus、FocusCap、FocusRegen、FocusDrain、FocusGain、FocusGainOnHit。
- 负载/移动。EquipmentLoad、EquippedWeight、MovementSpeed、SlowDown。
- 输出。OverallDamageDealt、Damage、AttackDamage、NormalAttackDamage、ChargedAttackDamage、RuneDamage、FireDamage、IceDamage、LightningDamage、PlagueDamage、FireDamageOverTime。
- 防御。Armor、PhysicalArmor、ShieldArmor、ElementalArmor、FireArmor、IceArmor、LightningArmor、PlagueArmor、DamageTaken、PhysicalDamageTaken、ElementalDamageTaken、FireDamageTaken、IceDamageTaken、LightningDamageTaken、PlagueDamageTaken、BleedDamageTaken、PoiseDefense、StaggerTaken。
- 异常。BuildupThresholdCoefficient、BuildupDealt、BurnBuildupDealt、FrostBuildupDealt、ShockBuildupDealt、InfectionBuildupDealt、BuildupResistance、BurnBuildupResistance、FrostBuildupResistance、ShockBuildupResistance、InfectionBuildupResistance、BuildupRecoveryRate、BurnBuildupRecoveryRate、FrostBuildupRecoveryRate、ShockBuildupRecoveryRate、InfectionBuildupRecoveryRate。

`StatClass` 的全部默认底值与父项见 §3.1。攻击/跑步费用按表合成。RunSPRecoveryMulti 在符合回复条件的跑步段额外乘一次，按原规则实际付费的跑步帧不回复。异常回复以 §2.6 对应该阶段的 RecoveryRate 作为显式底值，合成通用与对应异常修饰。阶段 3 的零抗性与护甲默认无同名累加。双槽合成对新增 Stats 读 StaggerTaken 和 PoiseDefense。Frost 乘算增量 -1 使 StaggerTaken 归 0。保留原 `PoiseConfig` 曲线及霸体参与方式。

`DamageRequest` 的现有内部构造为下列参数序列。新增重载只在结尾增加 `in RpgStrikeSnapshot strike`。属性继续保持前 21 个字段，另有 `RpgStrikeSnapshot Strike`、`DamageSchool School`、`DamageFlags Flags`、`DamageDelivery Delivery`，后三项只读投影。旧构造默认交 `Legacy`，`School=Physical`，Flags=0。`PayloadKind` 保留 Primary/BlockRecoil/ParryStagger=0/1/2，追加 StatusCascade=3，Periodic 仍为主队列载荷。

~~~csharp
internal DamageRequest(Character attacker, Character target, uint attackerGeneration, uint targetGeneration,
    ulong actionExecutionId, int subDamageId, float sampleTime, Vector3 travelDirection,
    Vector3 attackerFoot, Vector3 targetFoot, float weaponBaseDamage, float moveCompoundingMod,
    float poiseDamage, float extraStagger, float kickbackMulti, bool parryable, bool breaksBlock,
    bool knockdown, float knockUpSpeed, bool isCharged, PayloadKind kind, int parentSequence)
~~~

`DamageResult` 保留原参数顺序，新增重载只在尾部追加 `DamageSchool school, DamageFlags flags, float buildupApplied, bool frozenShatter`。初始构造取 Physical、None、0、false。另有 `public float AmountTaken => HpSpent`。Outcome 原序 `Hit=0,Blocked=1,Invulnerable=2,Parried=3,Recoiled=4`，Taken 对照到 Hit，无新枚举号覆盖旧值。

~~~csharp
internal DamageResult(int sourceIndex, Character target, Outcome result, float hpSpent, float staminaSpent,
    float interruptionDamage, float staggerDamage, bool interruptionApplied, bool staggerApplied,
    bool brokenBlock, bool died, HitReactionRequest reaction)
~~~

### 7.4 初始化、帧序、有序复位与旧场景

初始化先缓存所有根组件和由自己拥有的表现子节点，下发 Owner 后按装备/基本配置、背包、Stats、生命与耐力/Focus、战斗和行为、外观依赖初始化。初始槽值与底表都准备好后启用第一次属性提交，发初值后再对外可交互。敌人仅在 Stage4 训练变体装 Stats 与 Status，必要的生命/耐、Combat 和训练控制沿用。没有玩家专属组件的旧角色保持可初始化。作用域为场景的对象通过序列化引用与既有注册表接线。

| 帧段 | 固定顺序 |
| --- | --- |
| 边界 | 先处理待移交、注册、复位和传送事务，校验场景/代次/执行号。Stage4 按父子顺序推进环境平台，随后与既有姿态一起 Physics.SyncTransforms 一次。平台姿态被全员共同查询，人物取位移合成前的统一帧初 pose |
| A0 | 每角色缓存脚点、原 LocalTimeScale 与正 simDt，World 缓存平台上一/当前位姿。在 A 顶开头无条件清移动/转向。Stage4 对活着角色显式调用 TickStage4Temporal(simDt) 完成 Status、Rally、HP 恢复与 Focus、Inventory 冷却，按时间界限切片，脏 Stat 即时补算 |
| A1 | 应用有效负载，采 PlayerInput，选择锁定/交互焦点，应用交互抑制和装备提交，计算普通动作优先级，然后 A 推 Action 逻辑，状态调整 actionDt。Stage4 World 在全员 A 后推进投射物一遍 |
| Flush | 全员 A 后 CaptureDefense，按阶段 3 稳定键结算 Primary/反向载荷/周期与级联，同步清过时动作与死亡状态。其后提交世界资源载荷。读已更新的受方状态，保持拼刀场景的旧双边去重 |
| B / C | Movement 提交唯一 MotionStep，Rotation 合成平台/动作 yaw，Motor 处理攀爬/平台/原地形运动，FinishMotionStep 按执行号对耐力时间切片，接着 Stamina 和 Combat 裁决。C 写 Animator.speed 并用快照切状态。全局 paused 时 A 意图仍清，已暂停的游戏状态不推进 |

`ResetCharacter()` 可以沿现有 Manager 请求延迟到边界。进入 `ResettingResources` 以防重入并抑制中间快照发布，按下列**严格次序**同步执行各角色组件。

**Action → Controller/输入 → StatusEffect → Inventory → Equipment → Stats → Health → Stamina → Focus → Combat → Rune → Interaction → Targeting → Movement → Rotation → Motor → 重应用档位 → Model → Animation。**

Action 先释放旧号的预留、工具、攀爬/平台接点、姿态和冻结。Controller/输入清沿并按当前硬件重建基线。StatusEffect 清修饰、槽及负速键。Inventory 清预留与饱腹冷却，保留物品与快捷配方。Equipment 清待行事务，保留已穿装备与左右选槽。两者完成后，Stats 用保留的装备和角色底值重算。Health/SP 恢复当前有效上限，Focus=0。Combat 清双槽、防御快照与命中去重，并同步本次有效装备快照。Rune 清过期请求。Interaction 保留场景低语，清焦点、工具占用和冲刺闸。

World 对此代次收回已飞与预留投射物，保持已开宝箱、掉落、资源点和世界时钟。Motor 清跳跃、平台、攀爬与击退，恢复进入 Climbing 前保存的 `stepOffset`，并按既有探地校准。重应用档位后 Model 重建显示，Animation 恢复阶段 3 默认播放速率与本次快照。最后清顿帧、恢复 Hurtbox、递增 `LifeGeneration`、置活，在注册边界应用已验安全的复活姿态。执行号保持单调。

离开 `ResettingResources` 后，按 **Health → Stamina → Focus → Combat(Poise) → Equipment → Inventory → StatusEffects → Model** 对已挂载组件一次性发布完整初值快照。每个组件在这轮按现有通知通道发布一次各自的初值，StatusEffects 按槽序发布四个初值。阶段 1–3 角色沿既有发布路径。

死亡在 Health 的唯一扣血事务同步开始。清 A 意图，注销交互、无敌、挂点和负面状态，强制切入 `DeathAction`，已入队的有效出手照常结算。仅当 `Health.FrozenShatter == true` 时逻辑收尾时长为 `0.35 s`，动画走碎裂分支。`Health.FrozenShatter == false` 的常规死亡保持 `1.50 s`，并沿用既有沉降、实支撑停稳和收尾语义。传送复用 `CharacterMotorComponent.Teleport(Vector3)` 原定位路径。新 `Teleport(Vector3,ulong)` 只有匹配被认可的 Return Success 号才保留动作，其它旧行为照常取消，运动样本在位置更新后统一同步 Hurtbox。

三套封版 Hero/场景与各自 Controller、DodgeConfig、输入资产、动画和验证清单均只读引用。阶段 4 单独输出 `Assets/GameData/Configs/Stage4/`（包括 `Stage4InputActions.inputactions` 与角色配置）、`Assets/Prefabs/Characters/Stage4/`、场景和 §6 的 Art/Controller。`Stage4AssetSetupMenu` 复制阶段 3 输入资产后，将 `Stage4InputActions.inputactions` 中 `Player/Interact` 的动作级 `interactions` 清空为 `""`。阶段 3 输入资产保留其原始内容与哈希，短按 `E` 或 `buttonNorth` 在阶段 4 同帧触发交互或合格的手动爬边。32 位 Unity Layer 按名称找已有项，无项则用第一个空闲用户 Layer，只新建 `Stage4Interactable`（交互查询）和 `Stage4Platform`（地形和平台）。保留阶段 3 Character/Hurtbox Layer 号和 Character–Character 不互撞设置。封版 **365 EditMode + 298 PlayMode** 的每个旧测试名、输入注入、运行签名、场景独占时钟及其断言继续成立。 [既有帧调度](../Assets/Scripts/Game/CharacterSimulationManager.cs) · [旧角色代码](../Assets/Scripts/Characters/Core/Character.cs)

## 第 8 章　分步实施、白模场与量化验收

### 8.1 分步实施计划

各步使用独立 Stage4 装配输出及适用子场景。已有玩法可在同一白模区间继续演练。验收失败定位按对应 T 行，下一步仍以上一步签名和回归条件为输入。

| Step | 实施范围与依赖 | 本步独立验收 |
| --- | --- | --- |
| Step 4.1 | Hero_Stage4 骨架、Stats 缓存、装备/双手槽/防具戒指、负重、24 格基础库存与物品预留、基础静态模型管线。先接直剑和双盾，并用替换前后血量夹取验证环节。加载封版 Stage3 作只读输入 | 四档重量、独立左右切换、属性转换与已有翻滚，T01–T08 |
| Step 4.2 | 碎阳 27 招与持械树、火把、副手通路、短弓与共享弹丸池的箭分区。依赖 4.1 的模型、武器版本和负重 | 每路连段和至少两条双轨、隐藏后灯断、弓快射与蓄满，T09–T13 |
| Step 4.3 | 专注账户、六枚符文、学校数据和新 Damage 构造，搭起低语交互并完成登记、恢复 HP/SP 和边界回返闭环。该步保留已存在的组件驱动。需要 4.1 的资源聚合和 4.2 的攻击能力 | 弹反与命中专注、费用、双段符文和精确回返失败，T14–T16，T31 的低语登记、回满 HP/SP、回返子例 |
| Step 4.4 | 四异常、通用 Modifier、虚血与 HUD。扩展学校抗性、命中后置和异常层，复用 4.3 的类型化载荷 | 四槽、冻结独立乘速、虚血三段、固有回归，T17–T24 |
| Step 4.5 | 在既有背包事务上接快捷栏与饱腹、五消耗品与炸弹区、宝箱、低语复活反馈、三类采集、工具和拾取。依赖 4.2 共享池和 4.4 的属性/计时 | 吃食、投掷、开箱、休息、两挥掉落及失败保护，T25–T32 |
| Step 4.6 | 爬边、梯子、移动平台与嵌套接触。依赖 4.5 的交互与 4.1 的场景驱动 | 四种爬边姿态、上下梯/踢梯、旋转平台与离台，T33–T38 |
| Step 4.7 | 正式白模重装、最终所有静态/动画清单、零分配、双模式全量回归 | T39–T42，独立 Editor 与 Player 体验验证 |

### 8.2 白模布局、容量与测试口径

`Stage4_WhiteboxSetupMenu` 在新场景内按下表布置，中心坐标是 Unity XZ（Y=0 的基准平面）。所有站点有一个指定安全出生姿态和独立复位命令，取证模型缺失按白模尺寸回退。场中只有一个 PlayerController。目标由沿用的 TrainingDummyController 产生固定攻击、双目标、双收击盒或 Boss 标志夹具，切换站点可通过白模交互按钮，不用 AI。

| 站点 / 中心 (X,Z) m | 设施与验收用途 |
| --- | --- |
| 出生/低语 (0,0)、第二低语 (0,22) | 宽 4 m 出生区、双低语作最近点覆盖、独立补 Focus 站、初始 Spawn 和可阻挡落点 |
| 装备台 (-8,0) | 主副手均装满样板，左右初选直剑/木盾，四防具及三戒指置背包，三个工具已装。包里起始 §2.7 的消耗品和箭，无额外样板。可一键切 10/75/110/185 重量或给戒指做不同 H/F 的统计夹具 |
| 近战与符文 (8,0) | 20 m 直道、同代靶两名、两部位、轻/大盾、换血、易燃及 Boss 靶。标记站位距离和 0.5–1 m 近障，双靶互换 StableId |
| 短弓与炸弹 (8,16) | 30 m 直道、薄靶/实墙、2 m 爆炸内外标桩、无限箭开关和池占用显示 |
| 食药与宝箱 (-8,12) | 食品冷却可视条、慢速与无耐站、满包夹具、一个含固定清单的小宝箱与同优先级碰撞形状 |
| 工具与资源 (-8,24) | 并排树/矿/挖掘点，缺工具站、各工具槽/背包对照、掉落拾取区 |
| 爬边与梯子 (8,30) | 0.30/0.50/0.81/1.00/1.50/2.00/2.50 m 台阶、低净空、无接触贴墙视线。普通梯和可踢梯均用 ≥7 m 拉距覆盖两侧进场与滑降 |
| 平台 (22,30) | 4 m 往返台、闭环台、纯旋转、旋转父+平移子台、离台落点和低顶障碍。可单独停/开平台复测速度 |

**单机·拟定 D14**　白模预置 CombatConfig 为 8 个角色、每角色最多 8 个 Hurtbox、每击最多 2 个轨、QueryCapacity 128、每动作 HitKeyCapacity 128、DamageQueue 512、FlushLimit 2048，保证 8×7×2 的理论主命中量与额外派生。World 固定角色引用表与 64 个交互查询槽、平台 16 个、资源世界影响 128 笔、掉落池 32 份。每角色最多 32 个普通 Modifier 实例。超出数组/物理查询视为确定失败并清该次提交，保留计数给白模测试，合格路径的溢出为 0。Stage3 的 CombatConfig 实例及预算保留。

精确整数、状态、事件次数、布尔边界、容量和字节数，无容差。默认数值 HP/SP/Focus/积蓄及倍率绝对误差 ≤0.001，曲线/事件时钟 ≤0.00001 s，yaw ≤0.05°，物理位移 ≤0.02 m。源浮点端点测试取同一个 Q 转换结果并用其前后相邻 float，逻辑窗半开。独立测试 30/60/144 fps 用 `ManualDrive` 和带时间戳快照，将步长切在输入/场景动作事件边界，时间断言用逻辑锚点，显示记录帧号另查。无说明时环境平地，不开启顿帧且抬高训练双槽上限。测试间按真实 Reset 或新建夹具隔离。Editor 菜单回归测试在工程副本测，避免旧菜单自身改写封版测试资产。

### 8.3 EditMode / PlayMode 量化验收矩阵

| ID / 模式 | 测项 | 必须断言 |
| --- | --- | --- |
| T01 EditMode | 时钟与根写红线 | 原 89 个脚本范围继续扫描，阶段 4 新脚本全入扫。仅 Character/Manager 的各一处既有 Update/Time 采样，每步一个注册拥有者，0 处其它 Controller.Move/SetTrigger、Root Motion 开启、废代码占位或 Tab。原 Motor 传送校验继续 |
| T02 EditMode | Stat 乘数与单位元 | Base 100+20、两个 Additive +0.20/-0.10、两个独立 +0.20/-0.10，结果 142.56。重建两次仍相等，default 与 Identity 语义按表。裸装且无修饰时，省略底值调用 `GetStat(type)`，FireDamageOverTime、FireDamageTaken、StaggerTaken、BuildupDealt 均返回 1。显式 `GetStat(FireDamageTaken,0.5)` 返回 0.5。DamageTaken、ElementalDamageTaken、FireDamageTaken 分别有加算 +0.10/+0.20/+0.30 时，火受伤倍率为 1.60，各父项只计一次 |
| T03 EditMode / PlayMode | 脏位与转换原子性 | 同一批两项变更只重算一次，递次读取不再重算。加入/去掉 scarletRing 得有效 MaxHP/MaxFocus 80/60→60/80→80/60。加入两个转换源仍只互换一次。2 OR 1=3 不触发互换 |
| T04 EditMode | 四档边界 | 输入 59.5、102、170 落 Fast/Normal/Heavy，在负重比直接取相邻 float 时，向下保留该阈值所属档，向上进入下一档。170.0001 与负载上限 0 都 Encumbered，移动/回复四倍率逐项精确 |
| T05 PlayMode | 运行换装和派生取消 | 空手剥离组合 10/75/110/185 档正确。换档丢不匹配 Dodge，Fast 同源轻垫步可派生，Encumbered 无任何滚、RunAttack，普通 Attack 可开始。旧三滚每档沿封版实测 |
| T06 EditMode | 装备槽与库存事务 | 3/3/4/3/3 槽按类型校验。错误类型、空包和满包退装备原子失败，唯一戒只能放一格。任意备用物不计重，隐藏左手不计重。两侧同一帧分别 +1 模 3 |
| T07 PlayMode | 装备换盾伤害兼容 | 身甲 50、轻盾甲 40、裸伤 14，仍扣 7.168。大盾甲 160 扣 4.256。阶段 4 Hero 满 SP 60，封版 Hero 构建仍 50 |
| T08 PlayMode | 隐藏和模型 | 剑→巨剑→弓，副手选槽不被重写，左手渲染、格挡、弹反、火把灯均失效。切回直剑恢复所选，未重新按键不自动举。数据夹具确认箭袋只在 WeaponType=26 可见 |
| T09 PlayMode | 火把动作鲜活性 | 按住 0.20 s 不举，超过后经 Warmup 入 Held 点光强 1.5。两式主动扫掠各只命中一次、扣 6 SP。火把不产生盾结果，受击/复位/隐藏灯灭一次 |
| T10 EditMode | 巨剑原包与轨 | 27 个不同 AttackDefinition 均精确绑定，8 Windup 无 HitTrack、16 交付、3 直出。Run/Quickstep 同一 D/F/H。轨的时间与 SubId 匹配 §2.3，检查 B3Charge 的 A/R 与轨分开 |
| T11 PlayMode | 巨剑时轴与资源 | A3 早松至 Q(5461) 只交付轻击，满蓄从 Q(49152)，成本 20.25 且序号保持。D3、E3、H 的双轨只各命中一次，间隙 0 次。击中两个 Hurtbox 同轨只一次 |
| T12 EditMode / PlayMode | 弓释放与花费 | quick/follow 在指定 Q 时刻各出生 1，普通蓄力和蓄满子段 Q(21846/26871)，速度 30/60，压测无穿薄靶。两种 ChargeThreshold 各自 BreaksBlock=false，库存各 -1 |
| T13 PlayMode | 箭池与边界取消 | 池满、缺弹、起手后未到锚点被打断均无扣箭。无限箭库存不动。箭阻墙、3 s 到寿、攻击者换装保留、代次变化回收不旧击。48/16 分区无交叉占用 |
| T14 PlayMode | Focus 授予、上限与同挥多目标 | 裸命中两敌靶 +20，药水期间同击 +24。纯挡、非 NPC、DOT/符文默认 0，Enforce +10。弹反同号 +50 一次。FocusDrain>Regen 时在下限停住，复活 0 |
| T15 EditMode / PlayMode | 符文费用与伤害旗 | 兼容类/槽命中，100/100/50/100 精确消费。99.999 无法起动 100 费用，换刀排队无消费。fireSlam 两轨可分别击倒、SpecialAttack 标正确。heal 锚前无恢复，锚点 +40 |
| T16 PlayMode | 回返事务 | 无登记与落点被封时 0 次传送。成功走 Start、Loop、Success、一个同号边界 Teleport，资源保留。提交前受击/主动退出命中同一 Fail 精确片，0 次传送。死亡清失败令牌 |
| T17 EditMode / PlayMode | 实槽阈值与施加 | 100 标尺阈值严格 40/50/40/50，积蓄抗性 .25 时 raw 40→30。恰好达到才激活，替换白模标尺或用修饰器改阈值系数立即按新值。格挡与免疫不加槽 |
| T18 EditMode | DrainDelay 与满槽刷新 | Burn 距末击 2.98 s 正步 0.05 s 的扣量为 0.03×Q(6553)×40。Frost/Shock 满槽忽略追加且保留旧钟，Burn/Infection 补满只改余额，四槽排空各清一次 |
| T19 PlayMode | 冻结乘速、耐力分段和死亡 | SlowDown=30 得 0.70。SlowDown=100 或 Immobilized 得 Epsilon，起冻当步自主速度清。Animator.speed 等于状态倍率乘顿帧倍率，冻结事件未写顿帧字段。`Elapsed=2.0 s`、`TimeScaleMulti=Epsilon=1e-5`、阶段恢复倍率为 0.50 时，推进 `simDt=1/144 s` 正步，即使 `float` 游标端点相同也累计完整真实步。子段总时长等于 `simDt`，加权回复时长与 `0.50×simDt` 的误差 ≤1e-5 s。跨恢复倍率切点时子段总时长仍等于 `simDt`。冻结致死小怪仅碎裂一次并采用 0.35 s 逻辑收尾，Boss 与常规死亡采用 1.50 s，两支均保留沉降判据 |
| T20 PlayMode | DOT / 三种级联 / 抗性 | Burn 每个完整 1 s 结一次，基础 100×Q(3277)，火甲 50、DOT 源×1.20、火受伤×1.25 得原值×0.8×1.20×1.25。Burn 遇雷清槽，Frost 遇物理清槽到 4 m，Shock 仅一簇 1 m，单级上限 4 且无回环。感染先后两火击验证 +25% 从后续开始 |
| T21 EditMode / PlayMode | 修改器刷新与组 | 10 s 效果剩 4 刷 10 为 10，加时为 14，>600 钳 600。同油组始终一份，换异武器无增伤，换回恢复剩时。死亡清 RemoveOnDeath，休息清负面保留三种正面 |
| T22 PlayMode | Rally 覆写与兑现 | solaceRing 受两笔 20、25 则 8→10。非匿名受盾实扣 10 覆写 4，实扣 0 覆写 0 并清钟。无敌/匿名不覆写。旧余额 10、出手 14、Healing×0.5 得回 2、余 8、时钟 0。受治疗上限阻断实际回血时仍按 Healing 求值扣台账 |
| T23 PlayMode | 顺序与逐轨兑现 | 交换双方注册顺序同样的稳定结算，正确处理拼刀同时命中。符文两条有效 SubId 各允许一次虚血兑现，焦点/层归属与生命代次不串。相同台账的 UI 复制后重绑无旧事件 |
| T24 EditMode / PlayMode | Rally 帧率与 HUD | 30/60/144 fps 下，10 初始台账到 4 s 仍 10。5 s 与 §4.5 的 60 项乘积差 ≤0.001 且步数 300。6 s 恰清为 0。HP 60、Max100、虚血 10 显示 [0.60,0.70]，虚血大于缺口只裁视觉 |
| T25 EditMode | 固定包、快捷、预留和叠层 | 24 格×99 上限。相同 Item 先并堆。第 25 个占用请求失败且库存不变。食物格和三快捷格独立，取消同令牌两次只释放一份，旧代次令牌不能提交 |
| T26 PlayMode | 吃食、冷却与油 | 汤 Q(70997) 提交一次基本 70、余血封顶。肉干 10 s 恢复 20。8 s 冷却内第二餐禁用，满 8 s 可启动。药 +20% 持续 180 s，未直接增加 Focus。油 Q(45875)、60 s、不走且只有一个 WeaponOil |
| T27 PlayMode | 边走边吃与取消 | Normal、状态 0.7、食物 0.65 时目标速度相对基速 0.455。取消后回 0.70，清慢速回 1。死亡/受击强切同帧无残余意图。锚前后库存各走定义边界 |
| T28 PlayMode | 抛物线、爆炸与停顿 | 常规快速松键在 Q(100487) 生成，初速模 20、重力 40，2 m 内与边界命中，外 0.001 m 与遮挡处不命中。首碰/到期各恰好一次，短击停顿冻结消耗游标而已发弹继续推进 |
| T29 EditMode / PlayMode | 交互形状与同优先级 | 小箱 Box 三半尺寸、低语 1.50 m/360°、三采集形状/锥角含端点。扫描返回顺序反转时同优先级保留同一旧焦点，高优先级替换。交互后 0.5 s 内速度仍非冲刺。分别短按 `E` 和 `buttonNorth`，可用交互焦点在按下当帧受理 |
| T30 PlayMode | 箱子事务 | 开箱 1 次且入包汤 2、箭 6。满包后箱处于 OpenHasLoot，重试只取不再开，连续 3 次成功入口总增量相同。锚前切断无物品转移 |
| T31 PlayMode | 低语休息/复活 | 两个低语依次写当前 ID。锚点回满有效 HP/SP、清负面与虚血，Focus 不变。死亡复活 Focus=0、递增生命代次一次、定位最新点。包/节点/世界时钟维持，1.5 s 休息禁重复 |
| T32 PlayMode | 工具条件与掉落 | 三工具分别在 Q(62259/64443/169301) 交付，单次 5 SP，4→2→0，各掉 1。缺工具无扣耐、刀击树按 raw×Q(131) 微量损伤、刀击矿/挖掘点为 0。拾取只一次 |
| T33 EditMode / PlayMode | 爬边边界与动作选择 | 高 0.30/2.50、水平 1、角 50°、净空 1.0 的探针边界可过，任一越界拒绝。0.81 自动，略高仅手动。1.5 m 同距取 1 m，巨剑接专片。无可用交互焦点时短按 `E` 或 `buttonNorth`，合格手动爬边在按下当帧受理。进入 Climbing 的 `stepOffset=0`，正常完成、取消及复位恢复原值。`t < E` 时偏差 >0.02 m 中止，终帧的 `skinWidth` 回收沉降保留。踢掉台面、受击或死亡释放 Mode 和运动 |
| T34 PlayMode | 梯子进/出与脚相 | 底/顶左/顶右、上/下自动脱离路径按序列，入场高差 0.25、挂距 0.70，普通到快 ×1.35，慢下按独立逻辑曲线且所选 Clip 正播清根，两个 Idle 均可达。7 m 梯上从静止滑降满 1 s（剔除准备段）位移 5.10 m，限速 6，恢复倍率 0 |
| T35 PlayMode | 踢落快捷梯与中断 | 允许实例在 0.60 s 开启底端一次。普通梯 0 次。梯子中途受击/传送时无第二位移提交，恢复原 `stepOffset`，无残留锁或待机。0.35 逻辑秒碎裂时也走退出 |
| T36 EditMode / PlayMode | 平台模式与父子叠加 | 往返 2 s 达 4 m、4 s 返回，闭环 8 s 回起点，转台 1 s 为 90°。父 Yaw 与子平移场景用两个世界 Pose 验证 deltaPos、deltaYaw，任一点每步变换一次 |
| T37 PlayMode | 平台跟随与离台 | 30/60/144 fps 上相对脚点误差 ≤0.02 m、yaw ≤0.05°。平台融合分支一个非零步仅一次 MoveWorld。站定跟随没有跑耐扣除。离台继承 `deltaPos/rawDt` 一次，纯旋转切向正确，落地后清。平台遮挡无二次纠正和穿墙 |
| T38 PlayMode | 帧序、冻结与恢复 | 手驱 A 先清意图，在 P/Flush 冻结后 B 取消本步残位移，C 只播一次强切。角色顿帧期间平台移动、状态/道具时钟停。全场暂停平台停。复位序与 §7.4 一致。Inventory 与 Equipment 先清临时状态，Stats 用保留的穿戴重算，Combat 取到同一有效装备快照。全部已挂载组件的完整初值在 `ResettingResources` 退出后按清单发布一次，旧角色沿既有发布 |
| T39 EditMode | 静态模型与动画导入 | 完整 115 条 Stage4 新 Clip，27 巨剑攻击、27 巨剑移动、16 火把/弓、9 符文、18 物品/交互、18 攀爬，逐条 PathID/哈希/Loop/RootRule。所有清片 XZ 峰 ≤0.05 m，XYZ Y≤0.001 m。每个静态清单项有稳定键、合法网格或审计白模、URP Lit、指定挂点对齐 |
| T40 EditMode | 两菜单连续两轮 | 同输入先组 RPG Assets 再组 Whitebox，两轮前后 Stage4 GUID、localId、引用、Layer/场景层级和资产摘要完全一致，无重复组件。两轮均断言 `Stage4InputActions.inputactions` 中 `Player/Interact.interactions == ""`，且 `Stage3InputActions.inputactions` 的 SHA-256 等于首轮前记录值。其它封版 Scene/Prefab/Clips/Controller/Config 摘要逐字节一致 |
| T41 PlayMode | 稳态分配与峰值 | 各 30/60/144 fps 预热 120 帧、采 600 帧，覆盖弓、DOT/级联、虚血、消耗品、交互/平台与冻结收尾。主线程逻辑每帧 0 B、总计 0 B、池/队列溢出 0，记录有实际样本的 hit/commit/carry 计数。采样器、测试断言和导出在窗口外 |
| T42 EditMode / PlayMode | 封版回归 | 365 个旧 EditMode、298 个旧 PlayMode 名称与断言全部保留并通过，旧预制体/场景/控制器 SHA-256 与封版相同。对新增测试单独报数量、结果和失效资产名 |

### 8.4 单机·拟定审校索引

| 编号 | 已定选择 | 看这里 |
| --- | --- | --- |
| D01 | Stage4 60 SP、cap 与资源初值、100/14 平衡标尺、无装备基表、夹取/转换与 Epsilon | §2.1、§3.1 |
| D02 | 穿戴只计有效装备、主副手与藏左手的汇总、缺值装备的重量/护甲、空手与交易规则 | §2.2、§3.2 |
| D03 | 缺原数值的巨剑伤害与局部逻辑接线、火把光源/攻击与暗灯、短弓快射/续射/蓄力与有限箭开关 | §2.4、§3.3–§3.5 |
| D04 | 实用符文 0 Focus、启动事务、回返提交点、成功保留动作和失败片、武器符文乘算与取消 | §2.5、§4.2、§5.2 |
| D05 | 学校透抗顺序、初始元素积蓄比例、Burn DOT 抗性前后乘法、各级联范围系数/上限、冻结后轨道 | §2.6、§4.3–§4.4 |
| D06 | Rally 的 60 Hz 与上限处理、修饰器组和 600 s 上限、死亡/休息清除策略 | §4.4–§4.5 |
| D07 | 24 格/99 堆叠、快捷槽/初装、食物共享 8 s/次、进食移速和库存锚点事务 | §2.7、§5.1 |
| D08 | 箭/炸弹池 48/16、炸弹瞄准与弹道/伤害、一次租约与遮挡裁决 | §3.5、§5.1 |
| D09 | 交互粗筛/稳定候选、开箱/休息/掉落规则、两挥/5 SP、缺工具反馈和锚点 | §2.8、§5.3 |
| D10 | 爬边探测同距取低、净空/路径、阶梯动作时间、慢下爬正播、可踢快捷梯 | §2.9、§5.4 |
| D11 | 平台驱动轨、父子世界位姿合并、单 Move 与离台一份速度 | §5.5 |
| D12 | 阶段 4 输入绑定、优先级及取消、面板与测试入口 | §5.2 |
| D13 | 独立静态模型导入目录/白模、偏移规范、已选表现片和根骨清洗 | 第 6 章 |
| D14 | 白模布局、容量/溢出处理、数值与资源回归规程 | 第 8 章 |

架构师复审补丁已合入，阶段 4 总规格冻结，待按 `Step 4.1 ~ 4.7` 分步实施与 Unity 实测。
