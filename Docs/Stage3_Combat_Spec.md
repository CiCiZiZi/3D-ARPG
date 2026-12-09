# 阶段 3 · 单手直剑与盾牌近战战斗实现规格

**架构师审校稿，待逐章冻结。** 目标环境为 Unity 6000.1.15f1、URP 17.1.0、Input System 1.14.0、Test Framework 1.5.1。本文的脚本、资产、接口和测试均为下一轮实施契约。

## 第 1 章　阶段 3 目标、范围、止损边界与八条架构红线

### 1.1 可玩的闭环

玩家持血锈直剑与盾牌，以普通、蓄力、冲刺、垫步或滚后连段攻击同一套 `Character` 驱动的训练敌人。双方都能受伤、打断、失衡、弹刀、被弹反与死亡。白模可换轻盾/大盾对照，同一场景能复现拼刀双杀、半空死亡与复位。玩家 HUD 显示 HP/SP，敌人头顶 HUD 显示 HP 和双槽。M4 交付近战时间轴、判定、双侧反应，M5 交付血量与韧性并复用耐力，M8 交付持剑盾表现与这两种 HUD。

装备背包、运行时换装/负重聚合、Focus 实体与符文、暴击/背击、友伤伤害、Barrier/保命、元素异常、寻路或 AI 行为树、双人处决、战利品及复活点系统延期。训练敌人的招式由脚本或场景命令提交。`IsRipostable` 等原始字段可追溯，阶段 3 无处决请求。轻盾/大盾通过只读配置与对应模型预装或在白模复位边界切换。

### 1.2 数值的出处与读法

| 标记 | 本文约定 |
| --- | --- |
| 原 | 报告的 QDB 字段、代码分支、原包 Clip 或局部曲线。`Q(n) = n / 65536`，时间单位秒，长度米，角度度。原始整数列优先于显示小数 |
| 复核 | 架构师二次核读的五条源码结论，优先于报告早期的未确认表述。具体入口见 §2.4、§3.3、§3.5–3.7 |
| 既有 | 阶段 1/2 已有接口、窗口、资产路径与时钟。旧场景与已有 362 项测试是回归基线 |
| 单机·拍板 | 本轮给定的默认值及裁剪。窗口如 `[0.100,0.300)` 直接采用标称 float 秒值 |
| 单机·拟定 | 为填补空白而给出的可测试初值或实现选择，如逐击扣耐系数、前冲/击退曲线、弹反追加量和白模死亡时长。保留此标记以注明单机来源，表列数值已获架构师核准 |

架构以 §2.3、§3.2.2、§4.2、§5.2、§7、§9.3–9.4、§10 为准。已有队列、闪避、动作取消、资源与动画接口以阶段 2 §2.2、§2.5、§3.2、§4、§5、§7 及第 7 章列出的现行源码为准。报告中可按表名“逐招时间、费用与打击强度”“单手直剑动作槽和武器覆盖”“滚后三段的双命中样本”“原包 Clip 与本地接线索引”定位。 [架构基线](Architecture_v4.0.md) · [阶段 2 规格](Stage2_Action_Spec.md) · [阶段 3 原版证据报告](<C:/Users/g2839/.codex/visualizations/2026/12/08/01a2535e-8757-79c2-9382-bc9e63319f3d/stage3-original-evidence.canvas.tsx>)

### 1.3 八条架构红线

1. 每角色只有一个时钟驱动者。旧场景由 `Character.Update()` 驱动。阶段 3 由场景内唯一 `CharacterSimulationManager.Update()` 采一次 `rawDt`，显式横切 A、结算、B、C。组件与 Action 只收传参。
2. 角色根位移全部经 `Movement → Motor.Submit → CharacterMotorComponent` 的私有 `MoveWorld(Vector3 delta)`。前冲、击退、分离、倒地沉降遵守同一路径。根朝向只由 Rotation 提交。
3. HP 唯一写者为 `CharacterHealthComponent`。跨角色伤害只交 `DamageSystem`，HUD、武器、Hitbox 和 Action 无改血权限。
4. 武器/盾定义只描述数据，模型在真实骨骼 Socket 上装配。阶段 3 用固定预装，不引入阶段 4 的装备与换装组件。
5. 命中、无敌、蓄力、弹反、霸体与取消由逻辑游标决定。时间轴主动查询，禁用 `OnTriggerEnter` 驱动近战与 `AnimationEvent` 驱动判伤。
6. `Animator.applyRootMotion=false`，禁止 `Animator.SetTrigger`。按 `ActiveExecutionId` 与同执行内的阶段变化切换或重播。
7. A 首行在生死判断外依次 `_movement?.BeginFrameIntent()`、`_rotation?.BeginFrameIntent()`。单主动作逐帧提交约束，持久来源按 Key 管理，受击强切与死亡同步清除过时意图。
8. SO 与共享动画只读。每角色持有自己的动作实例、游标、资源、命中登记、挂点缓存与冷却。热路径禁止集合扩容、LINQ、闭包、逐步 GetComponent 及运行时烘焙。

## 第 2 章　单手直剑、双盾、伤害、韧性、受击与顿帧默认参数总表

### 2.1 招式入口与 Windup

**原**　`bloodRustedSword` 类别 StraightSword，伤害学校 9。worldlut 同组给出静态装备 `2186038249459830461`、专属 ActionSelection `2945131611253398080`、blade 配置 `1297013800657938646`。静态装备的 Moveset 为空。普通组为 A1/B1/C1 各自的 Windup，冲刺组和垫步组各有三槽并共用 RunAttack A1/B1/C1，滚后组为 A2Windup/B2/C2。下表所有整数为 Q 原值，两段均延续到 StateEnd，允许过蓄 `AllowOvercharge=true`。四个 Windup 的 PowerArmour 均为 0，自身无命中轨，`a=b=-1`。

| Windup → 轻/蓄交付 | 段 11 开始 Q（秒） | 段 12 开始 Q（秒） | Duration Q / StateEnd Q |
| --- | ---: | ---: | ---: |
| A1 → A1 / A1Charge | 2184（0.033325） | 31675（0.483322） | 50243 / 50244 |
| B1 → B1 / B1Charge | 2184（0.033325） | 28398（0.433319） | 43690 / 43690 |
| C1 → C1 / C1Charge | 4369（0.066666） | 29491（0.449997） | 42816 / 42598 |
| 滚 A2 → A2 / A2Charge | 2184（0.033325） | 40413（0.616653） | 55060 / 54613 |

**单机·拟定**　操作终点 `W=min(Duration,StateEnd)`，消除两字段不齐导致的末端空档。提前松手锁存到段 11，`t11 ≤ t < t12` 交付轻击，`t12 ≤ t < W` 松手交付蓄力，仍按住到 `W` 自动交付蓄力。释放只交付一次。交付时招式局部游标归零，起手与交付沿用一次攻击执行序号。

### 2.2 血锈剑逐招表

**原**　所有交付段 `RecoveryTimeOffset=0`、`PowerArmour=0`、`KnockDown=false`、`ParryableMode=0`（继承）。基底 `weaponBaseDamage=14`，武器基础削韧 `Q(78643)≈1.2`，攻击耐力基础项 `13.5 SP`。原版通过动态费用链取最终费用。**单机·拟定**　普通、蓄力及派生每次新攻击起手只付一次 `13.5 SP`、冻结 `0.50 s`，同一 Windup 交付与 C2 第二轨不重复付费，被抢占不退款。沿用阶段 2 正耐准入与可透支语义。训练测试可独立覆写。

表内 `a/b/E` 为首次生效、最后生效终点与 Duration 的 **Q 整数**。交付段以自身 Duration 作程序化后摇终点 E。C1Charge 的 StateEnd 另为 137625，差一个 Q 单位。`L=(E-b)/65536`，普通/末招分别用 §3.2 的阈值。`m/ΔP/K` 为复合伤害修饰、基础削韧偏移、击退倍率。原动作列与血锈剑有效列分别保留。普通槽打开 Override 时替换对应 StrikeData，ChargeOverride 关闭时读蓄力动作，独立副轨最后覆盖。`m` 列以 Q 整数记，`ΔP/K` 为已换算数。`P=Q(78643)+ΔP`，伤害倍率 `1+Q(m)`。所有普通交付轨 `SubDamageId=0`。

| 路由 / 交付段 | a / b / E（Q） | a / b / E（s，显示值） | 原动作 m / ΔP / K | 血锈剑有效 m / ΔP / K | OptimalDistance（Q → m） | 前冲峰 / 收尾（m，单机·拟定） |
| --- | --- | --- | --- | --- | --- | --- |
| 普通 A1 | 16384 / 25122 / 128887 | 0.250000 / 0.383331 / 1.966660 | 0 / 0 / 0.25 | 0 / 0 / 1 | 65536 → 1.0000 | 1.60 / 1.52 |
| 普通 B1 | 17476 / 32600 / 133256 | 0.266663 / 0.497437 / 2.033325 | 13107 / 0 / 1.5 | 6553 / 0 / 1 | 65536 → 1.0000 | 1.50 / 1.47 |
| 普通 C1（末） | 19660 / 28398 / 182408 | 0.299988 / 0.433319 / 2.783325 | 21626 / 0 / 1 | 13107 / 1 / 1 | 65536 → 1.0000 | 0.70 / -0.06 |
| 蓄力 A1Charge | 21845 / 28398 / 137625 | 0.333328 / 0.433319 / 2.099991 | 65536 / 1 / 2 | 65536 / 1 / 2 | 19661 → 0.3000 | 2.30 / 2.17 |
| 蓄力 B1Charge | 15291 / 25122 / 137625 | 0.233322 / 0.383331 / 2.099991 | 65536 / 1 / 2 | 65536 / 1 / 2 | 19661 → 0.3000 | 2.80 / 2.71 |
| 蓄力 C1Charge（末） | 21845 / 26214 / 137626 | 0.333328 / 0.399994 / 2.100006 | 65536 / 1 / 2 | 65536 / 1 / 2 | 19661 → 0.3000 | 4.40 / 4.28 |
| 冲刺 / 垫步 RunAttackA1 | 49152 / 58982 / 146363 | 0.750000 / 0.899994 / 2.233322 | 0 / 0 / 2 | 0 / 0 / 1.5 | 32768 → 0.5000 | 4.20 / 4.05 |
| 冲刺 / 垫步 RunAttackB1 | 34952 / 44782 / 133256 | 0.533325 / 0.683319 / 2.033325 | 6553 / 0 / 1.5 | 6553 / 0 / 1.5 | 32768 → 0.5000 | 3.40 / 3.28 |
| 冲刺 RunAttackC1（末） | 48059 / 54613 / 147456 | 0.733322 / 0.833328 / 2.250000 | 0 / 0 / 3 | 13107 / 1 / 1.5 | 13107 → 0.2000 | 5.40 / 5.29 |
| 垫步 RunAttackC1（末） | 48059 / 54613 / 147456 | 0.733322 / 0.833328 / 2.250000 | 0 / 0 / 3 | 39321 / 0 / 1.5 | 13107 → 0.2000 | 5.40 / 5.29 |
| 滚后 A2 | 13107 / 18568 / 133256 | 0.199997 / 0.283325 / 2.033325 | -19660 / 0 / 1 | -19660 / 0 / 1 | 19661 → 0.3000 | 0.65 / -0.05 |
| 滚后 A2Charge | 15291 / 20753 / 166024 | 0.233322 / 0.316666 / 2.533325 | 65536 / 1 / 2 | 65536 / 1 / 2 | 65536 → 1.0000 | 1.30 / 1.18 |
| 滚后 B2 | 19660 / 25122 / 133256 | 0.299988 / 0.383331 / 2.033325 | 0 / 0 / 1 | -13107 / 0 / 1 | 65536 → 1.0000 | 1.00 / 0.90 |
| 滚后 C2（末，轨 0） | 12014 / 57890 / 174762 | 0.183319 / 0.883331 / 2.666656 | 19660 / 0 / 1.5 | -6553 / 0 / 1.5 | 65536 → 1.0000 | 1.80 / 1.74 |

**原**　`straightSwordComboC2` 轨 0 仅 `[Q(12014),Q(18568)) = [0.183319,0.283325)`。轨 1 为 `[Q(37137),Q(57890)) = [0.566666,0.883331)`，`SubDamageId=1`，`UseAlternateStrikeData=true`，有效 `m=0, ΔP=1, K=1`。两窗之间无刀刃判定。程序化 `a/b` 包含整个两轨外包络。轨 1 的破坏物标志留在数据来源，首发只查询角色。

**单机·拟定**　前冲峰值/收尾是原创累计路程键，主要按原表的逐招 OptimalDistance、局部 Z 净变及 RootMotionScale 区分手感。例如 A1 轻击原 ΔZ≈1.5195 m，C1 轻击原 ΔZ≈−0.1024 m，RunA1 原 ΔZ≈6.7425 m、缩放≈0.60。表末两列各有独立含义，导入 Clip 的根轨迹不会再次乘入前冲。Windup 默认原地转向，攻击无额外垂直位移。详细积分见 §3.3。

### 2.3 双盾、格挡受击与弹反

| 字段（原版换算，除标注外） | woodenShield 轻盾 | glacialGreatshield 大盾 |
| --- | ---: | ---: |
| ShieldType / BlockingItemSize | 31 / 1 | 34 / 4 |
| 格挡全角（含两侧边界） | 100°（±50°） | 150°（±75°） |
| 盾起手 / 收盾（s，项目采用值） | 0 / 0 | 0.083 / 0.25（起手原 Q(5460)≈0.083313，项目取 0.083 s） |
| AllowMoving / AllowRunning / 转向倍率 | true / true / 1 | false / false / 1 |
| Warmup / Held 耐力回复倍率（Release 起两盾均为 1.0） | 0.90（原 Q(58982)） | 0.50 |
| 基础盾甲 / BaseShieldResistance | 40 / 0.20 | 160 / 0.20 |
| PoiseDamageOnBlock → 回向中断 / 失衡原始增量 | 1 → 100 / 10 | 2 → 125 / 25 |
| 格挡变化普通反应 VeryShort / Short / Medium / Long / VeryLong（s） | 0.186661 / 0.245605 / 0.333328 / 0.388885 / 0.466660 | 0.200012 / 0.233322 / 0.333328 / 0.388885 / 0.388885 |
| 无击退专用反应 / BrokenBlock（s） | 0.533325 / 0.933319 | 无引用 / 0.933319（两盾共用 smallShieldBrokenBlockReactionData） |
| 单机·拟定 BaseBlockCost / ShieldBlockStaminaMultiplier | 5 SP / 1.00 | 5 SP / 0.50 |
| 尝试段、成功段原绝对时轴（s） | [0,0.833328)、[0.833328,1.433319) | [0,0.833328)、[0.833328,1.633316) |
| 弹反全角 / 固定启动费 / 插件冷却（单机标称） | 120° / 15 SP / 0.10 s | 120° / 15 SP / 0.10 s |
| 显式 ID 13 原始 Q 起止 | 5436 / 16384 | 5462 / 16424 |

**单机·拍板**　玩家默认有效窗 `[0.100,0.300) s`（原程序锚点 Q(6552)/Q(19661)），Config 可选统一的 ID 13 标称窗 `[0.083,0.250) s`，两盾的原始显式端点保留在上表。副手短按门限 `0.20 s` 独立于盾起手。成功事件携带 `BaseFocusReward=50`。**单机·拟定**　弹反派生仅增加攻击方基础失衡 `ParryBonusStagger=25`，经攻击方失衡抗性缩放。失败受击采用轻受击 `Q(41945)≈0.640030 s`，扣实际入伤，已付 15 SP 不退。两项数值在白模 Config 中独立可调。

**原版弹反取消/预输入段**　下表为原绝对 Q 游标。ID 2 为一般动作/移动取消，ID 4 只对掩码相交的动作开放，ID 10 允许入队。每格写起点，结束一律取该行段末，左闭右开。Attempt 自 0 开始，两种 Success 的原表起点均为 Q(54613)。运行时按 §3.6 将 Success 各窗换到本次执行的时间轴。原轻盾另有 ID 44，未将其当作弹反判定。

| 盾与阶段 | ID 2 | ID 4 起点（mask） | ID 10 | 段末 Q |
| --- | ---: | --- | ---: | ---: |
| 轻盾 Attempt | 27306 | 24029（All）、27306（48、All） | 21845 | 54613 |
| 轻盾 Success | 70997 | 70997（2）、81919（48、All） | 55705 | 93934 |
| 大盾 Attempt | 45875 | 45875（All） | 17476 | 54613 |
| 大盾 Success | 101580 | 68812（48）、83011（2）、101580（All） | 55705 | 107041 |

**复核**　`StaminaSystem.cs`、`TryGetBlockHitReaction_94435552.c`、`TryGetHumanoidBlockReaction_94436384.c` 的当前链未见逐击格挡扣耐，也未读 `BrokenBlockReactionNoStamina (+0x50)`。单机按架构 §7.1 明订逐击费用和零耐破防。`BaseBlockCost=0` 或本盾倍率为 0 时关闭这次扣耐及耗尽破防，保留原 `BreaksBlock` 路径。普通格挡的 HP 减伤、反震与举盾回复倍率各自独立。

### 2.4 生命、护甲、双槽与受击

