// Matches Steamworks.NET's own switch, so this compiles out wherever Steamworks.NET does, not only where it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
using System;

namespace Nucleus.Integrations.Unity.Transports
{
    /// <summary>
    /// The former name of <see cref="SteamSockets"/>.
    /// </summary>
    [Obsolete("SteamNetworkingTransport was renamed to SteamSockets; use SteamSockets instead.")]
    public class SteamNetworkingTransport : SteamSockets { }
}
#endif
