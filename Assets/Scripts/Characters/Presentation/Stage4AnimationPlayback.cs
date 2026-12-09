using System;
using System.Collections.Generic;
using UnityEngine;
using Game.Characters.Combat.Actions;
using Game.Characters.Core;
using Game.Items;
using Game.World;
using BowMode = Game.Characters.Core.Stage4ActionCommand.BowMode;
using Phase = Game.Characters.Presentation.RpgPresentationSnapshot.PhaseKind;
using RuneKind = Game.Characters.Combat.RuneDefinition.RuneKind;

namespace Game.Characters.Presentation
{
    internal sealed class Stage4AnimationPlayback
    {
        internal const string StatePrefix = "Stage4_";

        internal const string TorchLayer = "Stage4TorchUpper";

        internal const string UpperItemLayer = "UpperItem";

        internal const string ItemActionSpeedParameter = "ItemActionSpeed";

        internal const string ClimbPhaseParameter = "ClimbPhase";

        internal const string ReturnFailLayer = "ReturnFail";

        internal const string GreatswordGround = "GroundGreatsword";

        internal const string GreatswordCombat = "GroundGreatswordCombat";

        internal const string GreatswordStealth = "GroundGreatswordStealth";

        internal const string BowGround = "GroundBow";

        private static readonly int ActionSpeed = Animator.StringToHash("ActionSpeed");

        private static readonly int ItemActionSpeed = Animator.StringToHash(ItemActionSpeedParameter);

        private static readonly int ClimbPhase = Animator.StringToHash(ClimbPhaseParameter);

        private static readonly int GroundGreatswordHash = Animator.StringToHash("Base Layer." + GreatswordGround);

        private static readonly int GroundGreatswordCombatHash = Animator.StringToHash("Base Layer." + GreatswordCombat);

        private static readonly int GroundGreatswordStealthHash = Animator.StringToHash("Base Layer." + GreatswordStealth);

        private static readonly int GroundBowHash = Animator.StringToHash("Base Layer." + BowGround);

        private static readonly int ReturnFailHash = Animator.StringToHash(ReturnFailLayer + "." + StatePrefix + "ReturnFail");

        private readonly Animator _animator;

        private readonly int _torchLayer;

        private readonly int _returnFailLayer;

        private readonly int _itemLayer;

        private readonly MotionState[] _states = new MotionState[(int)MotionKey.Count];

        private readonly Dictionary<AnimationClip, MotionState> _clips = new Dictionary<AnimationClip, MotionState>();

        private ulong _baseExecution;

        private ulong _upperExecution;

        private ulong _failureExecution;

        private int _baseHash;

        private int _upperHash;

        private int _activeUpperLayer;

        internal Stage4AnimationPlayback(Animator animator, AnimationClip[] clips)
        {
            _animator = animator;
            _torchLayer = animator.GetLayerIndex(TorchLayer);
            _returnFailLayer = animator.GetLayerIndex(ReturnFailLayer);
            _itemLayer = animator.GetLayerIndex(UpperItemLayer);
            foreach (AnimationClip clip in clips)
            {
                string layer = IsItemUpper(clip.name) ? UpperItemLayer : IsTorchUpper(clip.name) ? TorchLayer : "Base Layer";
                int hash = Animator.StringToHash(layer + "." + StatePrefix + clip.name);
                int index = layer == UpperItemLayer ? _itemLayer : layer == TorchLayer ? _torchLayer : 0;
                var state = new MotionState(hash, clip.length, index);
                _clips.Add(clip, state);
                if (Enum.TryParse(clip.name, true, out MotionKey key) && (uint)key < _states.Length)
                {
                    _states[(int)key] = state;
                }
            }

            for (int i = 0; i < _states.Length; i++)
            {
                if (_states[i].Length <= 0f)
                {
                    throw new InvalidOperationException($"Stage 4 缺少动画状态 {(MotionKey)i}。");
                }
            }
        }

        internal static bool IsTorchUpper(string key) => key is "TorchIdle" or "TorchWarmup" or "TorchHeld";