| 来源 / 参数 | 默认值及边界 |
| --- | --- |
| 单机·拍板　主角 MaxHP / 身体护甲 / MaxInterruption / MaxStagger | 100 / 0 / 100 / 100。初始两槽及冷却为 0。原 ExpectedHeroHealth(1)=100 仅是预期曲线 |
| 单机·拟定　主角 PoiseDefense / 白模敌人 | 主角 0。敌人初始 MaxHP 100、身体护甲 0、PoiseDefense 0、双上限 100/100，缺省无盾。每项支持独立 Config/实例覆盖，不改主角 |
| 原　ArmorResistanceCurve（两端钳制，分段线性） | 护甲 0 / 50 / 200 / 400 → 抗性 0 / 0.20 / 0.50 / 0.70。1 级攻方平穿、百分比穿透均为 0 |
| 原　PoiseToInterruptionDamageScaling | P=0 / 0.5 / 1 / 2 / 3 / 4 / 5 → 0 / 25 / 100 / 125 / 150 / 175 / 200 |
| 原　PoiseToStaggerDamageScaling | P=0 / 1 / 2 / 3 / 4 / 5 → 0 / 10 / 25 / 50 / 80 / 120（P=0.5 插值为 5） |
| 原　PoiseDefenseToInterruptionResistanceScaling | 总防御 0 / 5 → 0 / 0.90，中间线性 |
| 原　PoiseDefenseToStaggerResistanceScaling | 总防御 0 / 1 / 2 / 3 / 4 / 5 → 0 / 0.10 / 0.20 / 0.35 / 0.50 / 0.70 |
| 原　两槽冻结 / 衰减 | 中断 2.0 s、失衡 6.0 s，各 30 单位/s。`ToggleUseInterruptionBar=1` |
| 既有　主角耐力 | 50 SP，上限回复基速 35 SP/s，负重、可透支、跑锁与耗尽惩罚依阶段 2 §2.3 |
| 单机·拍板　局部顿帧（攻守双方相同） | 轻击 0.04 s，蓄力重击/破韧 0.08 s，格挡/弹刀 0.06 s，弹反成功 0.10 s。四项可各自设 0 |

| 逻辑反应 | 默认动作时长与选择 |
| --- | --- |
| Poise / 轻、中、重、Massive | 原 `ClampPoiseLevelValue(P)=clamp(ceil(P),0,5)`。主角等级 2/3/4/5 → Light 0.640030 / Medium 1.354156 / Heavy 2.399994 / Massive 2.399994 s。等级 1 无普通主动作映射，默认只给轻量表现；代理弹刀另走 Recoil |
| Stagger / Knockdown | 原大失衡选 `heroHeavyHitReactionData` 2.399994 s。倒地动作 1.766663 s，普通起身 0.500000 s。单机倒地后接普通起身，倒地未获支撑可保持末姿等待。原滚起 1.399994 s 仅作索引 |
| Block / BrokenBlock | 上表双盾时长。单机按原始削韧等级 1–5 选五档，0 优先无击退引用，大盾无此引用时取 VeryShort。破防同次扣耐见 §3.5 |
| Recoiled / Parried | 直剑优先类别引用 `1HSlashingReactionDefaultBlockedAttackHitReact` 1.099991 s、`1HSlashingReactionParriedAttackHitReact` 1.566666 s（约 1.567）。一手弹刀回退四档 0.933319 / 1.100311 / 1.083328 / 1.416656 s |
| Death | 原主角 `DeathHitReaction=0`。单机·拟定 主角与同骨架训练敌人取共享死亡候选，逻辑 `DeathDuration=1.50 s`，达到该时长且脚底实支撑停稳才收尾。`raiderDeath` 原片 5.15 s，Death 状态 `ActionSpeed=1.0`，原速播放与末姿保持见 §4.1、§4.2。原 `mutantSoldierDeathReactionData=4.449997 s` 仅为该敌人样本 |

### 2.5 运动、顿帧取舍与几何预算

| 来源 / 字段 | 默认值 |
| --- | --- |
| 复核　RTTM | 常规 `MaxRTTM=20, RTTMScale=1`，RunAttack `2 / 0.30`，基速 360°/s。窗长 0.50 s、末端提前 0.02 s，窗外倍率 0。Windup 自身最多转 0.20 s |
| 原　blade 盒 / 人形收击体 | 半尺寸 Q(3538,41156,1310)，局部偏心 Q(0,12189,0)，单位四元数，向地面投影、向持有者延伸 0.75，右手 ID 1000。接收体 0 原为圆柱，半径 Q(26214)、高 Q(122552)，原局部位置/中心为零 |
| 单机·拍板 / 拟定　软推挤 | 半径默认各 0.40 m，合计 0.80 m。拟定每角色合速度帽 1.20 m/s，距离线性衰减，无敌闪避与死亡穿身开关默认 true |
| 单机·拟定　击退 | `BaseKickDistance=0.60 m, KickDuration=0.20 s`，前段快后段慢，见 §3.7。成功格挡受方距离乘原 `BlockingEntityKickbackScale≈0.85`。普通直剑弹刀/被弹反反冲距离取 0.30 / 0.60 m |
| 单机·拟定　场景预算 | 活跃角色 ≤16，每角色查询层碰撞体 ≤2，每招 ≤2 副轨。每次查询 64 格，每执行 32 个去重键，队列 512 格，Flush 最多处理 1024 条（含派生）。编辑器/注册时核验容量 |

## 第 3 章　逐模块逻辑与公式规格

### 3.1 输入消歧、请求优先级与派生路由

`PlayerInputComponent.Sample(rawDt)` 唯一采样。阶段 3 输入资产复用 `Player/Attack`（鼠标左键、手柄 X/West），新增 `Player/Offhand`（右键、LB）和 `Player/Parry`（F、LT）。副手合法按下后，松开时按住 `≤0.20 s` 发一个弹反请求。仍持有且严格 `>0.20 s` 才发起举盾，之后释放只撤盾。阶段 2 闪避/冲刺的 0.25 s 另计。专用弹反键按下沿直出，同一物理控件重绑两者时归 Offhand，独立设备的有效边沿保序。一次按下及释放即使同一渲染帧也能重放。沿用 32 格固定边沿缓冲、溢出计数和硬件基线重建。训练命令与测试注入走同一请求提交口。

**单机·拟定的完整请求表**　数值大者胜，同级后发生者覆盖。原五插件的顺序为 Mainhand(1) < Parry(2) < Dodge(3) < Block(4) < BlockBreak(5)。请求数值与动作位掩码分开管理。

| 优先级 | 请求 / 类型 | 接纳或消费条件 |
| ---: | --- | --- |
| 10 | AutoJump / Default | 既有正步、空槽、空动作与探地条件 |
| 15 | 普通 / 蓄力起手、连段、RunAttack、QuickstepAttack、RollAttack / Melee | 攻击键按下，保存路线、段号、源执行号和方向 |
| 20 | ManualJump / Default | 既有白模专用开关 |
| 25 | Parry / Parry | 合用键短放或专用键按下，持盾且冷却到期 |
| 30 | Dodge / Dodge 或 QuickDodge | 既有普通闪避与负重门控 |
| 40 | FastRollFromQuickStep / Dodge | 既有同源派生、时间、方向及付费豁免 |
| 45 | Block / Block | 长按首次越阈值走 Warmup。普通 BlockHit 自然结束时，仅可向空槽提交跳过起手的接回请求；释放、死亡或过期清未执行举盾 |
| 50 | 训练破盾重击 / Melee | 训练命令选择带 BreaksBlock 的 AttackDefinition，无首发玩家肩撞键 |
| 强制通道 | HitReaction / Death | 由 Flush 或 Health 死亡事件直接切入。受方 BrokenBlock 是反应，主动破盾属于上一行 |

攻键按下时，当前是 QuickStep 则锁定垫步组，任一 Roll 则锁定滚后组。已在攻击有效连段时沿该组取下一段。空闲时按本帧准入的地面普通冲刺意图选 Run，否则选 Normal。交付方向取有效硬锁、软锁、当前平面输入、角色前向依序回退。训练命令给出显式目标时，替代玩家硬/软锁查询。对同一动作内的后续输入，连段、闪避后的路由和源序号在接纳时固化。自然结束后，已合法排入的后继在 TTL 内仍可启动。本后继已通过启动校验、正在同一次提交中替换源动作时，允许消费匹配的 `SourceExecutionId` 一次。其余取消均立即作废该源序号，并丢弃依赖它的请求，包括其他请求的 Replaced、移动取消、LostGround、受击强切、传送、复位和死亡。跨空闲重新起手从组内 A 开始，不增设全局连段超时。末段后新攻键在合格窗回到普通 A1，重新评估当时地面路由。

闪避动作仍按阶段 2 窗决定入队/执行。QuickStep 对 Melee 的 ID 4 自 0.183 s 起，Fast/Normal/FatRoll 自 0.417 / 0.567 / 0.883 s 起。ID 10 只决定可排，TTL 仍为 0.25 模拟秒。过早且既不能排也不能打断的按键被拒绝。原插件 `SkipTimeFromQuickStep≈0.20 s` 不作为统一派生门槛。攻击派生另付其启动费，阶段 2 的透支豁免只属于轻滚。

原始输入时钟只负责边沿和持有判别。`simDt=0` 时可接纳当前合法窗的请求并记住攻键已松，禁止推进 Windup、消耗槽、扣启动费或推进 TTL。`CombatInputFrame.AttackPressId` 仅在合法 `AttackPressed` 边沿单调递增一次。持续按住、松开、采样与重建基线均保留最近的序号。生成攻击请求时封存 `requestPressId=frame.AttackPressId`；每帧按 `!(frame.AttackHeld && frame.AttackPressId == requestPressId)` 判定该次按压已释放。释放后的另一合法按下拥有新序号。全局暂停、失焦重建、死亡、复位清掉未消费边沿并以实际键态为基线，恢复时仍按住的键须先释放。

**单机防御动作占用**　Block 的 Warmup/Release 不接普通打断，Held 可排入并切换 Attack、Parry 或已准入的 Dodge。移动输入本身不取消举盾。长按只在首次越阈值时发普通 Block。攻击/闪避主动取消举盾后，本次持有须先释放才可重新起盾。Parry 的 2/4/10 见 §2.3。HitReaction 禁普通打断，最后 0.10 s 开放预输入，自然退出后在下一正步消费。Death 全程不接槽。强制切入见 §7.1。

**BlockHit 接回**　普通 `HitReactionAction(Kind == Block)` 自然结束，且副手从入盾起连续持有时，调度器在 B3 检查 `_pending == null`。仅空槽可提交优先级 45、`SkipWarmup=true` 的 Block，下一次 A 的可执行正步复核持盾资格后直接进入 Held。槽内已有尾段预输入的 Attack、Parry 或 Dodge 时保留原请求，本次自动接回机会结束；禁止用 45 覆盖或在之后补交。普通 BlockHit 期间若出现松开沿（即使同帧又按下），立即失防并取消本次接回资格。BrokenBlock 或其他取消不产生接回请求。

### 3.2 Windup、交付游标和程序化后摇

`AttackAction` 是每角色缓存的一个主动作。四种 Windup 从 §2.1 选普通/蓄力后继。Run 与 Quickstep 三段、滚 B2/C2 直接从招式 `t=0` 开始。`AttackAction` 从 Windup 首帧起，在任意帧以 `!(frame.AttackHeld && frame.AttackPressId == requestPressId)` 判定本次请求已松键。首次判真即锁存该次释放，按 §2.1 的 11/12 时刻交付一次。按下与松开同帧、排队时已松键、或松开后另一击处于按住状态，都适用这一判定。后续新按压不能让旧 Windup 再蓄力。过蓄持续时间仅推进模拟钟。跨阈值的逻辑步按边界切片，命中时钟、位移和表现共享同一个交付时刻 `u`。普通直出 `u=0`。Windup、交付、当前招收尾都用同一执行号，每次真正启动下一招才递增。`SourceExecutionId` 属于派生校验，不充当本次去重 ID。

动作基类继续以单调 `Elapsed` 推进，交付后以 `t=Elapsed-u` 查询表。Windup 自身无伤害/程序取消窗。进入交付后，基类收到绝对锚点 `u+a、u+b、u+E`，积分与显示取局部时间。在计算 `StepEndTime` 前让战斗动作根据本步已有边沿确定 `u` 及总时长，正好跨过自动交付时只把剩余步长给攻击。不得在 `Tick` 中重置基类的私有 `Elapsed`。阶段 2 每 A 最多启动一个排队主动作，Windup 内换阶段不再仲裁或扣费。

设 `L=max(0,E-b)`，入队偏移 `o=0`，末招修正 `adj=L×(0.50−0.18)`，其余 `adj=0`。`q=clamp((a+b)/2−L×o+adj,0,E)`，入队为 `q≤t<E`。进度 `p=-1` 当 `t<b`，到后摇且 `L=0` 时 `p=0`，其余 `p=clamp01((t-b)/L)`。非末招接攻击 `p≥0.05`，接其他动作、移动取消 `p≥0.18`。各组末招三者均 `p≥0.50`。普通请求仍优先于移动取消。A1 轻击的入队、接攻击、移动取消分别约 0.316666 / 0.462498 / 0.668330 s。**接口取舍**　现行基类先检查显式 2/4/10。程序化攻击向该基类提供专用窗口视图，屏蔽同用途的显式 2/4/10，仅保留有独立消费者的段。闪避、跳跃与弹反的显式窗沿用各自配置。

### 3.3 RTTM 转向和目标停距

**复核**　见 `UpdateMovement_92350688.c` L266–267、L533–539。`s=max(0,a−0.52), e=a−0.02`。仅 `e>s` 且 `s≤t<e` 时 `ω=360×min(MaxRTTM,RTTMScale/(e-s))`。常规取 20/1，RunAttack 取 2/0.30，含共用 Run 资产的垫步组。窗外倍率严格为 0，Active、生效轨之间的间隙与后摇均锁向。Windup 用后继普通招的原始 `s、e` 和完整窗宽 `e-s` 计算 ω，仅将有效时间截为 `[s,min(e,0.20))`。若 `min(e,0.20)≤s` 则无转向；截短不改变分母。交付时重建局部窗。对无方向/重合目标使用已锁存的平面输入或角色前向。进入锁向不应令阶段 2 的 LockOn 或平速回退重新转向。

防御快照取 B2 将提交的 A 末逻辑朝向，纯查询使用相同的禁转/来源和角预算规则，不提前转动 Transform。设有效终点 `eActive` 在 Windup 取 `min(e,0.20)`，交付段取 `e`。实际偏转角上限 `ω×max(0,min(t1,eActive)-max(t0,s))`，用向目标的最短 yaw 差钳制。跨窗保留有效子区间，使用单独的 Attack 角预算通道，允许超过普通显式请求的 720°/s。A1 常规窗 `[0,0.23)` 内约 1565.217°/s；RunA1 窗 `[0.23,0.73)` 为 216°/s。A 中按同一公式查询预测朝向用于刀刃采样，B2 只提交一次根 yaw。C 显示该结果。

前冲以 §2.2 每招的峰值 `Dpeak` 和收尾 `Dend` 构造五个累计米数键：`(0,0)、(a,0.45Dpeak)、(b,Dpeak)、(b+0.18L,Dend)、(E,Dend)`。相邻键线性插值，等时键取右值，端外钳制。对每个子区间取 `ΔS=S(t1)-S(t0)`，沿逻辑刀手前向投影到 XZ。回撤允许负增量。曲线取差保证步长变化下无人/无墙路程一致。写 `SetOverrideVelocityThisFrame(avgXZ,endXZ)`，平均速只除本帧正 `simDt`，极小正步 `≤1e-5 s` 用解析段斜率，`simDt≤0` 不提交。无目标照曲线走，不向目标传送。

有效目标距离 `d=length(targetXZ-selfXZ)`，停距 `R=OptimalDistance+rSelf+rTarget`。当 `d-R≤0`，位移速度乘 `1−clamp01(dot(moveDirXZ,toTargetXZ))`，两方向均单位化。正冲为零，正切或背离保留，斜冲按点积衰减。由外向内跨界的子步在首次到 `d=R` 的时刻拆分，对余段施加削减，避免单个大步越靶。完全重合时用最近有效向靶方向；缺少历史时抑制正前冲，软分离处理重合。以双方脚底的水平中心算 d，半径取战斗轮廓，不用瞄准点高度或 Motor 的皮肤修正半径。

### 3.4 时间轴主动扫掠、姿态与去重

攻方在 A 的正模拟步按轨道主动采样。终点 `t>0` 时依次在 `t−simDt×0.5f` 和 `t` 取姿态，`t=0` 只查当前点。每条轨只接受其 `[start,end)`。实际切片用其自己的正步长，游标在交付末封顶时用实际经过的时间。对跨过窄窗或弯折键的步，补切交集的左端、区间中点/终点，必要时在相邻姿态间做连续胶囊/盒扫掠；终端几何可以作扫掠终点，接触时刻等于关闭端的结果丢弃。无论逻辑步多长，都不得把两条 C2 轨之间的空档连扫。

