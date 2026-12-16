using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Netcode;
using UnityEngine;
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// NGO 3.3.0 NetworkTransport backed directly by Valve SteamNetworkingSockets (Steam Datagram Relay / SDR).
    /// Enables 2-4 player Host-Authority Co-op over Valve's relay servers with zero port forwarding.
    /// Guarantees zero network activity or background worlds until StartServer() or StartClient() is explicitly called.
    /// </summary>
    public sealed class SteamNetworkingSocketsTransport : NetworkTransport
    {
        public const int DefaultVirtualPort = 0;
        public const int MaxUnreliablePayloadBytes = 1200;
        public const int MaxReliablePayloadBytes = 524288; // k_cbMaxSteamNetworkingSocketsMessageSizeSend (512 KiB)
        private const int MaxMessagesPerPoll = 64;
        private const int MaxPollBatchesPerFrame = 8;
        private const int InitialReceiveBufferSize = 65536;

        [SerializeField] private int _virtualPort = DefaultVirtualPort;
        [SerializeField] private int _maxConnections = 4;

        private ulong _targetHostSteamId;
        private bool _isServerRunning;
        private bool _isClientRunning;

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private HSteamListenSocket _listenSocket = HSteamListenSocket.Invalid;
        private HSteamNetPollGroup _pollGroup = HSteamNetPollGroup.Invalid;
        private HSteamNetConnection _clientConnection = HSteamNetConnection.Invalid;
        private bool _clientConnected;
        private ulong _nextClientId = 1UL;

        private readonly Dictionary<ulong, HSteamNetConnection> _clientIdToConnection = new Dictionary<ulong, HSteamNetConnection>(8);
        private readonly Dictionary<HSteamNetConnection, ulong> _connectionToClientId = new Dictionary<HSteamNetConnection, ulong>(8);
        private readonly Dictionary<ulong, ulong> _clientIdToSteamId = new Dictionary<ulong, ulong>(8);
        private readonly HashSet<ulong> _connectedClientIds = new HashSet<ulong>();
        private readonly List<HSteamNetConnection> _scratchConnections = new List<HSteamNetConnection>(8);
        private readonly IntPtr[] _receiveMessagePtrs = new IntPtr[MaxMessagesPerPoll];
        private byte[] _receiveBuffer = new byte[InitialReceiveBufferSize];

        private Callback<SteamNetConnectionStatusChangedCallback_t> _connectionStatusCallback;
#endif

        public override ulong ServerClientId => 0UL;

        public override bool IsSupported
        {
            get
            {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
                return true;
#else
                return false;
#endif
            }
        }

        public int VirtualPort
        {
            get => _virtualPort;
            set => _virtualPort = Math.Max(0, value);
        }

        public int MaxConnections
        {
            get => _maxConnections;
            set => _maxConnections = Math.Clamp(value, 1, 16);
        }

        public ulong TargetHostSteamId
        {
            get => _targetHostSteamId;
            set => _targetHostSteamId = value;
        }

        public bool IsServerRunning => _isServerRunning;
        public bool IsClientRunning => _isClientRunning;

        /// <summary>
        /// Deterministic delivery-to-SteamNetworkingSend flags mapper with automatic MTU promotion
        /// for oversized unreliable packets. Exposed for automated verification.
        /// </summary>
        public static int MapDeliveryToSteamSendFlags(NetworkDelivery delivery, int payloadBytes)
        {
            const int unreliableNoNagle = 1; // k_nSteamNetworkingSend_Unreliable | k_nSteamNetworkingSend_NoNagle
            const int reliableNoNagle = 9;   // k_nSteamNetworkingSend_Reliable | k_nSteamNetworkingSend_NoNagle

            switch (delivery)
            {
                case NetworkDelivery.Unreliable:
                case NetworkDelivery.UnreliableSequenced:
                    return payloadBytes > MaxUnreliablePayloadBytes ? reliableNoNagle : unreliableNoNagle;
                case NetworkDelivery.Reliable:
                case NetworkDelivery.ReliableSequenced:
                case NetworkDelivery.ReliableFragmentedSequenced:
                default:
                    return reliableNoNagle;
            }
        }

        public void ConfigureClientTarget(ulong hostSteamId, int virtualPort = DefaultVirtualPort)
        {
            _targetHostSteamId = hostSteamId;
            _virtualPort = Math.Max(0, virtualPort);
        }

        public bool TryGetRemoteSteamId(ulong clientId, out ulong steamId)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            return _clientIdToSteamId.TryGetValue(clientId, out steamId);
#else
            steamId = 0UL;
            return false;
#endif
        }

        public override void Initialize(NetworkManager networkManager = null)
        {
            // Intentionally does NOT open any Steam sockets or initialize SteamAPI here so idle scenes stay silent.
        }

        public override bool StartServer()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!IsSteamSocketsReadyForStart())
            {
                Debug.Log("[ZSE SteamTransport] StartServer aborted: Steamworks runtime is not initialized.");
                return false;
            }

            Shutdown();

            try
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                EnsureConnectionStatusCallbackRegistered();

                _pollGroup = SteamNetworkingSockets.CreatePollGroup();
                if (_pollGroup == HSteamNetPollGroup.Invalid)
                {
                    Debug.LogError("[ZSE SteamTransport] CreatePollGroup failed.");
                    Shutdown();
                    return false;
                }

                _listenSocket = SteamNetworkingSockets.CreateListenSocketP2P(_virtualPort, 0, null);
                if (_listenSocket == HSteamListenSocket.Invalid)
                {
                    Debug.LogError("[ZSE SteamTransport] CreateListenSocketP2P failed.");
                    Shutdown();
                    return false;
                }

                _nextClientId = 1UL;
                _isServerRunning = true;
                _isClientRunning = false;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ZSE SteamTransport] StartServer exception: " + ex.Message);
                Shutdown();
                return false;
            }
