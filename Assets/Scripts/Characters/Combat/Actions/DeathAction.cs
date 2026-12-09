using Game.Characters.Core;
using Game.Characters.Presentation;
using Game.Items;
using Phase = Game.Characters.Combat.CombatPresentationSnapshot.PhaseKind;
using Reaction = Game.Characters.Combat.CombatPresentationSnapshot.ReactionKind;

namespace Game.Characters.Combat.Actions
{
    public sealed class DeathAction : CharacterAction
    {
        internal const float ShatterDuration = 0.35f;

        protected override float Duration => Owner.Health.FrozenShatter ? ShatterDuration : Owner.Combat.Death.DeathDuration;

        internal override CombatPresentationSnapshot CombatPresentation => new CombatPresentationSnapshot(null, Owner.Combat.Shield,
            default, Reaction.Death, Phase.Death, default, Elapsed, Duration, AtEnd && Owner.Combat.Settled);

        internal override RpgPresentationSnapshot RpgPresentation => Owner.Health.FrozenShatter
            ? new RpgPresentationSnapshot(ExecutionId, RpgPresentationSnapshot.PhaseKind.FrozenShatter, ItemId.None,
                Elapsed, Duration, Elapsed / Duration, shatter: true)
            : default;

        internal DeathAction(Character owner) : base(owner)
        {
        }

        internal override bool CanFinishMotionStep(bool landed) => AtEnd && Owner.Combat.Settled;

        protected override void OnStart(in ActionRequest request)
        {
            Owner.Movement.ClearAutonomousMotion();
            Owner.Rotation.BlockTurnThisFrame();
        }

        protected override void Tick(float simDt)
        {
            Owner.Movement.BlockMoveThisFrame();
        }
    }
}
