using UnityEngine;
using UnityEditor;

namespace Game.Editor
{
    public static class Stage1TestStationGizmos
    {
        private static GUIStyle _label;

        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected)]
        private static void DrawStation(Stage1TestStationMarker station, GizmoType type)
        {
            if (_label == null)
            {
                _label = new GUIStyle(EditorStyles.whiteBoldLabel);
                _label.normal.background = Texture2D.grayTexture;
                _label.padding = new RectOffset(5, 5, 2, 2);
                _label.alignment = TextAnchor.MiddleCenter;
            }

            Handles.Label(station.WorldAnchor, station.Code + " " + station.Title, _label);
        }
    }
}