位姿取 `AttackDefinition` 中随招式时间变化的局部 blade 位置/四元数，以本帧开始的根足点和 §3.3 同源的预测 yaw/受停距约束的前冲变换到世界。静态遮挡限制预测前冲和刀刃有效线段，不越过实墙命中。目标 Hurtbox 取统一 A 用的已提交位姿，独立于渲染骨骼与 B 阶段先后。`Physics.OverlapBoxNonAlloc` 使用半尺寸，扫掠转动时沿烘焙姿态分段，胶囊宽相候选须再过同一时刻 blade/收击体窄相。Hitbox 用目标 `Collider.GetInstanceID()` 查询场景 Manager 的只读 Hurtbox 映射，再读取 Owner（§6.2）；过滤自己、非敌对、失效代次及非角色。多收击盒同靶选最早接触，等时按稳定部位 ID。只读碰撞查询及烘焙规则见 §5。

新攻击启动清空其预分配命中缓存，键 `(Attacker, ActionExecutionId, SubDamageId, Target)`。在通过筛选并成功投队时原子登记一次，命中无敌目标也占用该次尝试，避免持续停留到无敌窗结束补扣。半步、整步、多帧和多个部位共用同一键。SubDamageId 由轨显式给定，C2 两键可以各扣一次。已投递请求保存攻方生命代次、数据和执行号。清缓存、被弹反、中断或死亡不会撤销 A 已合法入队的攻击。原版目标侧的 MainId/SubId、10 格、1 s 过期属于原始实现，本项目按执行生命周期去重。

### 3.5 伤害队列与格挡扣耐

1. A 完成后冻结每名角色的防御快照，含位置、朝向、无敌、`DefenseSnapshot.IsBlocking`、弹反执行号/阶段/时间、身体与盾甲、PoiseDefense 和本帧有效霸体。`IsBlocking` 为真当且仅当处于 `BlockAction.Held` 且副手仍持有，或处于普通 `HitReactionAction(Kind == Block)` 且副手自入盾起全程未松开。Warmup、Release、BrokenBlock 均为假。松开沿立即撤销资格，Flush 读取本帧 A 末快照。HP、SP、双槽和“目标已死”使用逐载荷更新后的值。攻方无须仍活着或持有原执行号。已死目标跳过，复用角色的不同生命代次不互投。
2. 帧内接触时刻取相对本帧 A 起点的模拟秒数，同一帧的不同动作共用零点。主载荷按帧内接触时刻、攻击者 StableId、ExecutionId、副轨、受方 StableId 升序。各角色先完成 A，再处理主载荷。派生按父载荷的同一稳定次序进入队尾，循环直至清空。普通查询结果顺序、注册先后、MonoBehaviour 更新先后不参与裁决。每个主载荷至多派生一条，派生标志禁止再次格挡、弹反、派生、触发额外命中费或 Focus 事件。仅开发测试诊断计数计入保护；容量/迭代超界立刻报出源帧、执行号及父项，中止并清除该批次，验收以零溢出为条件。
3. 先判敌我/有效目标与闪避无敌，免疫结果无 HP/SP/韧性/顿帧。再判可弹反标志、有效窗、正面角，成功走 §3.6。否则只有 `DefenseSnapshot.IsBlocking` 为真且 `dot(defenderForward,-travelDir)≥cos(fullAngle/2)` 时成立格挡。失败或背击方向按无盾结算。此处优先序为单机裁决，盾起手/收盾/扇区与防御快照见 §3.6。
4. `rawDmg=weaponBaseDamage×(1+moveCompoundingMod)`。保留 `GetArmorPenetration(int attackerLevel, out float flat, out float percent)`，首发等级固定 1，二者为 0。身体与生效盾各取 `A′=max(0,(A-flat)×(1-clamp01(percent)))`，`rA=clamp01(ArmorResistanceCurve(body′))`。格挡 `rB=clamp01(ArmorResistanceCurve(shield′)+0.20)`，其他 `rB=0`。`dmg=rawDmg×(1-rA)×(1-rB)`，`finalDmg=dmg>0 ? max(1,dmg) : 0`。单机 float 保留小数，无概率取整。身体 50、轻盾 40 对裸伤 14 得 7.168 HP，大盾 160 得 4.256 HP。正伤保底只对普通 HP 通道；反向零伤载荷始终零。
5. 成功入盾的本击先记 `blockStaminaCost=BaseBlockCost×max(0,attackPoiseDamage)×ShieldBlockStaminaMultiplier`，经 Stamina 单次扣除，按既有可透支/无限规则处理。定义 `broken=BreaksBlock || (cost>0 && !InfiniteStamina && CurrentStamina<=0)`。本次仍享受盾甲，后续解除举盾并进破防硬直，期间回复倍率 0，同时执行已有耗尽惩罚。仅完好且持盾方存活的近战格挡生成弹刀回向。攻方是否弹刀由其自身双槽决定。此处“仅完好”及破防本击减伤是单机取舍。
6. 由 Health 写 HP，实际扣量为 `min(CurrentHP,finalDmg)`。归零立即发布 Died。存活才应用本次双槽，选择防守方反应，汇总双侧顿帧；有效格挡也计算该主载荷的韧性，以支持失衡压过格挡。死亡同步清判定后，本帧仍保留该角色已入队的出手。暴击/背击/友伤/Barrier/保命留在未来的预计算或 Health 提交前扩展点，首发对友军直接过滤。

### 3.6 双槽、举盾、弹刀与弹反

**复核**　`PrecalculatePoiseDamage_94300384.c`、`ApplyPoiseDamage_94307360.c`、`TryGetPoiseHitReaction_94440304.c`。启用中断槽时，`activePowerArmour` 只在快照的当前主动作不可打断时取该动作配置，否则为 0。依 `IsInterruptible_93872880.c`，程序化攻击在一般动作或接攻击任一取消阈值达到时可打断，即非末段 `p≥min(0.18,0.05)=0.05`、末段 `p≥0.50`；显式动作检查活动的 ID 2/4/6。可排队本身不解除霸体。训练重击可以配置非零霸体。`D=PoiseDefense+activePowerArmour`，按 §2.4 两条防御曲线得 `rI/rS`。伤害曲线取**原始** P，夹到曲线端点后线性插值。`ΔI=I(P)×(1-rI), ΔS=(S(P)+extraStagger)×(1-rS)`；弹反专用回向为 `ΔI=0, ΔS=ParryBonusStagger×(1-rS)`。触发反应时读取 `ClampPoiseLevelValue(P)`，禁止用传统 `ceil(P−PoiseDefense−PowerArmour)` 替代双槽结算。

仅 `StaggerDamage=ΔS>0` 才进入两槽累加。普通载荷失衡加 `ΔS`、中断加非负 `ΔI`，冻结分别刷新 6/2 s；纯弹反追加只更新失衡及其冻结。先判 `Stagger≥MaxStagger`，置 `StaggerApplied`、清两槽及两冷却。否则若 `Interruption≥MaxInterruption`，置 `InterruptionApplied`、仅清中断及其冷却。余量不跨槽、不结转。每活体 B 步依原口径对各槽 `c=max(0,c-simDt)`，若 `c==0` 则当步 `v=max(0,v−30×simDt)`（解冻当步用整步）。零时间不回复，值与上限均发只读变化通知。

举盾使用 `Warmup → Held → Release`，普通请求从起手计时。轻盾可走/跑，重盾禁自主位移与冲刺。资格按 §3.5 的 `DefenseSnapshot.IsBlocking` 两种情况读取：Held 且持键，或普通 BlockHit 从入盾以来连续持键。强切普通 BlockHit 前从原举盾或上一段普通 BlockHit 继承这次持有记录，逐个消费副手边沿；首个松开沿即撤销，重新按下也不能补回。BrokenBlock、其他反应与死亡结束这次持有。破防后须释放再长按。自然接回仅按 §3.1 的空槽规则提交，`BlockAction.OnStart` 读取 `SkipWarmup`，直接进入 Held 的大盾不再经历 0.083 s 起手。

`BlockAction.GetStaminaRecoveryMultiplier(float actionTime)` 在 Warmup 与 Held 均返回本盾 `StaminaRecoveryMultiplier`（轻盾 0.90、大盾 0.50），从进入 Release 的时刻起立即返回 1.0，含整个大盾 0.25 s 收盾过渡。普通 BlockHit 可持续格挡，作为 HitReaction 的耐力回复倍率仍为 0。资源按相界拆步，见 §5.3。

**复核**　`HandleBlockingPoiseDamage_94310832.c`。完好近战格挡以持盾者为源、原攻击者为目标，投递 `HP=0, IsBlockRecoil=true, P=PoiseDamageOnBlock`。新载荷有父标识及独立序号，按攻击方 A 末 `D` 查双抗。仅在 `InterruptionApplied` 且原 P 的等级大于 0 时，选 `Recoiled`。若先满失衡走 `Stagger`。攻击者防御 0 时，轻盾 100/10、大盾 125/25；若 `D=5`，大盾仅加 12.5/7.5。盾尺寸只保留数据，禁止用盾重与武器重量直接决定弹刀。

弹反只在 `ParryAction.Attempt`、启动已付费、有效窗内、目标攻击可弹且位于含边界的 ±60° 时成功。Flush 内 `TryEnterSuccess` 首次成功时记录 `successOffset = Elapsed`，同一执行切为 Success，局部时钟取 `Elapsed-successOffset`。基类私有 `Elapsed` 保持单调，禁止跳到原表起点或倒拨。§2.3 原表成功段起点 `S0=Q(54613)`，其任一 ID 2/4/10 区间 `[x,y)` 先减去 S0 变为局部窗，再整体平移 `+successOffset`，运行窗为 `[successOffset+(x-S0),successOffset+(y-S0))`。Success 的 `Duration=successOffset+(原段末-S0)`；尝试未成功时以 Attempt 段末结束。重复成功通知不重写偏移或时长。

尝试态轻/大盾的 ID 2 移动取消及回复起点为 Q(27306)/Q(45875)，成功态为 `successOffset+Q(70997−54613)` / `successOffset+Q(101580−54613)`。同帧 B3 的 `PrepareActionRecovery` 回看 `[stepStart,successOffset)` 时，`t < successOffset` 的回复倍率为 0：成功发生在不晚于 0.30 s 的有效窗内，早于任一 Attempt 的 ID 2 起点。B3 依平移后的 Duration 判断 AtEnd，相变帧游标仍等于 successOffset，不能误结束或多算回复。

成功时防方免 HP、本击削韧和格挡费，发 `ParrySucceeded`（防方、攻方、执行号、基础奖励 50）。攻方收到同源派生，强制 `Parried` 并追加失衡。追加满槽照常清两槽并置标志，单次反震显示 Parried，死亡优先。同一 A 末有效 Attempt 快照内的多个合格来袭仍逐个处理，本次执行只切 Success、发奖励各一次。`FailedParry` 仅适用于 A 末仍为 `ParryAction.Attempt` 且在有效窗外的有效命中。Attempt 窗内的不可弹反/扇区外命中，以及 A 末已为 `ParryAction.Success` 时其他攻击的命中，均走普通命中流程。冷却 0.10 s 从退出弹反起按本角色正模拟秒计。

### 3.7 受击方向、优先级、击退与死亡

**复核**　`TryGetTakenHitReactionInfo_94433568.c`、`TryGetFailedParryReaction_94434400.c`、`GetHitDirection_94443360.c`。同次有效命中的受方顺序固定为 **Death → FailedParry → Stagger → Knockdown → Block / BrokenBlock → Poise / Recoiled**。FailedParry 须满足 §3.6 的 Attempt 窗外条件。Block 分支内有 broken 标志先选 BrokenBlock；附带的扣耐/碎盾仍执行，视觉可被更高优先级压过。未满足阈值时只发命中反馈，不强切主动作。成功弹反的 Parried 是攻方独立反应。对同一活体同一次 Flush 的多个候选保留最高优先级，等优先级先到者；单机将攻方 Parried 排在死亡之后、其余受方硬直之前，死亡始终立即取代。下一帧新的合法强制受击能以新执行号重播。

**固定输入向量**　`travelDir=normalize(victimPosXZ-attackerPosXZ)`（攻击者 → 受击者），取受击者 `F=ForwardXZ, R=RightXZ` 的单位基。令 `f=dot(travelDir,F), r=dot(travelDir,R)`。若 `abs(r)>abs(f)`，取 `r<0 ? Right : Left`；否则取 `f>=0 ? Back : Front`。45° 等值进前后。受击者面朝 +Z 时，攻击者在其 +Z/+X/−Z/−X 分别为 Front/Right/Back/Left。重合点先用已缓存的该击传播方向，再退到 `-F`。格挡角取反向 `-travelDir`，表现地面与闪避方向轴各自独立。

单机击退累计函数 `u=clamp01(t/T), K(t)=D×(2u−u²)`，`T=0.20 s`。一般受击 `D=BaseKickDistance×KickbackMulti`，Block 再乘 0.85；反震用 §2.5 专用距离并沿持盾者至攻方方向。每步取 `K(t1)−K(t0)` 沿传播方向提交，末端残差归零，撞墙由 Motor 实际裁剪。普通未进主反应的轻量反馈不额外抢占或注入全身硬直。击飞倒地首发采用水平击退 + 倒地/实支撑起身，已离地沿 Motor 重力；训练可用 Knockdown 标志触发。单机可选白模离地击飞档见 §5.3。

HP 从正变零时 Health 先发布最终血量，再同步 Died 一次。`HandleDied()` 先置 `IsAlive=false`，清顿帧与两类当帧意图、输入/槽、冲刺持键、锁定。调用 `Combat.OnOwnerDied()` 关闭本角色武器查询和全部 Hurtbox，再 `ForceEnterDeath()`。已死角色不能再次被扣血或被普通请求抢占。死亡的 A 仍清意图、只推进 DeathAction，B 禁自主移/转向与资源回复，保留垂速、重力和实支撑检查，C 继续播。逻辑到 1.50 s 仍未实支撑停稳时保持死亡态并继续沉降。先落地则等满逻辑时长，两项同时满足后收尾。尸体按 §4.1 保留 Death 表现及所选片段的末姿，直至复位。休眠前清水平余速，不为死亡制造二次跳跃/落地事件。

### 3.8 横切帧序、软推挤与 HUD

| 顺序 | 场景级屏障与实际工作 |
| --- | --- |
| 1 · 全员 A | `CharacterSimulationManager.SimulateFrame` 在全员 A 开头提交帧边界的 ResetCharacter/Teleport 等位姿变更，先调用一次全局 `Physics.SyncTransforms()`，再缓存全员起始位姿，开始角色 Tick 与扫掠。独立帧外变更完成后的同步见 §5.1。每角色调用一次 `AdvanceLocalTime(rawDt)` 留存 `simDt/localTimeScale`。所有角色依次 `TickControlAndAction(rawDt,simDt)`；开头先清两类意图，再执行存活控制、目标、PostTargetingTick、全态动作与扫掠入队。收齐 A 末防御快照 |
| 2 · Flush | `DamageSystem.FlushQueue()` 处理全部主载荷及派生，选反应、取消旧动作、清旧意图、触发双方顿帧和死亡。无第二次 A，不因当前攻击已取消撤回已入队攻击 |
| 3 · 全员 B | `TickLocomotionAndResources(simDt)` 内依次为 Movement（招式/击退/软推挤）、存活者 Rotation、Motor、`Actions.FinishMotionStep(simDt)`、存活者 Stamina、`Combat.TickResources(simDt)`。Flush 新切入的动作未经历本 A，不得用旧 ID 的末步结束它 |
| 4 · 全员 C | `TickPresentation(simDt,localTimeScale)` 同步 Animator 速度、执行号与阶段，捕获死亡/受击切入。其后 Camera、头顶 HUD 在 LateUpdate 取最终位姿 |

**同帧双杀**　A、B 双方已各自投递致死一刀，Flush 依稳定排序先杀一方，再结算其已入队出手，二者各死一次。对同一已死目标的后续载荷跳过。结算中产生的强制反应不会改写本帧 A 末防御快照。登记、卸载、复位和盾配置切换在帧边界提交，拒绝上一生命代次的队列引用。

**顿帧时钟**　沿用 `Character.TriggerHitstop(float)` 的取较长剩余时长规则；每个结果先分类：成功弹反取 0.10 s，失衡取 0.08 s，完好格挡、破防或弹刀取 0.06 s，未格挡的蓄力/普通分别取 0.08/0.04 s。多结果对同一角色取最高有效时长，不叠加秒数。当前帧 A/B/C 共用本次 `AdvanceLocalTime` 的返回值。Flush 新启动的停帧从下一次 `AdvanceLocalTime` 生效，不回滚 A 或二次扣 rawDt。既有实现先减 rawDt，剩余大于 0 时 `simDt=0, Animator.speed=0`，归零当步恢复。死亡清钟且不再给死者回挂顿帧。局部停帧照常采真实输入，双侧停帧各按自己角色的钟。

**软推挤**　使用全员 B 开始前的同一份脚底圆心、半径、垂直区间、存活与闪避状态。两角色的竖直范围不相交时跳过。设 `R=ri+rj, p=R-d`，仅 `p>0` 时取从 j 指向 i 的水平单位向量 n，重合时以 StableId 决定一对互反 ±X。每方分离速度 `n×min(Vmax×clamp01(p/R),p/(2h))`，h 为正模拟步；极小正步可直接限制位移 `min(Vmax×p/R×h,p/2)`。多邻居按 StableId 顺序累加，水平合速度钳到 Vmax。本步附加位移为合速度乘 h，Y 恒 0，不记为冲刺里程。单机默认任一方死亡、处于开启穿身的闪避 ID 7 或任一方局部停帧时跳过该对；若配置关闭穿尸，尸体作固定障碍只推活方。关闭闪避穿身后照常分离。活动列表和快照由 Manager 提供。

