// Matches Steamworks.NET's own platform check, so this compiles out wherever Steamworks.NET does, and not only when it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
#define NUCLEUS_STEAMWORKS_ENABLED
#endif
#if NUCLEUS_STEAMWORKS_ENABLED
using UnityEditor;

namespace Nucleus.Integrations.Unity.Steamworks.Samples.DedicatedServer.Editor
{
    /// <summary>
    /// Inspector presentation for <see cref="DedicatedServerListing"/>: the bootstrap, and the server name, map and player limit it lists.
    /// </summary>
    [CustomEditor(typeof(DedicatedServerListing))]
    public class DedicatedServerListingEditor : UnityEditor.Editor
    {
        /// <summary>
        /// The script reference the inspector's first row shows.
        /// </summary>
        private SerializedProperty _scriptSerializedProperty;
        /// <summary>
        /// The Steam bootstrap this listing waits on.
        /// </summary>
        private SerializedProperty _steamBootstrapSerializedProperty;
        /// <summary>
        /// The server name this listing advertises.
        /// </summary>
        private SerializedProperty _serverNameSerializedProperty;
        /// <summary>
        /// The map name this listing advertises.
        /// </summary>
        private SerializedProperty _mapNameSerializedProperty;
        /// <summary>
        /// The player limit this listing advertises.
        /// </summary>
        private SerializedProperty _maximumPlayersSerializedProperty;
        /// <summary>
        /// The GUI skin this listing draws with.
        /// </summary>
        private SerializedProperty _guiSkinSerializedProperty;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            // Drawn here rather than by Nucleus, whose script row adds a second help button that ignores this component's HelpURL.
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(_scriptSerializedProperty);

            serializedObject.Update();
            EditorGUILayout.PropertyField(_steamBootstrapSerializedProperty);
            EditorGUILayout.PropertyField(_serverNameSerializedProperty);
            EditorGUILayout.PropertyField(_mapNameSerializedProperty);
            EditorGUILayout.PropertyField(_maximumPlayersSerializedProperty);
            EditorGUILayout.PropertyField(_guiSkinSerializedProperty);
            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// Finds each serialized property once, as the inspector opens, rather than on every repaint.
        /// </summary>
        private void OnEnable()
        {
            _scriptSerializedProperty = serializedObject.FindProperty("m_Script");
            _steamBootstrapSerializedProperty = serializedObject.FindProperty("_steamBootstrap");
            _serverNameSerializedProperty = serializedObject.FindProperty("_serverName");
            _mapNameSerializedProperty = serializedObject.FindProperty("_mapName");
            _maximumPlayersSerializedProperty = serializedObject.FindProperty("_maximumPlayers");
            _guiSkinSerializedProperty = serializedObject.FindProperty("_guiSkin");
        }
    }
}
#endif
