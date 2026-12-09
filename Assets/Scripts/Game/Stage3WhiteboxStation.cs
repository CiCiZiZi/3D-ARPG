using UnityEngine;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Items;
using Game.UI;

namespace Game
{
    public sealed class Stage3WhiteboxStation : MonoBehaviour
    {
        [Header("训练角色与 HUD")]
        [SerializeField] private Character _hero;

        [SerializeField] private Character _dummy;

        [SerializeField] private PlayerHUDView _playerHUD;

        [SerializeField] private CharacterHUDView _targetHUD;

        [Header("配置站")]
        [SerializeField] private ShieldDefinition _wood;

        [SerializeField] private ShieldDefinition _great;

        [SerializeField] private Transform _thinStation;

        [SerializeField] private Transform _duelStation;

        public void SelectProfile(int index)
        {
            _hero.Health.StageTrainingLimit(null);
            _hero.ResetCharacter();
            _dummy.Health.StageTrainingLimit(null);
            _dummy.Combat.ResetTrainingProfile(index == 0 ? _wood : index == 1 ? _great : null, index == 3);
        }

        public void SelectHeroShield(int index)
        {
            ShieldDefinition shield = index == 0 ? _wood : index == 1 ? _great : null;
            _hero.Health.StageTrainingLimit(null);
            _hero.Combat.ResetTrainingProfile(shield, false);
        }

        public void Issue(int command)
        {
            var controller = (TrainingDummyController)_dummy.Controller;
            controller.SetTarget(_hero);
            controller.Issue((TrainingDummyController.TrainingCommand)command);
        }

        public void BindHUD(int reverse)
        {
            _playerHUD.Bind(reverse == 0 ? _hero : _dummy);
            _targetHUD.Bind(reverse == 0 ? _dummy : _hero);
        }

        public void PrepareDrill(int index)
        {
            bool duel = index == 1;
            Transform pad = duel ? _duelStation : _thinStation;
            Vector3 origin = new Vector3(pad.position.x, pad.position.y + 0.05f + _hero.Movement.Config.SkinWidth, pad.position.z);
            Vector3 forward = pad.forward;
            float? lethalLimit = duel ? _hero.Combat.Weapon.BaseDamage : (float?)null;
            _hero.Health.StageTrainingLimit(lethalLimit);
            _dummy.Health.StageTrainingLimit(lethalLimit);
            _hero.ResetCharacter();
            _dummy.Combat.ResetTrainingProfile(null, false, duel ? (float?)null : 0.05f);
            _hero.Motor.Teleport(duel ? origin - forward * 0.675f : origin);
            _dummy.Motor.Teleport(origin + forward * (duel ? 0.675f : 1.6f));
            _hero.Motor.CalibrateOnFlatGround();
            _dummy.Motor.CalibrateOnFlatGround();
            _hero.Actions.SubmitAttack(false, 0, 0d, forward, _dummy);
            if (duel)
            {
                Issue((int)TrainingDummyController.TrainingCommand.Light);
            }
        }

        public void ResetPair()
        {
            _hero.Health.StageTrainingLimit(null);
            _dummy.Health.StageTrainingLimit(null);
            _hero.ResetCharacter();
            _dummy.Combat.ResetTrainingProfile(_dummy.Combat.Shield, false);
        }
    }
}
