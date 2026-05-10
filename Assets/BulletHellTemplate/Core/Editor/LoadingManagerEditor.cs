#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;

namespace BulletHellTemplate
{
    /// <summary>
    /// Custom inspector for <see cref="LoadingManager"/>.
    /// Displays grouped settings in separate boxes and automatically renders
    /// any new serialized fields in the "Other Settings" box.
    /// </summary>
    [CustomEditor(typeof(LoadingManager))]
    public class LoadingManagerEditor : Editor
    {
        // Serialized properties
        private SerializedProperty loadingTextProp;
        private SerializedProperty uiLoadingProp;
        private SerializedProperty loadingProgressBarProp;
        private SerializedProperty minimumLoadingTimeProp;
        private SerializedProperty hardCloseTimeoutProp;
        private SerializedProperty loadingAudioClipProp;
        private SerializedProperty loadingTagProp;

        private HashSet<string> handledProps;

        private readonly Color headerColor = new(0.12f, 0.45f, 0.80f);
        private readonly Color labelColor = new(0.255f, 0.412f, 0.882f);

        private void OnEnable()
        {
            loadingTextProp = serializedObject.FindProperty("loadingText");
            uiLoadingProp = serializedObject.FindProperty("uiLoading");
            loadingProgressBarProp = serializedObject.FindProperty("loadingProgressBar");
            minimumLoadingTimeProp = serializedObject.FindProperty("minimumLoadingTime");
            hardCloseTimeoutProp = serializedObject.FindProperty("hardCloseTimeout");
            loadingAudioClipProp = serializedObject.FindProperty("loadingAudioClip");
            loadingTagProp = serializedObject.FindProperty("loadingTag");

            handledProps = new HashSet<string>
            {
                "m_Script",
                loadingTextProp.name,
                uiLoadingProp.name,
                loadingProgressBarProp.name,
                minimumLoadingTimeProp.name,
                hardCloseTimeoutProp.name,
                loadingAudioClipProp.name,
                loadingTagProp.name
            };
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            const string logoPath = "Assets/BulletHellTemplate/Core/Editor/EditorLogo/bizachi.png";
            EditorUIUtils.DrawTitleHeader("Loading Manager", logoPath, headerColor);

            DrawUIElementsBox();
            DrawLoadingSettingsBox();
            DrawAudioSettingsBox();
            DrawOtherSettingsBox();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawUIElementsBox()
        {
            EditorGUILayout.BeginVertical("box");
            EditorUIUtils.DrawSubHeader("UI Elements", labelColor);
            EditorGUILayout.PropertyField(loadingTextProp, new GUIContent("Loading Text", "Displays the animated loading text."));
            EditorGUILayout.PropertyField(uiLoadingProp, new GUIContent("Loading UI", "Root GameObject of the loading screen."));
            EditorGUILayout.PropertyField(loadingProgressBarProp, new GUIContent("Progress Bar", "Optional progress bar for feedback."));
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space();
        }

        private void DrawLoadingSettingsBox()
        {
            EditorGUILayout.BeginVertical("box");
            EditorUIUtils.DrawSubHeader("Loading Settings", labelColor);
            EditorGUILayout.PropertyField(minimumLoadingTimeProp, new GUIContent("Minimum Loading Time", "Seconds the screen stays visible."));
            EditorGUILayout.PropertyField(hardCloseTimeoutProp, new GUIContent("Hard Close Timeout", "Maximum seconds before forced close."));
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space();
        }

        private void DrawAudioSettingsBox()
        {
            EditorGUILayout.BeginVertical("box");
            EditorUIUtils.DrawSubHeader("Audio Settings", labelColor);
            EditorGUILayout.PropertyField(loadingAudioClipProp, new GUIContent("Loading Audio Clip", "Clip played during loading."));
            EditorGUILayout.PropertyField(loadingTagProp, new GUIContent("Audio Tag", "Tag or mixer group used for loading audio."));
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space();
        }

        private void DrawOtherSettingsBox()
        {
            EditorGUILayout.BeginVertical("box");
            EditorUIUtils.DrawSubHeader("Other Settings", labelColor);

            var prop = serializedObject.GetIterator();
            prop.NextVisible(true);
            while (prop.NextVisible(false))
            {
                if (handledProps.Contains(prop.name))
                    continue;

                EditorGUILayout.PropertyField(prop, true);
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space();
        }
    }
}
#endif
