using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Interaction;
using Game.Items;
using Game.World;

namespace Game.Characters.Combat
{
    [DisallowMultipleComponent]
    public sealed class CharacterRuneComponent : CharacterComponentBase
    {
        [Header("武器符文")]
        [SerializeField] private RuneDefinition _chargeStrike;

        [SerializeField] private RuneDefinition _fireDash;

        [SerializeField] private RuneDefinition _breakerThrust;

        [SerializeField] private RuneDefinition _fireSlam;

        [Header("实用符文")]
        [SerializeField] private RuneDefinition _return;

        [SerializeField] private RuneDefinition _heal;

        public RuneDefinition GetRune(int slot)
        {
            ItemId weapon = Owner.Equipment.Current.Right?.Id ?? ItemId.None;
            return (slot, weapon) switch
            {
                (0, ItemId.Sword) => _chargeStrike,
                (1, ItemId.Sword) => _fireDash,
                (0, ItemId.Greatsword) => _breakerThrust,
                (1, ItemId.Greatsword) => _fireSlam,
                (2, _) => _return,
                (3, _) => _heal,
                _ => null
            };
        }

        internal bool TrySubmit(int slot, Vector3 direction, double inputTime)
        {
            if (!Owner.IsAlive || Owner.GameplayPaused || slot < 0 || slot > 3)
            {
                return false;
            }

            RuneDefinition rune = GetRune(slot);
            if (rune == null)
            {
                Owner.Actions.ReportStage4Feedback(Stage4Feedback.Reason.WrongWeapon, ItemId.None);
                return false;
            }

            InteractableComponent whisper = rune.Kind == RuneDefinition.RuneKind.Return ? Owner.Interaction.RegisteredWhisper : null;
            uint version = rune.RequiredWeapon == ItemId.None ? 0 : Owner.Equipment.LoadoutVersion;
            var command = new Stage4ActionCommand(rune.RequiredWeapon, version, 0, default, slot, rune, whisper);
            return Owner.Actions.TrySubmit(new ActionRequest(ActionRequestKind.CastRune, DodgeVariant.None, ActionTypeFlags.Special,
                ActionConfig.CastRunePriority, direction, inputTime, 0, default, command));
        }
    }
}
