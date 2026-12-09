using System;
using System.Collections.Generic;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Combat.Actions;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Interaction;
using Game.Items;
using Game.World;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class CharacterSimulationManager : MonoBehaviour
    {
        private const int CharacterLayer = 10;

        private static CharacterSimulationManager _collisionOwner;

        [Header("场景战斗配置与初始角色")]
        [SerializeField] private CombatConfig _config;

        [SerializeField] private Character[] _initialCharacters = Array.Empty<Character>();

        [SerializeField] private bool _manualDrive;

        private Character[] _characters;

        private FrameState[] _states;

        private Dictionary<int, CharacterHurtboxComponent> _hurtboxes;

        private CombatConfig _allocatedConfig;

        private Character[] _registrations;

        private int _registrationCount;

        private Character[] _suspended;

        private int _suspendedCount;

        private bool _shutdownPending;

        private int _count;

        private bool _oldCollision;

        private bool _running;

        private bool _atBoundary;

        public bool ManualDrive
        {
            get => _manualDrive;
            set => _manualDrive = value;
        }

        internal ReadOnlySpan<Character> ActiveCharacters => new ReadOnlySpan<Character>(_characters, 0, _count);

        internal DamageSystem Damage { get; private set; }

        internal Stage4World World { get; private set; }

        internal CombatConfig Config => _config;

        internal int HurtboxMask { get; private set; }

        internal int SyncCount { get; private set; }

        internal ulong FrameNumber { get; private set; }

        private void OnEnable()
        {
            if (_collisionOwner != null && _collisionOwner != this)
            {
                Debug.LogError("角色碰撞层已有活动的场景调度器。", this);
                enabled = false;
                return;
            }

            _collisionOwner = this;
            _oldCollision = Physics.GetIgnoreLayerCollision(CharacterLayer, CharacterLayer);
            Physics.IgnoreLayerCollision(CharacterLayer, CharacterLayer, true);
            if (_config != null)
            {
                Configure(_config);
                for (int i = 0; i < _suspendedCount; i++)
                {
                    Character character = _suspended[i];
                    _suspended[i] = null;
                    if (character != null && character.isActiveAndEnabled)
                    {
                        Register(character);
                    }
                }

                _suspendedCount = 0;
                foreach (Character character in _initialCharacters)
                {
                    Register(character);
                }
            }
        }

        private void OnDisable()
        {
            if (_running)
            {
                _shutdownPending = true;
                return;
            }

            ReleaseOwnership();
        }

        private void Update()
        {
            if (!_manualDrive)
            {
                float rawDt = Time.deltaTime;
                SimulateFrame(rawDt);
            }
        }

        internal void Configure(CombatConfig config)
        {
            if (Damage != null && _allocatedConfig == config)
            {
                return;
            }

            if (_count != 0 || config == null || !config.IsValid())
            {
                throw new InvalidOperationException("场景战斗配置无效，或正在管理角色。");
            }

            _config = _allocatedConfig = config;
            _registrations = new Character[config.MaxCharacters];
            _suspended = new Character[config.MaxCharacters];
            _suspendedCount = _registrationCount = 0;
            HurtboxMask = config.HurtboxMask;
            _characters = new Character[config.MaxCharacters];
            _states = new FrameState[config.MaxCharacters];
            _hurtboxes = new Dictionary<int, CharacterHurtboxComponent>(config.MaxCharacters * config.MaxHurtboxesPerCharacter);
            Damage = new DamageSystem(config);
        }

        internal void ConfigureStage4(Stage4World world)
        {
            if (World == world)
            {
                return;
            }

            if (World != null)
            {
                foreach (Character character in ActiveCharacters)
                {
                    character.Actions?.CancelStage4ForWorldShutdown();
                }

                World.Bind(null);
            }

            World = world;
            World?.Bind(this);
        }

        public bool Register(Character character)
        {
            if (character == null || !isActiveAndEnabled || _config == null)
            {
                return false;
            }

            Configure(_config);
            if (_running && !_atBoundary)
            {
                return QueueRegistration(character);
            }

            if (character.Simulation == this)
            {
                return true;
            }

            if (character.Simulation != null || _count == _characters.Length || character.StableId <= 0)
            {
                return false;
            }

            character.InitializeComponents();
            int index = 0;
            while (index < _count && _characters[index].StableId < character.StableId)
            {
                index++;
            }

            if (!character.IsInitialized || (index < _count && _characters[index].StableId == character.StableId)
                || (character.Combat != null && !CanRegisterBody(character.Combat)))
            {
                return false;
            }

            Array.Copy(_characters, index, _characters, index + 1, _count - index);
            Array.Copy(_states, index, _states, index + 1, _count - index);
            _characters[index] = character;
            _states[index] = new FrameState { PreviousDrive = character.UseInternalUpdate };
            _count++;
            character.UseInternalUpdate = false;
            character.Simulation = this;
            if (character.Combat != null)
            {
                foreach (CharacterHurtboxComponent body in character.Combat.Hurtboxes)
                {
                    _hurtboxes.Add(body.Receiver.GetInstanceID(), body);
                }

                BindTargets(character, true);
            }

            return true;
        }

        public void Unregister(Character character)
        {
            if (World != null && character != null && character.Simulation == this)
            {
                character.Actions?.CancelStage4ForWorldShutdown();
                World.Projectiles.ReleaseOwner(character, character.LifeGeneration);
            }

            int i = IndexOf(character);
            if (i < 0)
            {
                RemoveQueued(character, _registrations, ref _registrationCount);
                RemoveQueued(character, _suspended, ref _suspendedCount);
                return;
            }

            if (_running)
            {
                _states[i].Remove = true;
                return;
            }

            RemoveAt(i);
        }

        internal bool TryGetHurtbox(int colliderInstanceId, out CharacterHurtboxComponent hurtbox)
        {
            return _hurtboxes.TryGetValue(colliderInstanceId, out hurtbox);
        }

        internal void SimulateFrame(float rawDt)
        {
            if (_running || !isActiveAndEnabled || Damage == null || !(rawDt > 0f) || !float.IsFinite(rawDt))
            {
                return;
            }

            _running = true;
            try
            {
                FrameNumber++;
                CommitBoundary(rawDt);
                Damage.BeginFrame(FrameNumber);
                if (World != null && World.Paused)
                {
                    for (int i = 0; i < _count; i++)
                    {
                        _characters[i].TickControlAndAction(0f, 0f);
                        _characters[i].TickPresentation(0f, 0f);
                    }

                    return;
                }

                World?.AdvanceInteractions(rawDt);
                for (int i = 0; i < _count; i++)
                {
                    _states[i].Start = _characters[i].Motor.FootPosition;
                    _states[i].Dt = _characters[i].AdvanceLocalTime(rawDt);
                    _states[i].Scale = _characters[i].LocalTimeScale;
                }

                for (int i = 0; i < _count; i++)
                {
                    _characters[i].TickControlAndAction(rawDt, _states[i].Dt);
                }

                World?.AdvanceProjectiles(rawDt);
                for (int i = 0; i < _count; i++)
                {
                    Character c = _characters[i];
                    if (c.Combat != null)
                    {
                        _states[i].Defense = c.Combat.CaptureDefense();
                    }
                }

                Damage.FlushQueue();
                World?.CommitResourceImpacts();
                CaptureSeparation();
                for (int i = 0; i < _count; i++)
                {
                    Character character = _characters[i];
                    character.Motor.PreparePlatformMotion(World, rawDt);
                    character.TickLocomotionAndResources(_states[i].Dt);
                }

                for (int i = 0; i < _count; i++)
                {
                    _characters[i].TickPresentation(_states[i].Dt, _states[i].Scale);
                }
            }
            finally
            {
                _atBoundary = false;
                _running = false;
                if (_shutdownPending)
                {
                    _shutdownPending = false;
                    ReleaseOwnership();
                }
            }
        }

        internal Vector3 StartFoot(Character character) => _states[IndexOf(character)].Start;

        internal float StepSeconds(Character character) => _states[IndexOf(character)].Dt;

        internal DefenseSnapshot Defense(Character character) => _states[IndexOf(character)].Defense;

        internal void SynchronizePoseChanges()
        {
            if (!_running && !_atBoundary)
            {
                SyncPhysics();
            }
        }

        internal void CommitQueuedPoseChanges()
        {
            if (!_running && !_atBoundary)
            {
                CommitBoundary();
            }
        }

        internal void QueueReset(Character character)
        {
            _states[IndexOf(character)].Reset = true;
        }

        internal void QueueTeleport(Character character, Vector3 position) => QueueTeleport(character, position, 0);

        internal void QueueStationVisit(Character character, Transform spawn)
        {
            QueueTeleport(character, character.Motor.RootPositionAtFoot(spawn.position), 0, spawn.rotation);
        }

        internal bool ExchangeTrainingIds(Character first, Character second)
        {
            if (_running || first == second || first.Simulation != this || second.Simulation != this
                || first.Controller is not TrainingDummyController || second.Controller is not TrainingDummyController)
            {
                return false;
            }

            Unregister(first);
            Unregister(second);
            first.ExchangeStableId(second);
            if (!Register(first) || !Register(second))
            {
                throw new InvalidOperationException("无法重新注册交换编号的训练靶。");
            }

            return true;
        }

        internal bool QueueReturnTeleport(Character character, Vector3 destination, ulong executionId)
        {
            return character.IsAlive && character.Actions.CanPreserveReturn(executionId)
                && QueueStage4Travel(character, destination, executionId);
        }

        internal bool QueueRespawn(Character character, Vector3 destination)
        {
            return character.Interaction != null && character.Interaction.CanRespawn && QueueStage4Travel(character, destination, 0);
        }

        internal bool DeferReset(Character character)
        {
            if (_running && !_atBoundary)
            {
                QueueReset(character);
                return true;
            }

            return false;
        }

        internal bool DeferTeleport(Character character, Vector3 position) => DeferTeleport(character, position, 0);

        internal bool DeferTeleport(Character character, Vector3 position, ulong preserveReturnExecutionId)
        {
            if (_running && !_atBoundary)
            {
                QueueTeleport(character, position, preserveReturnExecutionId);
                return true;
            }

            return false;
        }

        internal Vector3 Separation(Character character)
        {
            int index = IndexOf(character);
            ref FrameState self = ref _states[index];
            if (!self.Alive || self.Pass || self.Dt <= 0f)
            {
                return Vector3.zero;
            }

            Vector3 sum = Vector3.zero;
            for (int i = 0; i < _count; i++)
            {
                ref FrameState other = ref _states[i];
                if (i == index || other.Pass || other.Dt <= 0f || other.Body.y >= self.Top || self.Body.y >= other.Top)
                {
                    continue;
                }

                Vector3 away = self.Body - other.Body;
                away.y = 0f;
                float distance = away.magnitude;
                float radii = self.Radius + other.Radius;
                float overlap = radii - distance;
                if (overlap > 0f)
                {
                    Vector3 direction = distance > 0f ? away / distance : (index < i ? Vector3.left : Vector3.right);
                    float travel = Mathf.Min(_config.MaxSeparationSpeed * (overlap / radii) * self.Dt, overlap * 0.5f);
                    sum += direction * travel;
                }
            }

            return Vector3.ClampMagnitude(sum, _config.MaxSeparationSpeed * self.Dt);
        }

        private void ReleaseOwnership()
        {
            if (_count > 0)
            {
                Array.Copy(_characters, _suspended, _count);
                _suspendedCount = _count;
            }

            if (_registrationCount > 0)
            {
                Array.Clear(_registrations, 0, _registrationCount);
                _registrationCount = 0;
            }

            for (int i = _count - 1; i >= 0; i--)
            {
                RemoveAt(i);
            }

            Damage?.Clear();
            World?.Projectiles.Reset();
            if (_collisionOwner == this)
            {
                Physics.IgnoreLayerCollision(CharacterLayer, CharacterLayer, _oldCollision);
                _collisionOwner = null;
            }
        }

        private void CaptureSeparation()
        {
            for (int i = 0; i < _count; i++)
            {
                Character c = _characters[i];
                ref FrameState state = ref _states[i];
                state.Body = c.Motor.FootPosition;
                state.Top = state.Body.y + c.Movement.Config.Height;
                state.Radius = c.Combat != null ? c.Combat.Radius : _config.SeparationRadius;
                state.Alive = c.IsAlive;
                state.Pass = c.Combat == null || (!c.IsAlive && _config.PassCorpses)
                    || (_config.PassInvincibleDodges && c.Actions != null && c.Actions.ActiveAction is Game.Characters.Movement.DodgeAction
                    && c.Actions.IsInvincible);
            }
        }

        private void CommitBoundary(float rawDt = 0f)
        {
            _atBoundary = true;
            for (int i = _count - 1; i >= 0; i--)
            {
                if (_states[i].Remove)
                {
                    RemoveAt(i);
                }
            }

            for (int i = 0; i < _registrationCount; i++)
            {
                Character character = _registrations[i];
                _registrations[i] = null;
                Register(character);
            }

            _registrationCount = 0;
            for (int i = 0; i < _count; i++)
            {
                ref FrameState state = ref _states[i];
                if (state.Reset)
                {
                    state.Reset = false;
                    _characters[i].ResetCharacter();
                }

                if (state.Teleport)
                {
                    state.Teleport = false;
                    Character character = _characters[i];
                    character.Motor.Teleport(state.Destination, state.PreserveReturnExecutionId);
                    if (state.Facing is Quaternion facing)
                    {
                        character.Movement.ClearAutonomousMotion();
                        character.Rotation.ApplyTeleportRotation(facing);
                    }
                }
            }

            if (World != null && !World.Paused)
            {
                for (int i = 0; i < _count; i++)
                {
                    BoundaryTravel travel = _states[i].Travel;
                    if (travel.Generation != 0)
                    {
                        _states[i].Travel = default;
                        CommitStage4Travel(_characters[i], in travel);
                    }
                }

                if (rawDt > 0f)
                {
                    World.AdvancePlatforms(rawDt);
                }
            }

            _atBoundary = false;
            SyncPhysics();
        }

        private void QueueTeleport(Character character, Vector3 position, ulong preserveReturnExecutionId, Quaternion? facing = null)
        {
            ref FrameState state = ref _states[IndexOf(character)];
            state.Teleport = true;
            state.Destination = position;
            state.PreserveReturnExecutionId = preserveReturnExecutionId;
            state.Facing = facing;
        }

        private bool QueueStage4Travel(Character character, Vector3 destination, ulong executionId)
        {
            int index = IndexOf(character);
            InteractableComponent whisper = character.Interaction?.RegisteredWhisper;
            if (index < 0 || World == null || _states[index].Remove || whisper == null || _states[index].Travel.Generation != 0)
            {
                return false;
            }

            _states[index].Travel = new BoundaryTravel(whisper, destination, character.LifeGeneration, executionId);
            return true;
        }

        private static void CommitStage4Travel(Character character, in BoundaryTravel travel)
        {
            if (character.LifeGeneration != travel.Generation)
            {
                return;
            }

            bool respawn = travel.ExecutionId == 0;
            if (respawn ? !character.Interaction.CanRespawn
                : !character.IsAlive || !character.Actions.CanPreserveReturn(travel.ExecutionId))
            {
                return;
            }

            CastRuneAction rune = character.Actions.ActiveAction as CastRuneAction;
            if (!character.Interaction.IsRegistered(travel.Whisper))
            {
                rune?.FailReturn(Stage4Feedback.Reason.NoWhisperRegistered);
                return;
            }

            if (!travel.Whisper.TryGetSafeSpawnPose(character, out Pose spawn) || spawn.position != travel.Destination)
            {
                if (respawn)
                {
                    character.Actions.ReportStage4Feedback(Stage4Feedback.Reason.BlockedDestination, ItemId.None);
                }
                else
                {
                    rune.FailReturn(Stage4Feedback.Reason.BlockedDestination);
                }

                return;
            }

            if (respawn)
            {
                character.ResetCharacterAtSpawn(in spawn);
                return;
            }

            character.Motor.Teleport(character.Motor.RootPositionAtFoot(spawn.position), travel.ExecutionId);
            character.Rotation.ApplyTeleportRotation(spawn.rotation);
            rune.NotifyReturnCommitted(travel.ExecutionId);
        }

        private bool QueueRegistration(Character character)
        {
            int present = IndexOf(character);
            if (present >= 0)
            {
                _states[present].Remove = false;
                return true;
            }

            int reserved = _registrationCount;
            for (int i = 0; i < _count; i++)
            {
                if (!_states[i].Remove)
                {
                    reserved++;
                    if (_characters[i].StableId == character.StableId)
                    {
                        return false;
                    }
                }
            }

            for (int i = 0; i < _registrationCount; i++)
            {
                if (_registrations[i].StableId == character.StableId)
                {
                    return _registrations[i] == character;
                }
            }

            if (reserved >= _characters.Length || character.Simulation != null || character.StableId <= 0)
            {
                return false;
            }

            _registrations[_registrationCount++] = character;
            return true;
        }

        private static void RemoveQueued(Character character, Character[] entries, ref int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (entries[i] == character)
                {
                    entries[i] = entries[--count];
                    entries[count] = null;
                    return;
                }
            }
        }

        private void SyncPhysics()
        {
            Physics.SyncTransforms();
            SyncCount++;
        }

        private bool CanRegisterBody(CharacterCombatComponent combat)
        {
            if (combat.Config != _config || combat.Owner.gameObject.layer != CharacterLayer || HurtboxMask == 0 || combat.Hurtboxes.Length > _config.MaxHurtboxesPerCharacter)
            {
                return false;
            }

            foreach (CharacterHurtboxComponent body in combat.Hurtboxes)
            {
                if (body.Owner != combat.Owner || (HurtboxMask & (1 << body.gameObject.layer)) == 0 || _hurtboxes.ContainsKey(body.Receiver.GetInstanceID()))
                {
                    return false;
                }
            }

            return true;
        }

        private void BindTargets(Character character, bool add)
        {
            for (int i = 0; i < _count; i++)
            {
                Character other = _characters[i];
                if (other == character || other.Combat == null || !other.Combat.IsHostile(character))
                {
                    continue;
                }

                if (add)
                {
                    character.Targeting?.RegisterTarget(other.Combat.Marker);
                    other.Targeting?.RegisterTarget(character.Combat.Marker);
                }
                else
                {
                    character.Targeting?.UnregisterTarget(other.Combat.Marker);
                    other.Targeting?.UnregisterTarget(character.Combat.Marker);
                }
            }
        }

        private void RemoveAt(int index)
        {
            Character character = _characters[index];
            if (character.Combat != null)
            {
                BindTargets(character, false);
                foreach (int id in character.Combat.ColliderIds)
                {
                    _hurtboxes.Remove(id);
                }
            }

            if (World != null)
            {
                character.Actions?.CancelStage4ForWorldShutdown();
                World.Projectiles.ReleaseOwner(character, character.LifeGeneration);
            }

            character.Simulation = null;
            character.UseInternalUpdate = _states[index].PreviousDrive;
            int remaining = --_count - index;
            Array.Copy(_characters, index + 1, _characters, index, remaining);
            Array.Copy(_states, index + 1, _states, index, remaining);
            _characters[_count] = null;
            _states[_count] = default;
        }

        private int IndexOf(Character character)
        {
            for (int i = 0; i < _count; i++)
            {
                if (ReferenceEquals(_characters[i], character))
                {
                    return i;
                }
            }

            return -1;
        }

        private struct FrameState
        {
            internal bool PreviousDrive;

            internal bool Reset;

            internal bool Teleport;

            internal bool Remove;

            internal Vector3 Destination;

            internal ulong PreserveReturnExecutionId;

            internal Quaternion? Facing;

            internal BoundaryTravel Travel;

            internal Vector3 Start;

            internal float Dt;

            internal float Scale;

            internal DefenseSnapshot Defense;

            internal Vector3 Body;

            internal float Top;

            internal float Radius;

            internal bool Alive;

            internal bool Pass;
        }

        private readonly struct BoundaryTravel
        {
            internal BoundaryTravel(InteractableComponent whisper, Vector3 destination, uint generation, ulong executionId)
            {
                Whisper = whisper;
                Destination = destination;
                Generation = generation;
                ExecutionId = executionId;
            }

            internal InteractableComponent Whisper { get; }

            internal Vector3 Destination { get; }

            internal uint Generation { get; }

            internal ulong ExecutionId { get; }
        }
    }
}
