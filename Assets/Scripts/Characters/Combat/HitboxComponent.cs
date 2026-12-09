using UnityEngine;
using Game.Characters.Combat.Actions;
using Game.Characters.Core;
using Game.Items;
using Game.World;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class HitboxComponent : MonoBehaviour
    {
        private CharacterCombatComponent _owner;

        private WeaponDefinition _weapon;

        private Collider[] _overlaps;

        private Candidate[] _best;

        private int _count;

        private readonly ResourceCandidate[] _resourceCandidates = new ResourceCandidate[Stage4World.InteractionCapacity];

        private int _resourceCount;

        private bool _resourceSweepOverflow;

        private float[] _visited;

        private ulong _cursorExecution;

        private readonly Vector3[] _corners = new Vector3[8];

        private readonly Vector2[] _points = new Vector2[32];

        private readonly Vector2[] _hull = new Vector2[64];

        internal int QueryCount { get; private set; }

        internal int SyncsDuringSweeps { get; private set; }

        internal void Bind(CharacterCombatComponent owner, WeaponComponent weapon)
        {
            _owner = owner;
            _weapon = weapon.Definition;
            if (owner.Config != null)
            {
                _overlaps = new Collider[owner.Config.QueryCapacity];
                _best = new Candidate[owner.Config.MaxCharacters];
                _visited = new float[owner.Config.MaxTracks];
            }
        }

        internal void TickSweep(AttackDefinition attack, ulong executionId, float t0, float t1)
        {
            Character source = _owner.Owner;
            if (source.Simulation == null || source.Actions.ActiveAction is not AttackAction action || action.ExecutionId != executionId)
            {
                return;
            }

            bool torch = action.Request.Kind == ActionRequestKind.OffhandAttack;
            RpgStrikeSnapshot strike = source.Stats == null && source.Equipment == null ? default : _owner.CaptureStrike(
                torch ? ItemId.Torch : source.Equipment?.Current.Right?.Id ?? ItemId.None, DamageDelivery.Melee,
                torch ? DamageSchool.Heat : DamageSchool.Physical, DamageFlags.None, action.Charged, action.ActiveWeapon.FocusGainOnHit);
            TickSweep(attack, executionId, t0, t1, in strike);
        }

        internal void TickSweep(AttackDefinition attack, ulong executionId, float t0, float t1, in RpgStrikeSnapshot strike)
        {
            Character character = _owner.Owner;
            CharacterSimulationManager scene = character.Simulation;
            if (scene == null || scene.StepSeconds(character) <= 0f || !character.IsAlive
                || character.Actions.ActiveAction is not ISweepSource action || action.ExecutionId != executionId)
            {
                return;
            }

            if (attack.TrackCount > _visited.Length)
            {
                scene.Damage.AbortBatch(executionId, -1);
                return;
            }

            if (_cursorExecution != executionId)
            {
                _cursorExecution = executionId;
                _weapon = action.ActiveWeapon;
                for (int i = 0; i < _visited.Length; i++)
                {
                    _visited[i] = -1f;
                }
            }

            int syncs = scene.SyncCount;
            for (int index = 0; index < attack.TrackCount; index++)
            {
                if (!attack.TryGetTrack(index, out var track))
                {
                    continue;
                }

                float start = Mathf.Max(t0, track.Start);
                float end = Mathf.Min(t1, track.End);
                if (end <= _visited[index])
                {
                    continue;
                }

                if (start == 0f && _visited[index] == 0f)
                {
                    start = BitIncrement(0f);
                }
                if (start > end || start >= track.End || (start == end && !track.Contains(start)))
                {
                    continue;
                }

                _visited[index] = end;
                _count = 0;
                _resourceCount = 0;
                _resourceSweepOverflow = false;
                SweepTrack(action, in track, start, end, (t0 + t1) * 0.5f);
                SubmitCandidates(action, in track, index, in strike);
            }

            SyncsDuringSweeps += scene.SyncCount - syncs;
        }

        private void SweepTrack(ISweepSource action, in AttackDefinition.HitTrack track, float start, float end, float half)
        {
            if (start == end)
            {
                QueryInterval(action, in track, start, start);
                return;
            }

            var keys = track.PoseKeys;
            int key = 0;
            while (key < keys.Length && keys[key].Time <= start)
            {
                key++;
            }

            while (start < end)
            {
                float next = action.NextMotionKey(start, end);
                if (key < keys.Length)
                {
                    next = Mathf.Min(next, keys[key].Time);
                }

                if (half > start && half < next)
                {
                    next = half;
                }

                float mid = start + (next - start) * 0.5f;
                QueryInterval(action, in track, start, mid);
                QueryInterval(action, in track, mid, next);
                start = next;
                if (key < keys.Length && keys[key].Time == next)
                {
                    key++;
                }
            }
        }

        private void QueryInterval(ISweepSource action, in AttackDefinition.HitTrack track, float start, float end)
        {
            float mid = start + (end - start) * 0.5f;
            Blade blade = At(action, in track, mid);
            float margin = TravelBound(action, in track, start, end);
            Bounds bounds = new Bounds(blade.Center, (blade.Extents + Vector3.one * margin) * 2f);
            if (_weapon.ExtendToOwner)
            {
                Blade raw = blade.Original;
                Vector3 extents = raw.Extents + Vector3.one * margin;
                bounds.Encapsulate(raw.Center + extents);
                bounds.Encapsulate(raw.Center - extents);
                bounds.Encapsulate(blade.Owner + Vector3.one * margin);
                bounds.Encapsulate(blade.Owner - Vector3.one * margin);
            }

            CharacterSimulationManager scene = _owner.Owner.Simulation;
            Stage4World world = action is AttackAction ? scene.World : null;
            int mask = scene.HurtboxMask | (world?.InteractionMask ?? 0);
            int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, _overlaps, Quaternion.identity,
                mask, QueryTriggerInteraction.Collide);
            QueryCount++;
            if (count == _overlaps.Length)
            {
                scene.Damage.AbortBatch(action.ExecutionId, -1);
                _resourceSweepOverflow = true;
                world?.RecordInteractionOverflow();
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlaps[i];
                int colliderId = collider.GetInstanceID();
                if (world != null && world.TryGetInteractable(colliderId, out InteractableComponent node))
                {
                    CollectResourceContact(action, in track, node, collider.bounds, start, end);
                    continue;
                }

                if (!scene.TryGetHurtbox(colliderId, out var body) || !_owner.IsHostile(body.Owner)
                    || !body.Owner.IsAlive || _owner.AlreadyHit(action.ExecutionId, track.SubDamageId, body.Owner))
                {
                    continue;
                }

                int slot = CandidateIndex(body.Owner);
                if (slot < _count && _best[slot].Time < start)
                {
                    continue;
                }

                var volume = new ContactVolume(body.transform.position, body.Height, body.Radius);
                if (FindContact(action, in track, in volume, start, end, out float time))
                {
                    if (slot == _count)
                    {
                        _count++;
                    }
                    else if (_best[slot].Time < time || (_best[slot].Time == time && _best[slot].Part <= body.PartId))
                    {
                        continue;
                    }

                    _best[slot] = new Candidate(body.Owner, time, body.PartId);
                }
            }
        }

        private void CollectResourceContact(ISweepSource action, in AttackDefinition.HitTrack track,
            InteractableComponent node, Bounds bounds, float start, float end)
        {
            if (_resourceSweepOverflow || node.Kind != InteractionKind.ResourceNode || node.ResourceHp <= 0f)
            {
                return;
            }

            for (int i = 0; i < _resourceCount; i++)
            {
                if (_resourceCandidates[i].Target == node)
                {
                    return;
                }
            }

            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var volume = new ContactVolume(foot, bounds.size.y, Mathf.Max(bounds.extents.x, bounds.extents.z));
            if (FindContact(action, in track, in volume, start, end, out float sample))
            {
                _resourceCandidates[_resourceCount++] = new ResourceCandidate(node, sample);
            }
        }

        private bool FindContact(ISweepSource action, in AttackDefinition.HitTrack track, in ContactVolume volume,
            float left, float right, out float time)
        {
            time = left;
            Blade first = At(action, in track, left);
            if (left < track.End && Intersects(in first, in volume, 0f, out Vector3 point))
            {
                if (Visible(first.Owner, point))
                {
                    return true;
                }

                return FindVisibleExit(action, in track, in volume, left, right, out time);
            }

            float mid = left + (right - left) * 0.5f;
            if (mid == left || mid == right)
            {
                time = right;
                Blade last = At(action, in track, right);
                return right < track.End && Intersects(in last, in volume, 0f, out point) && Visible(last.Owner, point);
            }

            // 对单键段作保守包围，剩余区间按时间二分。关闭端仅可作为扫掠终点。
            float margin = TravelBound(action, in track, left, right);
            Blade middle = At(action, in track, mid);
            if (margin <= 0f || !Intersects(in middle, in volume, margin, out _))
            {
                return false;
            }

            return FindContact(action, in track, in volume, left, mid, out time)
                || FindContact(action, in track, in volume, mid, right, out time);
        }

        private bool FindVisibleExit(ISweepSource action, in AttackDefinition.HitTrack track, in ContactVolume volume,
            float start, float end, out float time)
        {
            float mid = start + (end - start) * 0.5f;
            float upper = end < track.End ? end : System.BitConverter.Int32BitsToSingle(System.BitConverter.SingleToInt32Bits(end) - 1);
            time = start;
            if (VisibleAt(action, in track, in volume, mid))
            {
                upper = mid;
            }
            else if (upper <= start || !VisibleAt(action, in track, in volume, upper))
            {
                return false;
            }

            while (true)
            {
                float split = start + (upper - start) * 0.5f;
                if (split == start || split == upper)
                {
                    time = upper;
                    return time < track.End;
                }

                if (VisibleAt(action, in track, in volume, split))
                {
                    upper = split;
                }
                else
                {
                    start = split;
                }
            }
        }

        private bool VisibleAt(ISweepSource action, in AttackDefinition.HitTrack track, in ContactVolume volume, float time)
        {
            Blade blade = At(action, in track, time);
            return time < track.End && Intersects(in blade, in volume, 0f, out Vector3 contact) && Visible(blade.Owner, contact);
        }

        private static float BitIncrement(float time)
        {
            return System.BitConverter.Int32BitsToSingle(System.BitConverter.SingleToInt32Bits(time) + 1);
        }

        private bool Visible(Vector3 foot, Vector3 contact)
        {
            Vector3 origin = foot + Vector3.up * Mathf.Clamp(contact.y - foot.y, 0.01f, _owner.Owner.Movement.Config.Height);
            return !Physics.Linecast(origin, contact, _owner.Config.StaticMask, QueryTriggerInteraction.Ignore);
        }

        private float TravelBound(ISweepSource action, in AttackDefinition.HitTrack track, float start, float end)
        {
            if (end == start)
            {
                return 0f;
            }

            Pose a = track.EvaluatePose(start);
            Pose b = track.EvaluatePose(end);
            float length = _weapon.BladeLocalCenter.magnitude + _weapon.BladeHalfExtents.magnitude;
            float radius = Mathf.Max(a.position.magnitude, b.position.magnitude) + length;
            AttackDefinition definition = action.Definition;
            float lunge;
            if (definition.HasLogicRoot)
            {
                Vector3 rootDelta = definition.EvaluateLogicRoot(end) - definition.EvaluateLogicRoot(start);
                lunge = new Vector2(rootDelta.x, rootDelta.z).magnitude;
            }
            else
            {
                lunge = Mathf.Abs(definition.EvaluateLunge(end) - definition.EvaluateLunge(start));
            }

            // 用四元数弦长计算弧角，避免小角度在 acos(dot) 中舍入到零。
            Quaternion qa = a.rotation;
            Quaternion qb = b.rotation;
            float sign = Quaternion.Dot(qa, qb) < 0f ? -1f : 1f;
            Vector4 chord = new Vector4(qa.x - sign * qb.x, qa.y - sign * qb.y, qa.z - sign * qb.z, qa.w - sign * qb.w);
            float angle = 4f * Mathf.Asin(Mathf.Min(1f, chord.magnitude * 0.5f));
            return lunge + Vector3.Distance(a.position, b.position) + radius * action.TurnRadians(start, end) + length * angle;
        }

        private Blade At(ISweepSource action, in AttackDefinition.HitTrack track, float time)
        {
            Pose root = action.RootAt(time);
            Pose pose = track.EvaluatePose(time);
            Quaternion rotation = root.rotation * pose.rotation;
            Vector3 center = root.position + root.rotation * pose.position + rotation * _weapon.BladeLocalCenter;
            Vector3 half = _weapon.BladeHalfExtents;
            Vector3 x = rotation * (Vector3.right * half.x);
            Vector3 y = rotation * (Vector3.up * half.y);
            Vector3 z = rotation * (Vector3.forward * half.z);
            bool project = _weapon.ProjectColliderToGround && y.x * y.x + y.z * y.z > 1e-12f;
            Vector3 rawCenter = center;
            Vector3 rawY = y;
            if (_weapon.ExtendToOwner)
            {
                Vector3 toOwner = root.position - center;
                toOwner.y = 0f;
                float near = Vector3.Dot(y, toOwner) >= 0f ? 1f : -1f;
                Vector3 extension = toOwner - near * y;
                extension.y = 0f;
                extension *= 0.5f * _weapon.ExtendToOwnerFactor;
                center += extension;
                y += near * extension;
            }

            return new Blade(center, x, y, z, root.position, project, rawCenter, rawY);
        }

        private bool Intersects(in Blade blade, in ContactVolume volume, float margin, out Vector3 contact)
        {
            if (_weapon.ExtendToOwner)
            {
                Blade raw = blade.Original;
                if (IntersectsShape(in raw, in volume, margin, out contact))
                {
                    return true;
                }
            }

            return IntersectsShape(in blade, in volume, margin, out contact);
        }

        private bool IntersectsShape(in Blade blade, in ContactVolume volume, float margin, out Vector3 contact)
        {
            Vector3 foot = volume.Foot;
            float low = foot.y - margin;
            float high = foot.y + volume.Height + margin;
            contact = default;
            if (blade.Center.y + blade.Extents.y < low || blade.Center.y - blade.Extents.y > high)
            {
                return false;
            }

            int count = 0;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = blade.Center + ((i & 1) == 0 ? -blade.X : blade.X)
                    + ((i & 2) == 0 ? -blade.Y : blade.Y) + ((i & 4) == 0 ? -blade.Z : blade.Z);
                _corners[i] = p;
                if (blade.Project || (p.y >= low && p.y <= high))
                {
                    _points[count++] = new Vector2(p.x, p.z);
                }
            }

            if (!blade.Project)
            {
                for (int i = 0; i < 8; i++)
                {
                    for (int bit = 1; bit <= 4; bit <<= 1)
                    {
                        if ((i & bit) == 0)
                        {
                            Cut(_corners[i], _corners[i | bit], low, ref count);
                            Cut(_corners[i], _corners[i | bit], high, ref count);
                        }
                    }
                }
            }

            if (count == 0)
            {
                return false;
            }

            Vector2 center = new Vector2(foot.x, foot.z);
            Vector2 nearest = ClosestOnHull(center, count);
            contact = new Vector3(nearest.x, Mathf.Clamp(blade.Center.y, low, high), nearest.y);
            double dx = (double)nearest.x - center.x;
            double dz = (double)nearest.y - center.y;
            double radius = (double)volume.Radius + margin;
            return dx * dx + dz * dz <= radius * radius;
        }

        private void Cut(Vector3 a, Vector3 b, float y, ref int count)
        {
            if ((a.y < y && b.y > y) || (b.y < y && a.y > y))
            {
                Vector3 at = a + (b - a) * ((y - a.y) / (b.y - a.y));
                _points[count++] = new Vector2(at.x, at.z);
            }
        }

        private Vector2 ClosestOnHull(Vector2 center, int count)
        {
            for (int i = 1; i < count; i++)
            {
                Vector2 p = _points[i];
                int j = i;
                while (j > 0 && (_points[j - 1].x > p.x || (_points[j - 1].x == p.x && _points[j - 1].y > p.y)))
                {
                    _points[j] = _points[j - 1];
                    j--;
                }

                _points[j] = p;
            }

            int n = 0;
            for (int i = 0; i < count; i++)
            {
                AddHullPoint(_points[i], 0, ref n);
            }

            int lower = n - 1;
            for (int i = count - 2; i >= 0; i--)
            {
                AddHullPoint(_points[i], lower, ref n);
            }

            bool inside = n >= 4;
            Vector2 nearest = _hull[0];
            float distance = (nearest - center).sqrMagnitude;
            for (int i = 1; i < n; i++)
            {
                Vector2 a = _hull[i - 1];
                Vector2 edge = _hull[i] - a;
                inside &= Cross(edge, center - a) >= 0f;
                float t = edge.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(center - a, edge) / edge.sqrMagnitude) : 0f;
                Vector2 p = a + edge * t;
                float d = (p - center).sqrMagnitude;
                if (d < distance)
                {
                    nearest = p;
                    distance = d;
                }
            }

            return inside ? center : nearest;
        }

        private void AddHullPoint(Vector2 p, int first, ref int n)
        {
            while (n >= first + 2 && Cross(_hull[n - 1] - _hull[n - 2], p - _hull[n - 1]) <= 0f)
            {
                n--;
            }

            _hull[n++] = p;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private int CandidateIndex(Character target)
        {
            int i = 0;
            while (i < _count && _best[i].Target != target)
            {
                i++;
            }

            return i;
        }

        private void SubmitCandidates(ISweepSource action, in AttackDefinition.HitTrack track, int index, in RpgStrikeSnapshot rpg)
        {
            bool charged = action is AttackAction { Charged: true };
            AttackDefinition.StrikeData strike = track.UseAlternateStrikeData ? track.AlternateStrikeData : action.Definition.BaseStrike;
            if (action is AttackAction melee && melee.Command.TrainingOverride == null
                && !_weapon.TryGetEffectiveStrikeData(melee.Command.Route, melee.Command.ComboIndex, charged, index, out strike))
            {
                return;
            }

            Character source = _owner.Owner;
            float actionRate = source.Actions.ActiveAction.StepRate;
            for (int i = 0; i < _count; i++)
            {
                Candidate c = _best[i];
                Pose root = action.RootAt(c.Time);
                Vector3 foot = root.position;
                Vector3 target = source.Simulation.StartFoot(c.Target);
                Vector3 travel = target - foot;
                travel.y = 0f;
                travel = travel.sqrMagnitude > 0f ? travel.normalized : root.rotation * Vector3.forward;
                var hit = new DamageRequest(source, c.Target, source.LifeGeneration, c.Target.LifeGeneration,
                    action.ExecutionId, track.SubDamageId, (c.Time - action.FrameLocalStart) / actionRate, travel, foot, target,
                    _weapon.BaseDamage, strike.MoveCompoundingMod, _weapon.BasePoiseDamage + strike.PoiseDamageOffset, 0f,
                    strike.KickbackMulti, strike.IsParryable(_weapon.DefaultParryable), strike.BreaksBlock, strike.KnockDown,
                    strike.KnockUpSpeed, charged, DamageRequest.PayloadKind.Primary, -1, rpg);
                _owner.TryQueueHit(in hit);
                _best[i] = default;
            }

            if (!_resourceSweepOverflow && _resourceCount > 0)
            {
                SubmitResourceContacts(action, track.SubDamageId, strike.MoveCompoundingMod, actionRate, in rpg);
            }
        }

        private void SubmitResourceContacts(ISweepSource action, int subDamageId, float moveMultiplier, float stepRate,
            in RpgStrikeSnapshot strike)
        {
            Character source = _owner.Owner;
            Stage4World world = source.Simulation.World;
            float raw = DamageSystem.RawDamage(_weapon.BaseDamage, moveMultiplier, in strike);
            for (int i = 0; i < _resourceCount; i++)
            {
                ResourceCandidate candidate = _resourceCandidates[i];
                InteractableComponent node = candidate.Target;
                float sample = Mathf.Max(0f, candidate.Time - action.FrameLocalStart) / stepRate;
                var impact = new ResourceImpactRequest(node, node.Generation, source, source.LifeGeneration,
                    action.ExecutionId, subDamageId, sample, ItemId.None, raw);
                world.TryQueueResourceImpact(in impact);
                _resourceCandidates[i] = default;
            }
        }

        internal interface ISweepSource
        {
            ulong ExecutionId { get; }

            AttackDefinition Definition { get; }

            WeaponDefinition ActiveWeapon { get; }

            float FrameLocalStart { get; }

            Pose RootAt(float time);

            float NextMotionKey(float time, float end);

            float TurnRadians(float from, float to);
        }

        private readonly struct ContactVolume
        {
            internal Vector3 Foot { get; }

            internal float Height { get; }

            internal float Radius { get; }

            internal ContactVolume(Vector3 foot, float height, float radius)
            {
                Foot = foot;
                Height = height;
                Radius = radius;
            }
        }

        private readonly struct ResourceCandidate
        {
            internal InteractableComponent Target { get; }

            internal float Time { get; }

            internal ResourceCandidate(InteractableComponent target, float time)
            {
                Target = target;
                Time = time;
            }
        }

        private readonly struct Candidate
        {
            internal Character Target { get; }

            internal float Time { get; }

            internal int Part { get; }

            internal Candidate(Character target, float time, int part)
            {
                Target = target;
                Time = time;
                Part = part;
            }
        }

        private readonly struct Blade
        {
            private readonly Vector3 _rawCenter;

            private readonly Vector3 _rawY;

            internal Blade Original => new Blade(_rawCenter, X, _rawY, Z, Owner, Project, _rawCenter, _rawY);

            internal Vector3 Center { get; }

            internal Vector3 X { get; }

            internal Vector3 Y { get; }

            internal Vector3 Z { get; }

            internal Vector3 Owner { get; }

            internal bool Project { get; }

            internal Vector3 Extents => new Vector3(Mathf.Abs(X.x) + Mathf.Abs(Y.x) + Mathf.Abs(Z.x),
                Mathf.Abs(X.y) + Mathf.Abs(Y.y) + Mathf.Abs(Z.y), Mathf.Abs(X.z) + Mathf.Abs(Y.z) + Mathf.Abs(Z.z));

            internal Blade(Vector3 center, Vector3 x, Vector3 y, Vector3 z, Vector3 owner, bool project, Vector3 rawCenter, Vector3 rawY)
            {
                _rawCenter = rawCenter;
                _rawY = rawY;
                Center = center;
                X = x;
                Y = y;
                Z = z;
                Owner = owner;
                Project = project;
            }
        }
    }
}