**HUD**　`Bind(Character)` 先解绑旧对象，读取 HP/SP/双槽当前值和各上限，注册一次变化/死亡订阅。`PlayerHUDView` 显示玩家 HP/SP 与当前剑盾标识，`CharacterHUDView` 绑定训练敌人的 HP/中断/失衡，跟随 `Points/HUDPoint`。单机头顶条距离 ≤15 m 且在镜前时可见，死亡立即隐藏，复位/重绑能再显示。事件只更新变化通道，数值为 `clamp01(current/max)`，负耐力的条显示零。禁用、销毁、回收、切换角色时 `Unbind()`，复活时装配者重绑并刷新满值。无 Tick 查询组件、无每帧拼接字符串，界面禁写数值。

## 第 4 章　表现层、持剑盾状态机与必接动画

### 4.1 状态拥有权和上下身分层

`Assets/GameData/Animations/HeroCombat_Stage3.controller` 继承阶段 2 的移动、闪避、跳跃、落地参数契约。Base Layer 的 `GroundArmed/GroundArmedCombat/Stealth/Airborne` 驱动持械常态。普通移动沿用 Speed 0/1.5/3/6 与 Jog/Run Lean；锁定步使用慢/快八向树，Direction 左正右负、±180 共用背向，QuickStep/Roll 的角度仍右正左负。首发沿用阶段 2 已清根的闪避/跃起/落地状态。敌人同骨架复用一套控制器，动作数据仍属于各自角色。

| 逻辑快照 | Base Layer 表现 | ShieldUpper 层 |
| --- | --- | --- |
| 地面 / Block | 持剑待机及走跑，轻盾移动用实际速度，大盾原地 | 单机 Override + Generic AvatarMask，包含上脊柱、左肩/臂/手及左盾挂点，排除根、骨盆、腿和右手武器链。Warmup 权重线性 0→1，Held=1，Release 按盾收盾时间 1→0，零时长直达 |
| Attack | `Windup_A1/B1/C1/A2`、各普通/蓄力交付、`Run_A/B/C`、`Roll_A2/B2/C2`（A2 可蓄力），C2 两轨共用一条 Clip | 退出举盾层，武器拖尾由表现消费轨开闭 |
| Parry | `ParryAttempt / ParrySuccess` 按盾选择 Clip，成功同执行号只切相一次，失手进四向受击 | 权重 0 |
| HitReaction | 四向 Light，Medium/Heavy/Massive/Stagger 以强度主片配四向增量姿态；另设 `BlockHit / BrokenBlock / Recoiled / Parried / KnockdownFall / KnockdownHold / KnockdownGetUp` | 普通格挡受击可保留下肢移动并用上身受击，其余根据受击快照释放举盾层 |
| Death | `Death` 从头以 `ActionSpeed=1.0` 播放，所选倒地段播完保持末姿，逻辑收尾后尸体仍留在该状态 | 强制 0，关闭拖尾 |

C 段先写 `Animator.speed=localTimeScale`。Stage 3 控制器新增统一 Float `ActionSpeed`（默认 1.0）。需匹配逻辑时长的非循环状态在 Editor 启用 `State Speed Multiplier`，绑定 `ActionSpeed` 并将这些状态的基础 Speed 设为 1。Windup、交付攻击、弹反、各类受击以及共用一条 Clip 的五档 BlockHit，均在入场/切相时写 `ActionSpeed = clipLength / logicalDuration`，取本次选中的片段秒数与正的逻辑段长。游戏每过一逻辑秒，目标状态的归一进度增加 `1/logicalDuration`。循环、默认与 Death 状态取 1.0；并行的底盘循环层使用自身固定速度，不能覆盖当前 BlockHit 的参数。退出到常态或复位时将参数恢复为 1.0。局部顿帧只经 `Animator.speed` 冻结播放。

新 `ExecutionId` 即使同状态也重播，同一执行只在 `Phase/AttackDefinition/Substate/HitDirection` 变化时切相。C 仅在入场或切相时用缓存的状态哈希调用 `Animator.Play/CrossFadeInFixedTime`。需对齐时长的状态若首次显示时逻辑段已推进，用一次 `Play` 定位 `clamp01(localElapsed/logicalDuration)`，之后由状态倍率推进，不逐帧重定位。零模拟步可切到新强制姿态，游标不动。阶段 2 的 `DodgeVariant.None → Jump` 只用于旧动作。动画事件不触发切招、无敌、命中或扣血。

白模 `raiderDeath` 以 `ActionSpeed=1.0` 从头原速播放。若须定位已播过的死亡姿态，取已播秒数除以所选片段长度。逻辑只等待 1.50 s 与脚底实支撑停稳两项条件。整片或所选倒地段先播完就保持最后一帧，Motor 可继续沉降；逻辑先收尾则尸体继续在 Death 状态原速播至所选段末并保持末姿，不因执行号归零切回 Ground。

### 4.2 最低必接 Clip 清单及导入规则

本地库根 `F:/dsh_workspaces/NoRestfortheWickeds/动画资源提取/WickedAnimationValidation/Assets/Extracted/Animations/`。下表每行均给出该根下的真实相对路径。PathID 是原始 ClassID 74 的**有符号 64 位整数**。同名来源以 `(CAB,PathID)` 区分，禁止转 float 或按文件名猜测。工程副本统一放 `Assets/Art/Characters/Hero/Animations/Stage3/`，保留列出的相对目录和文件名。同一本地片可被多状态引用。以下短码仅为源包 CAB 的查表键。

| 键 | 报告中的完整 CAB |
| --- | --- |
| D | `CAB-c96cdae22def2c264391645ea79e4d4c` |
| Q | `CAB-23b29681441dac8ddd1bbf0ad4506e14` |
| P | `CAB-fdc51b115548f0b7186d2c250b087e8d` |
| W | `CAB-166c03b3fc235a799e9dc7ffb7e6f8bd` |
| S | `CAB-6f73217dbfbbc410182e1df1685370fd.sharedAssets` |

“实引”是动作 Wrapper/View 可达，“条件”是 Blend/方向/盾分支可达，“候选”是本项目为持械、起身或死亡选定的可接线资产。白模候选 `raiderDeath` 原长 5.15 s，可保留全片，或仅在 Editor 工程副本裁出有效倒地段。两种接线均关闭 Loop、以 `ActionSpeed=1.0` 原速播放；禁止按 `5.15/1.50≈3.43` 倍压缩。逻辑收尾与落地后的末姿保持见 §2.4、§4.1。“XZ”“Y位”分别指删除 `Skeleton_GRP/root_JNT` 的水平/垂直**平移**变化，恒定平移回到绑定位置。“保持”保留静止姿态；如源有 yaw 另在副本用完整四元数剥离 Y twist，保持相邻半球连续与非 yaw 摆动（阶段 2 §4.4）。Y 位移和 Y 轴旋转是两种绑定。只清根，不清脊柱、手腕、盾、武器或脚部动画。先在 Editor 从原片取逻辑刀刃轨迹，再清理工程副本。

非方向叠加片按根骨 X/Z 两轴关键时刻的并集核对水平偏移 `sqrt(x²+z²)`（米，绑定位置为零）。原片任一键超过 `0.05 m` 须标记 `XZ` 或 `XZ+Y位`，工程副本每个键均须在 `0.05 m` 内。固定的非零偏移也适用。下表四条 `*MidAdditive` 方向叠加片保留其增量姿态。

**持械常态与八向移动**

| 用途与来源 | Clip | CAB / 原 PathID | 原长 s / Loop | 本地库相对路径 | 根清理 |
| --- | --- | --- | --- | --- | --- |
| 持剑待机 · 条件 | idle | D / `1150279958142022241` | 1.4833 / 是 | `combat/onehandshared/idle/idle_ca067b00.anim` | 保持 |
| 战斗待机 · 条件 | combatIdle | D / `-8716274272457885061` | 1.4833 / 是 | `combat/onehandshared/idle/combatIdle_647d5509.anim` | 保持 |
| 走 · 候选 | walk | D / `8659965463675542366` | 1.1667 / 是 | `combat/onehandshared/walk/walk_436ab3b8.anim` | 保持 |
| 慢跑 · 候选 | jog | D / `6807648183736022765` | 0.8333 / 是 | `combat/onehandshared/jog/jog_bc22de6d.anim` | 保持 |
| 慢跑左倾 · 候选 | jogLeanL45 | D / `4558999865732678616` | 0.8333 / 是 | `combat/onehandshared/jog/jogLeanL45_0d168cc7.anim` | 保持 |
| 慢跑右倾 · 候选 | jogLeanR45 | D / `-724687698842426394` | 0.8333 / 是 | `combat/onehandshared/jog/jogLeanR45_d351fda0.anim` | 保持 |
| 跑 · 候选 | run | D / `7088877985314670203` | 0.7000 / 是 | `combat/onehandshared/run/run_91062215.anim` | 保持 |
| 跑左倾 · 条件 | runLeanL45 | D / `9022656437490573908` | 0.7000 / 是 | `combat/onehandshared/run/runLeanL45_de0a5ba9.anim` | XZ |
| 跑右倾 · 条件 | runLeanR45 | D / `-2724447456275613251` | 0.7000 / 是 | `combat/onehandshared/run/runLeanR45_b8051a10.anim` | XZ |
| 潜行待机 · 条件 | sneakIdle | D / `7520815413289133190` | 1.4833 / 是 | `combat/onehandshared/idle/sneakIdle_8660346a.anim` | 保持 |
| 潜行走 · 条件 | sneakWalk | D / `8131901575613408338` | 1.1667 / 是 | `combat/onehandshared/walk/sneakWalk_50d07964.anim` | 保持 |
| 慢步前 · 候选 | combatWalkSlow | D / `6495460946157606244` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlow_2d604bcd.anim` | 保持 |
| 慢步左45 · 条件 | combatWalkSlowL45 | D / `1025747977936066062` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowL45_692a5d84.anim` | 保持 |
| 慢步左90 · 条件 | combatWalkSlowL90 | D / `7713573775177709901` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowL90_eb38493c.anim` | 保持 |
| 慢步左135 · 条件 | combatWalkSlowL135 | D / `5953138610497309284` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowL135_bfc5592b.anim` | 保持 |
| 慢步后 · 条件 | combatWalkSlow180 | D / `7509420638753526881` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlow180_1f588906.anim` | 保持 |
| 慢步右135 · 条件 | combatWalkSlowR135 | D / `8732387789233308244` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowR135_fabb9d11.anim` | 保持 |
| 慢步右90 · 条件 | combatWalkSlowR90 | D / `-5915685321702954596` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowR90_0cb1b5d5.anim` | 保持 |
| 慢步右45 · 条件 | combatWalkSlowR45 | D / `5195913843669354704` | 1.1667 / 是 | `combat/onehandshared/walk/combatWalkSlowR45_f53169be.anim` | 保持 |
| 快步前 · 条件 | combatWalkFast | D / `-2036158392232239641` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFast_7d98e19a.anim` | 保持 |
| 快步左45 · 条件 | combatWalkFastL45 | D / `-6830281703930639230` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastL45_408412da.anim` | 保持 |
| 快步左90 · 条件 | combatWalkFastL90 | D / `3058898910896263603` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastL90_18468bf8.anim` | 保持 |
| 快步左135 · 条件 | combatWalkFastL135 | D / `-8992904418567647793` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastL135_622b84ff.anim` | 保持 |
| 快步后 · 条件 | combatWalkFast180 | D / `-7979937064561105831` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFast180_6835f467.anim` | 保持 |
| 快步右135 · 条件 | combatWalkFastR135 | D / `3191155725019589704` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastR135_513cbd5d.anim` | 保持 |
| 快步右90 · 条件 | combatWalkFastR90 | D / `5717277187540590022` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastR90_cc08036f.anim` | 保持 |
| 快步右45 · 条件 | combatWalkFastR45 | D / `6359232393374166195` | 0.9333 / 是 | `combat/onehandshared/walk/combatWalkFastR45_5c64211a.anim` | 保持 |

**直剑攻击与起手**

| 用途与来源 | Clip | CAB / 原 PathID | 原长 s / Loop | 本地库相对路径 | 根清理 |
| --- | --- | --- | --- | --- | --- |
| A1 Windup · 实引 | Take 001 Cut | Q / `2245760926094513452` | 0.7667 / 否 | `shared/Take_001_Cut_cb8552fe.anim` | XZ |
| A1 轻击 · 实引 | attackA1 | Q / `8231461572736478398` | 1.9667 / 否 | `combat/straightswords/attacks/attackA1_6a3b87c3.anim` | XZ |
| A1 蓄力 · 实引 | attackA1Charged | Q / `7692395668626166713` | 2.1000 / 否 | `shared/attackA1Charged_b1328c98.anim` | XZ |
| B1 Windup · 实引 | Take 001 Cut | D / `-7941630938106079226` | 0.6667 / 否 | `combat/straightswords/attacks/Take_001_Cut_ad011149.anim` | XZ |
| B1 轻击 · 实引 | Take 001 | D / `434904426989151101` | 2.0333 / 否 | `combat/straightswords/attacks/Take_001_e8e42f35.anim` | XZ |
| B1 蓄力 · 实引 | attackB1Charged | Q / `4178560041394764052` | 2.1000 / 否 | `shared/attackB1Charged_c2c64dc4.anim` | XZ |
| C1 Windup · 实引 | Take 001 Cut | Q / `-6011096750548320315` | 0.6500 / 否 | `combat/straightswords/attacks/Take_001_Cut_1a8fa01c.anim` | XZ |
| C1 轻击 · 实引 | attackC1 | Q / `5726307298588755145` | 2.7833 / 否 | `combat/straightswords/attacks/attackC1_e018a163.anim` | XZ |
| C1 蓄力 · 实引 | attackC1Charged | Q / `-4255123667346230906` | 2.1000 / 否 | `shared/attackC1Charged_335813ea.anim` | XZ |
| 冲刺/垫步 A · 实引 | attackFromRunA | Q / `5083457710975741398` | 2.2333 / 否 | `combat/straightswords/attacks/attackFromRunA_17f88ad8.anim` | XZ |
| 冲刺/垫步 B · 实引 | attackFromRunB | Q / `6394743695415741967` | 2.0333 / 否 | `combat/straightswords/attacks/attackFromRunB_898ef42a.anim` | XZ |
| 冲刺/垫步 C · 实引 | attackFromRunC | Q / `8878578996803236985` | 2.2500 / 否 | `combat/straightswords/attacks/attackFromRunC_2893799f.anim` | XZ |
| 滚 A2 Windup · 实引 | Take 001 Cut | Q / `8691487152746287397` | 0.8333 / 否 | `combat/straightswords/attacks/Take_001_Cut_e0e776b8.anim` | XZ |
| 滚 A2 · 实引 | attackA2 | Q / `-9126286346452495372` | 2.0333 / 否 | `shared/attackA2_b6e7502e.anim` | XZ |
| 滚 A2 蓄力 · 实引 | attackA2Charged | Q / `9001895559013802295` | 2.5333 / 否 | `combat/straightswords/attacks/attackA2Charged_6a66e1f7.anim` | XZ |
| 滚 B2 · 实引 | attackB2 | Q / `9118617411212199059` | 2.0333 / 否 | `shared/attackB2_ee8b0e6e.anim` | XZ |
| 滚 C2 两轨 · 实引 | attackC2 | Q / `-1606627533170132969` | 2.6667 / 否 | `shared/attackC2_0c16cfeb.anim` | XZ |

**举盾、弹反、受击与死亡**