#else
            return false;
#endif
        }

        public override bool StartClient()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (_targetHostSteamId == 0UL)
            {
                Debug.LogWarning("[ZSE SteamTransport] StartClient aborted: TargetHostSteamId is 0.");
                return false;
            }

            if (!IsSteamSocketsReadyForStart())
            {
                Debug.Log("[ZSE SteamTransport] StartClient aborted: Steamworks runtime is not initialized.");
                return false;
            }

            Shutdown();

            try
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                EnsureConnectionStatusCallbackRegistered();

                SteamNetworkingIdentity identity = default;
                identity.SetSteamID64(_targetHostSteamId);

                _clientConnection = SteamNetworkingSockets.ConnectP2P(ref identity, _virtualPort, 0, null);
                if (_clientConnection == HSteamNetConnection.Invalid)
                {
                    Debug.LogError("[ZSE SteamTransport] ConnectP2P failed for SteamID " + _targetHostSteamId);
                    Shutdown();
                    return false;
                }

                _clientConnected = false;
                _isClientRunning = true;
                _isServerRunning = false;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[ZSE SteamTransport] StartClient exception: " + ex.Message);
                Shutdown();
                return false;
            }
#else
            return false;
#endif
        }

        public override void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery networkDelivery)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (payload.Array == null || payload.Count <= 0)
            {
                return;
            }

            if (payload.Count > MaxReliablePayloadBytes)
            {
                Debug.LogError("[ZSE SteamTransport] Payload exceeds SteamNetworkingSockets max size (" + payload.Count + " bytes).");
                return;
            }

            HSteamNetConnection targetConn = HSteamNetConnection.Invalid;
            if (_isServerRunning)
            {
                if (!_clientIdToConnection.TryGetValue(clientId, out targetConn))
                {
                    return;
                }
            }
            else if (_isClientRunning)
            {
                if (clientId != ServerClientId)
                {
                    return;
                }

                targetConn = _clientConnection;
            }

            if (targetConn == HSteamNetConnection.Invalid)
            {
                return;
            }

            int sendFlags = MapDeliveryToSteamSendFlags(networkDelivery, payload.Count);
            GCHandle pinHandle = GCHandle.Alloc(payload.Array, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = IntPtr.Add(pinHandle.AddrOfPinnedObject(), payload.Offset);
                EResult res = SteamNetworkingSockets.SendMessageToConnection(
                    targetConn,
                    ptr,
                    (uint)payload.Count,
                    sendFlags,
                    out _);

                if (res != EResult.k_EResultOK && res != EResult.k_EResultIgnored)
                {
                    Debug.LogWarning("[ZSE SteamTransport] SendMessageToConnection returned " + res + " for client " + clientId);
                }
            }
            finally
            {
                if (pinHandle.IsAllocated)
                {
                    pinHandle.Free();
                }
            }
