using System;
using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Core;
using Game.Items;

namespace Game.World
{
    internal sealed class ProjectileSystem
    {
        private const double MaximumStep = 1d / 120d;

        private const int QueryCapacity = 128;

        private const float BombRadius = 0.12f;

        private const float BombLifetime = 3f;

        private const float BombGravity = 40f;

        private const float BlastRadius = 2f;

        private const float MuzzleHeight = 1.35f;

        private const float MuzzleOffset = 0.35f;

        private const float SurfaceOffset = 0.001f;

        private static readonly RpgStrikeSnapshot BombStrike = new RpgStrikeSnapshot(ItemId.ConcussiveBomb,
            DamageSchool.Physical, DamageDelivery.Explosion, DamageFlags.SpecialAttack, 0f, 1f, 1f, 1f, 0f, 1f);

        private readonly Stage4World _world;

        private readonly int _arrowCapacity;

        private readonly Slot[] _slots;

        private readonly RaycastHit[] _hits = new RaycastHit[QueryCapacity];

        private readonly Collider[] _overlaps = new Collider[QueryCapacity];

        private uint _nextToken;

        internal event Action Changed;

        internal int LaunchCount { get; private set; }

        internal int ExplosionCount { get; private set; }

        internal Vector3 LastExplosionCenter { get; private set; }

        internal int QueryOverflowCount { get; private set; }

        internal int ArrowOverflowCount { get; private set; }

        internal int BombOverflowCount { get; private set; }

        internal ProjectileLaunch LastLaunch { get; private set; }

        internal DamageRequest LastImpact { get; private set; }

        internal ProjectileSystem(Stage4World world, int arrowCapacity, int bombCapacity)
        {
            _world = world;
            _arrowCapacity = arrowCapacity;
            _slots = new Slot[arrowCapacity + bombCapacity];
        }

        internal bool HasCapacity(ProjectileKind kind)
        {
            return FindFreeSlot(kind) >= 0;
        }

        internal bool TryGetFlight(ProjectileKind kind, Character owner, out Pose pose)
        {
            GetPartition(kind, out int start, out int end);
            for (int i = start; i < end; i++)
            {
                ref readonly Slot slot = ref _slots[i];
                if (slot.Flying && slot.Lease.Owner == owner)
                {
                    Vector3 velocity = slot.Launch.InitialVelocity + Vector3.down * (slot.Launch.Gravity * (float)slot.Age);
                    pose = new Pose(Evaluate(in slot.Launch, slot.Age), Quaternion.LookRotation(velocity));
                    return true;
                }
            }

            pose = default;
            return false;
        }

        internal int Count(ProjectileKind kind, bool flyingOnly = false)
        {
            GetPartition(kind, out int start, out int end);
            int count = 0;
            for (int index = start; index < end; index++)
            {
                ref readonly Slot slot = ref _slots[index];
                if (slot.Lease.Token != 0 && (!flyingOnly || slot.Flying))
                {
                    count++;
                }
            }

            return count;
        }

        internal bool TryReserve(ProjectileKind kind, Character owner, uint generation, ulong executionId,
            out ProjectileLease lease)
        {
            lease = default;
            if (_world.Simulation == null || owner == null || !owner.IsAlive || owner.LifeGeneration != generation
                || owner.Simulation != _world.Simulation || executionId == 0)
            {
                return false;
            }

            int index = FindFreeSlot(kind);
            if (index < 0)
            {
                if (kind == ProjectileKind.Arrow)
                {
                    ArrowOverflowCount++;
                }
                else
                {
                    BombOverflowCount++;
                }

                return false;
            }

            uint token = checked(++_nextToken);
            lease = new ProjectileLease(kind, index, token, owner, generation, executionId);
            _slots[index].Lease = lease;
            return true;
        }

        internal bool CanLaunch(in ProjectileLease lease)
        {
            return Matches(in lease) && !_slots[lease.Slot].Flying
                && lease.Owner.IsAlive && lease.Owner.LifeGeneration == lease.Generation
                && lease.Owner.Simulation == _world.Simulation;
        }

