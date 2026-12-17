// Matches Steamworks.NET's own platform check, so this compiles out wherever Steamworks.NET does, and not only when it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
#define NUCLEUS_STEAMWORKS_ENABLED
#endif
#if NUCLEUS_STEAMWORKS_ENABLED
using UnityEditor;
using UnityEngine;

namespace Nucleus.Integrations.Unity.Steamworks.Samples.Editor
{
    /// <summary>
    /// Inspector presentation for <see cref="SteamBootstrap"/>: the App ID, or the game server option with its ports, listing and login token,
    /// and whether Steam is up and the local Steam ID while playing.
    /// </summary>
    [CustomEditor(typeof(SteamBootstrap))]
    public class SteamBootstrapEditor : UnityEditor.Editor
    {
        /// <summary>
        /// The script reference the inspector's first row shows.
        /// </summary>
        private SerializedProperty _scriptSerializedProperty;
        /// <summary>
        /// Whether this bootstrap signs in as a dedicated game server.
        /// </summary>
        private SerializedProperty _gameServerEnabledSerializedProperty;
        /// <summary>
        /// The App ID, shown only while not a game server.
        /// </summary>
        private SerializedProperty _appIdSerializedProperty;
        /// <summary>
        /// The game server's port.
        /// </summary>
        private SerializedProperty _gameServerPortSerializedProperty;
        /// <summary>
        /// The game server's query port.
        /// </summary>
        private SerializedProperty _gameServerQueryPortSerializedProperty;
        /// <summary>
        /// The folder name the game server reports.
        /// </summary>
        private SerializedProperty _gameServerModDirectorySerializedProperty;
        /// <summary>
        /// The game description the game server reports.
        /// </summary>
        private SerializedProperty _gameServerDescriptionSerializedProperty;
        /// <summary>
        /// The version the game server reports.
        /// </summary>
        private SerializedProperty _gameServerVersionSerializedProperty;
        /// <summary>
        /// The game server's login token.
        /// </summary>
        private SerializedProperty _gameServerLoginTokenSerializedProperty;

        /// <inheritdoc/>
        public override void OnInspectorGUI()
        {
            // Drawn here rather than by Nucleus, whose script row adds a second help button that ignores this component's HelpURL.
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(_scriptSerializedProperty);

            serializedObject.Update();

            // The relaunch check is the user's Steam only, so a game server hides it.
            if (!_gameServerEnabledSerializedProperty.boolValue)
                EditorGUILayout.PropertyField(_appIdSerializedProperty);

            EditorGUILayout.PropertyField(_gameServerEnabledSerializedProperty, new GUIContent("Game Server", _gameServerEnabledSerializedProperty.tooltip));

            using (new EditorGUI.IndentLevelScope())
            {
                if (_gameServerEnabledSerializedProperty.boolValue)
                {
                    EditorGUILayout.PropertyField(_gameServerPortSerializedProperty);
                    EditorGUILayout.PropertyField(_gameServerQueryPortSerializedProperty);
                    EditorGUILayout.PropertyField(_gameServerModDirectorySerializedProperty);
                    EditorGUILayout.PropertyField(_gameServerDescriptionSerializedProperty);
                    EditorGUILayout.PropertyField(_gameServerVersionSerializedProperty);
                    EditorGUILayout.PropertyField(_gameServerLoginTokenSerializedProperty);
                }
            }

            serializedObject.ApplyModifiedProperties();

            if (!EditorApplication.isPlaying)
                return;

            SteamBootstrap steamBootstrap = (SteamBootstrap)target;

            EditorGUILayout.LabelField("Steam Initialized", steamBootstrap.IsSteamInitialized.ToString());
            EditorGUILayout.LabelField("Steam ID", steamBootstrap.OwnSteamId.ToString());
        }

        /// <summary>
        /// Finds each serialized property once, as the inspector opens, rather than on every repaint.
        /// </summary>
        private void OnEnable()
        {
            _scriptSerializedProperty = serializedObject.FindProperty("m_Script");
            _gameServerEnabledSerializedProperty = serializedObject.FindProperty("_gameServerEnabled");
            _appIdSerializedProperty = serializedObject.FindProperty("_appId");
            _gameServerPortSerializedProperty = serializedObject.FindProperty("_gameServerPort");
            _gameServerQueryPortSerializedProperty = serializedObject.FindProperty("_gameServerQueryPort");
            _gameServerModDirectorySerializedProperty = serializedObject.FindProperty("_gameServerModDirectory");
            _gameServerDescriptionSerializedProperty = serializedObject.FindProperty("_gameServerDescription");
            _gameServerVersionSerializedProperty = serializedObject.FindProperty("_gameServerVersion");
            _gameServerLoginTokenSerializedProperty = serializedObject.FindProperty("_gameServerLoginToken");
        }
    }
}
#endif