#endif
        }

        public override NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime)
        {
            clientId = 0UL;
            payload = default;
            receiveTime = Time.realtimeSinceStartup;
            return NetworkEvent.Nothing;
        }

        protected override void OnEarlyUpdate()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!_isServerRunning && !_isClientRunning)
            {
                return;
            }

            // Pump Steamworks callbacks inside NGO's EarlyUpdate BEFORE polling sockets so
            // Connecting/Connected/ClosedByPeer transitions strictly precede NetworkEvent.Data.
            SteamRuntimeManager runtime = SteamRuntimeManager.Instance;
            if (runtime != null && runtime.IsSteamInitialized)
            {
                runtime.PumpCallbacks();
            }

            if (!_isServerRunning && !_isClientRunning)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (_isServerRunning && _pollGroup != HSteamNetPollGroup.Invalid)
            {
                for (int batch = 0; batch < MaxPollBatchesPerFrame; batch++)
                {
                    int count = SteamNetworkingSockets.ReceiveMessagesOnPollGroup(_pollGroup, _receiveMessagePtrs, MaxMessagesPerPoll);
                    if (count <= 0)
                    {
                        break;
                    }

                    DispatchReceivedMessages(count, isServer: true, now);
                    if (count < MaxMessagesPerPoll)
                    {
                        break;
                    }
                }
            }
            else if (_isClientRunning && _clientConnection != HSteamNetConnection.Invalid)
            {
                for (int batch = 0; batch < MaxPollBatchesPerFrame; batch++)
                {
                    int count = SteamNetworkingSockets.ReceiveMessagesOnConnection(_clientConnection, _receiveMessagePtrs, MaxMessagesPerPoll);
                    if (count <= 0)
                    {
                        break;
                    }

                    DispatchReceivedMessages(count, isServer: false, now);
                    if (count < MaxMessagesPerPoll)
                    {
                        break;
                    }
                }
            }
#endif
        }

        protected override void OnPostLateUpdate()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (_isServerRunning)
            {
                _scratchConnections.Clear();
                foreach (HSteamNetConnection conn in _clientIdToConnection.Values)
                {
                    _scratchConnections.Add(conn);
                }

                for (int i = 0; i < _scratchConnections.Count; i++)
                {
                    SteamNetworkingSockets.FlushMessagesOnConnection(_scratchConnections[i]);
                }

                _scratchConnections.Clear();
            }
            else if (_isClientRunning && _clientConnection != HSteamNetConnection.Invalid)
            {
                SteamNetworkingSockets.FlushMessagesOnConnection(_clientConnection);
            }
#endif
        }

        public override void DisconnectRemoteClient(ulong clientId)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!_isServerRunning)
            {
                return;
            }

            if (_clientIdToConnection.TryGetValue(clientId, out HSteamNetConnection conn))
            {
                _clientIdToConnection.Remove(clientId);
                _connectionToClientId.Remove(conn);
                _clientIdToSteamId.Remove(clientId);
                _connectedClientIds.Remove(clientId);

                if (conn != HSteamNetConnection.Invalid)
                {
                    SteamNetworkingSockets.CloseConnection(conn, 0, "HostDisconnectedClient", true);
                }
            }
#endif
        }

        public override void DisconnectLocalClient()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (_clientConnection != HSteamNetConnection.Invalid)
            {
                HSteamNetConnection conn = _clientConnection;
                _clientConnection = HSteamNetConnection.Invalid;
                _clientConnected = false;
                _isClientRunning = false;
                SteamNetworkingSockets.CloseConnection(conn, 0, "ClientDisconnected", true);
            }
#endif
        }

        public override ulong GetCurrentRtt(ulong clientId)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            HSteamNetConnection conn = HSteamNetConnection.Invalid;
            if (_isServerRunning)
            {
                _clientIdToConnection.TryGetValue(clientId, out conn);
            }
            else if (_isClientRunning && clientId == ServerClientId)
            {
                conn = _clientConnection;
            }

            if (conn != HSteamNetConnection.Invalid)
            {
                SteamNetConnectionRealTimeStatus_t status = default;
                SteamNetConnectionRealTimeLaneStatus_t lane = default;
                if (SteamNetworkingSockets.GetConnectionRealTimeStatus(conn, ref status, 0, ref lane) == EResult.k_EResultOK &&
                    status.m_nPing > 0)
                {
                    return (ulong)status.m_nPing;
                }
            }
