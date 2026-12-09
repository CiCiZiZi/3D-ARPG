using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Game.Characters.Core;
using Game.Characters.Movement;

namespace Game
{
    [DisallowMultipleComponent]
    public sealed class Stage1WhiteboxOverlay : MonoBehaviour
    {
        private const float Range = 12f;

        private const float Margin = 14f;

        private const float Row = 19f;

        private static readonly Color PanelColor = new Color(0.035f, 0.065f, 0.085f, 0.91f);

        private static readonly Color LabelColor = new Color(0.03f, 0.055f, 0.07f, 0.8f);

        private static readonly Color Accent = new Color(0.60f, 0.92f, 0.79f);

        [Header("白模场景")]
        [SerializeField] private Character _hero;

        [SerializeField] private Camera _camera;

        private Stage1TestStationMarker[] _stations;

        private GUIContent[] _titles;

        private Rect[] _labels;

        private readonly GUIContent _measure = new GUIContent();

        private CharacterMotorComponent _motor;

        private Font _font;

        private GUIStyle _heading;

        private GUIStyle _caption;

        private GUIStyle _body;

        private GUIStyle _value;

        private GUIStyle _tag;

        private bool _visible = true;

        private int _toggleFrame = -1;

        private int _leftCount;

        private int _landedCount;

        private LandingSample _lastLanding;

        private void Awake()
        {
            var stations = new List<Stage1TestStationMarker>();
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                stations.AddRange(root.GetComponentsInChildren<Stage1TestStationMarker>(true));
            }

            _stations = stations.ToArray();
            _titles = new GUIContent[_stations.Length];
            _labels = new Rect[_stations.Length];
            for (int index = 0; index < _stations.Length; index++)
            {
                _titles[index] = new GUIContent(_stations[index].Code + " " + _stations[index].Title);
            }

            _font = Font.CreateDynamicFontFromOSFont(new[]
            {
                "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "WenQuanYi Zen Hei", "Arial"
            }, 16);
        }

        private void OnEnable()
        {
            if (_hero != null)
            {
                // 根节点的 OnEnable 可能早于 Hero.Awake，直接取同一预制体上的 Motor。
                _motor = _hero.GetComponent<CharacterMotorComponent>();
                if (_motor != null)
                {
                    _motor.LeftGround += OnLeftGround;
                    _motor.Landed += OnLanded;
                }
            }
        }

        private void OnDisable()
        {
            if (_motor != null)
            {
                _motor.LeftGround -= OnLeftGround;
                _motor.Landed -= OnLanded;
            }
        }

        private void OnDestroy()
        {
            if (_font != null)
            {
                Destroy(_font);
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (_toggleFrame != Time.frameCount && Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                _toggleFrame = Time.frameCount;
                _visible = !_visible;
            }

            if (!_visible || _hero == null || _motor == null || _camera == null || _hero.Movement == null)
            {
                return;
            }

            if (_body == null)
            {
                CreateStyles();
            }

            float scale = Mathf.Min(1.5f, Mathf.Min(Screen.width / 1024f, Screen.height / 580f));
            if (scale <= 0f)
            {
                return;
            }

            float width = Screen.width / scale;
            float height = Screen.height / scale;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            try
            {
                Rect status = new Rect(Margin, Margin, 278f, 65f + Row * (_landedCount > 0 ? 16 : 13));
                Stage1TestStationMarker nearest = FindNearestStation();
                Rect card = nearest == null ? default : CardRect(nearest, width);
                DrawWorldLabels(nearest, scale, width, height, status, card);
                DrawStatus(status);
                if (nearest != null)
                {
                    DrawStationCard(card, nearest);
                }
            }
            finally
            {
                GUI.matrix = previousMatrix;
            }
        }

        private void OnLeftGround()
        {
            _leftCount++;
        }

        private void OnLanded(LandingSample sample)
        {
            _landedCount++;
            _lastLanding = sample;
        }

        private void CreateStyles()
        {
            _body = Style(14, FontStyle.Normal, Color.white);
            _body.wordWrap = true;
            _heading = Style(17, FontStyle.Bold, Color.white);
            _heading.wordWrap = true;
            _caption = Style(13, FontStyle.Bold, Accent);
            _value = Style(14, FontStyle.Normal, Color.white);
            _value.alignment = TextAnchor.MiddleRight;
            _tag = Style(14, FontStyle.Bold, Color.white);
            _tag.alignment = TextAnchor.MiddleCenter;
        }

        private GUIStyle Style(int size, FontStyle weight, Color color)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.font = _font != null ? _font : GUI.skin.font;
            style.fontSize = size;
            style.fontStyle = weight;
            style.normal.textColor = color;
            style.padding = new RectOffset(0, 0, 0, 0);
            return style;
        }

        private Stage1TestStationMarker FindNearestStation()
        {
            Stage1TestStationMarker nearest = null;
            float limit = Range * Range;
            Vector3 position = _hero.transform.position;
            foreach (Stage1TestStationMarker station in _stations)
            {
                if (station != null && station.isActiveAndEnabled)
                {
                    float distance = (station.transform.position - position).sqrMagnitude;
                    if (distance <= limit)
                    {
                        limit = distance;
                        nearest = station;
                    }
                }
            }

            return nearest;
        }

        private Rect CardRect(Stage1TestStationMarker station, float width)
        {
            const float CardWidth = 360f;
            float inner = CardWidth - 2f * Margin;
            float height = 2f * Margin + 60f + TextHeight(station.Title, _heading, inner)
                + TextHeight(station.HowToTest, _body, inner) + TextHeight(station.Expected, _body, inner) + 16f;
            return new Rect(width - CardWidth - Margin, Margin, CardWidth, height);
        }

