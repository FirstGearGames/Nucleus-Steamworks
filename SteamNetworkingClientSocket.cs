// Matches Steamworks.NET's own switch, so this compiles out wherever Steamworks.NET does, not only where it is missing.
#if NUCLEUS_STEAMWORKS && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || UNITY_ANDROID || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using CodeBoost.Logging;
using Nucleus.Connections;
using Nucleus.Packets;
using Nucleus.Transports;
using Nucleus.Transports.Sockets;
using Steamworks;

namespace Nucleus.Integrations.Unity.Transports
{
    /// <summary>
    /// The client side of a <see cref="SteamSockets"/>. Connects to <see cref="SteamSockets.RemoteSteamId"/> or
    /// <see cref="SteamSockets.RemoteAddress"/>, or pairs with this peer's own server inside the process when it hosts.
    /// </summary>
    public class SteamNetworkingClientSocket : CommonSocket
    {
        /// <inheritdoc/>
        public override bool IsServer { get; protected set; } = false;

        /// <inheritdoc/>
        public override bool IsEmulated { get; protected set; } = false;

        /// <summary>
        /// Whether the last connect was closed by the far end before it opened, rather than timing out or failing on this peer.
        /// </summary>
        /// <remarks>Set by a connect and kept after it fails, so whoever asked can tell a peer that refused from one that never answered.</remarks>
        internal bool IsLastConnectRefused { get; private set; }

        /// <summary>
        /// Native message pointers filled by each receive call.
        /// </summary>
        private readonly IntPtr[] _messages = new IntPtr[SteamMessages.MaximumMessagesPerReceive];

        /// <summary>
        /// The arrays each send and the link's lanes are handed to Steam in.
        /// </summary>
        private readonly SteamSendBuffers _sendBuffers = new();

        /// <summary>
        /// The connection to a remote server, or invalid while disconnected or paired in process.
        /// </summary>
        private HSteamNetConnection _steamConnection = HSteamNetConnection.Invalid;

        /// <summary>
        /// This transport's own server socket while this client is paired with it in process, or null.
        /// </summary>
        /// <remarks>A paired client never touches Steam: packets pass between the two sockets as pooled copies.</remarks>
        private SteamNetworkingServerSocket _pairedServerSocket;

        /// <summary>
        /// Steam's report of the connection opening and closing.
        /// </summary>
        private Callback<SteamNetConnectionStatusChangedCallback_t> _connectionStatusChangedCallback;

        /// <summary>
        /// True once Steam reports the connection open.
        /// </summary>
        private bool _isSteamConnected;

        /// <summary>
        /// True once Steam reports the connection closed, until the engine is told.
        /// </summary>
        private bool _isSteamClosed;

        /// <summary>
        /// True when the link drop is due on the next receive pass.
        /// </summary>
        /// <remarks>
        /// A close is applied one pass after it is seen, so the messages read in the pass that saw it, a kick's reason among them, reach
        /// the game before it hears the link has gone.
        /// </remarks>
        private bool _isLinkDropDue;

        /// <summary>
        /// Stands in as the sender on inbound packets.
        /// </summary>
        /// <remarks>
        /// The engine attributes a client's inbound packet through the transport, so the server socket's own Connection serves. That
        /// Connection holds this link's applied-tick watermarks, so it is recycled with the link unless this peer is hosting.
        /// </remarks>
        private Connection _serverStandIn;

        /// <summary>
        /// How often a connect checks whether Steam has answered.
        /// </summary>
        private const int ConnectPollIntervalMilliseconds = 5;

        /// <summary>
        /// Steam's own connecting timeout, in seconds, which bounds the wait for its network config when nothing else does.
        /// </summary>
        private const uint SteamConnectingTimeoutSeconds = 10;

        /// <summary>
        /// Why this client closed its link, as the server's close log reads.
        /// </summary>
        private const string DisconnectedReason = "The client disconnected.";
        /// <summary>
        /// Why this client closed a link that reached a server other than the one it expected, as the server's close log reads.
        /// </summary>
        private const string UnexpectedServerReason = "The client expected a server with another Steam ID.";

