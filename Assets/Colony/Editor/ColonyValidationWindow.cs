using System.IO;
using UnityEditor;
using UnityEngine;

namespace Colony
{
    public sealed class ColonyValidationWindow : EditorWindow
    {
        const string Output = "Library/ColonyValidation.json";
        Vector2 scroll;
        static Report latest;

        [MenuItem("Colony/Validation report")]
        static void Open() => GetWindow<ColonyValidationWindow>("Colony").Show();

        internal static void Publish(Report report)
        {
            latest = report;
            File.WriteAllText(Output, report.Json());
            foreach (var c in report.checks)
            {
                if (c.ok) continue;
                var message = $"{c.name}: expected {c.expected}, actual {c.actual}";
                if (c.warning) Debug.LogWarning(message);
                else Debug.LogError(message);
            }
            if (!Application.isBatchMode) Open();
        }

        void OnGUI()
        {
            if (latest == null)
            {
                EditorGUILayout.LabelField("Run Colony/Validate golden or Colony/Build scene.");
                return;
            }
            EditorGUILayout.LabelField(latest.passed ? "PASS" : "FAIL", Output);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var c in latest.checks)
            {
                var type = c.ok ? MessageType.None : c.warning ? MessageType.Warning : MessageType.Error;
                EditorGUILayout.HelpBox($"{c.name}   expected {c.expected}   actual {c.actual}", type);
            }
            foreach (var value in latest.measurements)
                if (value.Key != "validation-a")
                    EditorGUILayout.LabelField(value.Key, value.Value?.ToString() ?? "");
            EditorGUILayout.EndScrollView();
        }
    }
}
