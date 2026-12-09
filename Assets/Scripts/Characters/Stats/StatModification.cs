namespace Game.Characters.Stats
{
    public readonly struct StatModification
    {
        public StatModification(StatType type, float flat, float additive, float compoundingDelta)
        {
            Type = type;
            Flat = flat;
            Additive = additive;
            CompoundingDelta = compoundingDelta;
        }

        public StatType Type { get; }

        public float Flat { get; }

        public float Additive { get; }

        public float CompoundingDelta { get; }

        // Unity 不序列化 readonly 字段。装配配置时转换一次，运行时只读。
        [System.Serializable]
        internal struct Serialized
        {
            [UnityEngine.SerializeField] private StatType _type;

            [UnityEngine.SerializeField] private float _flat;

            [UnityEngine.SerializeField] private float _additive;

            [UnityEngine.SerializeField] private float _compoundingDelta;

            internal Serialized(in StatModification value)
            {
                _type = value.Type;
                _flat = value.Flat;
                _additive = value.Additive;
                _compoundingDelta = value.CompoundingDelta;
            }

            internal StatModification Value => new StatModification(_type, _flat, _additive, _compoundingDelta);

            internal static StatModification[] Decode(Serialized[] fields)
            {
                var values = new StatModification[fields.Length];
                for (int index = 0; index < values.Length; index++)
                {
                    values[index] = fields[index].Value;
                }

                return values;
            }
        }
    }
}