#endif
            return 0UL;
        }

        public override void Shutdown()
        {
            _isServerRunning = false;
            _isClientRunning = false;

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            bool steamAvailable = IsSteamSocketsReadyForStart();

            if (_clientIdToConnection.Count > 0)
            {
                if (steamAvailable)
                {
                    foreach (HSteamNetConnection conn in _clientIdToConnection.Values)
                    {
                        if (conn != HSteamNetConnection.Invalid)
                        {
                            SteamNetworkingSockets.CloseConnection(conn, 0, "TransportShutdown", false);
                        }
                    }
                }

                _clientIdToConnection.Clear();
            }

            _connectionToClientId.Clear();
            _clientIdToSteamId.Clear();
            _connectedClientIds.Clear();
            _scratchConnections.Clear();

            if (_clientConnection != HSteamNetConnection.Invalid)
            {
                if (steamAvailable)
                {
                    SteamNetworkingSockets.CloseConnection(_clientConnection, 0, "TransportShutdown", false);
                }

                _clientConnection = HSteamNetConnection.Invalid;
            }

            _clientConnected = false;

            if (_pollGroup != HSteamNetPollGroup.Invalid)
            {
                if (steamAvailable)
                {
                    SteamNetworkingSockets.DestroyPollGroup(_pollGroup);
                }

                _pollGroup = HSteamNetPollGroup.Invalid;
            }

            if (_listenSocket != HSteamListenSocket.Invalid)
            {
                if (steamAvailable)
                {
                    SteamNetworkingSockets.CloseListenSocket(_listenSocket);
                }

                _listenSocket = HSteamListenSocket.Invalid;
            }

            if (_connectionStatusCallback != null)
            {
                _connectionStatusCallback.Dispose();
                _connectionStatusCallback = null;
            }
#endif
        }

        private void OnDestroy()
        {
            Shutdown();
        }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private static bool IsSteamSocketsReadyForStart()
        {
            SteamRuntimeManager runtime = SteamRuntimeManager.Instance;
            if (runtime == null || !runtime.IsSteamInitialized || !CallbackDispatcher.IsInitialized)
            {
                return false;
            }

            try
            {
                return SteamAPI.IsSteamRunning() && SteamUser.BLoggedOn();
            }
            catch
            {
                return false;
            }
        }

        private void EnsureConnectionStatusCallbackRegistered()
        {
            if (_connectionStatusCallback == null)
            {
                _connectionStatusCallback = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(HandleConnectionStatusChanged);
            }
        }

        private void DispatchReceivedMessages(int count, bool isServer, float receiveTime)
        {
            for (int i = 0; i < count; i++)
            {
                IntPtr msgPtr = _receiveMessagePtrs[i];
                _receiveMessagePtrs[i] = IntPtr.Zero;
                if (msgPtr == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    if (isServer ? !_isServerRunning : !_isClientRunning)
                    {
                        continue;
                    }

                    SteamNetworkingMessage_t msg = SteamNetworkingMessage_t.FromIntPtr(msgPtr);
                    int size = msg.m_cbSize;
                    if (size <= 0 || msg.m_pData == IntPtr.Zero)
                    {
                        continue;
                    }

                    ulong senderClientId;
                    if (isServer)
                    {
                        if (!_connectionToClientId.TryGetValue(msg.m_conn, out senderClientId) ||
                            !_connectedClientIds.Contains(senderClientId))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        if (msg.m_conn != _clientConnection || !_clientConnected)
                        {
                            continue;
                        }

                        senderClientId = ServerClientId;
                    }

                    if (size > _receiveBuffer.Length)
                    {
                        int doubled = _receiveBuffer.Length <= (int.MaxValue / 2) ? _receiveBuffer.Length * 2 : size;
                        int nextSize = size > MaxReliablePayloadBytes
                            ? size
                            : Math.Min(MaxReliablePayloadBytes, Math.Max(size, doubled));
                        _receiveBuffer = new byte[nextSize];
                    }

                    Marshal.Copy(msg.m_pData, _receiveBuffer, 0, size);
                    InvokeOnTransportEvent(
                        NetworkEvent.Data,
                        senderClientId,
                        new ArraySegment<byte>(_receiveBuffer, 0, size),
                        receiveTime);
                }
                finally
                {
                    SteamNetworkingMessage_t.Release(msgPtr);
                }
            }
        }

        private void HandleConnectionStatusChanged(SteamNetConnectionStatusChangedCallback_t evt)
        {
            HSteamNetConnection conn = evt.m_hConn;
            SteamNetConnectionInfo_t info = evt.m_info;

            if (_isServerRunning && _listenSocket != HSteamListenSocket.Invalid && info.m_hListenSocket == _listenSocket)
            {
                HandleServerConnectionStatus(conn, info);
                return;
            }

            if (_isClientRunning && _clientConnection != HSteamNetConnection.Invalid && conn == _clientConnection)
            {
                HandleClientConnectionStatus(conn, info);
            }
        }

        private void HandleServerConnectionStatus(HSteamNetConnection conn, SteamNetConnectionInfo_t info)
        {
            switch (info.m_eState)
            {
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
                    if (_connectionToClientId.Count >= _maxConnections)
                    {
                        SteamNetworkingSockets.CloseConnection(conn, 0, "LobbyFull", false);
                        return;
                    }

                    EResult acceptResult = SteamNetworkingSockets.AcceptConnection(conn);
                    if (acceptResult != EResult.k_EResultOK)
                    {
                        SteamNetworkingSockets.CloseConnection(conn, 0, "AcceptFailed", false);
                        return;
                    }

                    if (!SteamNetworkingSockets.SetConnectionPollGroup(conn, _pollGroup))
                    {
                        SteamNetworkingSockets.CloseConnection(conn, 0, "PollGroupFailed", false);
                        return;
                    }

                    ulong assignedId = _nextClientId++;
                    if (assignedId == ServerClientId)
                    {
                        assignedId = _nextClientId++;
                    }

                    _clientIdToConnection[assignedId] = conn;
                    _connectionToClientId[conn] = assignedId;
                    _clientIdToSteamId[assignedId] = info.m_identityRemote.GetSteamID64();
                    break;

                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                    if (_connectionToClientId.TryGetValue(conn, out ulong connectedId) &&
                        _connectedClientIds.Add(connectedId))
                    {
                        InvokeOnTransportEvent(NetworkEvent.Connect, connectedId, default, Time.realtimeSinceStartup);
                    }
                    break;

                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                    if (_connectionToClientId.TryGetValue(conn, out ulong disconnectedId))
                    {
                        _connectionToClientId.Remove(conn);
                        _clientIdToConnection.Remove(disconnectedId);
                        _clientIdToSteamId.Remove(disconnectedId);
                        bool wasConnected = _connectedClientIds.Remove(disconnectedId);

                        SteamNetworkingSockets.CloseConnection(conn, 0, "RemoteClosed", false);

                        if (wasConnected)
                        {
                            SetDisconnectEvent(
                                info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer
                                    ? DisconnectEvents.ClosedByRemote
                                    : DisconnectEvents.ProtocolTimeout,
                                info.m_szEndDebug);
                            InvokeOnTransportEvent(NetworkEvent.Disconnect, disconnectedId, default, Time.realtimeSinceStartup);
                        }
                    }
                    else
                    {
                        SteamNetworkingSockets.CloseConnection(conn, 0, "UntrackedClosed", false);
                    }
                    break;
            }
        }

        private void HandleClientConnectionStatus(HSteamNetConnection conn, SteamNetConnectionInfo_t info)
        {
            switch (info.m_eState)
            {
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                    if (!_clientConnected)
                    {
                        _clientConnected = true;
                        InvokeOnTransportEvent(NetworkEvent.Connect, ServerClientId, default, Time.realtimeSinceStartup);
                    }
                    break;

                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                    SetDisconnectEvent(
                        info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer
                            ? DisconnectEvents.ClosedByRemote
                            : DisconnectEvents.ProtocolTimeout,
                        info.m_szEndDebug);
                    _clientConnection = HSteamNetConnection.Invalid;
                    _clientConnected = false;
                    _isClientRunning = false;
                    SteamNetworkingSockets.CloseConnection(conn, 0, "ConnectionEnded", false);
                    InvokeOnTransportEvent(NetworkEvent.Disconnect, ServerClientId, default, Time.realtimeSinceStartup);
                    break;
            }
        }
#endif
    }
}
