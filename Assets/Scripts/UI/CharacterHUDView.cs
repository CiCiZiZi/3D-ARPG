using UnityEngine;
using UnityEngine.UI;
using Game.Characters.Core;

namespace Game.UI
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    public sealed class CharacterHUDView : MonoBehaviour
    {
        [Header("场景与头顶资源条")]
        [SerializeField] private Character _initialCharacter;

        [SerializeField] private Camera _camera;

        [SerializeField] private Image _health;

        [SerializeField] private Image _interruption;

        [SerializeField] private Image _stagger;

        private RectTransform _rect;

        private CanvasGroup _group;

        private Transform _point;

        private float _distanceSquared;

        public Character Source { get; private set; }

        public float HealthFill { get; private set; }

        public float InterruptionFill { get; private set; }

        public float StaggerFill { get; private set; }

        public bool IsVisible { get; private set; }

        public Vector2 ScreenPosition => _rect.position;

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _group = GetComponent<CanvasGroup>();
            _group.alpha = 0f;
        }

        private void OnEnable()
        {
            Bind(_initialCharacter);
        }

        private void OnDisable()
        {
            Character resume = Source;
            Unbind();
            _initialCharacter = resume;
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void LateUpdate()
        {
            Project();
        }

        public void Bind(Character character)
        {
            if (_group == null)
            {
                _rect = (RectTransform)transform;
                _group = GetComponent<CanvasGroup>();
                _group.alpha = 0f;
            }

            Unbind();
            if (character == null)
            {
                return;
            }

            character.InitializeComponents();
            Source = _initialCharacter = character;
            _point = character.transform.Find("Points/HUDPoint");
            if (_camera == null)
            {
                _camera = Camera.main;
            }

            float distance = character.Combat.Config.HudVisibleDistance;
            _distanceSquared = distance * distance;
            OnHealth(character.Health.CurrentHP, character.Health.MaxHP);
            OnPoise(character.Combat.Interruption, character.Combat.MaxInterruption, character.Combat.Stagger, character.Combat.MaxStagger);
            character.Health.HealthChanged += OnHealth;
            character.Health.Died += Hide;
            character.Combat.PoiseChanged += OnPoise;
            Project();
        }

        public void Unbind()
        {
            if (Source != null)
            {
                Source.Health.HealthChanged -= OnHealth;
                Source.Health.Died -= Hide;
                Source.Combat.PoiseChanged -= OnPoise;
            }

            Source = _initialCharacter = null;
            _point = null;
            SetFill(_health, 0f);
            SetFill(_interruption, 0f);
            SetFill(_stagger, 0f);
            HealthFill = InterruptionFill = StaggerFill = 0f;
            Hide();
        }

        internal void Project()
        {
            if (Source == null || !Source.IsAlive || _point == null || _camera == null)
            {
                Hide();
                return;
            }

            Vector3 position = _point.position;
            Vector3 screen = _camera.WorldToScreenPoint(position);
            bool visible = screen.z > 0f && (position - _camera.transform.position).sqrMagnitude <= _distanceSquared;
            SetVisible(visible);
            if (visible)
            {
                _rect.position = new Vector3(screen.x, screen.y, 0f);
            }
        }

        private void OnHealth(float current, float max)
        {
            HealthFill = Mathf.Clamp01(current / max);
            SetFill(_health, HealthFill);
            if (!IsVisible && Source.IsAlive && current == max)
            {
                Project();
            }
        }

        private void OnPoise(float interruption, float maxInterruption, float stagger, float maxStagger)
        {
            InterruptionFill = Mathf.Clamp01(interruption / maxInterruption);
            StaggerFill = Mathf.Clamp01(stagger / maxStagger);
            SetFill(_interruption, InterruptionFill);
            SetFill(_stagger, StaggerFill);
        }

        private static void SetFill(Image image, float value)
        {
            if (image != null)
            {
                image.fillAmount = value;
            }
        }

        private void Hide() => SetVisible(false);

        private void SetVisible(bool visible)
        {
            if (IsVisible != visible)
            {
                IsVisible = visible;
                _group.alpha = visible ? 1f : 0f;
            }
        }
    }
}
