using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Movement;
using Game.Characters.Presentation;
using Game.Characters.Status;
using Game.Items;
using Game.World;
using Move = Game.Items.AttackDefinition.Move;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using Stage4Buttons = Game.Characters.Controllers.Stage4InputFrame.Buttons;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage4VisualShowcase : MonoBehaviour
    {
        internal const int DemoCount = 10;

        private const float ResultSeconds = 1.10f;

        private const float CaptionInterval = 0.10f;

        private const float SettleSeconds = 0.10f;

        private static readonly string[] Titles =
        {
            "四档负重与换装", "主副手切换与火把", "碎阳巨剑连段与蓄力", "短弓射箭与炸弹", "专注与符文（含回返）",
            "元素异常·级联与虚血", "吃食物·冷却与宝箱", "工具采集与背挂", "爬边与梯子·踢梯", "嵌套平台与离台惯性"
        };

        private static readonly int[] Weights = { 10, 75, 110, 185 };

        private static readonly DodgeVariant[] Rolls =
        {
            DodgeVariant.QuickStep, DodgeVariant.NormalRoll, DodgeVariant.FatRoll, DodgeVariant.None
        };

        [Header("驱动与角色")]
        [SerializeField] private Stage4World _world;

        [SerializeField] private Stage4WhiteboxStation _station;

        [SerializeField] private Character _hero;

        [SerializeField] private PlayerInputComponent _input;

        [SerializeField] private CharacterModelComponent _model;

        [SerializeField] private CameraController _camera;

        [SerializeField] private Camera _shotCamera;

        [Header("白模站点")]
        [SerializeField] private Transform[] _entrances;

        [SerializeField] private Transform[] _marks;

        [SerializeField] private Character _runeTarget;

        [SerializeField] private Character _flammableTarget;

        [SerializeField] private Character _doubleTarget;

        [SerializeField] private Character _rangeTarget;

        [SerializeField] private InteractableComponent _returnWhisper;

        [SerializeField] private GameObject _returnBlocker;

        [SerializeField] private InteractableComponent _chest;

        [SerializeField] private InteractableComponent[] _resources;

        [SerializeField] private LadderComponent _shortcutLadder;

        [Header("演示面板与可视化")]
        [SerializeField] private GameObject _panel;

        [SerializeField] private GameObject _stopButton;

        [SerializeField] private GameObject _captions;

        [SerializeField] private Text _title;

        [SerializeField] private Text _description;

        [SerializeField] private Text _status;

        [SerializeField] private Text _panelResult;

        [SerializeField] private Transform _arrowView;

        [SerializeField] private Transform _bombView;

        [SerializeField] private Transform _blastView;

        private Step[] _steps;

        private Character _watchedTarget;

        private Character _aimTarget;

        private Character _boostedTarget;

        private Vector3 _fixedAim;

        private bool _running;

        private bool _sequence;

        private bool _prepared;

        private bool _stepEntered;

        private bool _stepReady;

        private bool _observed;

        private bool _restoreInfiniteArrows;

        private int _demo;

        private int _stepIndex;

        private int _demoFailures;

        private int _borrowedArrows;

        private int _blastCount;

        private int _strikeNumber;

        private float _stepTime;

        private float _settleTime;

        private float _resultTime;

        private float _captionTime;

        private float _blastTime;

        private float _standardFov;

        internal bool IsRunning => _running;

        internal int CompletedCount { get; private set; }

        internal int FailedSteps { get; private set; }

        internal string FailureDetails { get; private set; }

        private RpgPresentationSnapshot Presentation => _hero.Actions.GetPresentationSnapshot().Rpg;

        private ProjectileSystem Projectiles => _world.Projectiles;

        private void OnDisable() => StopShowcase();

        public void TogglePanel()
        {
            _panel.SetActive(!_panel.activeSelf);
            _stopButton.SetActive(_panel.activeSelf || _running);
        }

        public void StartDemo(int index)
        {
            if ((uint)index < DemoCount)
            {
                StartRun(index, false);
            }
        }

        public void StartSequence() => StartRun(0, true);

        public void StopShowcase()
        {
            if (_running)
            {
                EndRun("已停止 · 手动操作已恢复");
            }
        }

        internal static string GetTitle(int index) => Titles[index];

        internal bool AllowsPlatformJump(Character actor)
        {
            return _running && _demo == DemoCount - 1 && actor == _hero && _input.HasInjectedSnapshot;
        }

        internal void TickShowcase(float rawDt)
        {
            if (!_running)
            {
                return;
            }

            if (PressedCancel())
            {
                StopShowcase();
                return;
            }

            if (!_prepared)
            {
                PrepareDemo();
                return;
            }

            RefreshProjectileViews(rawDt);
            if (_settleTime > 0f)
            {
                _settleTime -= rawDt;
                return;
            }

            if (_stepIndex == _steps.Length)
            {
                HoldResult(rawDt);
                return;
            }

            TickStep(rawDt);
        }

        private void StartRun(int index, bool sequence)
        {
            if (!isActiveAndEnabled || _hero.Simulation == null)
            {
                return;
            }

            StopShowcase();
            _demo = index;
            _sequence = sequence;
            _running = true;
            CompletedCount = FailedSteps = 0;
            FailureDetails = string.Empty;
            _panel.SetActive(false);
            _stopButton.SetActive(true);
            _captions.SetActive(true);
            _title.text = $"[正在演示] {Titles[index]}";
            _description.text = "复位角色与站点夹具";
            _status.text = "准备中";
        }

        private void PrepareDemo()
        {
            _prepared = true;
            _stepIndex = _demoFailures = 0;
            _stepEntered = false;
            _settleTime = SettleSeconds;
            _blastCount = Projectiles.ExplosionCount;
            _restoreInfiniteArrows = _hero.Inventory.InfiniteArrows;
            _standardFov = _shotCamera.fieldOfView;
            if (!_station.PrepareShowcase(_entrances[_demo]))
            {
                RecordFailure("站点落脚点受阻");
                EndRun("演示失败 · " + FailureDetails);
                return;
            }

            _steps = _demo switch
            {
                0 => WeightSteps(),
                1 => TorchSteps(),
                2 => GreatswordSteps(),
                3 => RangedSteps(),
                4 => RuneSteps(),
                5 => ElementSteps(),
                6 => FoodSteps(),
                7 => ToolSteps(),
                8 => ClimbSteps(),
                _ => PlatformSteps()
            };
            Inject(default);
        }

        private void TickStep(float rawDt)
        {
            Step step = _steps[_stepIndex];
            if (!_stepEntered && EnterStep(step))
            {
                return;
            }

            if (_stepTime > 0f && !_observed)
            {
                _observed = step.Observe == null || step.Observe();
            }

            if (_stepTime >= step.Seconds)
            {
                if (!_stepReady || !_observed)
                {
                    RecordFailure(step.Caption);
                }

                _stepIndex++;
                _stepEntered = false;
                if (_stepIndex == _steps.Length)
                {
                    _resultTime = ResultSeconds;
                    _description.text = _demoFailures == 0 ? "完成 / 正常" : $"完成 · {_demoFailures} 项观察失败";
                    RefreshStatus();
                    Inject(default);
                }
                else
                {
                    EnterStep(_steps[_stepIndex]);
                }

                return;
            }

            Inject(_stepReady && step.Drive != null ? step.Drive(_stepTime) : default);
            _stepTime += rawDt;
            _captionTime -= rawDt;
            if (_captionTime <= 0f)
            {
                RefreshStatus();
                _captionTime = CaptionInterval;
            }
        }

        private bool EnterStep(Step step)
        {
            _stepEntered = true;
            _observed = false;
            _stepTime = _captionTime = 0f;
            _stepReady = step.Prepare == null || step.Prepare();
            _title.text = $"[正在演示] {Titles[_demo]} ({_stepIndex + 1}/{_steps.Length})";
            _description.text = step.Caption;
            if (step.Prepare == null)
            {
                return false;
            }

            Inject(default);
            _settleTime = SettleSeconds;
            RefreshStatus();
            return true;
        }

        private void HoldResult(float rawDt)
        {
            _resultTime -= rawDt;
            if (_resultTime > 0f)
            {
                return;
            }

            CompletedCount++;
            if (_sequence && _demo + 1 < DemoCount)
            {
                CleanupDemo();
                _demo++;
                return;
            }

            string result = FailedSteps == 0 ? "完成 / 正常" : $"完成 · {FailedSteps} 项观察失败";
            EndRun($"{result} · 已演示 {CompletedCount} 项");
        }

        private void EndRun(string message)
        {
            _running = false;
            CleanupDemo();
            _captions.SetActive(false);
            _stopButton.SetActive(_panel.activeSelf);
            _panelResult.text = message;
        }

        private void CleanupDemo()
        {
            _input.ReleaseInjectedSnapshot();
            if (!_prepared)
            {
                return;
            }

            _prepared = false;
            _hero.Actions.ClearPendingRequest();
            if (_hero.IsAlive)
            {
                _hero.Actions.CancelCurrent(ActionCancelReason.Reset);
            }

            _returnBlocker.SetActive(false);
            _station.ClearBagFiller();
            if (_demo == 0)
            {
                _station.ClearScarletConversionFixture();
            }

            if (_borrowedArrows > 0)
            {
                _hero.Inventory.RemoveAvailable(ItemId.StandardArrow, _borrowedArrows);
                _borrowedArrows = 0;
            }

            if (_demo == 3)
            {
                _hero.Inventory.SetInfiniteArrows(_restoreInfiniteArrows);
                _shotCamera.fieldOfView = _standardFov;
            }

            RestoreTrainingFixtures();
            _arrowView.gameObject.SetActive(false);
            _bombView.gameObject.SetActive(false);
            _blastView.gameObject.SetActive(false);
            _blastTime = 0f;
            _steps = null;
            _watchedTarget = _aimTarget = null;
            _fixedAim = Vector3.zero;
        }

        private void RestoreTrainingFixtures()
        {
            if (_boostedTarget != null)
            {
                _boostedTarget.Health.StageTrainingLimit(null);
                _boostedTarget = null;
            }

            CharacterSimulationManager simulation = _hero.Simulation;
            if (simulation == null || !simulation.isActiveAndEnabled || simulation.World != _world)
            {
                return;
            }

            Projectiles.ReleaseOwner(_hero, _hero.LifeGeneration);
            if (_demo is >= 1 and <= 5)
            {
                _station.ResetTrainingTargets(simulation);
            }

            if (_demo is >= 6 and <= 8)
            {
                _world.ResetWorldFixture();
            }
        }

        private void RecordFailure(string caption)
        {
            _demoFailures++;
            FailedSteps++;
            string stepStatus = _steps == null ? "站点准备" : _stepReady ? "未观测到预期结果" : "准备失败";
            FailureDetails += $"{Titles[_demo]} / {_stepIndex + 1} {caption} [{stepStatus}]\n"
                + $"  {_hero.Motor.FootPosition:F2} {_hero.Motor.Mode}/{_hero.Motor.Supported} · "
                + $"{_status.text.Replace('\n', ' ')}\n";
        }

        private void RefreshStatus()
        {
            EquipmentSnapshot equipment = _hero.Equipment.Current;
            CharacterAction action = _hero.Actions.ActiveAction;
            RpgPresentationSnapshot view = Presentation;
            string actionName = action is AttackAction attack ? attack.Definition.MoveId.ToString()
                : action?.Request.Kind.ToString() ?? "待机";
            string left = equipment.LeftHidden ? $"{ItemName(equipment.SelectedLeft)}（已隐藏）" : ItemName(equipment.EffectiveLeft);
            string result = !_stepReady ? "准备失败" : _observed ? "正常" : "观察中";
            if (_demoFailures > 0)
            {
                result += $" · {_demoFailures} 项未达预期";
            }

            if (_stepIndex == _steps.Length)
            {
                result = _demoFailures == 0 ? "完成 / 正常" : "完成 / 存在失败";
            }

            _status.text = $"{ItemName(equipment.Right)} / {left} · {equipment.WeightClass} {equipment.EquippedWeight:0.#} · {actionName} / {view.Phase}\n"
                + $"HP {_hero.Health.CurrentHP:0.#}/{_hero.Health.MaxHP:0.#} · SP {_hero.Stamina.CurrentStamina:0.#} · Focus {_hero.Focus.CurrentFocus:0.#}/{_hero.Focus.MaxFocus:0.#}"
                + $" · 虚血 {_hero.Health.RallyAmount:0.#} · {result}\n{ReadDetail(view)}";
        }

        private string ReadDetail(in RpgPresentationSnapshot view)
        {
            Stage4Feedback.Reason feedback = _hero.Actions.LastFeedback.Code;
            return _demo switch
            {
                1 => _model.TorchLit ? "火把已点亮" : "火把熄灭",
                2 => $"本招命中轨数 {_hero.Combat.HitCount} · 连段靶 {_runeTarget.Health.CurrentHP:0.#} HP · 双碰撞盒靶 {_doubleTarget.Health.CurrentHP:0.#} HP",
                3 => $"箭 {_hero.Inventory.Count(ItemId.StandardArrow)} · 炸弹 {_hero.Inventory.Count(ItemId.ConcussiveBomb)} · 初速 {Projectiles.LastLaunch.InitialVelocity.magnitude:0.#} m/s · 爆炸 {Projectiles.ExplosionCount}",
                4 => $"{view.Rune} · 低语 {(_hero.Interaction.RegisteredWhisper == _returnWhisper ? "已登记" : "待登记")} · {feedback}",
                5 => ReadTargetStatus(),
                6 => $"汤 {_hero.Inventory.Count(ItemId.MushroomSoup)} · 食物冷却 {_hero.Inventory.FoodCooldownRemaining:0.0} s · {feedback}",
                7 => $"手中工具 {_hero.Interaction.ToolItem} · 地面掉落 {_world.CountPickups()}",
                8 => $"{view.Ladder} / {view.LadderMotion} · 脚高 {_hero.Motor.FootPosition.y:0.00} m · 快捷梯 {(_shortcutLadder.IsDeployed ? "已展开" : "未展开")}",
                9 => $"平台 {_hero.Motor.RidingPlatformId} · {_hero.Motor.Mode} · 继承速度 {_hero.Motor.PlatformCarryVelocity.magnitude:0.00} m/s",
                _ => _hero.Actions.ActiveAction?.Request.Variant.ToString() ?? string.Empty
            };
        }

        private string ReadTargetStatus()
        {
            if (_watchedTarget == null)
            {
                return "观察橙色虚血与反击回血";
            }

            bool burn = _watchedTarget.StatusEffects.IsActive(DamageBuildupType.Burn);
            bool frost = _watchedTarget.StatusEffects.IsActive(DamageBuildupType.Frost);
            return $"靶 HP {_watchedTarget.Health.CurrentHP:0.#} · 邻靶 HP {_runeTarget.Health.CurrentHP:0.#}"
                + $" · 灼烧 {(burn ? "生效" : "无")} · 冻结 {(frost ? "生效" : "无")} · 碎裂 {(_watchedTarget.Health.FrozenShatter ? "已触发" : "无")}";
        }

        private void RefreshProjectileViews(float rawDt)
        {
            if (_demo != 3)
            {
                return;
            }

            ShowFlight(ProjectileKind.Arrow, _arrowView);
            ShowFlight(ProjectileKind.Bomb, _bombView);
            if (_blastCount != Projectiles.ExplosionCount)
            {
                _blastCount = Projectiles.ExplosionCount;
                _blastTime = 0.75f;
                _blastView.position = Projectiles.LastExplosionCenter + Vector3.up * 0.05f;
            }

            _blastTime = Mathf.Max(0f, _blastTime - rawDt);
            _blastView.gameObject.SetActive(_blastTime > 0f);
        }

        private void ShowFlight(ProjectileKind kind, Transform visual)
        {
            bool flying = Projectiles.TryGetFlight(kind, _hero, out Pose pose);
            if (flying)
            {
                visual.SetPositionAndRotation(pose.position, pose.rotation);
            }

            visual.gameObject.SetActive(flying);
        }

        private static bool PressedCancel()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                return true;
            }

            foreach (Gamepad gamepad in Gamepad.all)
            {
                if (gamepad.buttonEast.wasPressedThisFrame)
                {
                    return true;
                }
            }

            return false;
        }

        private void Inject(in DemoInput input)
        {
            InputKeys keys = input.Keys;
            var movement = new Stage2InputSnapshot(input.Axis, (keys & InputKeys.Sprint) != 0, (keys & InputKeys.Dodge) != 0,
                (keys & InputKeys.Jump) != 0, (keys & InputKeys.Lock) != 0, false, default, 0);
            var combat = new Stage3InputSnapshot(movement, (keys & InputKeys.Attack) != 0, (keys & InputKeys.Offhand) != 0, false);
            Vector3 aim = _aimTarget != null ? _aimTarget.Motor.FootPosition - _hero.Motor.FootPosition : _fixedAim;
            _input.InjectSnapshot(new Stage4InputSnapshot(combat, input.Buttons, aim));
        }

        private static string ItemName(ItemDefinition item) => item?.Id switch
        {
            ItemId.Sword => "直剑",
            ItemId.WoodenShield => "木盾",
            ItemId.Torch => "火把",
            ItemId.Greatsword => "碎阳巨剑",
            ItemId.ShortBow => "短弓",
            null => "空手",
            _ => item.Id.ToString()
        };

        private Step[] WeightSteps()
        {
            var steps = new Step[Weights.Length + 2];
            for (int i = 0; i < Weights.Length; i++)
            {
                int kit = i;
                string motion = kit switch
                {
                    0 => "轻垫步", 1 => "普通滚", 2 => "重滚", _ => "超重禁翻滚"
                };
                steps[kit] = new Step($"{Weights[kit]} 负重，前进后按闪避 → 观察{motion}", 1.85f, WeightInput,
                    () => _hero.Equipment.Current.EquippedWeight == Weights[kit] && (kit == 3
                        ? _stepTime >= 0.85f && _hero.Actions.ActiveAction is not DodgeAction
                        : _hero.Actions.ActiveAction?.Request.Variant == Rolls[kit]),
                    () => SetWeightKit(kit));
            }

            steps[4] = new Step("戴上 ScarletRing → 观察 HP / Focus 上限变成 60 / 80", 1.20f,
                observe: () => _hero.Health.MaxHP == 60f && _hero.Focus.MaxFocus == 80f,
                prepare: () => SetScarletRing(true));
            steps[5] = new Step("摘下 ScarletRing → 观察 HP / Focus 上限恢复 80 / 60", 1.20f,
                observe: () => _hero.Health.MaxHP == 80f && _hero.Focus.MaxFocus == 60f,
                prepare: () => SetScarletRing(false));
            return steps;
        }

        private static DemoInput WeightInput(float t)
        {
            InputKeys keys = t < 0.48f ? InputKeys.Sprint : t < 0.65f ? InputKeys.Sprint | InputKeys.Dodge : 0;
            return new DemoInput(t < 0.65f ? Vector2.up : Vector2.zero, keys);
        }

        private bool SetWeightKit(int kit)
        {
            _hero.Actions.CancelCurrent(ActionCancelReason.Reset);
            _hero.Stamina.ResetComponent();
            _station.SelectEquipmentKit(kit);
            return Visit(Mark.WeightLane) && _hero.Equipment.Current.EquippedWeight == Weights[kit];
        }

        private bool SetScarletRing(bool equipped)
        {
            bool present = false;
            for (EquipmentSlot slot = EquipmentSlot.Ring0; slot <= EquipmentSlot.Ring2; slot++)
            {
                present |= _hero.Equipment.GetEquipped(slot)?.Id == ItemId.ScarletRing;
            }

            if (present != equipped)
            {
                _station.ToggleScarletConversion();
            }

            return true;
        }

        private Step[] TorchSteps()
        {
            return new[]
            {
                new Step("直剑配木盾，长按副手 → 观察举盾与左手挂点", 1.60f,
                    Hold(new DemoInput(keys: InputKeys.Offhand), 1.10f),
                    () => _hero.Combat.CaptureDefense().IsBlocking,
                    () => PrepareLightHands(ItemId.Sword) && SelectHand(ItemId.WoodenShield, false)),
                new Step("切换火把并长按举起 → 观察暖机与照明", 1.85f,
                    Hold(new DemoInput(keys: InputKeys.Offhand), 1.45f),
                    () => _model.TorchLit, () => SelectHand(ItemId.Torch, false)),
                new Step("副手挥击 A → 观察火把熄灭和第一次挥击", 0.80f, Press(Stage4Buttons.OffhandAttack),
                    () => IsMove(Move.TorchA)),
                new Step("接副手挥击 B → 观察第二次挥击及训练靶受击", 2.35f, Follow(Move.TorchA, true),
                    () => IsMove(Move.TorchB)),
                new Step("切碎阳巨剑 → 观察左手火把隐藏、右上角副手提示", 1.15f,
                    observe: () => _hero.Equipment.Current.LeftHidden && !_model.TorchLit,
                    prepare: () => SelectHand(ItemId.Greatsword, true)),
                new Step("切短弓 → 观察副手仍保持隐藏", 1.15f,
                    observe: () => _hero.Equipment.Current.LeftHidden && !_model.TorchLit,
                    prepare: () => SelectHand(ItemId.ShortBow, true)),
                new Step("切回直剑并重新举火把 → 观察左手模型与照明恢复", 1.90f,
                    Hold(new DemoInput(keys: InputKeys.Offhand), 1.55f),
                    () => !_hero.Equipment.Current.LeftHidden && _model.TorchLit, () => SelectHand(ItemId.Sword, true))
            };
        }

        private Step[] GreatswordSteps()
        {
            return new[]
            {
                new Step("面对前后两座训练靶 → 装备碎阳巨剑，观察双手持剑", 0.90f,
                    Hold(new DemoInput(keys: InputKeys.Lock), 0.16f),
                    () => _hero.Equipment.Current.Right?.Id == ItemId.Greatsword, PrepareGreatsword),
                new Step("点按轻击第 1 段 → 观察起手和第一条刀轨", 0.80f, Hold(new DemoInput(keys: InputKeys.Attack), 0.10f),
                    () => IsMove(Move.GreatswordA3)),
                new Step("输入轻击第 2 段 → 观察连段衔接与靶的硬直", 1.18f, Follow(Move.GreatswordA3),
                    () => IsMove(Move.GreatswordB3)),
                new Step("输入轻击第 3 段 → 观察横扫与打击反馈", 1.10f, Follow(Move.GreatswordB3),
                    () => IsMove(Move.GreatswordC3)),
                new Step("接续长按攻击蓄满 → 观察第四段重击的蓄力姿态", 1.65f,
                    Follow(Move.GreatswordC3, charge: Move.GreatswordD3Windup), () => IsMove(Move.GreatswordD3Charge)),
                new Step("满蓄重击挥出 → 观察两条刀轨依次命中和训练靶的硬直", 1.80f,
                    observe: () => IsMove(Move.GreatswordD3Charge) && _hero.Combat.HitCount >= 2),
                new Step("前冲后按攻击 → 观察冲刺攻击的位移和缓冲收势", 2.45f, RunAttackInput,
                    () => IsMove(Move.GreatswordRunD), () => RepositionMelee(Mark.GreatswordRun))
            };
        }

        private bool PrepareGreatsword()
        {
            _boostedTarget = _runeTarget;
            _boostedTarget.Health.StageTrainingLimit(500f);
            _station.PlaceTrainingTarget(_runeTarget, At(Mark.ComboTarget));
            _station.PlaceTrainingTarget(_doubleTarget, At(Mark.ChargeTarget));
            bool armed = PrepareLightHands(ItemId.Greatsword);
            if (_hero.Equipment.GetEquipped(EquipmentSlot.Ring1)?.Id != ItemId.AgilityRing)
            {
                _hero.Equipment.TryEquip(EquipmentSlot.Ring1, ItemId.AgilityRing);
            }

            return armed;
        }

        private bool RepositionMelee(Mark mark)
        {
            _hero.Stamina.ResetComponent();
            return Visit(mark);
        }

        private static DemoInput RunAttackInput(float t)
        {
            InputKeys keys = t < 0.88f ? InputKeys.Sprint : 0;
            if (t is >= 0.66f and < 0.85f)
            {
                keys |= InputKeys.Attack;
            }

            return new DemoInput(t < 0.90f ? Vector2.up : Vector2.zero, keys);
        }

        private Step[] RangedSteps()
        {
            int arrows = 0;
            int shots = 0;
            int blasts = 0;
            float coveredHp = 0f;
            return new[]
            {
                new Step("切短弓，快射后接续射 → 观察连续两发和箭数扣减", 1.85f, QuickshotInput,
                    () => Projectiles.LaunchCount >= shots + 2 && _hero.Inventory.Count(ItemId.StandardArrow) == arrows - 2,
                    () =>
                    {
                        _hero.Inventory.SetInfiniteArrows(false);
                        _aimTarget = _rangeTarget;
                        shots = Projectiles.LaunchCount;
                        bool supplied = EnsureSupply(ItemId.StandardArrow, 3) && EnsureSupply(ItemId.ConcussiveBomb, 2);
                        arrows = _hero.Inventory.Count(ItemId.StandardArrow);
                        return supplied && PrepareLightHands(ItemId.ShortBow);
                    }),
                new Step("长按瞄准键蓄满 → 观察弓的满蓄保持", 2.35f, Hold(new DemoInput(buttons: Stage4Buttons.Aim)),
                    () => _hero.Actions.ActiveAction is BowAimAction aim && aim.Charge == 1f),
                new Step("松开瞄准 → 观察高初速射出、命中训练靶和再扣一支箭", 1.30f,
                    observe: () => Projectiles.LastLaunch.Charged && Projectiles.LastImpact.IsCharged && Projectiles.LastImpact.Target == _rangeTarget
                        && _hero.Inventory.Count(ItemId.StandardArrow) == arrows - 3),
                new Step("切震荡炸弹并进入投掷位 → 观察瞄准方向", 0.90f,
                    prepare: () => PrepareBomb(Mark.RangeLob, Vector3.right)),
                new Step("按住投掷键瞄准 → 观察抛掷预备姿势", 0.85f, Hold(new DemoInput(buttons: Stage4Buttons.UseQuick)),
                    () => Presentation.Phase == Phase.ItemAim,
                    () =>
                    {
                        blasts = Projectiles.ExplosionCount;
                        return true;
                    }),
                new Step("松开抛掷 → 观察飞行弧线和爆炸范围", 2.45f, observe: () => Projectiles.ExplosionCount > blasts),
                new Step("贴近墙的另一侧瞄准 → 观察同一训练靶位于遮挡后方", 1f,
                    prepare: () => PrepareBomb(Mark.RangeMuzzle, Vector3.left)),
                new Step("对墙抛掷 → 观察弹口预爆以及遮挡后的靶不掉血", 2.45f,
                    Hold(new DemoInput(buttons: Stage4Buttons.UseQuick), 0.48f),
                    () => Projectiles.ExplosionCount > blasts && _rangeTarget.Health.CurrentHP == coveredHp
                        && Mathf.Abs(Projectiles.LastExplosionCenter.x - _hero.Motor.FootPosition.x) < 0.5f,
                    () =>
                    {
                        blasts = Projectiles.ExplosionCount;
                        coveredHp = _rangeTarget.Health.CurrentHP;
                        return true;
                    })
            };
        }

        private static DemoInput QuickshotInput(float t)
        {
            InputKeys keys = t < 0.12f || t is >= 0.64f and < 0.78f ? InputKeys.Attack : 0;
            return new DemoInput(keys: keys);
        }

        private bool PrepareBomb(Mark mark, Vector3 aim)
        {
            _aimTarget = null;
            _fixedAim = aim;
            _shotCamera.fieldOfView = mark == Mark.RangeLob ? 72f : _standardFov;
            return _hero.Inventory.SetQuickSlot(0, ItemId.ConcussiveBomb) && _hero.Inventory.SelectQuickSlot(0) && Visit(mark);
        }

        private Step[] RuneSteps()
        {
            float injured = 0f;
            return new[]
            {
                new Step("补满专注，直剑施放 chargeStrike → 观察突进、命中和费用", 2.25f, Press(Stage4Buttons.Rune0),
                    () => RuneHit(RuneDefinition.RuneKind.ChargeStrike),
                    () => PrepareRune(ItemId.Sword, Mark.RuneDash)),
                new Step("直剑施放 fireDash → 观察火属性突进和硬直", 2.25f, Press(Stage4Buttons.Rune1),
                    () => RuneHit(RuneDefinition.RuneKind.FireDash),
                    () => PrepareRune(ItemId.Sword, Mark.RuneDash)),
                new Step("切巨剑施放 breakerThrust → 观察突刺长度和命中", 2.35f, Press(Stage4Buttons.Rune0),
                    () => RuneHit(RuneDefinition.RuneKind.BreakerThrust),
                    () => PrepareRune(ItemId.Greatsword, Mark.RuneDuel)),
                new Step("补满专注施放 fireSlam → 观察火属性重砸与击倒", 2.50f, Press(Stage4Buttons.Rune1),
                    () => RuneHit(RuneDefinition.RuneKind.FireSlam),
                    () => PrepareRune(ItemId.Greatsword, Mark.RuneDuel)),
                new Step("降低生命后施放 Heal → 观察读条和生命恢复", 1.80f, Press(Stage4Buttons.Rune3),
                    () => _hero.Health.CurrentHP > injured,
                    () =>
                    {
                        _hero.Actions.CancelCurrent(ActionCancelReason.Reset);
                        _hero.Health.ApplyDamage(35f);
                        injured = _hero.Health.CurrentHP;
                        _hero.Focus.AddFocus(_hero.Focus.MaxFocus);
                        return true;
                    }),
                new Step("在第二低语交互 → 观察登记与安全落点", 2.30f, Press(Stage4Buttons.Interact),
                    () => _hero.Interaction.RegisteredWhisper == _returnWhisper,
                    () => Visit(Mark.ReturnVisitor)),
                new Step("离开低语施放 Return → 观察启动与回返循环", 1.65f, Press(Stage4Buttons.Rune2),
                    () => Presentation.Phase == Phase.ReturnLoop, () => Visit(Mark.RuneDuel)),
                new Step("等待回返提交 → 观察传送和落地收势", 2.30f,
                    observe: () => Presentation.Phase == Phase.ReturnSuccess
                        && (_hero.Motor.FootPosition - _returnWhisper.transform.position).sqrMagnitude < 2f),
                new Step("布置回返落点阻挡并再次施法 → 观察同一低语仍已登记", 1.75f, Press(Stage4Buttons.Rune2),
                    () => Presentation.Phase == Phase.ReturnLoop,
                    () =>
                    {
                        _returnBlocker.SetActive(true);
                        return Visit(Mark.RuneDuel);
                    }),
                new Step("等待净空检查 → 观察回返失败表现和原地保留", 1.75f,
                    observe: () => _hero.Actions.LastFeedback.Code == Stage4Feedback.Reason.BlockedDestination
                        && (_hero.Motor.FootPosition - At(Mark.RuneDuel).position).sqrMagnitude < 0.05f)
            };
        }

        private bool PrepareRune(ItemId weapon, Mark mark)
        {
            _hero.Actions.CancelCurrent(ActionCancelReason.Reset);
            bool selected = PrepareLightHands(weapon);
            _station.ResetTrainingTargets(_world.Simulation);
            _hero.Focus.AddFocus(_hero.Focus.MaxFocus);
            return selected && Visit(mark);
        }

        private bool RuneHit(RuneDefinition.RuneKind rune)
        {
            RpgPresentationSnapshot view = Presentation;
            return view.Phase == Phase.RuneCast && view.Rune == rune && _hero.Combat.HitCount > 0;
        }

        private Step[] ElementSteps()
        {
            float hpAfterHit = 0f;
            float hpAfterHeat = 0f;
            float neighborBefore = 0f;
            return new[]
            {
                new Step("佩戴 SolaceRing，训练靶真实出招 → 观察血条出现橙色虚血", 1.80f,
                    observe: () => _hero.Health.RallyAmount > 0f,
                    prepare: () =>
                    {
                        bool ready = PrepareLightHands(ItemId.Sword) && EquipRing(ItemId.SolaceRing, EquipmentSlot.Ring0);
                        _station.IssueTrainingAttack();
                        return ready;
                    }),
                new Step("直剑反击训练靶 → 观察橙色虚血兑现为生命", 1.80f,
                    t => new DemoInput(t < 0.22f ? Vector2.up : Vector2.zero, t is >= 0.22f and < 0.38f ? InputKeys.Attack : 0),
                    () => _hero.Health.CurrentHP > hpAfterHit,
                    () =>
                    {
                        hpAfterHit = _hero.Health.CurrentHP;
                        return true;
                    }),
                new Step("对易燃靶施加灼烧 → 观察持续状态与第一次 DOT 扣血", 1.80f,
                    observe: () => _flammableTarget.StatusEffects.IsActive(DamageBuildupType.Burn)
                        && (_world.Simulation.Damage.LastResult.Flags & DamageFlags.Continuous) != 0
                        && _flammableTarget.Health.CurrentHP < hpAfterHeat,
                    prepare: () =>
                    {
                        _watchedTarget = _flammableTarget;
                        hpAfterHeat = _flammableTarget.Health.CurrentHP;
                        return ElementImpact(_flammableTarget, DamageSchool.Heat, 5f, 20f);
                    }),
                new Step("雷击灼烧靶 → 观察灼烧消耗与相邻训练靶同时掉血", 1.55f,
                    observe: () => !_flammableTarget.StatusEffects.IsActive(DamageBuildupType.Burn)
                        && _runeTarget.Health.CurrentHP < neighborBefore,
                    prepare: () =>
                    {
                        neighborBefore = _runeTarget.Health.CurrentHP;
                        return ElementImpact(_flammableTarget, DamageSchool.Electric, 5f, 0f);
                    }),
                new Step("对正要出招的易燃靶施加寒冰 → 观察冻结和动作停滞", 1.55f,
                    observe: () => _flammableTarget.StatusEffects.IsActive(DamageBuildupType.Frost)
                        && _flammableTarget.StatusTimeScale < 1f,
                    prepare: FreezeTrainingTarget),
                new Step("冻结时施加致命元素命中 → 观察非 Boss 碎裂死亡", 1.40f,
                    observe: () => _flammableTarget.Health.FrozenShatter && !_flammableTarget.IsAlive,
                    prepare: () => ElementImpact(_flammableTarget, DamageSchool.Cold, 500f, 0f))
            };
        }

        private bool FreezeTrainingTarget()
        {
            var controller = (TrainingDummyController)_flammableTarget.Controller;
            controller.SetTarget(_hero);
            controller.Issue(TrainingDummyController.TrainingCommand.Light);
            return ElementImpact(_flammableTarget, DamageSchool.Cold, 5f, 20f);
        }

        private bool ElementImpact(Character target, DamageSchool school, float damage, float buildup)
        {
            Vector3 from = _hero.Motor.FootPosition;
            Vector3 to = target.Motor.FootPosition;
            var strike = new RpgStrikeSnapshot(ItemId.Sword, school, DamageDelivery.Melee, DamageFlags.None, 0f, 1f, 1f, buildup, 0f, 1f);
            var request = new DamageRequest(_hero, target, _hero.LifeGeneration, target.LifeGeneration, ulong.MaxValue,
                ++_strikeNumber, 0f, to - from, from, to, damage, 0f, 0f, 0f, 1f, false, false, false, 0f, false,
                DamageRequest.PayloadKind.Primary, -1, in strike);
            return _world.Simulation.Damage.Enqueue(in request);
        }

        private Step[] FoodSteps()
        {
            float injured = 0f;
            int soups = 0;
            int arrows = 0;
            return new[]
            {
                new Step("扣除生命后边走边吃蘑菇汤 → 观察上身进食、减速、回血和 8 秒冷却", 1.90f,
                    t => new DemoInput(t < 1.12f ? Vector2.down * 0.7f : Vector2.zero,
                        buttons: t < 0.14f ? Stage4Buttons.UseFood : 0),
                    () => _hero.Health.CurrentHP > injured && _hero.Inventory.FoodCooldownRemaining > 0f,
                    () =>
                    {
                        _hero.Health.ApplyDamage(32f);
                        injured = _hero.Health.CurrentHP;
                        return EnsureSupply(ItemId.MushroomSoup, 2) && _hero.Inventory.SetFoodSlot(ItemId.MushroomSoup);
                    }),
                new Step("冷却内再次吃蘑菇汤 → 观察冷却条和拒用提示", 1.10f, Press(Stage4Buttons.UseFood),
                    () => _hero.Actions.LastFeedback.Code == Stage4Feedback.Reason.FoodOnCooldown),
                new Step("填满背包后交互宝箱 → 观察开箱动画和等待取物", 2.30f, Press(Stage4Buttons.Interact),
                    () => _chest.Chest == InteractableComponent.ChestState.OpenHasLoot,
                    () => FillBagForChest(out soups, out arrows)),
                new Step("满包取物被拦截 → 观察库存未增加，奖励留在箱里", 1.40f,
                    observe: () => _hero.Actions.LastFeedback.Code == Stage4Feedback.Reason.InventoryFull
                        && _hero.Inventory.Count(ItemId.MushroomSoup) == soups && _hero.Inventory.Count(ItemId.StandardArrow) == arrows),
                new Step("腾出背包后再次交互 → 观察直接取箱，奖励整批入包", 1.95f, Press(Stage4Buttons.Interact),
                    () => _chest.Chest == InteractableComponent.ChestState.Empty
                        && _hero.Inventory.Count(ItemId.MushroomSoup) == soups + 2 && _hero.Inventory.Count(ItemId.StandardArrow) == arrows + 6,
                    () =>
                    {
                        _station.ClearBagFiller();
                        return true;
                    })
            };
        }

        private bool FillBagForChest(out int soups, out int arrows)
        {
            soups = _hero.Inventory.Count(ItemId.MushroomSoup);
            int added = Mathf.Max(0, 99 - _hero.Inventory.Count(ItemId.StandardArrow));
            bool filled = EnsureSupply(ItemId.StandardArrow, 99);
            _borrowedArrows = filled ? added : 0;
            arrows = _hero.Inventory.Count(ItemId.StandardArrow);
            _station.ToggleFullBag();
            return filled && _station.VisitForShowcase(_entrances[6]);
        }

        private Step[] ToolSteps()
        {
            var steps = new List<Step>
            {
                new Step("抵达工具与资源站 → 观察手中直剑和背部挂点", 0.90f,
                    prepare: () => PrepareLightHands(ItemId.Sword))
            };
            AddResourceSteps(steps, _resources[0], "树", "铜斧", ItemId.CopperAxe, ItemId.Wood);
            AddResourceSteps(steps, _resources[1], "铜矿", "铜镐", ItemId.CopperPickaxe, ItemId.CopperOre);
            AddResourceSteps(steps, _resources[2], "挖掘点", "铜铲", ItemId.CopperShovel, ItemId.ExcavatedLoot);
            return steps.ToArray();
        }

        private void AddResourceSteps(List<Step> steps, InteractableComponent node, string name, string tool, ItemId toolId, ItemId loot)
        {
            int before = 0;
            steps.Add(new Step($"走到{name}前 → 观察当前交互焦点", 2.10f, _ => WalkNear(node, 0.70f),
                () => _stepTime >= 1.40f && _hero.Interaction.Current == node));
            AddHarvestSwing(steps, node, name, tool, toolId, false);
            AddHarvestSwing(steps, node, name, tool, toolId, true);
            steps.Add(new Step($"靠近并拾取{name}掉落 → 观察工具收回和物品入包", 1.85f,
                t => t < 0.65f ? WalkNear(node, 0.46f) : new DemoInput(buttons: t < 0.80f ? Stage4Buttons.Interact : 0),
                () => _hero.Inventory.Count(loot) > before,
                () =>
                {
                    before = _hero.Inventory.Count(loot);
                    return true;
                }));
        }

        private void AddHarvestSwing(List<Step> steps, InteractableComponent node, string name, string tool, ItemId toolId, bool second)
        {
            string swing = second ? "第二次" : "第一次";
            Func<bool> result = second ? () => node.ResourceHp == 0f && _world.CountPickups() > 0
                : () => node.ResourceHp == 2f;
            steps.Add(new Step($"{swing}用{tool}采集 → 观察直剑背挂和工具挥动", 1.95f, Press(Stage4Buttons.Interact),
                () => _hero.Interaction.ToolItem == toolId && BackSocketOccupied()));
            steps.Add(new Step(second ? $"观察{name}破坏并产生掉落" : $"观察{name}第一次敲击的反馈", 0.83f,
                observe: result));
        }

        private DemoInput WalkNear(InteractableComponent node, float distance)
        {
            Vector3 toward = node.transform.position - _hero.Motor.FootPosition;
            toward.y = 0f;
            if (toward.sqrMagnitude <= distance * distance && Vector3.Dot(_hero.Rotation.Forward, toward.normalized) > 0.94f)
            {
                return default;
            }

            var axis = new Vector2(Vector3.Dot(toward, _camera.PlanarRight), Vector3.Dot(toward, _camera.PlanarForward));
            return new DemoInput(axis.normalized * Mathf.Clamp(axis.magnitude * 1.8f, 0.45f, 1f));
        }

        private bool BackSocketOccupied()
        {
            Transform socket = _model.BackSocket;
            for (int i = 0; i < socket.childCount; i++)
            {
                if (socket.GetChild(i).gameObject.activeSelf)
                {
                    return true;
                }
            }

            return false;
        }

        private Step[] ClimbSteps()
        {
            Vector3 kickStart = default;
            return new[]
            {
                new Step("向 0.81 m 边缘前进 → 观察无需交互键的自动爬边", 1.85f,
                    Hold(new DemoInput(Vector2.up), 0.65f), () => Presentation.Phase == Phase.Edge,
                    () => PrepareLightHands(ItemId.Sword) && Visit(Mark.AutoEdge)),
                new Step("手持碎阳巨剑对 1.00 m 边缘按交互 → 观察专用爬边动作", 2.05f, Press(Stage4Buttons.Interact),
                    () => Presentation.Phase == Phase.Edge && Presentation.EdgeIndex == 1 && Presentation.Item == ItemId.Greatsword,
                    () => SelectHand(ItemId.Greatsword, true) && Visit(Mark.ManualEdge)),
                new Step("对低净空边缘按交互 → 观察角色不钻入障碍", 1.25f, Press(Stage4Buttons.Interact),
                    () => _stepTime >= 1f && _hero.Motor.Supported && _hero.Motor.Mode != LocomotionMode.Climbing
                        && !_hero.Motor.TryFindClimbEdge(_hero.Rotation.Forward, out _),
                    () => Visit(Mark.LowEdge)),
                new Step("在普通梯底交互 → 观察上梯、手脚挂接与驻停", 0.95f, Press(Stage4Buttons.Interact),
                    () => Presentation.Phase == Phase.Ladder, () => Visit(Mark.LadderBottom)),
                new Step("向上普通爬 → 观察双脚交替和爬升速度", 1.35f, Hold(new DemoInput(Vector2.up)),
                    () => Presentation.Ladder == LadderState.Climbing),
                new Step("按住冲刺向上快爬 → 观察速度变化", 1.55f, Hold(new DemoInput(Vector2.up, InputKeys.Sprint)),
                    () => Presentation.Ladder == LadderState.Climbing && _hero.Motor.FootPosition.y > 2f),
                new Step("松开冲刺并向下 → 观察慢下爬片与脚离梯间距", 1.20f, Hold(new DemoInput(Vector2.down)),
                    () => Presentation.LadderMotion == RpgPresentationSnapshot.LadderSegment.SlowDown),
                new Step("按住冲刺向下 → 观察滑降和底端脱离", 1.70f, Hold(new DemoInput(Vector2.down, InputKeys.Sprint)),
                    () => Presentation.Ladder == LadderState.SlidingDown),
                new Step("到快捷梯顶 → 观察梯身尚未展开", 0.95f, observe: () => !_shortcutLadder.IsDeployed,
                    prepare: () => Visit(Mark.LadderTop)),
                new Step("Shift + E 踢落梯身 → 观察梯子展开且脚点保持", 1.65f,
                    Hold(new DemoInput(keys: InputKeys.Sprint, buttons: Stage4Buttons.Interact), 0.20f),
                    () => _shortcutLadder.IsDeployed && (_hero.Motor.FootPosition - kickStart).sqrMagnitude < 0.0025f,
                    () =>
                    {
                        kickStart = _hero.Motor.FootPosition;
                        return true;
                    })
            };
        }

        private Step[] PlatformSteps()
        {
            var steps = new List<Step>();
            AddPlatformSteps(steps, Mark.PingPongRider, 1, "往返平台", false);
            AddPlatformSteps(steps, Mark.NestedRider, 5, "旋转父平台上的平移子平台", true);
            return steps.ToArray();
        }

        private void AddPlatformSteps(List<Step> steps, Mark marker, int id, string name, bool checkYaw)
        {
            float sp = 0f;
            float yaw = 0f;
            Vector3 origin = default;
            steps.Add(new Step($"站上{name} → 观察脚点落稳和平台编号", 0.90f,
                observe: () => _hero.Motor.RidingPlatformId == id, prepare: () => Visit(marker)));
            steps.Add(new Step($"松开方向跟随{name} → 观察相对站位、朝向和耐力", 1.35f,
                Hold(new DemoInput(keys: InputKeys.Sprint)),
                () => _hero.Motor.RidingPlatformId == id && (_hero.Motor.FootPosition - origin).sqrMagnitude > 0.04f
                    && _hero.Stamina.CurrentStamina >= sp - 0.001f
                    && (!checkYaw || Mathf.Abs(Mathf.DeltaAngle(yaw, _hero.Rotation.YawDegrees)) > 10f),
                () =>
                {
                    sp = _hero.Stamina.CurrentStamina;
                    yaw = _hero.Rotation.YawDegrees;
                    origin = _hero.Motor.FootPosition;
                    return true;
                }));
            steps.Add(new Step($"从{name}起跳 → 观察离台时继承切向速度", 1.10f,
                Hold(new DemoInput(Vector2.down, InputKeys.Jump), 0.17f),
                () => _hero.Motor.Mode == LocomotionMode.Airborne && _hero.Motor.PlatformCarryVelocity.sqrMagnitude > 0.01f));
            steps.Add(new Step("松开方向并落地 → 观察平台惯性归零", 1.35f,
                observe: () => _hero.Motor.Supported && _hero.Motor.PlatformCarryVelocity.sqrMagnitude < 0.000001f));
        }

        private bool PrepareLightHands(ItemId weapon)
        {
            if (_hero.Equipment.Current.EquippedWeight >= 110f)
            {
                _station.SelectEquipmentKit(0);
            }

            return SelectHand(weapon, true);
        }

        private bool SelectHand(ItemId item, bool right)
        {
            CharacterEquipmentComponent equipment = _hero.Equipment;
            EquipmentSnapshot snapshot = equipment.Current;
            int current = right ? snapshot.RightIndex : snapshot.LeftIndex;
            EquipmentSlot first = right ? EquipmentSlot.RightHand0 : EquipmentSlot.LeftHand0;
            for (int i = 0; i < 3; i++)
            {
                int slot = (current + i) % 3;
                if (equipment.GetEquipped(first + slot)?.Id != item)
                {
                    continue;
                }

                for (int cycles = 0; cycles < i; cycles++)
                {
                    if (!equipment.TryCycle(right, !right))
                    {
                        return false;
                    }
                }

                return true;
            }

            return equipment.TryEquip(first + current, item);
        }

        private bool EquipRing(ItemId item, EquipmentSlot slot)
        {
            return _hero.Equipment.GetEquipped(slot)?.Id == item || _hero.Equipment.TryEquip(slot, item);
        }

        private bool EnsureSupply(ItemId id, int count)
        {
            int deficit = count - _hero.Inventory.Count(id);
            if (deficit <= 0)
            {
                return true;
            }

            Span<ItemStack> supplies = stackalloc ItemStack[1];
            supplies[0] = new ItemStack(id, deficit);
            return _hero.Inventory.TryAddAll(supplies);
        }

        private Transform At(Mark mark) => _marks[(int)mark];

        private bool Visit(Mark mark) => _station.VisitForShowcase(At(mark));

        private bool IsMove(Move move) => _hero.Actions.ActiveAction is AttackAction attack && attack.Definition.MoveId == move;

        private Func<float, DemoInput> Follow(Move source, bool offhand = false, Move? charge = null)
        {
            DemoInput input = offhand ? new DemoInput(buttons: Stage4Buttons.OffhandAttack) : new DemoInput(keys: InputKeys.Attack);
            return _ =>
            {
                if (_hero.Actions.ActiveAction is not AttackAction attack)
                {
                    return default;
                }

                Move move = attack.Definition.MoveId;
                bool ready = move == source && attack.CanInterruptByAction(ActionTypeFlags.Melee, attack.Elapsed);
                return ready || move == charge ? input : default;
            };
        }

        private static Func<float, DemoInput> Hold(DemoInput input, float seconds = float.PositiveInfinity)
        {
            return t => t < seconds ? input : default;
        }

        private static Func<float, DemoInput> Press(Stage4Buttons buttons) => Hold(new DemoInput(buttons: buttons), 0.13f);

        private readonly struct Step
        {
            internal Step(string caption, float seconds, Func<float, DemoInput> drive = null, Func<bool> observe = null, Func<bool> prepare = null)
            {
                Caption = caption;
                Seconds = seconds;
                Drive = drive;
                Observe = observe;
                Prepare = prepare;
            }

            internal string Caption { get; }

            internal float Seconds { get; }

            internal Func<float, DemoInput> Drive { get; }

            internal Func<bool> Observe { get; }

            internal Func<bool> Prepare { get; }
        }

        private readonly struct DemoInput
        {
            internal DemoInput(Vector2 axis = default, InputKeys keys = default, Stage4Buttons buttons = default)
            {
                Axis = axis;
                Keys = keys;
                Buttons = buttons;
            }

            internal Vector2 Axis { get; }

            internal InputKeys Keys { get; }

            internal Stage4Buttons Buttons { get; }
        }

        [Flags]
        private enum InputKeys
        {
            Sprint = 1,
            Dodge = 2,
            Jump = 4,
            Lock = 8,
            Attack = 16,
            Offhand = 32
        }

        internal enum Mark
        {
            WeightLane,
            TorchDuel,
            GreatswordClose,
            GreatswordRun,
            ComboTarget,
            ChargeTarget,
            RuneDuel,
            RuneDash,
            RangeLob,
            RangeMuzzle,
            ReturnVisitor,
            AutoEdge,
            ManualEdge,
            LowEdge,
            LadderBottom,
            LadderTop,
            PingPongRider,
            NestedRider
        }
    }
}