        internal bool TryLaunch(in ProjectileLease lease, in ProjectileLaunch launch, bool publish = true)
        {
            if (!CanLaunch(in lease) || !float.IsFinite(launch.Position.sqrMagnitude)
                || !(launch.InitialVelocity.sqrMagnitude > 0f) || !float.IsFinite(launch.InitialVelocity.sqrMagnitude)
                || !(launch.Radius > 0f) || !(launch.Lifetime > 0f))
            {
                return false;
            }

            ref Slot slot = ref _slots[lease.Slot];
            slot.Flying = true;
            slot.Launch = launch;
            slot.FrameOffset = Mathf.Max(0f, launch.FrameOffset);
            LastLaunch = launch;
            LaunchCount++;
            if (launch.Obstructed)
            {
                slot = default;
            }

            if (publish)
            {
                PublishCurrent();
            }

            return true;
        }

        internal bool TryLaunchBomb(in ProjectileLease lease, Vector3 direction, float frameOffset)
        {
            if (lease.Kind != ProjectileKind.Bomb || !CanLaunch(in lease))
            {
                return false;
            }

            Vector3 chest = _world.Simulation.StartFoot(lease.Owner) + Vector3.up * MuzzleHeight;
            if (!TryFindMuzzleContact(lease.Owner, chest, direction, out Contact muzzle))
            {
                return false;
            }

            var launch = new ProjectileLaunch(chest + direction * MuzzleOffset, (direction + Vector3.up).normalized * 20f,
                BombRadius, BombLifetime, BombGravity, frameOffset, in BombStrike, 25f, 3f, true);
            if (!TryLaunch(in lease, in launch, false))
            {
                return false;
            }

            _slots[lease.Slot].MuzzleContact = muzzle;
            return true;
        }

        internal void Release(in ProjectileLease lease)
        {
            if (Matches(in lease) && !_slots[lease.Slot].Flying)
            {
                _slots[lease.Slot] = default;
            }
        }

        internal void Tick(float rawDt)
        {
            bool changed = false;
            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (!slot.Flying)
                {
                    continue;
                }

                ProjectileLease lease = slot.Lease;
                if (lease.Owner == null || lease.Owner.LifeGeneration != lease.Generation
                    || lease.Owner.Simulation != _world.Simulation || !StepProjectile(ref slot, rawDt))
                {
                    slot = default;
                    changed = true;
                }
            }

            if (changed)
            {
                PublishCurrent();
            }
        }

        internal void ReleaseOwner(Character owner, uint generation)
        {
            bool changed = false;
            for (int index = 0; index < _slots.Length; index++)
            {
                ref Slot slot = ref _slots[index];
                if (slot.Lease.Owner == owner && slot.Lease.Generation == generation)
                {
                    changed |= slot.Flying;
                    slot = default;
                }
            }

            if (changed)
            {
                PublishCurrent();
            }
        }

        internal void Reset()
        {
            Array.Clear(_slots, 0, _slots.Length);
            LastLaunch = default;
            LastImpact = default;
            LaunchCount = 0;
            ExplosionCount = 0;
            LastExplosionCenter = default;
            QueryOverflowCount = 0;
            ArrowOverflowCount = BombOverflowCount = 0;
        }

        internal void PublishCurrent() => Changed?.Invoke();

