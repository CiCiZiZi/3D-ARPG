using UnityEngine;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage1TestStationMarker : MonoBehaviour
    {
        [Header("验收说明")]
        [SerializeField] private string _code;

        [SerializeField] private string _title;

        [SerializeField, TextArea(2, 5)] private string _howToTest;

        [SerializeField, TextArea(2, 6)] private string _expected;

        [Header("标签位置")]
        [SerializeField] private Vector3 _anchorOffset = new Vector3(0f, 2.2f, 0f);

        public string Code => _code;

        public string Title => _title;

        public string HowToTest => _howToTest;

        public string Expected => _expected;

        public Vector3 AnchorOffset => _anchorOffset;

        public Vector3 WorldAnchor => transform.TransformPoint(_anchorOffset);
    }
}