        private float TextHeight(string text, GUIStyle style, float width)
        {
            _measure.text = text;
            return Mathf.Ceil(style.CalcHeight(_measure, width));
        }

        private void DrawWorldLabels(Stage1TestStationMarker nearest, float scale, float width, float height, Rect status, Rect card)
        {
            int drawn = 0;
            for (int index = 0; index < _stations.Length; index++)
            {
                Stage1TestStationMarker station = _stations[index];
                if (station == null || !station.isActiveAndEnabled)
                {
                    continue;
                }

                Vector3 screen = _camera.WorldToScreenPoint(station.WorldAnchor);
                if (screen.z < _camera.nearClipPlane || screen.z > _camera.farClipPlane || !_camera.pixelRect.Contains(screen))
                {
                    continue;
                }

                float tagWidth = _tag.CalcSize(_titles[index]).x + 16f;
                float x = Mathf.Clamp(screen.x / scale - tagWidth * 0.5f, 0f, width - tagWidth);
                float y = Mathf.Clamp(height - screen.y / scale - 24f, 0f, height - 24f);
                Rect tag = new Rect(x, y, tagWidth, 24f);
                if (tag.Overlaps(status))
                {
                    tag.y = status.yMax + 2f;
                }

                if (tag.Overlaps(card))
                {
                    tag.y = card.yMax + 2f;
                }

                for (int other = 0; other < drawn; other++)
                {
                    if (tag.Overlaps(_labels[other]))
                    {
                        tag.y = _labels[other].yMax + 2f;
                        other = -1;
                    }
                }

                tag.y = Mathf.Min(tag.y, height - tag.height);
                _labels[drawn++] = tag;
                Fill(tag, station == nearest ? new Color(0.08f, 0.30f, 0.25f, 0.95f) : LabelColor);
                GUI.Label(tag, _titles[index], _tag);
            }
        }

        private void DrawStatus(Rect rect)
        {
            Fill(rect, PanelColor);
            float x = rect.x + Margin;
            float y = rect.y + 10f;
            float w = rect.width - 2f * Margin;
            GUI.Label(new Rect(x, y, w, 25f), "角色状态", _heading);
            GUI.Label(new Rect(x, y, w, 24f), "F1  显示 / 隐藏", _value);
            y += 30f;
            StatusRow(x, ref y, w, "Gait", _hero.Movement.Gait.ToString());
            StatusRow(x, ref y, w, "IsStealth", Flag(_hero.Movement.IsStealth));
            StatusRow(x, ref y, w, "|PlanarVelocity|", Speed(_hero.Movement.PlanarVelocity.magnitude));
            StatusRow(x, ref y, w, "|ActualVelocity|", Speed(_motor.ActualVelocity.magnitude));
            StatusRow(x, ref y, w, "Animation.SpeedTarget", _hero.Animation != null ? Speed(_hero.Animation.SpeedTarget) : "—");
            StatusRow(x, ref y, w, "Mode", _motor.Mode.ToString());
            StatusRow(x, ref y, w, "Supported / NearGround", Flag(_motor.Supported) + " / " + Flag(_motor.NearGround));
            StatusRow(x, ref y, w, "IsSourceFalling", Flag(_motor.IsSourceFalling));
            StatusRow(x, ref y, w, "VerticalSpeed", Speed(_motor.VerticalSpeed));
            StatusRow(x, ref y, w, "SlideSpeed", Speed(_motor.SlideSpeed));
            StatusRow(x, ref y, w, "LeftGround / Landed", $"{_leftCount} / {_landedCount}");
            y += 5f;
            GUI.Label(new Rect(x, y, w, Row), "最近一次着地", _caption);
            y += Row;
            if (_landedCount == 0)
            {
                GUI.Label(new Rect(x, y, w, Row), "尚无着地样本", _body);
            }
            else
            {
                StatusRow(x, ref y, w, "SourceDrop", $"{_lastLanding.SourceDrop:F3} m");
                StatusRow(x, ref y, w, "GeometricDrop", $"{_lastLanding.GeometricDrop:F3} m");
                StatusRow(x, ref y, w, "Band", _lastLanding.Band.ToString());
                StatusRow(x, ref y, w, "RelativeSeverity", _lastLanding.RelativeSeverity.ToString("F3"));
            }
        }

        private void StatusRow(float x, ref float y, float width, string name, string value)
        {
            GUI.Label(new Rect(x, y, width, Row), name, _body);
            GUI.Label(new Rect(x, y, width, Row), value, _value);
            y += Row;
        }

        private static string Flag(bool value)
        {
            return value ? "是" : "否";
        }

        private static string Speed(float value)
        {
            return $"{value:F3} m/s";
        }

        private void DrawStationCard(Rect card, Stage1TestStationMarker station)
        {
            Fill(card, PanelColor);
            Fill(new Rect(card.x, card.y, 3f, card.height), Accent);
            float x = card.x + Margin;
            float y = card.y + Margin;
            float w = card.width - 2f * Margin;
            GUI.Label(new Rect(x, y, w, 20f), "测试点  " + station.Code, _caption);
            y += 20f;
            Paragraph(x, ref y, w, station.Title, _heading);
            GUI.Label(new Rect(x, y, w, 20f), "怎么测", _caption);
            y += 20f;
            Paragraph(x, ref y, w, station.HowToTest, _body);
            GUI.Label(new Rect(x, y, w, 20f), "预期通过条件", _caption);
            y += 20f;
            Paragraph(x, ref y, w, station.Expected, _body);
        }

        private void Paragraph(float x, ref float y, float width, string text, GUIStyle style)
        {
            float height = TextHeight(text, style, width);
            GUI.Label(new Rect(x, y, width, height), text, style);
            y += height + 8f;
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
