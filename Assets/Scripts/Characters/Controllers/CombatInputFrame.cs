using System;

namespace Game.Characters.Controllers
{
    public readonly struct CombatInputFrame
    {
        private readonly EdgeKind _kinds;

        private readonly Four<Four<Four<Edge>>> _history;

        public uint AttackPressId { get; }

        public bool AttackHeld { get; }

        public bool OffhandHeld { get; }

        public bool BlockHeld { get; }

        public bool DedicatedParryHeld { get; }

        public int EdgeCount { get; }

        public bool AttackPressed => (_kinds & EdgeKind.AttackPressed) != 0;

        public bool AttackReleased => (_kinds & EdgeKind.AttackReleased) != 0;

        public bool OffhandPressed => (_kinds & EdgeKind.OffhandPressed) != 0;

        public bool OffhandReleased => (_kinds & EdgeKind.OffhandReleased) != 0;

        public bool BlockPressed => (_kinds & EdgeKind.BlockPressed) != 0;

        public bool BlockReleased => (_kinds & EdgeKind.BlockReleased) != 0;

        public bool ParryPressed => (_kinds & EdgeKind.ParryPressed) != 0;

        public bool DedicatedParryReleased => (_kinds & EdgeKind.DedicatedParryReleased) != 0;

        internal CombatInputFrame(uint attackPressId, bool attackHeld, bool offhandHeld, bool blockHeld,
            bool dedicatedParryHeld, EdgeKind kinds, ReadOnlySpan<Edge> edges)
        {
            AttackPressId = attackPressId;
            AttackHeld = attackHeld;
            OffhandHeld = offhandHeld;
            BlockHeld = blockHeld;
            DedicatedParryHeld = dedicatedParryHeld;
            _kinds = kinds;
            EdgeCount = edges.Length;
            // 32 个物理沿可跨过多个长按门限。按值保存这一帧，后续采样不会覆盖已交付的顺序。
            _history = edges.IsEmpty ? default : new Four<Four<Four<Edge>>>(
                ReadPage(edges, 0), ReadPage(edges, 16), ReadPage(edges, 32), ReadPage(edges, 48));
        }

        public Edge GetEdge(int index)
        {
            if ((uint)index >= EdgeCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _history[index >> 4][(index >> 2) & 3][index & 3];
        }

        internal CombatInputFrame WithoutEdges()
        {
            return new CombatInputFrame(AttackPressId, AttackHeld, OffhandHeld, BlockHeld, DedicatedParryHeld, default, default);
        }

        private static Four<Four<Edge>> ReadPage(ReadOnlySpan<Edge> edges, int start)
        {
            return start >= edges.Length ? default : new Four<Four<Edge>>(ReadFour(edges, start), ReadFour(edges, start + 4),
                ReadFour(edges, start + 8), ReadFour(edges, start + 12));
        }

        private static Four<Edge> ReadFour(ReadOnlySpan<Edge> edges, int start)
        {
            return start >= edges.Length ? default : new Four<Edge>(edges[start],
                start + 1 < edges.Length ? edges[start + 1] : default, start + 2 < edges.Length ? edges[start + 2] : default,
                start + 3 < edges.Length ? edges[start + 3] : default);
        }

        [Flags]
        public enum EdgeKind
        {
            None = 0,
            AttackPressed = 1,
            AttackReleased = 2,
            OffhandPressed = 4,
            OffhandReleased = 8,
            BlockPressed = 16,
            BlockReleased = 32,
            DedicatedParryPressed = 64,
            DedicatedParryReleased = 128,
            ParryPressed = 256
        }

        public readonly struct Edge
        {
            public EdgeKind Kind { get; }

            public uint AttackPressId { get; }

            public double RawTime { get; }

            public int Order { get; }

            internal Edge(EdgeKind kind, uint attackPressId, double rawTime, int order)
            {
                Kind = kind;
                AttackPressId = attackPressId;
                RawTime = rawTime;
                Order = order;
            }
        }

        private readonly struct Four<T> where T : struct
        {
            private readonly T _first;

            private readonly T _second;

            private readonly T _third;

            private readonly T _fourth;

            internal T this[int index] => index < 2 ? (index == 0 ? _first : _second) : (index == 2 ? _third : _fourth);

            internal Four(T first, T second, T third, T fourth)
            {
                _first = first;
                _second = second;
                _third = third;
                _fourth = fourth;
            }
        }
    }
}