| 用途与来源 | Clip | CAB / 原 PathID | 原长 s / Loop | 本地库相对路径 | 根清理 |
| --- | --- | --- | --- | --- | --- |
| 轻盾持续举盾 · 候选 | blockIdle | D / `-8130662353337519926` | 1.4833 / 是 | `combat/onehandshared/attacks/blockIdle_9f60f792.anim` | 保持 |
| 大盾持续举盾 · 候选 | blockIdleLoop | D / `-7715868685308494252` | 1.4833 / 是 | `combat/shield/attacks/blockIdleLoop_a9750f04.anim` | 保持 |
| 大盾收盾 · 候选 | greatShieldBlockIdleOut | P / `-1008680402659694234` | 0.3333 / 否 | `shared/greatShieldBlockIdleOut_6f2d4dfe.anim` | XZ |
| 轻盾格挡受击 · 条件 | blockIdleHitReact | W / `8615387661495587993` | 0.2333 / 否 | `shared/blockIdleHitReact_72d4b8d7.anim` | XZ |
| 大盾格挡受击 · 条件 | blockIdleHitReact | P / `8615387661495587993` | 0.2333 / 否 | `shared/blockIdleHitReact_72d4b8d7.anim` | XZ |
| 轻盾无击退上身 · 条件 | shieldBlockHitReactUB | W / `761059810205870765` | 0.5333 / 否 | `shared/shieldBlockHitReactUB_c24b0365.anim` | 保持 |
| 双盾破防 · 条件 | blockBreak | W / `-2373468716026035632` | 0.9333 / 否 | `shared/blockBreak_1e77ec25.anim` | 保持 |
| 轻盾 Attempt · 条件 | blockParryFull | W / `8384070514770482748` | 0.8333 / 否 | `shared/blockParryFull_2b09263e.anim` | XZ |
| 轻盾 Success · 条件 | blockParryContact | W / `-2239168963227052484` | 0.6000 / 否 | `shared/blockParryContact_e72f3163.anim` | XZ |
| 大盾 Attempt · 条件 | blockParryFull | P / `8384070514770482748` | 0.8333 / 否 | `shared/blockParryFull_2b09263e.anim` | XZ |
| 大盾 Success · 条件 | Take 001 | P / `2481818385325135420` | 0.6333 / 否 | `shared/Take_001_a7f3a802.anim` | XZ |
| 轻受击前/弹反失手前 · 条件 | hitReactLight | D / `177147522188540769` | 0.5000 / 否 | `combat/onehandshared/hitreactions/hitReactLight_304234cd.anim` | XZ |
| 轻受击后 · 条件 | backLight | D / `-8594315663933313220` | 0.5000 / 否 | `combat/onehandshared/hitreactions/backLight_9e7d7e82.anim` | 保持 |
| 轻受击左 · 条件 | hitReactLightL | D / `-2392754122119098925` | 0.5000 / 否 | `combat/onehandshared/hitreactions/hitReactLightL_cfe8effb.anim` | XZ |
| 轻受击右 · 条件 | hitReactLightR | D / `-7066035150556450067` | 0.5000 / 否 | `combat/onehandshared/hitreactions/hitReactLightR_dd78bd34.anim` | 保持 |
| 中受击主片 · 条件 | frontMid | W / `-4648842257378784283` | 1.0833 / 否 | `shared/frontMid_4dbae942.anim` | XZ |
| 重/大失衡主片 · 条件 | frontHeavy | W / `-1871210415464581997` | 2.4000 / 否 | `shared/frontHeavy_5000f9b1.anim` | XZ |
| 中重反应方向前叠加 · 条件 | frontMidAdditive | D / `-1385217489293045820` | 0.5500 / 否 | `combat/onehandshared/hitreactions/frontMidAdditive_8d29afa7.anim` | 保持 |
| 方向后叠加 · 条件 | backMidAdditive | D / `-5968541371740196880` | 0.5500 / 否 | `combat/onehandshared/hitreactions/backMidAdditive_cffb9231.anim` | 保持 |
| 方向左叠加 · 条件 | leftMidAdditive | D / `-8790314386408415810` | 0.5500 / 否 | `combat/onehandshared/hitreactions/leftMidAdditive_0f3a7ce6.anim` | 保持 |
| 方向右叠加 · 条件 | rightMidAdditive | D / `-4144121864019171179` | 0.5500 / 否 | `combat/onehandshared/hitreactions/rightMidAdditive_bcee6188.anim` | 保持 |
| 直剑弹刀/一手中档回退 · 实引 | blockedHitReact | D / `1305845974352104167` | 1.1000 / 否 | `combat/onehandshared/hitreactions/blockedHitReact_d6f795e0.anim` | XZ |
| 一手短弹刀回退 · 条件 | blockedHitReactShort | P / `7421351457814420567` | 0.9333 / 否 | `shared/blockedHitReactShort_0a17ee07.anim` | XZ |
| 一手长弹刀回退 · 条件 | blockedHitReactLong | P / `1550156871227553020` | 1.0833 / 否 | `shared/blockedHitReactLong_a6748051.anim` | XZ |
| 一手特长弹刀回退 · 条件 | blockedHitReactVeryLong | P / `530406816814164641` | 1.4167 / 否 | `shared/blockedHitReactVeryLong_d67b43e9.anim` | XZ |
| 直剑被弹反 · 实引 | parriedHitReact | D / `7710350493808138453` | 1.5667 / 否 | `combat/onehandshared/hitreactions/parriedHitReact_9cced5ad.anim` | XZ |
| 地面倒地 · 条件 | knockdownFront | D / `4025997663704020641` | 1.5000 / 否 | `combat/onehandshared/hitreactions/knockdownFront_f376a0d6.anim` | XZ |
| 击飞跌落 · 条件 | knockdownFallFront | W / `-2139325845757209093` | 1.4833 / 否 | `shared/knockdownFallFront_25419e6f.anim` | XZ+Y位 |
| 空中等待实支撑 · 候选 | knockdownFallFrontLoop | P / `-4137665444148503028` | 1.0000 / 是 | `shared/knockdownFallFrontLoop_153dee24.anim` | XZ |
| 普通起身 · 候选 | knockdownFrontGetup | D / `3546023104558776394` | 0.5000 / 否 | `combat/onehandshared/hitreactions/knockdownFrontGetup_1067762c.anim` | XZ |
| 白模死亡 · 候选 | raiderDeath | S / `3` | 5.1500 / 否 | `shared/raiderDeath_08755d92.anim` | XZ |

### 4.3 骨骼挂点与白模装配

`RightHandWeaponSocket` 挂右手武器骨（原 BoneId 1000），`LeftHandShieldSocket` 挂左手盾骨（1006）；左手武器骨 1003 另有用途。工具按骨架路径在实际手骨下创建挂点并检查轴与握点，前、上分别与角色 +Z/+Y 对齐校准。武器使用 `weaponRoot` 下的 `TrailStartPoint/TrailEndPoint` 对应原 `trailStart/trailEnd`，原 GameObject PathID 分别 `-7558576795977137537/-3523326757228395905`。剑的 `surfaceCollisionStart` 为 `-2785466332000763265`，仅供贴表面表现。拖尾由显示层读取逻辑轨开闭，渲染插值与 Animator 暂停均不改变烘焙的逻辑刀轨。训练敌人使用同 Generic 骨架或能逐路径绑定的同构白模，装配时校验 Socket、遮罩和根绑定。

## 第 5 章　Unity 物理层、Hitbox/Hurtbox 与 Motor、Rotation、Stamina 衔接

### 5.1 层、形状与坐标

| 对象 / 查询 | 层与几何 | 工程契约 |
| --- | --- | --- |
| 世界与地面 | WorldStatic=8、Terrain=9 | 继续使用阶段 1 的静态/探地 Mask，`QueryTriggerInteraction.Ignore`。SphereCastNonAlloc 复用结果数组，丢弃 `hit.distance≤0`，再分别筛最近可支撑面与陡面 |
| 角色根 | Character=10、Unity CharacterController | 阶段 3 关闭 Character×Character 碰撞，仅解与原静态层的碰撞。Manager 开启时保存此层对旧值并设 `Physics.IgnoreLayerCollision(10,10,true)`，退出恢复。场景内只允许一个所有者。保持原胶囊、stepOffset、皮肤、离地宽限和重力 |
| 身体收击体 | Editor 将当前空闲的 Layer 11 分配为 Hurtbox。运行时先取 `layer=LayerMask.NameToLayer("Hurtbox")`，确认有效后缓存 `hurtMask=1 << layer`。只按名称生成掩码，禁止硬编码层号 | `BodyHurtbox` 是无 Rigidbody 的子级 Trigger Box。原人形圆柱 r≈0.40、h≈1.87；以脚底至 `foot.y+h` 为竖直范围，Box 宽相取 size=(2r,h,2r)、center.y=h/2，窄相复核 XZ 半径与竖直交叠。部位倍率 1，查询层只放已注册收击体 |
| 剑刃 | `weaponColliderBlade`、Primary、Origin=0，半尺寸约 (0.053986,0.627991,0.019989) m，局部中心 (0,0.185989,0) m | `OverlapBoxNonAlloc(center,halfExtents,buffer,rotation,hurtMask,Collide)`；经 Manager 的只读映射取 Hurtbox.Owner。宽相只提交候选。ProjectColliderToGround 与 ExtendToOwner=true、0.75 均须接入实际查询 |
| 装饰及相机 | 拖尾、盾模型、HUD 无战斗碰撞体 | 武器渲染器及其骨骼轴不承担角色间碰撞。盾格挡是时间/扇区条件，盾模型碰到刀刃不会自行挡伤 |

**单机几何换算**　从本地烘焙的 blade 姿态取两端 `center ± rot·(0,halfY,0)`；沿足点所在平面对刀刃长轴作 XZ 投影，保留原姿态扫出的垂直范围，限制到与目标身体竖向范围相交的部分。由近端到持有者中心线再延伸该段水平差的 0.75，近端偏移为 `0.75×(ownerXZ−nearXZ)`，远端保持。投影长轴退化时保留原 OBB 与到主人的有效内段，禁止把全高度柱投到另一层地板。静态墙体裁剪接触前的视线/扫掠，优先比较接触路径长度。前后姿态与投影包围联合做宽相，最后用原 blade 及规定延伸体裁定。这里的 Unity 形状等价方案属于拟定实现，QDB 参数见 §2.5。

装配时对未清根 Clip 的真骨架以 120 Hz 及所有轨开闭/姿态键采样，优先使用报告所指该轨的 PositionCurve/RotationCurve 烘焙数据。若直接从本地 Clip 烘焙，按原动作与武器实际 Socket 求相对于同一采样时刻逻辑根的位姿，记录来源为“单机骨骼烘焙”。位置逐段线性，旋转归一化最短弧插值，禁止把 Clip 根平移再加到 §3.3 的前冲。A 只读烘焙键，默认收击体跟随逻辑根。原 QuickStep 第 0 体可独立用曲线 16 偏移；首发拟定该可选偏移为零，阶段 2 ID 7 无敌照旧。

**查询前的物理同步**　工程 `ProjectSettings/DynamicsManager.asset` 的 `m_AutoSyncTransforms = 0`。上一步移动角色根后，子级 BodyHurtbox 的新位置必须显式同步到物理世界。`CharacterSimulationManager.SimulateFrame` 每帧在全员 A 开头、首个角色扫掠前统一调用一次全局 `Physics.SyncTransforms()`。`ResetCharacter()` 或 `Motor.Teleport(...)` 提交后也由 Manager 对该批已完成的变更同步一次，再开放物理查询。若变更在 A 起点提交，共用本帧这一次调用；独立帧外变更在批次完成后立即同步。禁止在单角色 Tick、单次扫掠、半步/整步或每条轨的循环中调用。

### 5.2 Movement 与 Rotation 的提交边界

A 写招式覆盖或普通移动。Flush 强切时清除旧动作本步的速度覆盖、附加位移、朝向和待发起跳，先保留已入队命中，再建立新反应约束。正常取消只清自身来源。B1 将 `avgAttackXZ×simDt` 或自主平面运动，与本步击退及软分离合入一个 `MotionStep(planarVelocity,planarDisplacement,extraDisplacement)`。击退可走 `AddDisplacementThisFrame(Vector3 worldDelta)` 或独占速度覆盖，同一份只提交一次。斜坡、墙面、顶棚由原 Motor 处理。B2 先看全局锁转/自然下落，再看 Stage 3 专属角预算、原 Action 来源、LockOn、自主转向；原 `RequestFacingThisFrame` 的 720°/s 帽、0.5625 平速平方门限及阶段 1/2 行为均保留。

`IsOrdinarySprintStep` 仅表示自主地面冲刺。大盾、攻击、击退和纯推挤不产生冲刺扣费。角色确实在普通冲刺且带外力时，阶段 3 的持续费只比较经碰撞实现的自主分量，不能用外力越过原 `Δp²/simDt` 门槛。可在 Motor 的原水平求解中记录自主子步实际位移供读，阶段 1/2 既有 `LastDisplacement`（全三维总量）及其旧门控不变。所有模长除法保留原极小步保护。死亡时零化自主输入及覆盖，不从 8/60 s 历史窗再生成水平移动。

### 5.3 Motor、受击与耐力的接口所有权

- 反应的 `OnStart` 在 Flush 内同步禁旧意图。击退按**新执行**的正逻辑区间取差，下一次 A 推进首段，不在 Flush 再推进整帧。普通击退、受击/倒地进墙不得穿透。单机训练击飞可设 `KnockUpSpeed=3.0 m/s`（普通剑招 0）。Motor 在 B 受控接受一次绑定反应执行号的起飞，取消向地吸附、处理碰顶并沿原重力沉降；已离地不重置跌落基准。取消跳跃或死亡时 `StopJumpDrive(oldId)` 释放跳跃控制，保留现有垂速。`Supported && Mode==Grounded` 且 `abs(VerticalSpeed)≤0.01 m/s` 判为可收尾支撑，禁止读取 `CharacterController.isGrounded` 代替。
- 格挡受击使用 Stamina 的专用逐击扣费口，允许从零结算并沿用 `Spend` 的透支、跑锁与惩罚。`TrySpendStartup` 仍只服务起手。无限耐力不扣、不因耗尽破防，`BreaksBlock` 仍有效。`BlockAction`、`ParryAction`、`HitReactionAction` 实现 `GetStaminaRecoveryMultiplier(float actionTime)`。普通受击 0.50，Block/BrokenBlock/Recoiled/Parried 为 0。攻击按 §2.2 冻结并在可移动取消后允许回复。强切前后的冻结按执行号交接。破防的普通冻结覆盖整段，退出后保留更长的既有透支惩罚。
- `BlockAction.GetStaminaRecoveryMultiplier(float actionTime)` 按所查时刻返回倍率。Warmup、Held 均取当前盾牌倍率（0.90/0.50），Release 从松键相界起取 1.0。BlockAction 记录本次执行的相界，在 `NextRecoveryBoundary(float time, float end)` 取基类窗口与 Warmup→Held、Held→Release 中最近的有效边界。提前松开则计实际 Release 起点，跳过零长阶段。B3 的 `PrepareActionRecovery` 按每个半开子区间的左端取值，跨相的一步可积分出两种倍率。
- `ParryAction.GetStaminaRecoveryMultiplier(float actionTime)` 精确为 `CanInterruptByMovement(actionTime) ? 1f : 0f`。Success 使用 §3.6 已平移到本次执行的窗口。Flush 改相的同帧 B3 仍积分 A 刚走过的区间；其中 `t < successOffset` 的倍率为 0，不能把成功段未来的 ID 2 门槛算到这一步。
- 攻防资源变化事件在本次提交状态一致后发出。新受击与死亡可在 Flush 内切状态；B 的 `FinishMotionStep` 必须匹配 A 推进的执行号，新动作的首步回复亦不得被旧步快照覆盖。无有效动作时间切片的破防/受击入场帧仍按其回复门控计费/冻结。顿帧期间不衰减 SP 冻结或韧性。

## 第 6 章　Config、Definition 只读资产与每角色运行数据

### 6.1 资产与实例配置

下列路径均相对于 `Assets/GameData/Configs/Stage3/`。SO 的字段为 `[SerializeField] private`，对外只给只读属性、索引读取或 `ReadOnlySpan<T>`；不暴露可写数组。编辑器验证有限非负数、正上限、升序键、半开时间窗、稳定部位/副轨 ID、Clip 与 Socket 引用。绘制 Inspector 和烘焙在 Editor 完成。

| 资产 / 类型 | 只读内容 | 消费者 |
| --- | --- | --- |
| `Weapons/BloodRustedSword.asset` · WeaponDefinition | BaseDamage 14、BasePoiseDamage Q(78643)、基础攻击费 13.5、伤害学校、可弹反继承默认 true、blade 盒、武器视图引用、四组有序槽、直剑 Recoiled/Parried 反应 | Combat 初始化缓存负载，Attack 获取当前路线与覆盖项 |
| `Attacks/straightSword*.asset` · AttackDefinition | §2.1 四个 Windup 引用 Normal/Charge，§2.2 十三个独立交付定义（Run 三招共用），Duration/StateEnd、11/12、a/b、offset、PowerArmour、轨道 ID/时间/局部位姿/AlternateStrikeData、动作基础打击参数与前冲累计键。武器槽保存 Override 开关/值，保留 Quickstep C 与 Run C 差异 | Attack 的只读快照、Hitbox 烘焙轨与表现索引 |
| `Attacks/TrainingBreakHeavy.asset`、`TrainingUnparryable.asset`、`TrainingKnockdown.asset` · AttackDefinition | 单机训练变体使用 A1Charge 或 A1 的时间轴和姿态，可分别设置 BreaksBlock、不可弹反、Knockdown/KnockUpSpeed。测试霸体与零伤档通过白模配置显式选择 | 训练控制器仍提交普通 Attack 请求 |
| `Shields/WoodenShield.asset`、`Shields/GlacialGreatshield.asset` · ShieldDefinition | 扇区/起收时长、许移/跑、转速/回复倍率、盾甲与反震、格挡费用倍率、格挡/破防/Attempt/Success 片及反应引用 | Block、Parry、DamageSystem 及装配 |
| `CombatConfig.asset` · CombatConfig | BaseBlockCost、BaseShieldResistance、护甲/穿透接口、弹反模式/角/消歧/冷却/奖励/追加失衡、RTTM、四类顿帧、击退、分离半径/帽/豁免、掩码、容量与白模参数（§2） | 场景统一公式，角色只读引用。盾的来源、每攻方实例的打击数据均显式传入 |
| `Health/HeroHealth.asset`、`Health/DummyHealth.asset` · HealthConfig | MaxHP、身体护甲；独立模板。角色实例可覆写这两项 | Health 初始化、Combat 防御快照 |
| `Poise/HeroPoise.asset`、`Poise/DummyPoise.asset` · PoiseConfig | PoiseDefense、双槽上限、双积累/双抗曲线、冻结/衰减与反应映射 | Combat，每角色独立的积累器 |
| `DeathConfig.asset` · DeathConfig | DeathDuration、死亡末姿、支撑停稳阈值和白模保留实体选项 | DeathAction、Animation |
| `Stage3InputActions.inputactions` · InputActionAsset | 从阶段 2 副本生成，保留 Sprint/Dodge/Jump/LockTarget/切锁语义，键位见 §3.1。Attack 使用 Button 原始按下/松开沿，新增 Offhand/Parry 和各 binding group | PlayerInput 自己克隆并缓存对应 Player map，训练敌人不装 PlayerInput |

