using Game.Characters.Combat;
using Game.Characters.Movement;
using Game.Items;
using Game.World;

namespace Game.Characters.Core
{
    internal readonly struct Stage4ActionCommand
    {
        internal Stage4ActionCommand(ItemId item, uint loadoutVersion, uint pressId, BowMode bowMode)
            : this(item, loadoutVersion, pressId, bowMode, -1, null)
        {
        }

        internal Stage4ActionCommand(ItemId item, uint loadoutVersion, uint pressId, BowMode bowMode,
            int runeSlot, RuneDefinition rune, InteractableComponent target = null, uint targetVersion = 0,
            int quickSlot = -1, uint shortcutRevision = 0, uint targetGeneration = 0, in ClimbPlan climb = default)
        {
            Item = item;
            RuneSlot = runeSlot;
            Rune = rune;
            Target = target;
            TargetVersion = targetVersion;
            TargetGeneration = targetGeneration;
            QuickSlot = quickSlot;
            ShortcutRevision = shortcutRevision;
            LoadoutVersion = loadoutVersion;
            PressId = pressId;
            Mode = bowMode;
            Climb = climb;
        }

        internal Stage4ActionCommand(ItemId item, int runeSlot, InteractableComponent target, uint targetVersion,
            uint loadoutVersion, uint pressId, BowMode bowMode, in ClimbPlan climb)
            : this(item, loadoutVersion, pressId, bowMode, runeSlot, null, target, targetVersion, climb: climb)
        {
        }

        internal ItemId Item { get; }

        internal int RuneSlot { get; }

        internal RuneDefinition Rune { get; }

        internal InteractableComponent Target { get; }

        internal uint TargetVersion { get; }

        internal uint TargetGeneration { get; }

        internal int QuickSlot { get; }

        internal uint ShortcutRevision { get; }

        internal uint LoadoutVersion { get; }

        internal uint PressId { get; }

        internal BowMode Mode { get; }

        internal ClimbPlan Climb { get; }

        internal enum BowMode
        {
            None,
            Quickshot,
            FollowUp,
            Aim
        }
    }
}