        internal static bool IsItemUpper(string key) => key is "FoodEat" or "DrinkPotionOneHand" or "DrinkPotionOneHandTorch"
            or "DrinkPotionGreatsword" or "DrinkPotion";

        internal static bool UsesClimbPhase(string key) => key is "LadderUp" or "LadderSlowDown";

        internal static bool UsesUpperItem(in ActionPresentationSnapshot action) =>
            action.IsActive && action.Kind == ActionRequestKind.UseItem
                && action.Rpg.Item is ItemId.MushroomSoup or ItemId.Jerky or ItemId.FocusVial;

        internal static int GroundHash(ItemId right, bool stealth, bool strafe, int standard)
        {
            return right switch
            {
                ItemId.Greatsword when stealth => GroundGreatswordStealthHash,
                ItemId.Greatsword when strafe => GroundGreatswordCombatHash,
                ItemId.Greatsword => GroundGreatswordHash,
                ItemId.ShortBow => GroundBowHash,
                _ => standard
            };
        }

        internal int TorchTurnHash(bool left) => _states[(int)(left ? MotionKey.TorchRunLeft180 : MotionKey.TorchRunRight180)].Hash;

        internal void Reset()
        {
            _animator.SetLayerWeight(_torchLayer, 0f);
            if (_itemLayer >= 0)
            {
                _animator.SetLayerWeight(_itemLayer, 0f);
                _animator.SetFloat(ItemActionSpeed, 1f);
            }

            _activeUpperLayer = 0;
            ClearReturnFailure();
            _baseExecution = _upperExecution = 0;
            _baseHash = _upperHash = 0;
        }

        internal bool Sync(in ActionPresentationSnapshot action, ItemId right, bool torch, bool grounded)
        {
            RpgPresentationSnapshot rpg = action.Rpg;
            SyncReturnFailure(in rpg);
            if (!action.IsActive || rpg.Phase is Phase.Idle or Phase.FrozenShatter)
            {
                _baseExecution = 0;
                _baseHash = 0;
                bool showTorch = torch && grounded && (!action.IsActive || action.Kind == ActionRequestKind.Block);
                if (showTorch)
                {
                    Play(_states[(int)MotionKey.TorchIdle], 0, 0f, 0f);
                }
                else
                {
                    ClearUpper();
                }

                return false;
            }

            MotionKey key = Select(in rpg, right, torch);
            MotionState state = key == MotionKey.Count ? _clips[action.Combat.Attack.Clip] : _states[(int)key];
            if (rpg.Phase == Phase.Ladder && rpg.Ladder == LadderState.Climbing)
            {
                _animator.SetFloat(ClimbPhase, rpg.Progress);
            }

            bool loop = rpg.Phase == Phase.ItemAim || (rpg.Interaction == InteractionKind.Chest && rpg.Phase == Phase.InteractLoop);
            float duration = loop || rpg.Phase is Phase.TorchHeld or Phase.BowFullHold or Phase.BowAim ? state.Length : rpg.Duration;
            float time = loop || rpg.Phase == Phase.ReturnLoop ? Mathf.Repeat(rpg.Time, duration) : rpg.Time;
            Play(state, rpg.ExecutionId, time, duration);
            return state.Layer == 0;
        }

        private static MotionKey Select(in RpgPresentationSnapshot rpg, ItemId right, bool torch)
        {
            return rpg.Phase switch
            {
                Phase.TorchWarmup => MotionKey.TorchWarmup,
                Phase.TorchHeld => MotionKey.TorchHeld,
                Phase.BowAim => MotionKey.BowAimEnter,
                Phase.BowWindup => MotionKey.ArrowWindup,
                Phase.BowFullHold => MotionKey.ArrowFullHold,
                Phase.BowRelease when rpg.Mode == BowMode.Quickshot => MotionKey.Quickshot,
                Phase.BowRelease when rpg.Mode == BowMode.FollowUp => MotionKey.BowFollowUp,
                Phase.BowRelease => rpg.Progress >= 1f ? MotionKey.ArrowChargedResolve : MotionKey.ArrowResolve,
                Phase.RuneCast => RuneKey(rpg.Rune),
                Phase.ReturnStart => MotionKey.ReturnStart,
                Phase.ReturnLoop => MotionKey.ReturnLoop,
                Phase.ReturnSuccess => MotionKey.ReturnSuccess,
                Phase.ReturnFail => MotionKey.ReturnFail,
                Phase.ItemStart => MotionKey.BombStart,
                Phase.ItemAim => MotionKey.BombAim,
                Phase.ItemCommit => ItemKey(rpg.Item, right, torch),
                Phase.InteractEnter or Phase.InteractLoop or Phase.InteractExit => InteractionKey(in rpg),
                Phase.Edge => EdgeKey(rpg.EdgeIndex, rpg.Item == ItemId.Greatsword),
                Phase.Ladder => LadderKey(in rpg),
                _ => MotionKey.Count
            };
        }