        private int FindFreeSlot(ProjectileKind kind)
        {
            GetPartition(kind, out int start, out int end);
            for (int index = start; index < end; index++)
            {
                if (_slots[index].Lease.Token == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        private void GetPartition(ProjectileKind kind, out int start, out int end)
        {
            start = kind == ProjectileKind.Bomb ? _arrowCapacity : 0;
            end = kind switch
            {
                ProjectileKind.Arrow => _arrowCapacity,
                ProjectileKind.Bomb => _slots.Length,
                _ => 0
            };
        }

        private bool Matches(in ProjectileLease lease)
        {
            if (lease.Token == 0 || (uint)lease.Slot >= _slots.Length)
            {
                return false;
            }

            ref readonly ProjectileLease current = ref _slots[lease.Slot].Lease;
            return current.Token == lease.Token && current.Kind == lease.Kind && current.Owner == lease.Owner
                && current.Generation == lease.Generation && current.ExecutionId == lease.ExecutionId;
        }

        private bool StepProjectile(ref Slot slot, float rawDt)
        {
            float offset = Mathf.Min(rawDt, slot.FrameOffset);
            slot.FrameOffset -= offset;
            if (slot.MuzzleContact.Exists && slot.FrameOffset <= 0f)
            {
                Explode(in slot, slot.MuzzleContact.Point, slot.MuzzleContact.SurfaceNormal, offset);
                return false;
            }

            double start = slot.Age;
            double end = Math.Min(start + ((double)rawDt - offset), slot.Launch.Lifetime);
            while (slot.Age < end)
            {
                double next = Math.Min(slot.Age + MaximumStep, end);
                Vector3 origin = Evaluate(in slot.Launch, slot.Age);
                Vector3 travel = Evaluate(in slot.Launch, next) - origin;
                if (Sweep(in slot, origin, travel, offset + (float)(slot.Age - start), (float)(next - slot.Age)))
                {
                    return false;
                }

                slot.Age = next;
            }

            if (slot.Age < slot.Launch.Lifetime)
            {
                return true;
            }

            if (slot.Lease.Kind == ProjectileKind.Bomb)
            {
                Explode(in slot, Evaluate(in slot.Launch, slot.Age), Vector3.zero, offset + (float)(slot.Age - start));
            }

            return false;
        }

        private bool Sweep(in Slot slot, Vector3 origin, Vector3 travel, float sample, float seconds)
        {
            float length = travel.magnitude;
            if (!(length > 0f))
            {
                return false;
            }

            Vector3 direction = travel / length;
            if (!TrySweep(slot.Lease.Owner, origin, slot.Launch.Radius, direction, length, out Contact hit))
            {
                return true;
            }

            if (!hit.Exists)
            {
                return false;
            }

            float impactTime = sample + seconds * Mathf.Clamp01(hit.Distance / length);
            if (slot.Lease.Kind == ProjectileKind.Bomb)
            {
                Explode(in slot, hit.Point, hit.SurfaceNormal, impactTime);
            }
            else if (hit.Body != null)
            {
                QueueImpact(in slot, hit.Body.Owner, direction, impactTime);
            }

            return true;
        }

        private bool TryFindMuzzleContact(Character source, Vector3 origin, Vector3 direction, out Contact best)
        {
            CharacterSimulationManager simulation = _world.Simulation;
            int staticMask = simulation.Config.StaticMask;
            int count = Physics.OverlapSphereNonAlloc(origin, BombRadius, _overlaps, staticMask | simulation.HurtboxMask,
                QueryTriggerInteraction.Collide);
            best = Contact.None;
            if (count == _overlaps.Length)
            {
                QueryOverflowCount++;
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlaps[i];
                Contact hit = Classify(source, collider, 0f, origin, -direction);
                if (hit.Exists)
                {
                    Contact contact = AtInitialOverlap(in hit, collider, origin);
                    best = Earlier(in best, in contact);
                }
            }

            return best.Exists || TrySweep(source, origin, BombRadius, direction, MuzzleOffset, out best);
        }

        private bool TrySweep(Character source, Vector3 origin, float radius, Vector3 direction, float length, out Contact best)
        {
            CharacterSimulationManager simulation = _world.Simulation;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, _hits, length,
                simulation.Config.StaticMask | simulation.HurtboxMask, QueryTriggerInteraction.Collide);
            best = Contact.None;
            if (count == _hits.Length)
            {
                QueryOverflowCount++;
                return false;
            }

            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _hits[index];
                Vector3 point = hit.distance > 0f ? hit.point : origin;
                Contact contact = Classify(source, hit.collider, hit.distance, point, hit.normal);
                if (contact.Exists)
                {
                    if (hit.distance <= 0f)
                    {
                        contact = AtInitialOverlap(in contact, hit.collider, origin);
                    }

                    best = Earlier(in best, in contact);
                }
            }

            return true;
        }

        private static Contact AtInitialOverlap(in Contact contact, Collider collider, Vector3 origin)
        {
            if (collider is not (BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true }))
            {
                return contact;
            }

            Vector3 point = collider.ClosestPoint(origin);
            Vector3 outward = origin - point;
            return new Contact(0f, contact.StaticId, point,
                contact.Static && outward.sqrMagnitude > 1e-8f ? outward.normalized : contact.SurfaceNormal, contact.Body);
        }