`Stage3InputActions.inputactions` 是独立输入动作资产，按 Input System 的资产工具保存。阶段 2 的 ActionConfig / DodgeConfig / JumpConfig / StaminaConfig / TargetingConfig / MovementConfig 可直接只读引用；需改值的实验使用独立配置。两角色可指向同一把剑，两份盾永久只读。`ShieldDefinition=null` 表示未持盾，此时不接纳举盾和盾弹反。白模切盾只在场景初装或受控复位生效，同时切换模型和 HUD 标识。

### 6.2 运行数据、寿命与无分配预算

| 所有者 | 实例字段与有效期 |
| --- | --- |
| Character / Manager | StableId、生命代次、当前驱动归属、局部时钟、按 StableId 排列的注册表、A 起点/B 起点位置及 A 末防御快照、当帧 simDt/scale。场景唯一的 `Collider.GetInstanceID() → CharacterHurtboxComponent` 映射由 CharacterSimulationManager 在 `Register` 写入该角色全部 Collider，在 `Unregister` 移除，回收后旧键查询失败。按 16×2 个收击体预留容量 |
| Health / Combat | CurrentHP/MaxHP；当前身体护甲、PoiseDefense、I/S 上限、两积累和两冻结、盾负载、副手自入盾以来的连续持有记录、弹反执行/奖励已发标志、冷却、是否可以查询或被查询。实例覆盖保存在组件配置或构造的角色数据 |
| ActionComponent / AttackAction | 五种新主动作各一实例，复用单槽、单调 ulong 序号与原始/模拟时钟。保存路线与段号、按键序号、Windup 与交付偏移 u、运行中的两轨查询游标、有效方向、累计米数、临时反应与表现阶段 |
| Combat / Hitbox | 固定键数组存攻方、执行号、副 ID、目标；轨道/部位索引与 NonAlloc 结果缓冲。HitboxComponent 只读查询所属 Manager 的 Hurtbox 映射，不在每角色复制字典。新招清计数，重复候选不创建对象 |
| DamageSystem | 帧内值类型请求与结果，稳定排序用预分配空间，派生标志及 parentSequence，帧末待处理数必须为零。去重只在一次攻击内，不跨复活代次 |
| Presentation / HUD | 缓存 Animator 参数、状态完整路径哈希、已显示的执行号和相位，HUD 缓存当前绑定源、图像与方法组订阅。回收清旧订阅和显示历史 |

单机默认 16 角色至多 480 个主命中（每人最多 15 个对手、两轨），每主至多一派生，整批 ≤960。主请求全部排定，再边出队边进派生，512 格足够，1024 为故障保护。每次查询最多 32 个注册收击体，小于 64 格，单执行最多 30 个目标/副轨键，小于 32 格。提高人数、轨数或部位数须同步重算容量，满缓冲不可当作“查全”。装配/载入允许分配，稳定后采样、排序、入队、去重、HUD 变化回调禁止托管分配。

## 第 7 章　脚本清单、既有脚本增量与精确接口契约

### 7.1 既有代码的增量契约

本节以当前 `Assets/Scripts/` 源码为基准。下表左列是已存在的入口或具体行为，右列是待实现增量。既有访问级别、构造、枚举整数、测试注入和直接调用方式继续可用。

| 路径（前缀 Assets/Scripts/）与实查现状 | 增量及兼容条件 |
| --- | --- |
| `Characters/Core/Character.cs` 有 `public bool UseInternalUpdate { get; set; }=true`、`TriggerHitstop(float)`、无参 `ResetCharacter()`，已有 internal 的 `AdvanceLocalTime(float)`、三个 Tick 和 `HandleDied()` | 加只读 `public CharacterHealthComponent Health { get; }`、`public CharacterCombatComponent Combat { get; }`、`internal float LocalTimeScale { get; }`、`internal CharacterSimulationManager Simulation { get; }`。现有 `internal void TickControlAndAction(float rawDt,float simDt)`、`TickLocomotionAndResources(float simDt)`、`TickPresentation(float simDt,float localTimeScale)` 原签名保留。根先缓存组件再 Initialize；绑定/解绑 Health.Died 后按 §3.7 强切 |
| `Characters/Core/CharacterAction.cs` 有 `CanStart(in ActionRequest)`（拒绝死亡、无方向及不允许的 Mode）、`StartExecution(in ActionRequest,ulong,bool)`、`Advance(float)`、`Finish(ActionCancelReason?)` 及 FirstActiveTime/LastActiveTime/RecoveryTimeOffset/IsComboEnd | 复用上述生命周期与正步推进。新增 `protected virtual void PrepareStep(float simDt)`（仅需预先解算相变的动作覆写）及 `internal virtual bool CanFinishMotionStep(bool landed)` 默认沿用 AtEnd/跳跃着地。Death 改为时长与真实停稳同时满足；Knockdown 可等待支撑。阶段 3 专用防御/取消窗读 §3.2，将既有 `internal float NextRecoveryBoundary(float time, float end)` 改为 `internal virtual float NextRecoveryBoundary(float time, float end)`，保留默认窗口/程序化后摇扫描及无中间边界时返回 end 的实现。BlockAction 覆写后合并 Warmup→Held 与 Held→Release 的实际相界，正区间始终返回 `time < next ≤ end` |
| `Characters/Core/CharacterActionComponent.cs` 现有 `internal bool TrySubmit(in ActionRequest)`、`Tick(float simDt)`、`FinishMotionStep(float simDt)`、`CancelCurrent(ActionCancelReason)`、`ActiveAction`、`public ulong ActiveExecutionId`；定义表长度仅到 FastRollFromQuickStep | 扩表到 Death，初始化阶段 3 缓存五个 Action。新增 `internal void ForceEnterHitReaction(in HitReactionRequest reaction)`、`internal void ForceEnterDeath()`。普通 TrySubmit 明确拒绝这两种强制 Kind。死亡 Tick 仅放行 Death，跳过普通候选、移动取消和自动跳。B3 比较执行号再收口。普通 BlockHit 自然结束时保留副手连续持有资格，仅当 `_pending == null` 才排入跳过起手的 Block；已有请求原样保留。Flush 内 `ParryAction.TryEnterSuccess` 同号记录 `successOffset = Elapsed`，禁止倒拨基类私有 Elapsed；将 Success 局部 ID 2/4/10 窗及局部段末整体平移 +successOffset。相变帧 B3 的 `PrepareActionRecovery` 对 `t < successOffset` 返回倍率 0，`AtEnd` 按平移后的 Duration 判断。死亡/倒地不用旧跳跃落地快照抢结束 |
| `Characters/Core/ActionRequest.cs` 实际为 readonly struct，构造 `ActionRequest(ActionRequestKind,DodgeVariant,ActionTypeFlags,int,Vector3,double,ulong)`。同文件含 Kind、取消原因、表现/着地快照 | 保留七参数构造和 `ActionPresentationSnapshot(ulong,ActionRequestKind,DodgeVariant,Vector3,float,bool)`。Kind 0–4 保留，在末尾依序追加 `Attack=5,Block=6,Parry=7,HitReaction=8,Death=9`。新增八参数重载（尾参 `in AttackCommand attack`）与只读 `AttackCommand Attack { get; }`；旧构造传 default。给 Block 请求增加 `public bool SkipWarmup { get; }`，所有普通构造默认 false；仅自然收尾路径通过 `internal static ActionRequest ResumeBlock(Vector3 direction,double inputTime,ulong sourceExecutionId)` 创建 true 的接回请求，源号为刚自然结束的普通 BlockHit。扩展表现快照的只读战斗阶段数据及内部重载，旧六参默认空 |
| `Characters/Core/ActionTypeFlags.cs` 已有 `Melee=2,Dodge=16,QuickDodge=32,Block=64,Parry=128,All=-1` | 直接复用，不增写该文件的位值。Death/HitReaction 不经普通 mask，强制入口不需发明“最高优先级”位。`Characters/Core/ActionConfig.cs` 的 10/20/30/40 与 `QueueTtl` 沿用，新增请求常量取 §3.1 |
| `Characters/Movement/CharacterMovementComponent.cs` 有 `BeginFrameIntent()`、`BlockMoveThisFrame()`、`AddDisplacementThisFrame(Vector3)`、`SetOverrideVelocityThisFrame(Vector3,Vector3)`；`Tick(float)` 将 extra 与主动位移分别提交 | Movement 读取 Manager 本步角色表/快照并累计 §3.8 分离。受击/死亡切换清当步过时意图，死亡绕过输入窗与自主平速。原三个 MotionStep 分量语义和每步一次 Submit 保留 |
| `Characters/Movement/CharacterRotationComponent.cs` 的 `RequestFacingThisFrame(FacingSource,Vector3,float)` 将速度 clamp 到 720，原 `BlockTurnThisFrame()` 禁整步 | 新增 `internal void RequestAttackFacingThisFrame(Vector3 worldDirection,float maxDeltaDegrees)`，专供 §3.3，参数是整个有效子窗角预算。新增 `internal float PreviewAttackYaw(Vector3 worldDirection,float maxDeltaDegrees)` 返回由步初 yaw 算出的角度，不写 Transform。零预算占有动作朝向，禁止漏回旧锁定槽。普通路径、闪避限速原样 |
| `Characters/Movement/CharacterMotorComponent.cs` 有 `Submit(in MotionStep)`、`Tick(float)`、`StopJumpDrive(ulong)`、`ResetComponent()`、`Teleport(Vector3)`、FootPosition/Supported/Mode/VerticalSpeed 与私有 MoveWorld | 沿用实支撑和沉降；为训练击飞新增 `internal void RequestKnockupThisFrame(ulong executionId,float verticalSpeed)`，只消费当前受击 ID，零速度无起飞。新增 `internal Vector3 LastOrdinaryDisplacement { get; }` 仅供 §5.2 区分外力；原总位移、Landed 与跳跃段契约保留 |
| `Characters/Combat/CharacterStaminaComponent.cs` 有 `CanStartCost(float)`、`TrySpendStartup(float,float,ulong,bool)`、`ReleaseActionFreeze(ulong)`、`PrepareActionRecovery(CharacterAction,float,float)`；CurrentStamina 私有 setter，现无变化事件 | 新增 `internal float SpendBlockImpact(float cost)` 返回扣后余额；`internal void FreezeRecovery(float seconds)` 取较长通用冻结；`public event Action<float,float> StaminaChanged` 参数为 current/max。B3 的 `PrepareActionRecovery` 对 Block 相界切片，对 Flush 已切 Success 的 Parry，在 `t < successOffset` 的本步区间按 0 积分。所有实际扣费、回复和复位走同一通知口，原透支、跑锁、无限与派生豁免保持 |
| `Characters/Combat/CharacterTargetingComponent.cs` 有 `HardTarget/SoftTarget/CurrentTarget`、`TryGetTargetOffset(out Vector3)`、`RegisterTarget(TargetableMarker)`、`UnregisterTarget(TargetableMarker)`、`ClearTargets()` | 复用注册表和有效性过滤。Stage 3 的 `Game/TargetableMarker.cs` 添加 `internal void BindCharacter(Character owner)` 和只读角色引用，以绑定实体的存活/阵营供锁定；阶段 2 无 Owner 的木桩仍读原字段。Combat 从注册项取得逻辑足点/半径，绝不假定 ITargetable 自带半径 |
| `Characters/Controllers/PlayerInputComponent.cs` 有 `public CharacterControlInput Sample(float rawDt)`、`internal void InjectSnapshot(Vector2,bool,bool)`、`InjectSnapshot(in Stage2InputSnapshot)`、`ReleaseInjectedSnapshot()` 和 32 格边沿 | 新增 `internal void InjectSnapshot(in Stage3InputSnapshot snapshot)`。既有三参数是预解析跑键，两种旧注入及输入实例的启停不改。`Characters/Controllers/CharacterControlInput.cs` 追加只读 `CombatInputFrame Combat { get; }` 与内部重载；WithoutEdges 去一次沿，WithoutStealth 保留战斗数据。`Stage2InputSnapshot.cs` 直接作为新快照的字段复用 |
| `Characters/Controllers/PlayerController.cs` 现有 `public override void Tick(float rawDt,float simDt)` 采样、`internal override void PostTargetingTick(float simDt)` 决定冲刺后单槽提交；现存闪避分支可提前返回 | 先/后按 §3.1 统一收集同帧候选再按优先级提交。战斗候选不被旧闪避分支的提前返回截断。使用已准入的 sprint、最新目标、当前闪避变体及源 ID；同控件边沿只认一次。`CharacterControllerBase` 的签名不改 |
| `Characters/Presentation/CharacterAnimationComponent.cs` 已有 `internal void Tick(float simDt,float localTimeScale)`，先写 speed、非正步早退；`PresentAction` 默认把非 Dodge 变体送 Jump | 在初始化按 Stage 3 套件与 Controller 参数校验启用。缓存 `ActionSpeed` 的 Float 哈希，按 §4.1 在入场/切相写时长倍率，Death 原速、复位恢复 1.0。按 Kind 先分派战斗快照，再进入原 Dodge/Jump 路径；已判为阶段 3 时在零步早退前同步新强切状态/死亡末姿，游标不动。哈希、层索引、遮罩与 Clip 在装配/初始化缓存。旧 SampleTargets、着地、转身及旧控制器参数保持 |

**强制切入的事务边界**　先检验反应属于当前目标/代次；已死只允许首次 Death，同一次结果幂等。选中普通 BlockHit 时，在清理前传递仍有效的副手连续持有记录。清单槽、派生/连段资格及旧末步/落地视觉，调用旧实例一次 `Finish(reason)` 释放跳跃和冻结，清理旧 A 意图。取 `checked(++lastExecutionId)`、初始化缓存新实例并以有效朝向启动，绕过普通 TrySubmit / CanStart / 耐力 / 地面 / 取消窗。非重复的强切即使同种反应也产生新号；一次死亡不能重复递增。`FinishMotionStep` 仅在本次 A 确实推进过该 ID 时交接资源或自然结束。完成快照保留原 ID 供 C 消费，空闲的 `ActiveExecutionId=0`。无战斗组件的旧场景调用 `HandleDied()` 仍走原 CancelCurrent(Died) 路径。

### 7.2 新增文件与对外接口

路径均以前缀 `Assets/Scripts/` 为根。除下表指定的公开 API，系统间运行期写接口用 internal，值类型按 `in` 传入。初始化钩子不在 Tick 内查依赖。

