// Matches Steamworks.NET's own switch, so this compiles out wherever Steamworks.NET does, not only where it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
using Nucleus.Integrations.Unity.Transports;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Nucleus.Integrations.Unity.Editor
{
    /// <summary>
    /// Inspector presentation for <see cref="SteamHostMigration"/>: the shared host migration inspector, with the address an IP host is
    /// reached at. All presentation lives here per project convention.
    /// </summary>
    [CustomEditor(typeof(SteamHostMigration))]
    [CanEditMultipleObjects]
    public class SteamHostMigrationEditor : NetworkHostMigrationEditor
    {
        /// <summary>
        /// The address an IP host is reached at, published while migration is possible.
        /// </summary>
        private SerializedProperty _hostedAddressSerializedProperty;
        /// <summary>
        /// The Steam heading and hosted address, shown only for a host addressed by IP.
        /// </summary>
        private VisualElement _steamVisualElement;
        /// <summary>
        /// The transport beside the component, whose addressing decides whether the address is shown, or null when there is none.
        /// </summary>
        private SteamTransport _steamTransport;

        /// <inheritdoc/>
        /// <remarks>The transport's own edits are tracked too, since its addressing decides whether the address is shown.</remarks>
        protected override void BuildServiceSettings(VisualElement rootVisualElement)
        {
            _steamVisualElement = new();
            _steamVisualElement.Add(NucleusInspectorGUI.CreateHeading("Steam"));
            _steamVisualElement.Add(new PropertyField(_hostedAddressSerializedProperty));
            rootVisualElement.Add(_steamVisualElement);

            _steamTransport = ((SteamHostMigration)target).GetComponent<SteamTransport>();

            if (_steamTransport != null)
                _steamVisualElement.TrackSerializedObjectValue(new(_steamTransport), OnTransportChanged);
        }

        /// <inheritdoc/>
        protected override void Refresh()
        {
            base.Refresh();

            // Only a host addressed by IP has an address of its own to publish. A mixed selection shows it, so nothing in use is hidden.
            bool isHostedAddressShown = serializedObject.isEditingMultipleObjects || _steamTransport == null || _steamTransport.Addressing is SteamAddressing.IpAddress;

            NucleusInspectorGUI.SetDisplayed(_steamVisualElement, isHostedAddressShown);
        }

        /// <summary>
        /// Finds each serialized property once, as the inspector opens, rather than on every repaint.
        /// </summary>
        private void OnEnable() => _hostedAddressSerializedProperty = serializedObject.FindProperty("_hostedAddress");

        /// <summary>
        /// Shows or hides the address after the transport beside the component was edited.
        /// </summary>
        /// <param name="transportSerializedObject">The transport that was edited.</param>
        private void OnTransportChanged(SerializedObject transportSerializedObject) => Refresh();
    }
}
#endif