        private static MotionKey EdgeKey(int index, bool greatsword)
        {
            return index switch
            {
                0 => MotionKey.Edge0_5m,
                1 when greatsword => MotionKey.EdgeGreatsword1m,
                1 => MotionKey.Edge1m,
                _ => MotionKey.Edge2m
            };
        }

        private static MotionKey LadderKey(in RpgPresentationSnapshot rpg)
        {
            return rpg.LadderMotion switch
            {
                RpgPresentationSnapshot.LadderSegment.SlowDown => MotionKey.LadderSlowDown,
                RpgPresentationSnapshot.LadderSegment.SlideEnter => MotionKey.LadderSlideEnter,
                RpgPresentationSnapshot.LadderSegment.SlideToIdleRight => MotionKey.LadderSlideToIdleR,
                RpgPresentationSnapshot.LadderSegment.SlideToIdleLeft => MotionKey.LadderSlideToIdleL,
                _ => rpg.Ladder switch
                {
                    LadderState.GetOnTopFromRight => MotionKey.LadderOnTopRight,
                    LadderState.GetOnTopFromLeft => MotionKey.LadderOnTopLeft,
                    LadderState.GetOnBottom => MotionKey.LadderOnBottom,
                    LadderState.GetOffTop => MotionKey.LadderOffTop,
                    LadderState.GetOffBottom => MotionKey.LadderOffBottom,
                    LadderState.IdleRightFootDown => MotionKey.LadderIdleR,
                    LadderState.IdleLeftFootDown => MotionKey.LadderIdleL,
                    LadderState.SlidingDown => MotionKey.LadderSlide,
                    LadderState.KickDown => MotionKey.LadderKick,
                    _ => MotionKey.LadderUp
                }
            };
        }

        private static MotionKey ItemKey(ItemId item, ItemId right, bool torch)
        {
            return item switch
            {
                ItemId.MushroomSoup or ItemId.Jerky => MotionKey.FoodEat,
                ItemId.FlamescaleOil => MotionKey.BladeOil,
                ItemId.ConcussiveBomb => MotionKey.BombThrow,
                _ => right switch
                {
                    ItemId.Sword => torch ? MotionKey.DrinkPotionOneHandTorch : MotionKey.DrinkPotionOneHand,
                    ItemId.Greatsword => MotionKey.DrinkPotionGreatsword,
                    _ => MotionKey.DrinkPotion
                }
            };
        }

        private static MotionKey InteractionKey(in RpgPresentationSnapshot rpg)
        {
            return rpg.Interaction switch
            {
                InteractionKind.Chest => rpg.Phase switch
                {
                    Phase.InteractLoop => MotionKey.ChestLoop,
                    Phase.InteractExit => MotionKey.ChestExit,
                    _ => rpg.ChestGrab ? MotionKey.ChestGrab : MotionKey.ChestOpen
                },
                InteractionKind.Pickup => MotionKey.Pickup,
                InteractionKind.ResourceNode => rpg.Item switch
                {
                    ItemId.CopperAxe => MotionKey.ChopTree,
                    ItemId.CopperPickaxe => MotionKey.MineOre,
                    _ => MotionKey.DigSpot
                },
                _ => MotionKey.WhisperInteract
            };
        }

        private static MotionKey RuneKey(RuneKind rune)
        {
            return rune switch
            {
                RuneKind.ChargeStrike => MotionKey.ChargeStrike,
                RuneKind.FireDash => MotionKey.FireDash,
                RuneKind.BreakerThrust => MotionKey.BreakerThrust,
                RuneKind.FireSlam => MotionKey.FireSlam,
                _ => MotionKey.Heal
            };
        }