        private Contact Classify(Character source, Collider collider, float distance, Vector3 point, Vector3 normal)
        {
            CharacterSimulationManager simulation = _world.Simulation;
            bool wall = !collider.isTrigger && ((1 << collider.gameObject.layer) & simulation.Config.StaticMask) != 0;
            if (wall)
            {
                return new Contact(distance, collider.GetInstanceID(), point, normal, null);
            }

            if (simulation.TryGetHurtbox(collider.GetInstanceID(), out var body) && body.Owner.IsAlive
                && source.Combat.IsHostile(body.Owner))
            {
                return new Contact(distance, 0, point, Vector3.zero, body);
            }

            return Contact.None;
        }

        private void Explode(in Slot slot, Vector3 center, Vector3 surfaceNormal, float sampleTime)
        {
            ExplosionCount++;
            LastExplosionCenter = center;
            Character source = slot.Lease.Owner;
            CharacterSimulationManager simulation = _world.Simulation;
            Vector3 sightOrigin = center + surfaceNormal * SurfaceOffset;
            foreach (Character target in simulation.ActiveCharacters)
            {
                if (!target.IsAlive || !source.Combat.IsHostile(target))
                {
                    continue;
                }

                Vector3 foot = simulation.StartFoot(target);
                Vector3 anchor = foot + Vector3.up * (0.5f * target.Movement.Config.Height);
                if ((anchor - center).sqrMagnitude > BlastRadius * BlastRadius
                    || Physics.Linecast(sightOrigin, anchor, simulation.Config.StaticMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                Vector3 travel = foot - center;
                travel.y = 0f;
                QueueDamage(in slot, target, travel.normalized, center, foot, sampleTime);
            }
        }

        private void QueueImpact(in Slot slot, Character target, Vector3 direction, float sampleTime)
        {
            Vector3 foot = _world.Simulation.StartFoot(target);
            QueueDamage(in slot, target, direction, foot - direction, foot, sampleTime);
        }

        private void QueueDamage(in Slot slot, Character target, Vector3 direction, Vector3 origin, Vector3 foot, float sampleTime)
        {
            Character source = slot.Lease.Owner;
            ref readonly ProjectileLaunch launch = ref slot.Launch;
            var damage = new DamageRequest(source, target, slot.Lease.Generation, target.LifeGeneration, slot.Lease.ExecutionId,
                0, sampleTime, direction, origin, foot, launch.BaseDamage, 0f, launch.PoiseDamage, 0f, 1f,
                false, false, launch.Knockdown, 0f, launch.Charged,
                DamageRequest.PayloadKind.Primary, -1, launch.Strike);
            if (_world.Simulation.Damage.Enqueue(in damage))
            {
                LastImpact = damage;
            }
        }

        private static Vector3 Evaluate(in ProjectileLaunch launch, double age)
        {
            float t = (float)age;
            return launch.Position + launch.InitialVelocity * t + Vector3.down * (0.5f * launch.Gravity * t * t);
        }

        private static Contact Earlier(in Contact a, in Contact b)
        {
            if (b.Distance != a.Distance)
            {
                return b.Distance < a.Distance ? b : a;
            }

            if (a.Static || b.Static)
            {
                return a.Static && (!b.Static || a.StaticId <= b.StaticId) ? a : b;
            }

            int order = a.Body.Owner.StableId.CompareTo(b.Body.Owner.StableId);
            return order < 0 || (order == 0 && a.Body.PartId <= b.Body.PartId) ? a : b;
        }

        private struct Slot
        {
            internal ProjectileLease Lease;

            internal ProjectileLaunch Launch;

            internal Contact MuzzleContact;

            internal float FrameOffset;

            internal double Age;

            internal bool Flying;
        }

        private readonly struct Contact
        {
            internal static readonly Contact None = new Contact(float.PositiveInfinity, 0, default, default, null);

            internal float Distance { get; }

            internal int StaticId { get; }

            internal bool Static => StaticId != 0;

            internal bool Exists => Static || Body != null;

            internal Vector3 Point { get; }

            internal Vector3 SurfaceNormal { get; }

            internal CharacterHurtboxComponent Body { get; }

            internal Contact(float distance, int staticId, Vector3 point, Vector3 surfaceNormal, CharacterHurtboxComponent body)
            {
                Distance = distance;
                StaticId = staticId;
                Point = point;
                SurfaceNormal = surfaceNormal;
                Body = body;
            }
        }
    }
}