| 新文件 / 命名空间 | 类型、基类与必须提供的签名 |
| --- | --- |
| `Characters/Combat/CharacterHealthComponent.cs` · Game.Characters.Combat | `sealed CharacterHealthComponent : CharacterComponentBase`。`public float CurrentHP { get; }`、`MaxHP`、`BodyArmor`；`public event Action<float,float> HealthChanged`、`public event Action Died`；`internal float ApplyDamage(float amount)` 返回实际扣量，`public override void ResetComponent()` 恢复上限。扣血只由 DamageSystem 调用 |
| `Characters/Combat/CharacterCombatComponent.cs` · Game.Characters.Combat | `sealed CharacterCombatComponent : CharacterComponentBase`；`public WeaponDefinition Weapon { get; }`、`public ShieldDefinition Shield { get; }`、`public float Interruption { get; }`、`public float MaxInterruption { get; }`、`public float Stagger { get; }`、`public float MaxStagger { get; }`、`public float PoiseDefense { get; }`。`public event Action<float,float,float,float> PoiseChanged`（I,maxI,S,maxS）、`public event Action<ParrySucceededEvent> ParrySucceeded`。`internal DefenseSnapshot CaptureDefense()`、`internal void BeginAttack(ulong executionId)`、`internal bool TryQueueHit(in DamageRequest request)`、`internal void ApplyResult(in DamageResult result)`、`internal void TickResources(float simDt)`、`internal void OnOwnerDied()`、`internal void RestoreHurtboxes()`、`public override void ResetComponent()` |
| `Characters/Combat/HitboxComponent.cs` · Game.Characters.Combat | `sealed HitboxComponent : MonoBehaviour`；`internal void Bind(CharacterCombatComponent owner,WeaponComponent weapon)`、`internal void TickSweep(AttackDefinition attack,ulong executionId,float t0,float t1)`。按轨提交候选，仅查 Manager 的 `TryGetHurtbox`。扫掠不触发同步，也不复用渲染时刻的骨骼矩阵判伤 |
| `Characters/Combat/CharacterHurtboxComponent.cs` · Game.Characters.Combat | `sealed CharacterHurtboxComponent : MonoBehaviour`；`public Character Owner { get; }`、`public int PartId { get; }`、`internal void Bind(Character owner)`、`internal void SetReceivable(bool enabled)` |
| `Items/WeaponComponent.cs` · Game.Items | `sealed WeaponComponent : MonoBehaviour`；`public WeaponDefinition Definition { get; }`、`public Transform TrailStartPoint { get; }`、`TrailEndPoint`；`internal void Bind(CharacterCombatComponent owner)`。装配期解析并缓存 Hitbox，不自行 Tick |
| `Characters/Combat/Actions/AttackAction.cs` · Game.Characters.Combat.Actions | `sealed AttackAction : CharacterAction, IStaminaRecoveryModifyingAction`，`internal AttackAction(Character owner)`。覆写起手费用、冻结、PrepareStep、阶段时长/锚点与 Tick，`public float GetStaminaRecoveryMultiplier(float actionTime)`；通过当前 Request.Attack 选择轨与路线并固化 `requestPressId=Request.Attack.PressId`，Windup 首帧及后续均使用 §3.2 的松键判定 |
| `Characters/Combat/Actions/BlockAction.cs` · Game.Characters.Combat.Actions | `sealed BlockAction : CharacterAction, IStaminaRecoveryModifyingAction`，`internal BlockAction(Character owner)`。`OnStart(in ActionRequest request)` 读取 `SkipWarmup`，普通请求走 Warmup，仍具连续持有资格的接回请求直接进 Held。`public float GetStaminaRecoveryMultiplier(float actionTime)`、`internal override float NextRecoveryBoundary(float time, float end)` 依 §5.3 读取本次执行的相界 |
| `Characters/Combat/Actions/ParryAction.cs` · Game.Characters.Combat.Actions | `sealed ParryAction : CharacterAction, IStaminaRecoveryModifyingAction`，`internal ParryAction(Character owner)`。`internal bool TryEnterSuccess(ulong expectedExecutionId)` 在 Flush 内按执行号只记录一次 `successOffset = Elapsed`，保持基类 Elapsed 单调。用每实例的窗口视图将 Success 局部 ID 2/4/10 平移 +successOffset，Duration 同步按 §3.6 换轴，共享配置只读。`public float GetStaminaRecoveryMultiplier(float actionTime)` 依 §5.3 |
| `Characters/Combat/Actions/HitReactionAction.cs`、`DeathAction.cs` · 同上 | `sealed HitReactionAction : CharacterAction, IStaminaRecoveryModifyingAction`，`internal HitReactionAction(Character owner)`、`internal void Configure(in HitReactionRequest reaction)`、`public float GetStaminaRecoveryMultiplier(float actionTime)`。`sealed DeathAction : CharacterAction`，`internal DeathAction(Character owner)`、`internal override bool CanFinishMotionStep(bool landed)`。两者仅被强切，复用对象在启动/终止时重置私有游标 |
| `Characters/Controllers/TrainingDummyController.cs` · Game.Characters.Controllers | `sealed TrainingDummyController : CharacterControllerBase`；`public void SetTarget(Character target)`、`public void Issue(TrainingCommand command)`、`public override void Tick(float rawDt,float simDt)`、`internal override void PostTargetingTick(float simDt)`、`public override void ResetComponent()`。TrainingCommand 为嵌套枚举含 Light、Charge、BreaksBlock、Unparryable、Combo、Knockdown、RaiseShield、ReleaseShield、Parry。场景按钮/测试发命令，Combo 按正常窗逐段提交 |
| `Game/CharacterSimulationManager.cs` · Game | `sealed CharacterSimulationManager : MonoBehaviour`；`public bool Register(Character character)`、`public void Unregister(Character character)`、`internal void SimulateFrame(float rawDt)`、`internal ReadOnlySpan<Character> ActiveCharacters { get; }`、`internal DamageSystem Damage { get; }`。新增 `internal bool TryGetHurtbox(int colliderInstanceId,out CharacterHurtboxComponent hurtbox)`。Register/Unregister 为该场景映射的唯一写入口，SimulateFrame 在全员 A 前按 §5.1 统一同步物理姿态。场景引用显式传递 |
| `Game/DamageSystem.cs` · Game | 场景拥有的 `sealed class DamageSystem`（普通 C#）；`internal DamageSystem(CombatConfig config)`、`internal bool Enqueue(in DamageRequest request)`、`internal void FlushQueue()`、`internal int PendingCount { get; }`、`internal static HitDirection GetHitDirection(Vector3 travelDir,Vector3 victimForward,Vector3 victimRight)`。消费一次父结果并登记派生交给同一队列 |
| `UI/PlayerHUDView.cs`、`UI/CharacterHUDView.cs` · Game.UI | `sealed PlayerHUDView : MonoBehaviour`、`sealed CharacterHUDView : MonoBehaviour`，各有 `public void Bind(Character character)`、`public void Unbind()`；Player 读 Health/Stamina 和当前只读负载，Character 读 Health/Combat 与 HUDPoint，只有投影需要 LateUpdate |
| `Items/WeaponDefinition.cs`、`Items/AttackDefinition.cs`、`Items/ShieldDefinition.cs` · Game.Items | 各为 sealed ScriptableObject，公开只读字段对应 §6.1。`public AttackDefinition GetAttack(AttackRoute route,int index)`（Weapon，0 基）、`public bool TryGetTrack(int index,out HitTrack track)`（Attack）、`public float GetBlockReactionDuration(int level)`（Shield）。`HitTrack` 为 AttackDefinition 内的只读值，含 SubDamageId、Start、End、打击覆盖与烘焙键只读视图 |
| `Characters/Combat/CombatConfig.cs`、`HealthConfig.cs`、`PoiseConfig.cs`、`DeathConfig.cs` · Game.Characters.Combat | 各为 sealed ScriptableObject，公开只读 §2、§6.1 对应参数。CombatConfig 暴露 `public float EvaluateArmorResistance(float effectiveArmor)`、`public void GetArmorPenetration(int attackerLevel,out float flat,out float percent)`。PoiseConfig 暴露 `public void EvaluatePoise(float poiseDamage,float totalDefense,out float interruptionDamage,out float staggerDamage)`。仅计算不写实例 |
| `Editor/Stage3CombatSetupMenu.cs`、`Editor/Stage3WhiteboxSetupMenu.cs` · Game.Editor | 两个 static 类，各有幂等 `[MenuItem] public static void Setup()`。前者生成配置、刀轨、输入、动画/Mask 及两套 Prefab，后者装配白模、Manager、注册名单、测试站与 HUD |
| `Assets/Tests/EditMode/Stage3CombatEditModeTests.cs`、`Assets/Tests/PlayMode/Stage3CombatPlayModeTests.cs` | 直接使用现有 Game.EditModeTests / Game.PlayModeTests 与 InternalsVisibleTo。精确窗口、公式、装配和静态红线归 EditMode，驱动、物理、回收和 GC 归 PlayMode |

**值类型契约**　下列每个命名的主值类型各为同名 `.cs` 文件，嵌套枚举/值单列注明，避免可变引用泄露。类型中的引用只读，事件在主线程同步发布。

| 路径、命名空间 | 构造或必备字段 |
| --- | --- |
| `Characters/Controllers/Stage3InputSnapshot.cs`、`CombatInputFrame.cs` · Game.Characters.Controllers | `public readonly struct Stage3InputSnapshot`，`Stage3InputSnapshot(in Stage2InputSnapshot movement,bool attackHeld,bool offhandHeld,bool dedicatedParryHeld)`。`public readonly struct CombatInputFrame` 暴露 AttackPressed/Released/Held、AttackPressId、OffhandHeld、BlockHeld、BlockReleased、ParryPressed、各边沿 raw 时间及次序；同采样多边沿由固定缓冲保序重放。`uint AttackPressId` 仅随合法 AttackPressed 递增，释放或持续持有时保留。按 `!(frame.AttackHeld && frame.AttackPressId == requestPressId)` 判旧请求已松键；副手松开沿即使随后重按也要传给普通 BlockHit |
| `Characters/Combat/AttackCommand.cs`、`AttackRoute.cs` · Game.Characters.Combat | `public readonly struct AttackCommand` 保存 AttackRoute、int ComboIndex、uint PressId、AttackDefinition 训练覆盖、Character Target；来源自然退出、被本后继成功替换或被其他原因取消的记录按 SourceExecutionId 维护，消费/作废见 §3.1。`public enum AttackRoute { Normal,Run,Quickstep,Roll,Training }`。允许空目标，消歧与方向快照归请求；旧构造 default 没有训练覆盖 |
| `Characters/Combat/DefenseSnapshot.cs`、`HitReactionRequest.cs`、`HitDirection.cs` · Game.Characters.Combat | `internal readonly struct DefenseSnapshot` 保存 §3.5 的 A 末状态、StableId、生命代次、活动序号、Attack/Parry/Block 阶段及 `bool IsBlocking`（Held 持键或普通 BlockHit 连续持键）。`internal readonly struct HitReactionRequest` 保存 Kind、HitDirection、传播方向、P 等级、kickDistance、Duration、来源标识。`public enum HitDirection { Front,Back,Left,Right }` 与表现轴独立 |
| `Characters/Combat/DamageRequest.cs`、`DamageResult.cs`、`ParrySucceededEvent.cs` · Game.Characters.Combat | `internal readonly struct DamageRequest` 含 Attacker/Target、双方代次、ulong ActionExecutionId、int SubDamageId、sampleTime、方向/足点、weaponBaseDamage、moveCompoundingMod、P、extraStagger、KickbackMulti、Parryable/BreaksBlock/Knockdown 与派生 Kind/父序。`internal readonly struct DamageResult` 含源索引、受方、结果 Hit/Blocked/Invulnerable/Parried/Recoiled、实扣 HP/SP、两槽增量、InterruptionApplied/StaggerApplied/BrokenBlock/死亡标志及所选反应。`public readonly struct ParrySucceededEvent` 含 Defender、Attacker、ulong ExecutionId、float BaseFocusReward |
| `Characters/Combat/CombatPresentationSnapshot.cs` · Game.Characters.Combat | `public readonly struct CombatPresentationSnapshot` 保存定义/盾标识、攻击/反应种类、阶段、方向、局部时刻和死亡收尾标志。由 `ActionPresentationSnapshot` 的只读属性暴露；阶段 1/2 的调用者仍可只读旧字段 |

### 7.3 安装、复位与旧场景兼容

1. `Assets/Prefabs/Characters/Hero_Stage3.prefab`、`Assets/Prefabs/Characters/EnemyDummy_Stage3.prefab` 均保留共用 Character、Motor、Movement、Rotation、Actions、Stamina、Health、Combat、Presentation。主角挂 PlayerInput/PlayerController/Targeting；敌人仅挂 TrainingDummyController，配置可独立设置 MaxHP、护甲、PoiseDefense、双上限、盾。阶段 3 实例绑定 Hurtboxes/BodyHurtbox、Points/TargetPoint、Points/HUDPoint、实际双手 Socket 与 Weapon/Hitbox。测试敌人可用只读 TargetableMarker 绑定其 Character。运行时切盾通过显式受控复位，不改共享 SO。
2. `Assets/Scenes/Stage3_WhiteboxTest.unity` 配场景级 Manager、相机、地面与碰撞站、双 HUD 和序列化角色清单，出生/回收用 Register/Unregister。首个 Update 前即移交驱动并置 `UseInternalUpdate=false`，归还时恢复此前值。禁用/重载幂等解绑。阶段 1/2 不挂 Manager，默认 true，各自读时钟。无 Health/Combat 的旧变体仍可初始化，只有安装了阶段 3 套件的变体才验证新增依赖。共享 Config/Clip 不写回，旧 Prefab/Controller/Scene 不作为写入目标。
3. `ResetCharacter()` 固定为 **Action → Controller/输入 → StatusEffect → Stats → Health → Stamina → Combat → Targeting → Movement → Rotation → Motor → 重应用负重 → Animation**。StatusEffect/Stats 在本阶段仅保留顺序。先释放动作/冻结、清预输入与训练命令，重建键基线；回血/耐、清双槽与计时/去重/奖励，静默清起跳/倒地段与击退。最后清局部顿帧、恢复 Hurtbox、保持攻击盒关闭直到下一招、递增生命代次并置活，向已重绑 HUD 发布完整初始值。执行序号不回卷。复位在 Flush 外执行，单独 Teleport 不回满资源。二者提交后均按 §5.1 同步 Hurtbox 位姿。
4. 幂等菜单按稳定路径和子资产名称创建/更新，复用已有 GUID，验证双组输入绑定、动画索引、层 Mask、刀轨、两个角色根及唯一主控制器。用 Unity Editor API 建资源/Layer/Prefab/AnimatorController/场景，禁止手写序列化 YAML。保留原项目 `Assets/Prefabs/Characters/Hero.prefab`、`Hero_Stage2.prefab` 和旧输入资产。
5. **既有红线测试的实质衔接**　`Assets/Tests/EditMode/ArchitectureRedlineTests.cs` 当前扫描全部 Scripts，只放行 `Characters/Core/Character.cs` 的 Update 与该方法内的 Time.deltaTime。实施 Manager 的同一批必须把**指定文件 `Game/CharacterSimulationManager.cs` 中指定 Update 方法的唯一 rawDt 采样**精确纳入架构 §9.3 允许范围，并新增双驱动互斥断言。原 Character/Motor 限制、其他脚本扫描及全部旧断言继续运行，不能通过跳测、移出扫描目录或放宽全局正则使回归变绿。

## 第 8 章　白模场景与 Unity EditMode / PlayMode 量化验收规程

### 8.1 场景、夹具与记录

白模由 Stage3WhiteboxSetupMenu 创建。设置 20 m 平地双向跑道、墙、30° 坡、4 m 高台与落点；放置木盾、大盾、无盾及高韧配置站。测试可锁住训练靶的自主输入、切换出生朝向、镜像敌我 StableId，及在相同根上挂两个不同部位的 Hurtbox。常态训练只有一名 PlayerController。配置站在帧间复位测试角色，不直接改 SO。HUD 带两种绑定站，另设半步穿过薄靶和“双方同一步命中”的站点。

EditMode 对纯曲线、签名、数据、窗端点和 Editor 二次装配做断言。PlayMode 用 `Stage3InputSnapshot` / `TrainingDummyController.Issue` 驱动真实 `CharacterSimulationManager.SimulateFrame(rawDt)`，测几何、动作、物理、事件及 Animator。手动驱动时停用自动 Update，帧内只走一套驱动。默认无伤害修饰、单部位、平地、正面、未声明的角色无盾；测独立公式时关闭四种 hitstop、提高双上限以免意外抢占。每个子例从独立复位/确定的快照开始。

整数、ID、状态、事件数、顺序、容量和分配字节数精确相等。除单列外，HP/SP/槽值/倍率的绝对误差 ≤0.001，解析时钟/端点 ≤0.00001 s，角度 ≤0.05°，实位移 ≤0.02 m。半开端点直接注入同一个 float 表值与其前后样本，容差不用于改变布尔判定。帧率对照分别用 `1/30、1/60、1/144 s` 及同一带时间戳的输入，窗口断言按逻辑游标，实画面在研判过渡时再记录帧号。GC 采集、诊断导出和测试自身断言放在测量区间外。

### 8.2 逐项验收矩阵

