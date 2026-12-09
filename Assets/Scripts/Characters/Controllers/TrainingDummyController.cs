using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Core;
using Game.Items;
using EdgeKind = Game.Characters.Controllers.CombatInputFrame.EdgeKind;

namespace Game.Characters.Controllers
{
    public sealed class TrainingDummyController : CharacterControllerBase
    {
        [Header("训练招式覆盖")]
        [SerializeField] private AttackDefinition _breakHeavy;

        [SerializeField] private AttackDefinition _unparryable;

        [SerializeField] private AttackDefinition _knockdown;

        private readonly TrainingCommand[] _commands = new TrainingCommand[32];

        private readonly CombatInputFrame.Edge[] _edges = new CombatInputFrame.Edge[32];

        private Character _target;

        private int _count;

        private int _sampled;

        private double _clock;

        private uint _pressId;

        private bool _attackHeld;

        private bool _shieldHeld;

        private int _comboRemaining;

        private ulong _comboSource;

        private bool _continuingCombo;

        public override void ResetComponent()
        {
            ClearPendingInput();
            _clock = 0d;
        }

        internal override void ClearPendingInput()
        {
            base.ClearPendingInput();
            _count = _sampled = _comboRemaining = 0;
            _comboSource = 0;
            _target = null;
            _attackHeld = _shieldHeld = false;
        }

        public void SetTarget(Character target) => _target = target;

        public void Issue(TrainingCommand command)
        {
            if (!Owner.IsAlive || Owner.GameplayPaused)
            {
                return;
            }

            if (_count == _commands.Length)
            {
                throw new InvalidOperationException("训练命令超过单帧输入容量。");
            }

            _commands[_count++] = command;
        }

        public override void Tick(float rawDt, float simDt)
        {
            _clock += rawDt;
            _continuingCombo = PrepareComboPress();
            _sampled = _count;
            EdgeKind all = default;
            for (int i = 0; i < _sampled; i++)
            {
                EdgeKind kind = ObserveCommand(_commands[i]);
                all |= kind;
                _edges[i] = new CombatInputFrame.Edge(kind, _pressId, _clock, i);
            }

            var combat = new CombatInputFrame(_pressId, _attackHeld, _shieldHeld, _shieldHeld, false, all, _edges.AsSpan(0, _sampled));
            CurrentInput = new CharacterControlInput(Vector2.zero, false, false, false, false, false, false, false,
                false, Vector2.zero, 0, _clock, 0d, 0f, 0, combat);
            WorldMoveDirection = Vector3.zero;
            Owner.Movement.SetMoveIntent(Vector3.zero, 0f, false, false);
        }

        internal override void PostTargetingTick(float simDt)
        {
            Vector3 direction = _target != null ? _target.Motor.FootPosition - Owner.Motor.FootPosition : Owner.Rotation.Forward;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Owner.Rotation.Forward;
            for (int i = 0; i < _sampled; i++)
            {
                Submit(_commands[i], _edges[i].AttackPressId, direction);
            }

            _count -= _sampled;
            if (_count > 0)
            {
                Array.Copy(_commands, _sampled, _commands, 0, _count);
            }

            _sampled = 0;
        }

        private bool PrepareComboPress()
        {
            if (_comboRemaining == 0 || _count != 0 || Owner.Actions.PendingRequest.HasValue)
            {
                return false;
            }

            if (!(Owner.Actions.ActiveAction is AttackAction attack))
            {
                _comboRemaining = 0;
                return false;
            }

            if (attack.ExecutionId == _comboSource || !attack.CanInterruptByAction(ActionTypeFlags.Melee, attack.Elapsed))
            {
                return false;
            }

            _comboSource = attack.ExecutionId;
            _comboRemaining--;
            _commands[_count++] = TrainingCommand.Light;
            return true;
        }

        private EdgeKind ObserveCommand(TrainingCommand command)
        {
            switch (command)
            {
                case TrainingCommand.RaiseShield:
                    _shieldHeld = true;
                    return EdgeKind.OffhandPressed | EdgeKind.BlockPressed;
                case TrainingCommand.ReleaseShield:
                    _shieldHeld = false;
                    return EdgeKind.OffhandReleased | EdgeKind.BlockReleased;
                case TrainingCommand.Parry:
                    return EdgeKind.ParryPressed;
                default:
                    _attackHeld = command == TrainingCommand.Charge;
                    _pressId = checked(_pressId + 1);
                    return _attackHeld ? EdgeKind.AttackPressed : EdgeKind.AttackPressed | EdgeKind.AttackReleased;
            }
        }

        private void Submit(TrainingCommand command, uint id, Vector3 direction)
        {
            if (command == TrainingCommand.ReleaseShield)
            {
                Owner.Actions.ReleasePendingBlock();
            }
            else if (command == TrainingCommand.RaiseShield || command == TrainingCommand.Parry)
            {
                bool block = command == TrainingCommand.RaiseShield;
                Owner.Actions.TrySubmit(new ActionRequest(block ? ActionRequestKind.Block : ActionRequestKind.Parry,
                    DodgeVariant.None, block ? ActionTypeFlags.Block : ActionTypeFlags.Parry,
                    block ? ActionConfig.BlockPriority : ActionConfig.ParryPriority, direction, _clock, 0));
            }
            else
            {
                AttackDefinition definition = command == TrainingCommand.BreaksBlock ? _breakHeavy
                    : command == TrainingCommand.Unparryable ? _unparryable : command == TrainingCommand.Knockdown ? _knockdown : null;
                if (definition == null && (command == TrainingCommand.BreaksBlock || command == TrainingCommand.Unparryable
                    || command == TrainingCommand.Knockdown))
                {
                    throw new InvalidOperationException("训练命令缺少对应的招式定义。");
                }

                if (!_continuingCombo)
                {
                    _comboRemaining = command == TrainingCommand.Combo ? 2 : 0;
                    _comboSource = 0;
                }
                Owner.Actions.SubmitAttack(false, id, _clock, direction, _target, definition, command == TrainingCommand.BreaksBlock);
            }
        }

        public enum TrainingCommand
        {
            Light,
            Charge,
            BreaksBlock,
            Unparryable,
            Combo,
            Knockdown,
            RaiseShield,
            ReleaseShield,
            Parry
        }
    }
}
