using System;
using System.Collections.Generic;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Movement;
using Game.Items;
using Game.World;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage4World : MonoBehaviour
    {
        public const int ArrowCapacity = 48;

        public const int BombCapacity = 16;

        internal const int InteractionCapacity = 64;

        internal const int PickupCapacity = 32;

        internal const int ResourceImpactCapacity = 128;

        internal const int PlatformCapacity = 16;

        [Header("场景调度")]
        [SerializeField] private CharacterSimulationManager _simulation;

        [SerializeField] private Stage4WhiteboxStation _focusStation;

        [SerializeField] private Stage4VisualShowcase _showcase;

        [SerializeField] private InteractableComponent[] _pickups = Array.Empty<InteractableComponent>();

        private readonly Dictionary<int, InteractableComponent> _byCollider =
            new Dictionary<int, InteractableComponent>(InteractionCapacity);

        private readonly Dictionary<int, InteractableComponent> _byStableId =
            new Dictionary<int, InteractableComponent>(InteractionCapacity);

        private readonly RaycastHit[] _interactionSight = new RaycastHit[InteractionCapacity];

        private readonly ResourceImpactRequest[] _resourceImpacts = new ResourceImpactRequest[ResourceImpactCapacity];

        private readonly MovingPlatformComponent[] _platforms = new MovingPlatformComponent[PlatformCapacity];

        private readonly LadderComponent[] _ladders = new LadderComponent[InteractionCapacity];

        private int _platformCount;

        private int _ladderCount;

        private ResourceHistory[] _resourceHistory;

        private ResourceKey[] _resourceKeys;

        private int _resourceImpactCount;

        internal CharacterSimulationManager Simulation { get; private set; }

        internal ProjectileSystem Projectiles { get; private set; }

        internal bool Paused { get; private set; }

        public bool PlatformsPaused { get; private set; }

        internal int PlatformOverflowCount { get; private set; }

        internal double InteractionClock { get; private set; }

        internal int InteractionMask { get; private set; }

        internal int InteractionOverflowCount { get; private set; }

        internal int ResourceOverflowCount { get; private set; }

        internal int PickupOverflowCount { get; private set; }

        internal int ResourceCommitCount { get; private set; }

        internal Stage4WhiteboxStation FocusStation => _focusStation;

        internal Stage4VisualShowcase Showcase => _showcase;

        private void OnEnable()
        {
            if (_simulation != null)
            {
                _simulation.ConfigureStage4(this);
            }
        }

        private void OnDisable()
        {
            if (Simulation != null && Simulation.World == this)
            {
                Simulation.ConfigureStage4(null);
            }
        }

        public void SetPaused(bool paused) => Paused = paused;

        public void SetPlatformsPaused(bool paused) => PlatformsPaused = paused;

        internal void Bind(CharacterSimulationManager simulation)
        {
            if (Simulation != simulation)
            {
                _showcase?.StopShowcase();
                Projectiles?.Reset();
                Simulation = simulation;
                ClearResourceImpacts();
            }

            Projectiles ??= new ProjectileSystem(this, ArrowCapacity, BombCapacity);
            InteractionMask = LayerMask.GetMask("Stage4Interactable");
            if (simulation != null && _resourceHistory?.Length != simulation.Config.MaxCharacters)
            {
                int capacity = simulation.Config.MaxCharacters;
                _resourceHistory = new ResourceHistory[capacity];
                _resourceKeys = new ResourceKey[capacity * ResourceImpactCapacity];
            }
        }

        internal void AdvanceProjectiles(float rawDt)
        {
            if (!Paused)
            {
                Projectiles.Tick(rawDt);
            }
        }

        internal void AdvanceInteractions(float rawDt)
        {
            InteractionClock += rawDt;
            _showcase?.TickShowcase(rawDt);
        }

        internal void AdvancePlatforms(float rawDt)
        {
            float dt = Paused || PlatformsPaused ? 0f : rawDt;
            for (int i = 0; i < _platformCount; i++)
            {
                _platforms[i].Advance(dt);
            }
        }

        internal bool TryGetPlatform(int colliderId, out MovingPlatformComponent platform)
        {
            for (int i = 0; i < _platformCount; i++)
            {
                if (_platforms[i].ColliderId == colliderId && _platforms[i].isActiveAndEnabled)
                {
                    platform = _platforms[i];
                    return true;
                }
            }

            platform = null;
            return false;
        }

        internal void RegisterPlatform(MovingPlatformComponent platform)
        {
            if (!CanRegisterPlatform(platform))
            {
                return;
            }

            int index = _platformCount;
            // 有向父子关系以 Transform 层级为准，平级保持注册顺序。
            for (int i = 0; i < _platformCount; i++)
            {
                if (_platforms[i].transform.IsChildOf(platform.transform))
                {
                    index = i;
                    break;
                }
            }

            Array.Copy(_platforms, index, _platforms, index + 1, _platformCount - index);
            _platforms[index] = platform;
            _platformCount++;
        }

        internal void UnregisterPlatform(MovingPlatformComponent platform)
        {
            RemoveRegistered(_platforms, ref _platformCount, platform);
        }

        internal bool TryPlanLadder(Character actor, bool kick, out ClimbPlan plan)
        {
            plan = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < _ladderCount; i++)
            {
                LadderComponent ladder = _ladders[i];
                if (!ladder.TryPlan(actor, kick, out ClimbPlan candidate))
                {
                    continue;
                }

                Vector3 anchor = candidate.EntryState == LadderState.GetOnBottom ? ladder.Bottom : ladder.Top;
                float distance = (anchor - candidate.StartFoot).sqrMagnitude;
                if (distance < best || (distance == best && ladder.StableId < plan.Ladder.StableId))
                {
                    best = distance;
                    plan = candidate;
                }
            }

            return plan.Ladder != null;
        }

        internal void RegisterLadder(LadderComponent ladder)
        {
            if (ladder.StableId <= 0 || ladder.gameObject.scene != gameObject.scene)
            {
                return;
            }

            for (int i = 0; i < _ladderCount; i++)
            {
                if (_ladders[i].StableId == ladder.StableId)
                {
                    return;
                }
            }

            if (_ladderCount == _ladders.Length)
            {
                RecordInteractionOverflow();
                return;
            }

            _ladders[_ladderCount++] = ladder;
        }

        internal void UnregisterLadder(LadderComponent ladder)
        {
            RemoveRegistered(_ladders, ref _ladderCount, ladder);
        }

        internal bool TryGetInteractable(int colliderId, out InteractableComponent target)
        {
            return _byCollider.TryGetValue(colliderId, out target);
        }

        internal bool HasInteractable(InteractableComponent target)
        {
            return _byStableId.TryGetValue(target.StableId, out InteractableComponent found) && found == target;
        }

        internal void RegisterInteractable(InteractableComponent target, int colliderId)
        {
            if (target.StableId <= 0 || target.gameObject.scene != gameObject.scene || _byStableId.ContainsKey(target.StableId))
            {
                return;
            }

            if (_byStableId.Count >= InteractionCapacity)
            {
                RecordInteractionOverflow();
                return;
            }

            _byStableId.Add(target.StableId, target);
            _byCollider.Add(colliderId, target);
        }

        internal void UnregisterInteractable(InteractableComponent target, int colliderId)
        {
            if (_byCollider.Remove(colliderId))
            {
                _byStableId.Remove(target.StableId);
            }
        }

        internal void RecordInteractionOverflow() => InteractionOverflowCount++;

        internal bool HasInteractionSight(Character actor, InteractableComponent target)
        {
            Vector3 eye = actor.Motor.FootPosition + Vector3.up * 0.90f;
            Vector3 direction = target.Anchor - eye;
            float length = direction.magnitude;
            if (length == 0f)
            {
                return true;
            }

            int count = Physics.RaycastNonAlloc(eye, direction / length, _interactionSight, length,
                Simulation.Config.StaticMask, QueryTriggerInteraction.Ignore);
            if (count == _interactionSight.Length)
            {
                RecordInteractionOverflow();
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _interactionSight[i];
                Transform obstacle = hit.collider.transform;
                if (hit.distance < length && !obstacle.IsChildOf(actor.transform) && !obstacle.IsChildOf(target.transform))
                {
                    return false;
                }
            }

            return true;
        }

        internal bool TryQueueResourceImpact(in ResourceImpactRequest impact)
        {
            if (!IsValidImpact(in impact) || !impact.Actor.IsAlive)
            {
                return false;
            }

            int actorIndex = FindResourceHistory(impact.Actor);
            if (actorIndex < 0)
            {
                ResourceOverflowCount++;
                return false;
            }

            ref ResourceHistory history = ref _resourceHistory[actorIndex];
            if (history.Actor != impact.Actor || history.Generation != impact.ActorGeneration
                || history.ExecutionId < impact.ExecutionId)
            {
                history = new ResourceHistory(impact.Actor, impact.ActorGeneration, impact.ExecutionId);
            }

            if (history.ExecutionId != impact.ExecutionId)
            {
                return false;
            }

            int first = actorIndex * ResourceImpactCapacity;
            var key = new ResourceKey(impact.Target.StableId, impact.Generation, impact.SubDamageId);
            for (int i = 0; i < history.Count; i++)
            {
                if (_resourceKeys[first + i].Matches(in key))
                {
                    return false;
                }
            }

            if (_resourceImpactCount == ResourceImpactCapacity || history.Count == ResourceImpactCapacity)
            {
                ResourceOverflowCount++;
                return false;
            }

            _resourceKeys[first + history.Count++] = key;
            InsertResourceImpact(in impact);
            return true;
        }

        internal void CommitResourceImpacts()
        {
            for (int i = 0; i < _resourceImpactCount; i++)
            {
                ref readonly ResourceImpactRequest impact = ref _resourceImpacts[i];
                if (IsValidImpact(in impact) && impact.Target.TryApplyResourceDamage(in impact))
                {
                    ResourceCommitCount++;
                }
            }

            Array.Clear(_resourceImpacts, 0, _resourceImpactCount);
            _resourceImpactCount = 0;
        }

        internal bool TrySpawnPickup(ItemId item, Vector3 position)
        {
            foreach (InteractableComponent pickup in _pickups)
            {
                if (pickup.PickupItem == ItemId.None && HasInteractable(pickup))
                {
                    pickup.SetPickup(item, position);
                    return true;
                }
            }

            PickupOverflowCount++;
            return false;
        }

        internal int CountPickups()
        {
            int count = 0;
            foreach (InteractableComponent pickup in _pickups)
            {
                if (pickup.PickupItem != ItemId.None)
                {
                    count++;
                }
            }

            return count;
        }

        internal void ResetWorldFixture()
        {
            foreach (InteractableComponent target in _byStableId.Values)
            {
                target.ResetFixture();
            }

            for (int i = 0; i < _ladderCount; i++)
            {
                _ladders[i].ResetFixture();
            }

            for (int i = 0; i < _platformCount; i++)
            {
                _platforms[i].ResetFixture();
            }

            PlatformsPaused = false;
            ClearResourceImpacts();
            InteractionOverflowCount = ResourceOverflowCount = PickupOverflowCount = ResourceCommitCount = 0;
            PlatformOverflowCount = 0;
        }

        private bool CanRegisterPlatform(MovingPlatformComponent platform)
        {
            if (platform.gameObject.scene != gameObject.scene)
            {
                return false;
            }

            for (int i = 0; i < _platformCount; i++)
            {
                if (_platforms[i].StableId == platform.StableId || _platforms[i].ColliderId == platform.ColliderId)
                {
                    return false;
                }
            }

            if (_platformCount == _platforms.Length)
            {
                PlatformOverflowCount++;
                return false;
            }

            return true;
        }

        private static void RemoveRegistered<T>(T[] entries, ref int count, T entry) where T : MonoBehaviour
        {
            int index = Array.IndexOf(entries, entry, 0, count);
            if (index >= 0)
            {
                count--;
                Array.Copy(entries, index + 1, entries, index, count - index);
                entries[count] = null;
            }
        }

        private bool IsValidImpact(in ResourceImpactRequest impact)
        {
            return Simulation != null && impact.Actor != null && impact.Actor.Simulation == Simulation
                && impact.Actor.LifeGeneration == impact.ActorGeneration && impact.ExecutionId != 0
                && impact.Target != null && impact.Target.Kind == InteractionKind.ResourceNode
                && impact.Target.Generation == impact.Generation && impact.Target.ResourceHp > 0f && HasInteractable(impact.Target)
                && impact.RawDamage > 0f && float.IsFinite(impact.RawDamage) && float.IsFinite(impact.SampleTime);
        }

        private int FindResourceHistory(Character actor)
        {
            int available = -1;
            for (int i = 0; i < _resourceHistory.Length; i++)
            {
                Character previous = _resourceHistory[i].Actor;
                if (previous == actor)
                {
                    return i;
                }

                if (available < 0 && (previous == null || previous.Simulation != Simulation))
                {
                    available = i;
                }
            }

            return available;
        }

        private void InsertResourceImpact(in ResourceImpactRequest impact)
        {
            int index = _resourceImpactCount++;
            while (index > 0 && Compare(in impact, in _resourceImpacts[index - 1]) < 0)
            {
                _resourceImpacts[index] = _resourceImpacts[index - 1];
                index--;
            }

            _resourceImpacts[index] = impact;
        }

        private void ClearResourceImpacts()
        {
            Array.Clear(_resourceImpacts, 0, _resourceImpactCount);
            _resourceImpactCount = 0;
            if (_resourceHistory != null)
            {
                Array.Clear(_resourceHistory, 0, _resourceHistory.Length);
            }
        }

        private static int Compare(in ResourceImpactRequest a, in ResourceImpactRequest b)
        {
            int result = a.SampleTime.CompareTo(b.SampleTime);
            if (result == 0)
            {
                result = a.Actor.StableId.CompareTo(b.Actor.StableId);
            }

            if (result == 0)
            {
                result = a.ExecutionId.CompareTo(b.ExecutionId);
            }

            if (result == 0)
            {
                result = a.SubDamageId.CompareTo(b.SubDamageId);
            }

            return result == 0 ? a.Target.StableId.CompareTo(b.Target.StableId) : result;
        }

        private struct ResourceHistory
        {
            internal Character Actor { get; }

            internal uint Generation { get; }

            internal ulong ExecutionId { get; }

            internal int Count { get; set; }

            internal ResourceHistory(Character actor, uint generation, ulong executionId)
            {
                Actor = actor;
                Generation = generation;
                ExecutionId = executionId;
                Count = 0;
            }
        }

        private readonly struct ResourceKey
        {
            private readonly int _nodeId;

            private readonly uint _generation;

            private readonly int _subDamageId;

            internal ResourceKey(int nodeId, uint generation, int subDamageId)
            {
                _nodeId = nodeId;
                _generation = generation;
                _subDamageId = subDamageId;
            }

            internal bool Matches(in ResourceKey other) =>
                _nodeId == other._nodeId && _generation == other._generation && _subDamageId == other._subDamageId;
        }
    }
}