        /// <summary>
        /// Creates a new instance.
        /// </summary>
        public SteamNetworkingClientSocket() { }

        /// <inheritdoc/>
        public override void Initialize(Transport transport)
        {
            base.Initialize(transport);
            InitializeConnection();
        }

        /// <summary>
        /// Pairs with this peer's own server when it hosts, or otherwise connects to the configured Steam ID or IP address and reports
        /// connected once Steam has.
        /// </summary>
        /// <returns>The result of the state change.</returns>
        /// <remarks>
        /// Gives up after <see cref="SteamSockets.ConnectTimeoutMilliseconds"/>, or when Steam does if that is zero.
        /// </remarks>
        protected override async Task<ConnectionStateChangeResult> ConnectAsync()
        {
            // A link already up, or on its way up, is left as it is.
            if (State is LocalConnectionState.Connected or LocalConnectionState.Connecting || _steamConnection != HSteamNetConnection.Invalid)
                return ConnectionStateChangeResult.AlreadyInState;

            SteamSockets steamSockets = (SteamSockets)Transport;
            SteamNetworkingServerSocket serverSocket = steamSockets.ServerSocket;
            ulong remoteSteamId = steamSockets.RemoteSteamId;
            uint connectTimeoutMilliseconds = steamSockets.ConnectTimeoutMilliseconds;

            IsLastConnectRefused = false;

            // A link the server closed is released here before the next one is made.
            ReleaseSteam();

            /* Recycled rather than reused, so a new link carries none of the last one's identity, authentication or watermarks. The
             * stand-in is kept only by a host, whose server socket is live and whose Connection describes the server it is running. */
            RecycleConnection();

            if (SteamSocketsInterface.IsShutDown(isGameServer: false))
            {
                Logger<SteamNetworkingClientSocket>.LogError("Steam is not initialized, so the client cannot start. Make sure Steam is initialized before the client starts.");

                return AbandonConnect();
            }

            bool isHosting = serverSocket.State is LocalConnectionState.Connected;

            serverSocket.RecycleStandInUnlessHosting();

            _serverStandIn = serverSocket.Connection;

            SteamAddressing addressing = steamSockets.Addressing;
            // A fake IP address is dialled exactly as a real one is; Steam recognises it and routes the link over its relay.
            bool isIpAddressing = addressing is SteamAddressing.IpAddress or SteamAddressing.FakeIp;
            string remoteAddress = steamSockets.RemoteAddress;
            ushort port = steamSockets.Configuration.ServerPort;
            SteamNetworkingIPAddr remoteIpAddress = default;
            bool isRemoteIpAddressRead = isIpAddressing && SteamSocketsInterface.TryParseIpAddress(remoteAddress, port, out remoteIpAddress);

            if (isHosting)
            {
                bool isOwnServerNamed = addressing switch
                {
                    SteamAddressing.IpAddress => string.IsNullOrEmpty(remoteAddress) || isRemoteIpAddressRead && remoteIpAddress.IsLocalHost() && remoteIpAddress.m_port == port,
                    SteamAddressing.FakeIp => string.IsNullOrEmpty(remoteAddress) || remoteAddress == steamSockets.HostedFakeAddress,
                    _ => remoteSteamId == 0 || remoteSteamId == SteamSocketsInterface.GetSteamId(serverSocket.IsGameServer),
                };

                if (isOwnServerNamed)
                    return ConnectLocallyPaired(serverSocket);
            }

            if (isIpAddressing ? !isRemoteIpAddressRead || string.IsNullOrEmpty(remoteAddress) : remoteSteamId == 0)
            {
                Logger<SteamNetworkingClientSocket>.LogError(isIpAddressing
                    ? $"[{remoteAddress}] is not a server address. Set [{nameof(SteamSockets)}.{nameof(SteamSockets.RemoteAddress)}] to the server's IP address before connecting."
                    : $"No server to connect to. Set [{nameof(SteamSockets)}.{nameof(SteamSockets.RemoteSteamId)}] to the host's Steam ID before connecting.");

                return ConnectionStateChangeResult.UnspecifiedError;
            }

            string remoteTarget = isIpAddressing ? remoteAddress : remoteSteamId.ToString();
            long nowTimestamp = Stopwatch.GetTimestamp();
            long deadlineTimestamp = connectTimeoutMilliseconds == 0 ? long.MaxValue : nowTimestamp + connectTimeoutMilliseconds * Stopwatch.Frequency / 1000;
            long networkConfigDeadlineTimestamp = Math.Min(deadlineTimestamp, nowTimestamp + SteamConnectingTimeoutSeconds * Stopwatch.Frequency);
            bool isShutDown = false;

            SteamSocketsInterface.InitRelayNetworkAccess(isGameServer: false);
            steamSockets.ApplyNetworkConditions();

            /* A dial made before Steam has its network config fails at once, as happens straight after Steam starts, so the dial waits for
             * it inside the connect's deadline. With no deadline it waits as long as Steam would let the link connect, then dials anyway and
             * leaves the failure to Steam. Steam can shut down during a wait, after which no call may be made on it. */
            while (!SteamSocketsInterface.IsNetworkConfigSettled() && Stopwatch.GetTimestamp() < networkConfigDeadlineTimestamp)
            {
                await Task.Delay(ConnectPollIntervalMilliseconds);

                isShutDown = SteamSocketsInterface.IsShutDown(isGameServer: false);

                if (isShutDown)
                    break;
            }

            if (isShutDown || Stopwatch.GetTimestamp() >= deadlineTimestamp && !SteamSocketsInterface.IsNetworkConfigSettled())
            {
                Logger<SteamNetworkingClientSocket>.LogError($"Could not connect to [{remoteTarget}]: {(isShutDown ? "Steam was shut down" : "Steam's network config did not arrive in time")}.");

                return AbandonConnect();
            }

            _connectionStatusChangedCallback = SteamSocketsInterface.CreateStatusCallback(isGameServer: false, OnConnectionStatusChanged);
            SteamNetworkingConfigValue_t[] connectionOptions = SteamSocketsInterface.CreateConnectionOptions(steamSockets, isServer: false);
            _steamConnection = isIpAddressing ? SteamSocketsInterface.ConnectByIPAddress(ref remoteIpAddress, connectionOptions) : SteamSocketsInterface.ConnectP2P(remoteSteamId, connectionOptions);

            if (_steamConnection == HSteamNetConnection.Invalid)
            {
                Logger<SteamNetworkingClientSocket>.LogError($"Steam refused to connect to [{remoteTarget}]. Make sure Steam is initialized before the client starts.");

                return AbandonConnect();
            }

            SteamSocketsInterface.ConfigureLanes(isGameServer: false, _steamConnection, _sendBuffers.LanePriorities, _sendBuffers.LaneWeights);

            /* Read again after every wait: Steam's callback pump, which sets these, runs on this thread between them. A Steam shut down
             * meanwhile raises nothing more, so that ends the wait too. */
            while (!_isSteamConnected && !_isSteamClosed && Stopwatch.GetTimestamp() < deadlineTimestamp)
            {
                isShutDown = SteamSocketsInterface.IsShutDown(isGameServer: false);

                if (isShutDown)
                    break;

                await Task.Delay(ConnectPollIntervalMilliseconds);
            }

            if (!_isSteamConnected)
            {
                Logger<SteamNetworkingClientSocket>.LogError($"Could not connect to [{remoteTarget}]{(isShutDown ? ": Steam was shut down" : string.Empty)}.");

                return AbandonConnect();
            }

            // Checked once the link is up, when Steam has authenticated whoever answered at the address.
            if (isIpAddressing && !IsExpectedServer(steamSockets.ExpectedServerSteamId, remoteTarget))
            {
                SteamSocketsInterface.CloseConnection(isGameServer: false, _steamConnection, UnexpectedServerReason, isLingerEnabled: false);
                _steamConnection = HSteamNetConnection.Invalid;

                return AbandonConnect();
            }

            if (!TryDriveLocalStateTo(NetworkRole.Client, LocalConnectionState.Connected))
                return AbandonConnect();

            return ConnectionStateChangeResult.Success;
        }

        /// <summary>
        /// Joins this peer's own server inside the process, without Steam.
        /// </summary>
        /// <param name="serverSocket">This transport's server socket, already listening.</param>
        /// <returns>The result of the state change.</returns>
        /// <remarks>
        /// This socket's own Connection becomes the server's roster entry for it rather than a second one being minted, so every check
        /// asking whether the peer over there is this peer answers by identity. This socket stays that Connection's only owner.
        /// </remarks>
        private ConnectionStateChangeResult ConnectLocallyPaired(SteamNetworkingServerSocket serverSocket)
        {
            if (!TryDriveLocalStateTo(NetworkRole.Client, LocalConnectionState.Connected))
            {
                TransportManager.SetLocalConnectionState(NetworkRole.Client, LocalConnectionState.Disconnected, Connection);

                return ConnectionStateChangeResult.UnspecifiedError;
            }

            /* Set before the pairing is made: making it runs this peer's whole authentication synchronously, and anything sent from inside
             * that must find this socket already paired. */
            _pairedServerSocket = serverSocket;

            if (serverSocket.EnsurePairLocalClient())
                return ConnectionStateChangeResult.Success;

            _pairedServerSocket = null;

            TransportManager.SetLocalConnectionState(NetworkRole.Client, LocalConnectionState.Disconnected, Connection);

            return ConnectionStateChangeResult.InvalidSocketState;
        }

        /// <inheritdoc/>
        protected override Task<ConnectionStateChangeResult> DisconnectAsync()
        {
            /* A paired link has no Steam connection to close and no far end to tell: the peer is this process. The server socket hears the
             * drop and unpairs while the link's id still names its roster entry, and the unpair below is a backstop. */
            if (_pairedServerSocket is not null)
            {
                SteamNetworkingServerSocket pairedServerSocket = _pairedServerSocket;

                if (!TryDriveLocalStateTo(NetworkRole.Client, LocalConnectionState.Disconnected))
                    return GetResultTask(ConnectionStateChangeResult.UnspecifiedError);

                pairedServerSocket.UnpairLocalClient();

                // Only while still down: a handler raised by the drop may already have started the next link.
                if (State is LocalConnectionState.Disconnected)
                    RecycleConnection();

                return GetResultTask(ConnectionStateChangeResult.Success);
            }

            if (_steamConnection == HSteamNetConnection.Invalid)
                return GetResultTask(ConnectionStateChangeResult.AlreadyInState);

            ReleaseSteam();

            ConnectionStateChangeResult connectionStateChangeResult = TryDriveLocalStateTo(NetworkRole.Client, LocalConnectionState.Disconnected) ? ConnectionStateChangeResult.Success : ConnectionStateChangeResult.UnspecifiedError;

            /* Recycled at the stop, after the walk, and only while still down, so nothing between two links reads a Connection carrying the
             * last one's state. The stand-in goes with it unless this peer is still hosting. */
            if (State is not LocalConnectionState.Disconnected)
                return GetResultTask(connectionStateChangeResult);

            RecycleConnection();

            ((SteamSockets)Transport).ServerSocket.RecycleStandInUnlessHosting();

            return GetResultTask(connectionStateChangeResult);
        }

        /// <inheritdoc/>
        protected override void SendPacket(OutgoingPacket outgoingPacket)
        {
            if (_pairedServerSocket is not null)
            {
                if (State is not LocalConnectionState.Connected)
                {
                    Nucleus.Managers.Transports.TransportManager.NotifyPacketFailed(outgoingPacket);

                    return;
                }

                _pairedServerSocket.ReceiveLocalPacket(outgoingPacket);
                Nucleus.Managers.Transports.TransportManager.NotifyPacketOffloaded(outgoingPacket);

                return;
            }

            if (State is not LocalConnectionState.Connected || _steamConnection == HSteamNetConnection.Invalid || SteamSocketsInterface.IsShutDown(isGameServer: false))
            {
                Nucleus.Managers.Transports.TransportManager.NotifyPacketFailed(outgoingPacket);

                return;
            }

            EResult sendResult = SteamMessages.Send(isGameServer: false, _steamConnection, outgoingPacket.Channel, outgoingPacket.Payload, _sendBuffers);

            if (sendResult is EResult.k_EResultOK)
            {
                Nucleus.Managers.Transports.TransportManager.NotifyPacketOffloaded(outgoingPacket);

                return;
            }

            Nucleus.Managers.Transports.TransportManager.NotifyPacketFailed(outgoingPacket);

            ((SteamSockets)Transport).RaiseSendFailed(NetworkRole.Client, outgoingPacket.Receiver, outgoingPacket.Channel, sendResult);
        }

        /// <inheritdoc/>
        /// <remarks>Called by the network loop from Unity's <c>Update</c>, so this is the main thread.</remarks>
        protected override void ReceivePackets(ref List<IncomingPacket> receivedPackets)
        {
            if (_isLinkDropDue)
            {
                _isLinkDropDue = false;

                _ = DisconnectAsync();

                return;
            }

            /* A paired link takes what its server socket queued for it, copying each packet so the Writer the server still holds can go
             * back, the same hand-over an offline transport makes. */
            if (_pairedServerSocket is not null)
            {
                if (State is LocalConnectionState.Connected)
                    _pairedServerSocket.HandOverToPairedClient(receivedPackets);

                return;
            }

            if (_steamConnection == HSteamNetConnection.Invalid || _serverStandIn is null)
                return;

            // A Steam shut down under a live link took the link with it, and Steamworks.NET throws on any further call.
            if (SteamSocketsInterface.IsShutDown(isGameServer: false))
            {
                Logger<SteamNetworkingClientSocket>.LogWarning("Steam was shut down while the client was connected, so the client stopped. Shut Steam down only after the transport stops.");

                _ = DisconnectAsync();

                return;
            }

            int messageCount;

            do
            {
                messageCount = SteamSocketsInterface.ReceiveMessagesOnConnection(isGameServer: false, _steamConnection, _messages);

                for (int i = 0; i < messageCount; i++)
                {
                    ArraySegment<byte> payload = SteamMessages.TakePayload(_messages[i], out _, out Channel channel);
                    receivedPackets.Add(new(payload, channel, _serverStandIn));
                }
            } while (messageCount == _messages.Length);

            // Steam still hands over what arrived before a close, so the drop waits until those messages have been read.
            if (_isSteamClosed && State is LocalConnectionState.Connected)
                _isLinkDropDue = true;
        }

        /// <summary>
        /// Called by the server socket when it ends the in-process pairing, by a kick, a refusal or the server stopping.
        /// </summary>
        /// <remarks>
        /// Nothing else would drop this link, so the drop is held for the loop as a close read off a socket is. Idempotent, so a client
        /// disconnect and a server stop that both reach it leave this socket as either alone would.
        /// </remarks>
        internal void NotifyLocalPairingStopped()
        {
            _pairedServerSocket = null;

            if (State is LocalConnectionState.Connected)
                DeferLocalClientLinkDrop();
        }

        /// <summary>
        /// Reads Steam's live status of the link to the server.
        /// </summary>
        /// <param name="connection">This socket's own Connection, or the one inbound packets from the server are attributed to.</param>
        /// <param name="steamConnectionStatus">The status, when there is a Steam link to read.</param>
        /// <returns>True when <paramref name="connection"/> names this client's Steam link; a paired client has none.</returns>
        internal bool TryGetSteamConnectionStatus(Connection connection, out SteamConnectionStatus steamConnectionStatus)
        {
            if (connection is not null && _pairedServerSocket is null && (ReferenceEquals(connection, Connection) || ReferenceEquals(connection, _serverStandIn)))
                return SteamSocketsInterface.TryGetSteamConnectionStatus(isGameServer: false, _steamConnection, out steamConnectionStatus);

            steamConnectionStatus = default;

            return false;
        }

        /// <summary>
        /// Reads the identity Steam authenticated for the server this client is linked to over Steam.
        /// </summary>
        /// <param name="serverIdentity">The server's identity.</param>
        /// <returns>True when this client has a Steam link to read it from; a paired client has none.</returns>
        internal bool TryGetServerIdentity(out SteamNetworkingIdentity serverIdentity)
        {
            serverIdentity = default;

            return _pairedServerSocket is null && _steamConnection != HSteamNetConnection.Invalid && SteamSocketsInterface.TryGetRemoteIdentity(isGameServer: false, _steamConnection, out serverIdentity);
        }

        /// <summary>
        /// Returns whether the server this client's link reached is the one it expects, logging why not when it is not.
        /// </summary>
        /// <param name="expectedServerSteamId">The Steam ID the server must have, or <see cref="SteamSockets.UnsetSteamId"/> to accept any.</param>
        /// <param name="remoteTarget">Where the link was dialled, for the log.</param>
        /// <returns>True when nothing is expected, or when Steam authenticated the server as the expected Steam ID.</returns>
        private bool IsExpectedServer(ulong expectedServerSteamId, string remoteTarget)
        {
            if (expectedServerSteamId is SteamSockets.UnsetSteamId)
                return true;

            SteamNetworkingSockets.GetConnectionInfo(_steamConnection, out SteamNetConnectionInfo_t connectionInfo);

            ulong serverSteamId = connectionInfo.m_identityRemote.GetSteamID64();
            bool isServerAuthenticated = (connectionInfo.m_nFlags & Constants.k_nSteamNetworkConnectionInfoFlags_Unauthenticated) == 0;

            if (isServerAuthenticated && serverSteamId == expectedServerSteamId)
                return true;

            Logger<SteamNetworkingClientSocket>.LogWarning($"Refused the server at [{remoteTarget}]: Steam {(isServerAuthenticated ? $"authenticated it as [{serverSteamId}]" : "could not authenticate it")}, not as the expected [{expectedServerSteamId}].");

            return false;
        }

        /// <summary>
        /// Handles Steam's report of the connection changing state. Raised from inside Steam's callback pump on the main thread.
        /// </summary>
        /// <param name="statusChanged">What changed.</param>
        private void OnConnectionStatusChanged(SteamNetConnectionStatusChangedCallback_t statusChanged)
        {
            if (statusChanged.m_hConn != _steamConnection)
                return;

            switch (statusChanged.m_info.m_eState)
            {
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                    _isSteamConnected = true;

                    return;
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                    SteamSocketsInterface.LogClosed(in statusChanged.m_info, "The link to the server");

                    if (!_isSteamConnected)
                        IsLastConnectRefused = statusChanged.m_info.m_eState is ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer;

                    _isSteamClosed = true;

                    return;
            }
        }

        /// <summary>
        /// Unwinds a failed connect, leaving the socket as it was before it was tried.
        /// </summary>
        /// <returns>An unspecified failure, for the caller to return.</returns>
        private ConnectionStateChangeResult AbandonConnect()
        {
            ReleaseSteam();

            TransportManager.SetLocalConnectionState(NetworkRole.Client, LocalConnectionState.Disconnected, Connection);

            return ConnectionStateChangeResult.UnspecifiedError;
        }

        /// <summary>
        /// Closes the connection and stops listening for Steam's callbacks.
        /// </summary>
        /// <remarks>A Steam already shut down has closed the connection itself, so its handle is only forgotten then.</remarks>
        private void ReleaseSteam()
        {
            _connectionStatusChangedCallback?.Dispose();
            _connectionStatusChangedCallback = null;

            if (_steamConnection != HSteamNetConnection.Invalid)
            {
                if (!SteamSocketsInterface.IsShutDown(isGameServer: false))
                    SteamSocketsInterface.CloseConnection(isGameServer: false, _steamConnection, DisconnectedReason, isLingerEnabled: false);

                _steamConnection = HSteamNetConnection.Invalid;
            }

            _isSteamConnected = false;
            _isSteamClosed = false;
            _isLinkDropDue = false;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// A paired link has already been dropped by the time a socket is returned, its disconnect being what ends the pairing, so it is
        /// only forgotten here.
        /// </remarks>
        public override void OnReturn()
        {
            ReleaseSteam();

            _pairedServerSocket = null;
            _serverStandIn = null;

            base.OnReturn();
        }
    }
}
#endif
