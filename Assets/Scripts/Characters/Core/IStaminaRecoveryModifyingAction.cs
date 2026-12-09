namespace Game.Characters.Core
{
    public interface IStaminaRecoveryModifyingAction
    {
        float GetStaminaRecoveryMultiplier(float actionTime);
    }
}
