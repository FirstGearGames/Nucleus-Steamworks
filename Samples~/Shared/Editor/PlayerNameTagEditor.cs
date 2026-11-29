// Matches Steamworks.NET's own platform check, so this compiles out wherever Steamworks.NET does, and not only when it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
#define NUCLEUS_STEAMWORKS_ENABLED
#endif
#if NUCLEUS_STEAMWORKS_ENABLED
using UnityEditor;

namespace Nucleus.Integrations.Unity.Steamworks.Samples.Editor
{
    /// <summary>
    /// Inspector presentation for <see cref="PlayerNameTag"/>: the skin, the height above the object, and the speaking icon with its
    /// size, which is drawn only once an icon is set.
    /// </summary>
    [CustomEditor(typeof(PlayerNameTag))]
    public class PlayerNameTagEditor : UnityEditor.Editor
    {
        /// <summary>
        /// The script reference the inspector's first row shows.
        /// </summary>
        private SerializedProperty _scriptSerializedProperty;
        /// <summary>
        /// The GUI skin this name tag draws with.
        /// </summary>
        private SerializedProperty _guiSkinSerializedProperty;
        /// <summary>
        /// The height the name tag is held above the object.
        /// </summary>
        private SerializedProperty _heightOffsetSerializedProperty;
        /// <summary>
        /// The speaking icon, drawn only once it is set.
        /// </summary>
        private SerializedProperty _speakingIconSerializedProperty;
        /// <summary>
        /// The speaking icon's size.
        /// </summary>
        private SerializedProperty _speakingIconSizeSerializedProperty;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            // Drawn here rather than by Nucleus, whose script row adds a second help button that ignores this component's HelpURL.
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(_scriptSerializedProperty);

            serializedObject.Update();
            EditorGUILayout.PropertyField(_guiSkinSerializedProperty);
            EditorGUILayout.PropertyField(_heightOffsetSerializedProperty);
            EditorGUILayout.PropertyField(_speakingIconSerializedProperty);

            using (new EditorGUI.IndentLevelScope())
            {
                if (_speakingIconSerializedProperty.objectReferenceValue != null)
                    EditorGUILayout.PropertyField(_speakingIconSizeSerializedProperty);
            }

            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// Finds each serialized property once, as the inspector opens, rather than on every repaint.
        /// </summary>
        private void OnEnable()
        {
            _scriptSerializedProperty = serializedObject.FindProperty("m_Script");
            _guiSkinSerializedProperty = serializedObject.FindProperty("_guiSkin");
            _heightOffsetSerializedProperty = serializedObject.FindProperty("_heightOffset");
            _speakingIconSerializedProperty = serializedObject.FindProperty("_speakingIcon");
            _speakingIconSizeSerializedProperty = serializedObject.FindProperty("_speakingIconSize");
        }
    }
}
#endif