        private void SyncReturnFailure(in RpgPresentationSnapshot rpg)
        {
            if (_returnFailLayer < 0)
            {
                return;
            }

            if (rpg.FailureExecutionId == 0)
            {
                ClearReturnFailure();
                return;
            }

            float weight = Mathf.Clamp01(rpg.FailureRemaining / CastRuneAction.ReturnFailDuration);
            if (_failureExecution != rpg.FailureExecutionId)
            {
                _failureExecution = rpg.FailureExecutionId;
                _animator.Play(ReturnFailHash, _returnFailLayer, 1f - weight);
            }

            _animator.SetLayerWeight(_returnFailLayer, weight);
        }

        private void ClearReturnFailure()
        {
            if (_returnFailLayer >= 0 && _failureExecution != 0)
            {
                _animator.SetLayerWeight(_returnFailLayer, 0f);
                _failureExecution = 0;
            }
        }

        private void Play(MotionState state, ulong execution, float time, float duration)
        {
            if (state.Layer > 0)
            {
                if (_upperExecution == execution && _upperHash == state.Hash)
                {
                    return;
                }

                if (_activeUpperLayer != state.Layer)
                {
                    ClearUpper();
                    _activeUpperLayer = state.Layer;
                    _animator.SetLayerWeight(state.Layer, 1f);
                }

                _upperExecution = execution;
                _upperHash = state.Hash;
            }
            else
            {
                ClearUpper();
                if (_baseExecution == execution && _baseHash == state.Hash)
                {
                    return;
                }

                _baseExecution = execution;
                _baseHash = state.Hash;
            }

            float rate = duration > 0f ? state.Length / duration : 1f;
            float start = duration > 0f ? Mathf.Clamp01(time / duration) : 0f;
            _animator.SetFloat(state.Layer == _itemLayer ? ItemActionSpeed : ActionSpeed, rate);
            _animator.Play(state.Hash, state.Layer, start);
        }

        private void ClearUpper()
        {
            if (_upperHash != 0)
            {
                _animator.SetLayerWeight(_activeUpperLayer, 0f);
                _activeUpperLayer = 0;
                _upperHash = 0;
                _upperExecution = 0;
            }
        }

        private enum MotionKey
        {
            TorchIdle,
            TorchWarmup,
            TorchHeld,
            TorchRunLeft180,
            TorchRunRight180,
            BowAimEnter,
            ArrowWindup,
            ArrowFullHold,
            Quickshot,
            BowFollowUp,
            ArrowChargedResolve,
            ArrowResolve,
            ChargeStrike,
            FireDash,
            BreakerThrust,
            FireSlam,
            Heal,
            ReturnStart,
            ReturnLoop,
            ReturnSuccess,
            ReturnFail,
            BombStart,
            BombAim,
            BombThrow,
            FoodEat,
            BladeOil,
            DrinkPotionOneHandTorch,
            DrinkPotionOneHand,
            DrinkPotionGreatsword,
            DrinkPotion,
            ChestLoop,
            ChestExit,
            ChestGrab,
            ChestOpen,
            Pickup,
            ChopTree,
            MineOre,
            DigSpot,
            WhisperInteract,
            Edge0_5m,
            EdgeGreatsword1m,
            Edge1m,
            Edge2m,
            LadderSlowDown,
            LadderSlideEnter,
            LadderSlideToIdleR,
            LadderSlideToIdleL,
            LadderOnTopRight,
            LadderOnTopLeft,
            LadderOnBottom,
            LadderOffTop,
            LadderOffBottom,
            LadderIdleR,
            LadderIdleL,
            LadderSlide,
            LadderKick,
            LadderUp,
            Count
        }

        private readonly struct MotionState
        {
            internal MotionState(int hash, float length, int layer)
            {
                Hash = hash;
                Length = length;
                Layer = layer;
            }

            internal int Hash { get; }

            internal float Length { get; }

            internal int Layer { get; }
        }
    }
}
