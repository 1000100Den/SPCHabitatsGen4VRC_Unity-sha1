using UnityEditor;
using UnityEngine;

namespace Colony
{
    public sealed class ColonyLightingWindow : EditorWindow
    {
        [SerializeField] SunAngle angle = SunSettings.DefaultAngle;
        [SerializeField] bool overrideDistance = SunSettings.OverrideDistance;

        [MenuItem("Colony/Build with lighting options")]
        static void Open() => GetWindow<ColonyLightingWindow>("Colony lighting");

        void OnGUI()
        {
            angle = (SunAngle)EditorGUILayout.EnumPopup("Sun angle", angle);
            var e = SunSettings.Euler(angle);
            EditorGUILayout.LabelField("Euler (degrees)", $"{e.x}, {e.y}, {e.z}");
            overrideDistance = EditorGUILayout.Toggle("Override shadow distance", overrideDistance);
            if (overrideDistance)
                EditorGUILayout.HelpBox($"Low {SunSettings.Low} m / Medium {SunSettings.Medium} m / High {SunSettings.High} m / Mobile {SunSettings.Mobile} m. Overrides user settings and may reduce performance.", MessageType.Warning);
            if (GUILayout.Button("Build scene")) ColonySceneBuilder.BuildWithLighting(angle, overrideDistance);
        }
    }
}
