using System;
using UnityEngine;

namespace Game.Characters.Movement
{
    [Serializable]
    public struct TurnRule
    {
        [Header("规则")]
        [SerializeField] private bool _enabled;

        [SerializeField] private string _id;

        [Header("角度（度）")]
        [SerializeField] private float _angleIdeal;

        [SerializeField] private float _angleFrom;

        [SerializeField] private float _angleTo;

        [Header("速度（m/s）")]
        [SerializeField] private float _speedFrom;

        [SerializeField] private float _speedTo;

        public bool Enabled => _enabled;

        public string Id => _id;

        public float AngleIdeal => _angleIdeal;

        public float AngleFrom => _angleFrom;

        public float AngleTo => _angleTo;

        public float SpeedFrom => _speedFrom;

        public float SpeedTo => _speedTo;

        public TurnRule(bool enabled, string id, float angleIdeal, float angleFrom, float angleTo,
            float speedFrom, float speedTo)
        {
            _enabled = enabled;
            _id = id;
            _angleIdeal = angleIdeal;
            _angleFrom = angleFrom;
            _angleTo = angleTo;
            _speedFrom = speedFrom;
            _speedTo = speedTo;
        }
    }
}
