// Matches Steamworks.NET's own switch, so this compiles out wherever Steamworks.NET does, not only where it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
using Steamworks;

namespace Nucleus.Integrations.Unity.Transports
{
    /// <summary>
    /// Steam's live view of one link: its ping, its quality each way, its rates and what is still queued on it.
    /// </summary>
    /// <remarks>
    /// Read through <see cref="SteamSockets.TryGetSteamConnectionStatus"/>. Steam measures these itself, beside the engine's own round
    /// trip time.
    /// </remarks>
    public readonly struct SteamConnectionStatus
    {
        /// <summary>
        /// Steam's current estimate of the round trip time, in milliseconds.
        /// </summary>
        public int PingMilliseconds { get; }

        /// <summary>
        /// The share of packets this side received intact, from 0 to 1, or a negative value while Steam has no measurement.
        /// </summary>
        public float LocalQuality { get; }

        /// <summary>
        /// The share of packets the other side received intact, from 0 to 1, or a negative value while Steam has no measurement.
        /// </summary>
        public float RemoteQuality { get; }

        /// <summary>
        /// The bytes a second currently sent.
        /// </summary>
        public float OutBytesPerSecond { get; }

        /// <summary>
        /// The bytes a second currently received.
        /// </summary>
        public float InBytesPerSecond { get; }

        /// <summary>
        /// The rate Steam is sending at, in bytes a second.
        /// </summary>
        public uint SendRateBytesPerSecond { get; }

        /// <summary>
        /// The reliable bytes queued and not yet sent.
        /// </summary>
        /// <remarks>A figure that keeps growing means the link cannot keep up, and Steam will soon refuse a send.</remarks>
        public uint PendingReliableBytes { get; }

        /// <summary>
        /// The unreliable bytes queued and not yet sent.
        /// </summary>
        public uint PendingUnreliableBytes { get; }

        /// <summary>
        /// The reliable bytes sent and not yet acknowledged.
        /// </summary>
        public uint SentUnacknowledgedReliableBytes { get; }

        /// <summary>
        /// Creates a new instance from Steam's own status.
        /// </summary>
        /// <param name="realTimeStatus">The status Steam reported.</param>
        internal SteamConnectionStatus(in SteamNetConnectionRealTimeStatus_t realTimeStatus)
        {
            PingMilliseconds = realTimeStatus.m_nPing;
            LocalQuality = realTimeStatus.m_flConnectionQualityLocal;
            RemoteQuality = realTimeStatus.m_flConnectionQualityRemote;
            OutBytesPerSecond = realTimeStatus.m_flOutBytesPerSec;
            InBytesPerSecond = realTimeStatus.m_flInBytesPerSec;
            SendRateBytesPerSecond = (uint)realTimeStatus.m_nSendRateBytesPerSecond;
            PendingReliableBytes = (uint)realTimeStatus.m_cbPendingReliable;
            PendingUnreliableBytes = (uint)realTimeStatus.m_cbPendingUnreliable;
            SentUnacknowledgedReliableBytes = (uint)realTimeStatus.m_cbSentUnackedReliable;
        }
    }
}
#endif
