using UnityEngine;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage2GapTestStation : MonoBehaviour
    {
        [Header("缺口测试几何（在组件菜单中切换）")]
        [SerializeField] private GameObject _bridge;

        [SerializeField] private GameObject _nearObstacle;

        [SerializeField] private GameObject _farObstacle;

        [SerializeField, HideInInspector] private Condition _condition = Condition.Gap;

        public Condition Current => _condition;

        private void OnEnable()
        {
            if (_bridge != null && _nearObstacle != null && _farObstacle != null)
            {
                SetCondition(_condition);
            }
        }

        public void SetCondition(Condition condition)
        {
            _condition = condition;
            _bridge.SetActive(condition == Condition.GroundAhead);
            _nearObstacle.SetActive(condition == Condition.NearBox);
            _farObstacle.SetActive(condition == Condition.FarBox);
        }

        [ContextMenu("缺口/前方有地")]
        private void GroundAhead() => SetCondition(Condition.GroundAhead);

        [ContextMenu("缺口/仅缺地")]
        private void GapOnly() => SetCondition(Condition.Gap);

        [ContextMenu("缺口/第一盒阻挡")]
        private void NearBox() => SetCondition(Condition.NearBox);

        [ContextMenu("缺口/第二盒阻挡")]
        private void FarBox() => SetCondition(Condition.FarBox);

        public enum Condition
        {
            GroundAhead,
            Gap,
            NearBox,
            FarBox
        }
    }
}
