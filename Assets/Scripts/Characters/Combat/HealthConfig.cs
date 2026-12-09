using UnityEngine;
using Game.Characters.Core;

namespace Game.Characters.Combat
{
    public sealed class HealthConfig : ScriptableObject
    {
        [Header("生命与身体护甲")]
        [SerializeField] private float _maxHP = 100f;

        [SerializeField] private float _bodyArmor = 0f;

        public float MaxHP => _maxHP;

        public float BodyArmor => _bodyArmor;

        private void OnValidate()
        {
            if (!IsValid())
            {
                Debug.LogError("生命上限须为有限正数，身体护甲须为有限非负数。", this);
            }
        }

        public bool IsValid()
        {
            return MaxHP > 0f && ActionConfig.IsNonNegative(MaxHP) && ActionConfig.IsNonNegative(BodyArmor);
        }
    }
}