| 编号 / 模式 | 触发条件与操作 | 可判定的通过条件 |
| --- | --- | --- |
| T01 · Edit/Play　副手边沿与仲裁 | 副手在 0.199/0.200/0.201 s 释放，另长持；F/LT 单按、两键映到同一控件；同帧依序提不同优先级及等优先级候选 | 前两者各一次弹反，长持只起盾，长按放手零次弹反。专键一个按下出一次，同控件只走 Offhand。10/15/20/25/30/40/45/50 中最大合法者胜，平级最后沿胜；槽始终 ≤1，0.249 s 尚在、0.250 s 到期 |
| T02 · Edit/Play　四个 Windup 与按压序号 | 对 A1/B1/C1/A2 各测段 11 前释放、段 11、段 12 前一个 Q、段 12、持续到 W。另记录旧请求 PressId，分别做同帧按放、排队时提前松开、松开后又按住新一击；最后一例让旧请求仍获得执行 | 窗口五例依次交付轻/轻/轻/蓄/蓄，段 12 的起点分别为 Q(31675)、Q(28398)、Q(29491)、Q(40413)。每个合法按下只增号一次，释放和续持增量为 0；三种早放情形在旧 Windup 首帧 `!(frame.AttackHeld && frame.AttackPressId == requestPressId)` 均为真，段 11 只交付一次轻击。持续按住且同号时为假。Windup 扫掠 0 次，每个新招执行号 +1，交付 ID 不变，费用一次 13.5 SP |
| T03 · Play　普通三击与蓄力 | 不回复耐力的满血无甲靶，高双槽上限，各在可接攻击窗输入 A/B/C；另对三段分别蓄力 | 普通伤害依次为 `14、14×(1+Q(6553))、14×(1+Q(13107))`，三段后 SP=9.5。三个 Charge 均为 28 HP，额外削韧偏移 +1。末招合格重开 A，空闲重启不跳 B |
| T04 · Edit/Play　冲刺/闪避派生 | 冲刺、QuickStep、Fast/Normal/FatRoll 中提交攻击；使用阶段 2 的 ID 10 及接 Melee 窗，另在 QuickStep 0.182/0.183 s 尝试。各路线走完三段 | 冲刺与垫步均为 Run A/B/C，C 的无甲伤害分别约 16.80/22.40。滚后为 A2Windup→B2→C2；首段快放/蓄力约 9.80/28 HP。QuickStep 0.182 拒、0.183 可切，三滚分别在 0.417/0.567/0.883 s 起可切；无派生免付攻击费 |
| T04a · Edit　派生源失效 | 对同一 SourceExecutionId 已接纳且在 TTL 内的后继，分别构造源自然结束、本后继成功替换、其他动作替换、移动取消、LostGround、受击强切、传送、复位与死亡 | 前两例可启动后继一次。其余各例该源资格立即失效，即使随后落地或恢复控制，旧后继的启动数和扣费数均为 0 |
| T05 · Edit　程序化后摇 | A1 轻击与普通末 C1 用 a/b/E 公式，在 q、接攻击与移动取消阈值的前后 0.0001 s 提交 | A1 入队/接攻击/移取消为 0.316666/0.462498/0.668330 s（±0.00001 s）；原显式 ID 10 的 0.149994 s 不提前开队。C1 用 `adj=0.32L`、三类取消均 `b+0.50L`，过早排入可先到 TTL |
| T06 · Play　C2 双轨与多收击体 | 单执行 C2 两轨各覆盖同靶两个 Collider、每窗跨至少四个步，靶 HP=100、冻结分离/击退 | 去重键数 2，SubId 为 0/1，只有两条主结算。两次分别为 `14×(1+Q(-6553))` 和 14，末 HP≈73.39987。空档取样命中数 0；新执行可再命中两次 |
| T07 · Play　高速半步/窄窗 | 1/30 s 内刀心相对薄靶 x 从 −1 到 +1 m，半步恰在 0，首尾均不相交；另测完整窄窗在两常规样点之间及仅关闭端相触 | 半步命中 1 次；窄窗切片/扫掠命中 1 次；仅 t=end 接触为 0 次，t=0 样本只查一次，simDt=0 查零次。实墙后的目标伤害为 0 |
| T07a · Play　Hurtbox 位姿同步 | 保持 `m_AutoSyncTransforms = 0`，靶子使用无 Rigidbody 的子 Trigger Box。让上一 B 通过 Motor 将靶移入刀位；另在下一 A 前批量 ResetCharacter/Teleport 移回，以及在帧外独立提交后立即查询。各例均不等待 FixedUpdate | 第一次查询即只命中新位置，旧位置为 0，移出后旧刀位为 0。常规帧与 A 前合批帧各有 1 次全局 SyncTransforms，帧外独立批结束后首次查询前有 1 次；增加角色、轨道和半步均不增加扫掠内同步次数（恒为 0） |
| T08 · Edit/Play　RTTM 角预算 | A1 起手目标横向 90°，有效窗内推进 0.010 s；另 RunA1 有效窗内推 0.050 s。在 e、Active、中间空档和后摇切换硬锁当前目标 | A1 约转 15.65217°，RunA1 约 10.8°；窗外 yaw 差 0±0.05°，跨 e 只计入窗的时间。全程不受 720 帽误截；阶段 2 原转向仍至多 720°/s |
| T08a · Edit　Windup RTTM 截窗 | A1 后继普通窗宽 0.23 s，Windup 有效窗止于 0.20 s。在相互独立且步初尚差 90° 的样本分别从 0 推至 0.010 s、从 0.195 推至 0.205 s、从 0.200 推至 0.210 s | 均以 `ω=360/0.23` 计算，三步分别转 15.65217°、7.82609°、0°（±0.05°）。空交集的角预算为 0 |
| T09 · Edit/Play　前冲与停距 | A1 平地无目标测五个键；有目标双方 r=0.40、OptimalDistance=1，中心距从 2.00 跨进 1.80；另在 1.80 以 0°/60°/90°移动 | 无目标到 a/b/收尾为 0.72/1.60/1.52 m。正冲在 1.80±0.02 m 停止；到界后的速度保留系数 0/0.5/1。无根跳变，墙前停下 |
| T10 · Edit　浮点伤害 | 裸伤 14，护甲 0/50/200/400，另测身体 50、双盾 40/160，正裸伤 0.2 及裸伤 0 | 无盾得 14/11.2/7/4.2 HP，两盾得 7.168/4.256 HP；护甲 200 与大盾得 2.66 HP。最小正值取 1，零仍 0，无随机取整。一级穿透为 0/0 |
| T11 · Edit　两条累积曲线与霸体 | 用 P=0/0.5/1/2/3/4/5 对全键；P=2 时给防方 PoiseDefense=1、PowerArmour=4，在不可打断/已可打断两种快照下结算，槽上限设 1000 | 基线两列逐点等于 §2.4；D=5 时新增 I/S=12.5/7.5，霸体失效 D=1 时为 102.5/22.5；普通招在 p=0.05、末招在 p=0.50 的确切边界解除霸体。给 `StaggerDamage=0` 的载荷即使带正中断基值，两槽与冻结均不变 |
| T12 · Edit/Play　双槽阈值、冻结与衰减 | 上限均 100；空槽收 P=2；另由 I=95,S=80 收 P=2；再构造两槽都未满、冻结距归零尚 0.01 s 的实例 | 第一组 I=0、S=25，只置 InterruptionApplied。第二组两槽同为 0 且仅 StaggerApplied。普通命中刷新冻结为 2/6 s；0.01 s 剩余后推进 0.02 s，该槽减 0.60，另一槽仍冻结。停帧 0 衰减 |
| T13 · Play　双盾角、起收、SP 与破防 | 轻盾在 50°/50.1°，大盾在 75°/75.1°。大盾测项目起手 0.083 s 两侧及松盾 0.25 s；无通用冻结时各持续举盾 0.2 s。P=2 分别用 SP=10/5，另测 BaseBlockCost=0 及 BreaksBlock | 边界含、超界不挡；轻盾即时启停且可走跑，大盾起手前不挡、收盾立即失防且过渡 0.25 s，举盾位移 0。回复量 6.3/3.5 SP（Normal 档且不满）。受击扣 10/5，归零均进 BrokenBlock 0.933319 s，回复 0。零费用+零 SP 普通格挡成立，BreaksBlock 仍破 |
| T13a · Edit/Play　举盾三相耐力 | 双盾在 Warmup、Held、Release 起点分别查倍率。轻盾起手长为 0，直接查首个 Held 样本。另用 Normal 大盾、无冻结且不满耐，记录 Warmup 到 0.083 s、Held 到 0.100 s、其后 Release；以一次 [0,0.120) 资源步积分 | 轻盾 Warmup 配置倍率/Held/Release 为 0.90/0.90/1.0，大盾为 0.50/0.50/1.0。大盾 NextRecoveryBoundary 顺次给出 0.083、0.100、0.120 s，回复 `35×(0.100×0.50+0.020×1.0)=2.45 SP`。收盾过渡期间立即使用 1.0 |
| T13b · Play　BlockHit 持盾资格 | 双盾分别持续按住吃一次普通 BlockHit，硬直期间再吃正面非破盾一击；另在硬直中松开、同帧松开再按、或直接触发 BrokenBlock。各例独立，普通格挡夹具保证 HP/SP 充足且未满失衡 | 连续持有时第二击仍 Blocked、硬直回复 0。松开样本 A 末 IsBlocking=false，再击按无盾扣伤；即使已重按也不恢复旧 Held。BrokenBlock 全程失防。连续持有、自然结束且空槽时只提交 1 个 SkipWarmup 请求，下一可执行正步直接 Held，大盾重复起手时长为 0 s |
| T13c · Play　BlockHit 尾段单槽 | 持大盾连续按住，在普通 BlockHit 末尾 0.10 s 内分别独立预输入合法 Attack、专用 Parry 或 Dodge，记录 B3 前后的槽与下一正步启动动作 | 三例均保留原 Kind、Priority 与 InputTime，自动接回提交数为 0；下一可执行正步启动对应玩家请求一次。对照空槽例才可提交优先级 45 |
| T14 · Play　回向弹刀与失衡优先 | 完好双盾各挡一次，攻击者 D=0 或 5，对照 I 上限 100/120。另让守方 S=90、入盾 P=2；以及攻方 S=90 的大盾反震 | 回向 HP 0，只生成一次。D=0、上限 120 时轻盾 I=100 未弹、大盾中断并使攻方 Recoiled 1.099991 s；D=5 大盾仅 I/S=12.5/7.5。盾方 S 满时表现 Stagger 高于 Block；攻方 S 满时清两槽，优先 Stagger |
| T15 · Edit/Play　弹反角与两种窗 | 两种盾各测程序窗 0.099/0.100/0.299/0.300 和 ID 13 标称窗 0.082/0.083/0.249/0.250，正面 60°/60.1°；穿插不可弹反击 | 每组仅中间两刻可弹，夹角 60° 含，60.1° 拒。不可弹反击免伤 0 次。一次起手 15 SP，持续持键不再起手，退出后不足 0.10 s 再试被拒 |
| T15a · Edit/Play　弹反成功同帧 B3 | 两盾分别在 A 将 Attempt 由 0.180 推至 0.200 s，Flush 成功并重复通知，再运行 B3。直接记录回复倍率/积分并排除通用冻结遮蔽。按 §2.3 逐窗检查 ID 2/4/10 的左闭右开边界及段末 | 成功只记录一次 `successOffset = Elapsed = 0.200 s`，执行号不变，Success 局部时钟为 0。B3 对 [0.180,0.200) 的倍率和可回复秒数均为 0，AtEnd=false。各端点均为 `0.200+(原端点−Q(54613))`；轻/大盾 ID 2 起点分别为 `0.200+Q(16384)` / `0.200+Q(46967)`，其前倍率 0、起点起为 1。AtEnd 只在各自 `0.200+Q(39321)` / `0.200+Q(52428)` 起为真 |
| T16 · Play　弹反成功与失手 | 有效窗内让可弹 A1 命中，D=0；重复读取快照。另于 Attempt 窗前/窗后击中、目标原 S=99。再对 ParryBonusStagger 命中阈值测两槽；独立子例在下一帧 A 末已为 Success 时再受其他攻击 | 成功者 HP 不变，只进一次 Success 并发一次 BaseFocusReward=50；攻方强切 Parried 1.566666 s、额外 S=25、I 不增。追加满槽清两槽仍显示 Parried。失败样本扣 14 HP，选 FailedParry 0.640030 s 优先于原本满槽的 Stagger；无奖励。A 末已为 Success 的后续命中按普通流程扣血/削韧，FailedParry 次数为 0，无第二次弹反奖励 |
| T17 · Edit/Play　方向、倒地与击退 | 受方 +Z 朝前，攻方在前后左右与四条对角；组合死亡、Stagger、Knockdown、Block、Poise 标志。平地 D=0.60、T=0.20 s 测曲线与墙，训练档 3 m/s 离地 | 四轴依次 Front/Back/Left/Right，前侧两条对角 Front，后侧两条 Back。严格按 §3.7 优先级，一击只占一个主要反应。0.10/0.20 s 累计 0.45/0.60 m，碰墙无穿透。倒地 1.766663 s 后须实支撑才接 0.5 s 起身 |
| T18 · Play　双侧顿帧、预输入与暂停 | 分别触发轻、蓄力/破韧、盾/弹刀、成功弹反；轻击在 A1 的 A 末游标 0.35 s 命中，随后 1/120 s 步内按放攻键。另将四类配置归零 | 两人分别收到 0.04/0.08/0.06/0.10 s，第三人照常走。轻击的接下来四小步均 simDt=0、Animator.speed=0、游标与槽 TTL 不动；预输入一次，在解冻且可替换的首步启动一次。零时长无停帧，全局暂停期间的按键恢复时零误发 |
| T19 · Play　软推挤与踩头 | 两个同高角色 d=0.60，R=0.80，1/60 s 一步；交换注册次序、完全重合、无敌穿身、死亡穿身、上下层交叉 | 对称速度各 0.30 m/s，距离到 0.610±0.002 m，Y 变化 ≤0.002 m。重合时方向互反、速度各 ≤1.20，无 NaN。无敌/死亡默认成对跳过，不同高度互推 0，站在对方头顶不获得 Motor 支撑 |
| T20 · Play　Flush、强切与同帧双杀 | 两个 14 HP 角色 A 各入队 14，同帧另投向已死目标；调换注册次序；令守方在 A 末刚进入无敌/刚离开盾窗。用合法满预算及异常故障夹具测试保护 | 两者 HP=0、Died 各 1、Death 各 1，尸体后续实扣 0。死亡源已排队之刀仍生效。防御只按 A 末，交换注册结果一致。命中/强切均清旧槽，B 不结束新动作；合法队列含派生 ≤960，帧末 PendingCount=0，异常在上限内终止 |
| T21 · Play　半空死亡与复位 | 在 4 m 平台外空中致死，带非空预输入、锁定及局部顿帧；注入任意普通动作，再执行 ResetCharacter。另用高台使落地晚于 1.50 s，并在平地用原长 5.15 s 的 raiderDeath 对照逻辑与表现 | 同帧 IsAlive=false、判定关闭、意图/目标/槽为空，旧执行终止一次，空中保持重力。死亡动画/游标推进，须同时满足 1.50 s 和实支撑停稳才收尾。高台在 1.50 s 若仍离地，收尾次数为 0；平地实支撑时逻辑在 1.50 s 收尾。Death 的 ActionSpeed=1.0，全片播放到 1.50 s 的归一进度约 0.29126，逻辑退出不切回 Ground；原速播至所选段末并在落地后保持末姿。复位 HP/SP=100/50、两槽/冻结=0、可受击，拖尾/扫掠关闭，复活后首个 ID 大于死前所有 ID |
| T22 · Play　HUD 与表现绑定 | A→A 重绑→B→Unbind；扣血、耗耐、改上限后复位，检查死亡、回收、再启用与 HUDPoint 跟随。连续两次同种受击、同号弹反相变 | 初绑/复绑值与来源相同，50/100 HP 的 fill=0.5±0.001，A 在换绑后推送 0 次，B 每次变化响应 1 次。死亡头顶条隐藏，复位即刷满；不同执行号同状态重播 2 次，同号 Success 只切 1 次。头顶条相对锚点投影误差 ≤1 像素 |
| T22a · Edit/Play　逻辑段长与状态倍率 | 检查 Stage 3 控制器的 Float ActionSpeed 和需对齐的状态绑定。用同一 BlockHit Clip 逐个切入轻/大盾五档逻辑时长，再切攻击、各类受击、循环态及 Death；插入局部顿帧 | 每次入场/切相只 Play 或 CrossFade 一次。需对齐状态的 `ActionSpeed = clipLength / logicalDuration`，段中点归一进度为 0.5；同号同相后续帧重定位次数为 0。循环/默认/Death 均取 1.0。顿帧时 Animator.speed=0，已设定的状态倍率不变。Death 全片或 Editor 裁剪副本均按 1.0 原速播放 |
| T23 · Play　帧率与 GC | 30/60/144 fps 同脚本输入，关闭顿帧对齐 A1/C2 解析时间与累计位移，再开启顿帧复演 T18。用高 HP 木桩维持战斗，预热 120 帧，至少采样连续 600 帧双人攻击/格挡/分离/HUD（用预分配采样记录） | 三档命中数/HP/SP 扣费/最终反应完全同序，浮点差依本章容差；同曲线无阻末位移差 ≤0.02 m，动作边沿呈现时差 ≤各自一显示帧。冻结结束整步衰减的取样差 ≤30/30=1 槽单位。Profiler 对玩法与 HUD 稳态调用栈 `GC.Alloc=0 B/帧`，无溢出或临时查询分配 |
| T24 · Edit/Play　装配、红线与旧回归 | 两个 Stage3 菜单各运行两次，比较资源 GUID、层矩阵、绑定/层/状态/组件/命中轨数；核对 §4.2 manifest 与根绑定。单独加载两代旧场景并运行原 EditMode+PlayMode 全套 | 重复新增数 0、缺失引用数 0、两套动作输入不串、根位移和 yaw 无双重驱动。阶段 3 每帧每角色 A/B/C 各 1、Flush 1，旧场景 UseInternalUpdate=true 且无 Manager。原 362 项全部通过，失败/跳过 0，新增验收另计；静态扫描按 §7.3 的精确驱动例外，唯一 MoveWorld 规则通过 |
| T24a · Edit/Play　层位、同步与映射回收 | 校验 Layer 11、查询/探地掩码和物理参数。Manager 注册有两个 BodyHurtbox Collider 的训练靶，逐键查询、注销并重新注册；对多角色及 C2 双轨分别统计同步次数 | `LayerMask.NameToLayer("Hurtbox")==11`，查询 Mask 从名称所得索引生成，静态/探地 Mask 排除 Hurtbox。m_AutoSyncTransforms 仍为 0；每帧全员 A 之前全局同步 1 次，单次扫掠中 0 次。场景映射新增 2 个键，两者均指向正确部位；注销后两键均查无，重注册后仍仅 2 个，Hitbox 无每角色字典 |

**冻结门槛**　单机数值已获核准；架构师最终冻结本稿后实施菜单、代码与测试。第 8 章定义未来验收标准，本稿未在 Unity 中编译/运行。
