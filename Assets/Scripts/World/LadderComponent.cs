using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Movement;

namespace Game.World
{
    [DisallowMultipleComponent]
    public sealed class LadderComponent : MonoBehaviour
    {
        internal const float MaxHeightDiff = 0.25f;

        internal const float DistanceFromLadder = 45875f / 65536f;

        private static readonly float InteractionCos = Mathf.Cos(60f * Mathf.Deg2Rad);

        private static readonly float KickCos = Mathf.Cos(80f * Mathf.Deg2Rad);

        [Header("梯子挂点（局部坐标）")]
        [SerializeField] private Stage4World _world;

        [SerializeField] private int _stableId;

        [SerializeField] private Vector3 _bottom;

        [SerializeField] private Vector3 _top = new Vector3(0f, 7f, 0f);

        [SerializeField] private Vector3 _exitBottom = new Vector3(0f, 0f, 1f);

        [SerializeField] private Vector3 _exitTop = new Vector3(1f, 7f, 0.45f);

        [Header("快捷梯")]
        [SerializeField] private bool _canKickDown;

        [SerializeField] private GameObject _deployment;

        private Character _attachedActor;

        private ulong _attachedExecution;

        private uint _version = 1;

        private bool _deployed;

        public Vector3 Bottom => transform.TransformPoint(_bottom);

        public Vector3 Top => transform.TransformPoint(_top);

        public Vector3 ExitBottom => transform.TransformPoint(_exitBottom);

        public Vector3 ExitTop => transform.TransformPoint(_exitTop);

        public Vector3 Outward => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

        public bool CanKickDown => _canKickDown;

        public bool IsDeployed => !_canKickDown || _deployed;

        internal int StableId => _stableId;

        internal int DeploymentCount { get; private set; }

        private void OnEnable()
        {
            _world?.RegisterLadder(this);
            ApplyDeployment();
        }

        private void OnDisable()
        {
            _world?.UnregisterLadder(this);
            InvalidateAttachment();
        }

        internal bool TryPlan(Character actor, bool kick, out ClimbPlan plan)
        {
            plan = default;
            if (!isActiveAndEnabled || !actor.IsAlive || actor.Motor.Mode != LocomotionMode.Grounded
                || !actor.Motor.Supported || _attachedActor != null || (kick && (!_canKickDown || IsDeployed)))
            {
                return false;
            }

            Vector3 foot = actor.Motor.FootPosition;
            Vector3 outward = Outward;
            Vector3 top = Top;
            if ((kick || IsDeployed) && IsInApproach(foot, top, outward, kick ? KickCos : InteractionCos))
            {
                Vector3 right = Vector3.Cross(Vector3.up, outward);
                LadderState entry = kick ? LadderState.KickDown : Vector3.Dot(foot - top, right) >= 0f
                    ? LadderState.GetOnTopFromRight : LadderState.GetOnTopFromLeft;
                return MakePlan(actor, foot, top, outward, entry, out plan);
            }

            Vector3 bottom = Bottom;
            return !kick && IsDeployed && IsInApproach(foot, bottom, outward, InteractionCos)
                && MakePlan(actor, foot, bottom, outward, LadderState.GetOnBottom, out plan);
        }

        internal bool CanAttach(uint version, LadderState entry)
        {
            return isActiveAndEnabled && _version == version && _attachedActor == null && (entry == LadderState.KickDown
                ? _canKickDown && !IsDeployed : IsDeployed);
        }

        internal void Attach(Character actor, ulong executionId)
        {
            _attachedActor = actor;
            _attachedExecution = executionId;
        }

        internal bool IsAttached(Character actor, ulong executionId, uint version)
        {
            return isActiveAndEnabled && _version == version && _attachedActor == actor && _attachedExecution == executionId;
        }

        internal void Release(Character actor, ulong executionId)
        {
            if (_attachedActor == actor && _attachedExecution == executionId)
            {
                _attachedActor = null;
                _attachedExecution = 0;
            }
        }

        internal bool Deploy(ulong executionId)
        {
            if (IsDeployed || executionId == 0 || executionId != _attachedExecution || _attachedActor == null)
            {
                return false;
            }

            _deployed = true;
            DeploymentCount++;
            ApplyDeployment();
            return true;
        }

        internal void ResetFixture()
        {
            InvalidateAttachment();
            _deployed = false;
            DeploymentCount = 0;
            ApplyDeployment();
        }

        internal static bool IsInApproach(Vector3 foot, Vector3 anchor, Vector3 outward, float coneCos)
        {
            Vector3 offset = foot - anchor;
            if (Mathf.Abs(offset.y) > MaxHeightDiff)
            {
                return false;
            }

            offset.y = 0f;
            float distance = offset.magnitude;
            return distance <= DistanceFromLadder && Vector3.Dot(offset, outward) >= distance * coneCos;
        }

        private bool MakePlan(Character actor, Vector3 start, Vector3 anchor, Vector3 outward,
            LadderState entry, out ClimbPlan plan)
        {
            Vector3 target = entry == LadderState.KickDown ? start : anchor + outward * DistanceFromLadder;
            bool clear = actor.Motor.CanOccupyFootPose(target) && actor.Motor.IsClimbPathClear(start, target);
            plan = clear ? new ClimbPlan(start, target, outward, this, entry, -1, _version) : default;
            return clear;
        }

        private void ApplyDeployment()
        {
            if (_deployment != null)
            {
                _deployment.SetActive(IsDeployed);
            }
        }

        private void InvalidateAttachment()
        {
            _version++;
            _attachedActor = null;
            _attachedExecution = 0;
        }
    }
}
