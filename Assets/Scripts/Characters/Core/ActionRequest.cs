using UnityEngine;
using Game.Characters.Combat;
using Game.Characters.Movement;
using Game.Characters.Presentation;

namespace Game.Characters.Core
{
    public readonly struct ActionRequest
    {
        public ActionRequestKind Kind { get; }

        public DodgeVariant Variant { get; }

        public ActionTypeFlags Type { get; }

        public int Priority { get; }

        public Vector3 Direction { get; }

        public double InputTime { get; }

        public ulong SourceExecutionId { get; }

        public AttackCommand Attack { get; }

        public bool SkipWarmup { get; }

        internal Stage4ActionCommand Stage4 { get; }

        public ActionRequest(ActionRequestKind kind,
            DodgeVariant variant,
            ActionTypeFlags type,
            int priority,
            Vector3 direction,
            double inputTime,
            ulong sourceExecutionId)
            : this(kind, variant, type, priority, direction, inputTime, sourceExecutionId, default)
        {
        }

        public ActionRequest(ActionRequestKind kind, DodgeVariant variant, ActionTypeFlags type, int priority,
            Vector3 direction, double inputTime, ulong sourceExecutionId, in AttackCommand attack)
            : this(kind, variant, type, priority, direction, inputTime, sourceExecutionId, attack, default)
        {
        }

        internal ActionRequest(ActionRequestKind kind, DodgeVariant variant, ActionTypeFlags type, int priority,
            Vector3 direction, double inputTime, ulong sourceExecutionId, in AttackCommand attack, in Stage4ActionCommand stage4)
        {
            Attack = attack;
            Stage4 = stage4;
            SkipWarmup = false;
            Kind = kind;
            Variant = variant;
            Type = type;
            Priority = priority;
            Direction = direction;
            InputTime = inputTime;
            SourceExecutionId = sourceExecutionId;
        }

        private ActionRequest(Vector3 direction, double inputTime, ulong sourceExecutionId)
            : this(ActionRequestKind.Block, DodgeVariant.None, ActionTypeFlags.Block, ActionConfig.BlockPriority,
                direction, inputTime, sourceExecutionId)
        {
            SkipWarmup = true;
        }

        internal static ActionRequest ResumeBlock(Vector3 direction, double inputTime, ulong sourceExecutionId)
        {
            return new ActionRequest(direction, inputTime, sourceExecutionId);
        }
    }

    public enum ActionRequestKind
    {
        None,
        AutoJump,
        ManualJump,
        Dodge,
        FastRollFromQuickStep,
        Attack = 5,
        Block = 6,
        Parry = 7,
        HitReaction = 8,
        Death = 9,
        BowAim = 10,
        OffhandAttack = 11,
        CastRune = 12,
        UseItem = 13,
        Interact = 14,
        Climb = 15
    }

    public enum DodgeVariant
    {
        None,
        QuickStep,
        FastRoll,
        NormalRoll,
        FatRoll
    }

    public enum ActionCancelReason
    {
        Movement,
        Replaced,
        LostGround,
        Died,
        Reset,
        Teleport
    }

    public readonly struct ActionPresentationSnapshot
    {
        public ulong ExecutionId { get; }

        public ulong ActiveExecutionId => IsActive ? ExecutionId : 0;

        public ActionRequestKind Kind { get; }

        public DodgeVariant Variant { get; }

        public Vector3 Direction { get; }

        public float Elapsed { get; }

        public bool IsActive { get; }

        public CombatPresentationSnapshot Combat { get; }

        internal RpgPresentationSnapshot Rpg { get; }

        public ActionPresentationSnapshot(ulong executionId,
            ActionRequestKind kind,
            DodgeVariant variant,
            Vector3 direction,
            float elapsed,
            bool isActive)
            : this(executionId, kind, variant, direction, elapsed, isActive, default)
        {
        }

        internal ActionPresentationSnapshot(ulong executionId, ActionRequestKind kind, DodgeVariant variant,
            Vector3 direction, float elapsed, bool isActive, in CombatPresentationSnapshot combat)
            : this(executionId, kind, variant, direction, elapsed, isActive, combat, default)
        {
        }

        internal ActionPresentationSnapshot(ulong executionId, ActionRequestKind kind, DodgeVariant variant,
            Vector3 direction, float elapsed, bool isActive, in CombatPresentationSnapshot combat, in RpgPresentationSnapshot rpg)
        {
            Combat = combat;
            Rpg = rpg;
            ExecutionId = executionId;
            Kind = kind;
            Variant = variant;
            Direction = direction;
            Elapsed = elapsed;
            IsActive = isActive;
        }
    }

    public readonly struct JumpLandingSnapshot
    {
        public ulong LandingId { get; }

        public ulong SourceExecutionId { get; }

        public LandingSample Sample { get; }

        public float PlanarSpeed { get; }

        public bool IsHeavy { get; }

        public JumpLandingSnapshot(ulong landingId,
            ulong sourceExecutionId,
            LandingSample sample,
            float planarSpeed)
            : this(landingId, sourceExecutionId, sample, planarSpeed, JumpConfig.DefaultReactionHeight)
        {
        }

        internal JumpLandingSnapshot(ulong landingId, ulong sourceExecutionId, LandingSample sample,
            float planarSpeed, float reactionHeight)
        {
            IsHeavy = sample.GeometricDrop > reactionHeight;
            LandingId = landingId;
            SourceExecutionId = sourceExecutionId;
            Sample = sample;
            PlanarSpeed = planarSpeed;
        }
    }
}
