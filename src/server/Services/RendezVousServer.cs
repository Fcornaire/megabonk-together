using LiteNetLib;
using LiteNetLib.Utils;
using MegabonkTogether.Common.Messages;
using MemoryPack;
using System.Collections.Concurrent;
using System.Net;

namespace MegabonkTogether.Server.Services
{
    public class HostInfo
    {
        public IPEndPoint Local;
        public IPEndPoint Remote;
        public DateTime RegisteredAt = DateTime.UtcNow;
        public bool AwaitingRegistration;
    }

    public class PendingClient
    {
        public string ClientId;
        public IPEndPoint Local;
        public IPEndPoint Remote;
        public DateTime RegisteredAt = DateTime.UtcNow;
    }

    public class ProcessedPair
    {
        public DateTime ProcessedAt = DateTime.UtcNow;
    }

    public class RelayPeer
    {
        public uint ConnectionId;
        public NetPeer NetPeer;
        public RelaySession Session;
        public bool IsHost;
        public IPEndPoint EndPoint;
    }

    public class RelaySession
    {
        public uint HostConnectionId;
        public DateTime LastJoinedAt = DateTime.UtcNow;

        public RelayPeer Host;
        public ConcurrentDictionary<uint, RelayPeer> Clients = new();
        public ConcurrentQueue<PendingRelayMessage> PendingToHost = new();

        private readonly object hostLock = new();

        public bool SendToHost(byte[] payload, DeliveryMethod deliveryMethod)
        {
            lock (hostLock)
            {
                if (Host.NetPeer != null)
                {
                    Host.NetPeer.Send(payload, deliveryMethod);
                    return true;
                }

                PendingToHost.Enqueue(new PendingRelayMessage { Payload = payload, DeliveryMethod = deliveryMethod });
                return false;
            }
        }

        public int BindHost(NetPeer peer)
        {
            lock (hostLock)
            {
                Host.NetPeer = peer;

                int sent = 0;
                while (PendingToHost.TryDequeue(out var message))
                {
                    peer.Send(message.Payload, message.DeliveryMethod);
                    sent++;
                }
                return sent;
            }
        }
    }

    public class PendingRelayMessage
    {
        public byte[] Payload;
        public DeliveryMethod DeliveryMethod;
    }

    public class PendingRelayConnection
    {
        public uint ConnectionId;
        public IPEndPoint RemoteEndPoint;
        public bool IsHost;
        public uint HostConnectionId;
        public DateTime CreatedAt = DateTime.UtcNow;
    }

    public interface IRendezVousServer
    {
        public int ActiveRelaySessionCount { get; }
        public void CleanRelaySession(uint connectionId);
        public bool HoldHostWithSpentRelayRetry(uint hostId);
    }

    public class RendezVousServer : IRendezVousServer
    {
        private NetManager udpServer;
        private EventBasedNetListener listener;
        private readonly ILogger<RendezVousServer> logger;
        private readonly ClientCountries clientCountries;

        private readonly ConcurrentDictionary<string, HostInfo> registeredHosts = new();
        private readonly ConcurrentDictionary<string, ConcurrentBag<PendingClient>> pendingClients = new();
        private readonly ConcurrentDictionary<string, ProcessedPair> processedPairs = new();

        private readonly ConcurrentDictionary<uint, RelaySession> sessions = new();
        private readonly ConcurrentDictionary<NetPeer, RelayPeer> peerLookup = new();

        private readonly ConcurrentDictionary<uint, PendingRelayConnection> pendingRelayConnections = new();
        private readonly ConcurrentDictionary<string, DateTime> relayRetryUsedHosts = new();

        private bool hasStarted = false;

        public int ActiveRelaySessionCount => sessions.Values.Count(s => !s.Clients.IsEmpty);

        private const int RENDEZVOUS_PORT = 5678;
        private const int POOLING_INTERVAL_MS = 5;

        private static readonly TimeSpan HOST_RETENTION = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan PENDING_CLIENT_RETENTION = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan PROCESSED_PAIR_RETENTION = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan PENDING_RELAY_RETENTION = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan UNBOUND_SESSION_RETENTION = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan RELAY_RETRY_RETENTION = TimeSpan.FromHours(1);

        public RendezVousServer(ILogger<RendezVousServer> logger, ClientCountries clientCountries)
        {
            this.logger = logger;
            this.clientCountries = clientCountries;
            InitializeUDPRendezvous();

            Task.Run(async () =>
            {
                var cancellationTokenSource = new CancellationTokenSource();
                var token = cancellationTokenSource.Token;
                while (!token.IsCancellationRequested)
                {
                    if (hasStarted)
                    {
                        Update();
                    }
                    await Task.Delay(POOLING_INTERVAL_MS, token);
                }
            });

            Task.Run(async () =>
            {
                var cancellationTokenSource = new CancellationTokenSource();
                var token = cancellationTokenSource.Token;
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), token);
                    CleanupStaleEntries();
                }
            });
        }

        private void InitializeUDPRendezvous()
        {
            listener = new EventBasedNetListener();
            udpServer = new NetManager(listener)
            {
                UpdateTime = POOLING_INTERVAL_MS,
                IPv6Enabled = true,
                UnconnectedMessagesEnabled = true,
                NatPunchEnabled = true,
                UseNativeSockets = true
            };

            var natListener = new EventBasedNatPunchListener();

            natListener.NatIntroductionRequest += (localEndpoint, remoteEndpoint, token) =>
            {
                try
                {
                    string[] parts = token.Split('|');
                    if (parts.Length < 3)
                    {
                        logger.LogWarning("NAT introduction request rejected: invalid token format");
                        return;
                    }

                    string role = parts[0];
                    string hostId = parts[1];
                    string peerId = parts[2];
                    bool forceRelay = parts.Length > 3 && parts[3] == "force_relay";

                    var requester = role == "host"
                        ? $"HOST {clientCountries.LabelOf(hostId)}"
                        : $"CLIENT {clientCountries.LabelOf(peerId)} to HOST {clientCountries.LabelOf(hostId)}";
                    logger.LogInformation($"NAT introduction request from {requester} (external {GetIpVersion(remoteEndpoint)}, local {GetIpVersion(localEndpoint)}{(forceRelay ? ", force relay" : "")})");

                    if (role == "host")
                    {
                        HandleHostRegistration(hostId, localEndpoint, remoteEndpoint, forceRelay);
                    }
                    else
                    {
                        HandleClientRegistration(hostId, peerId, localEndpoint, remoteEndpoint, forceRelay);
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error processing NAT introduction request");
                }
            };

            //natListener.NatIntroductionSuccess += (target, natType, token) =>
            //{
            //    // Ignore on server side
            //};

            //listener.PeerConnectedEvent += peer =>
            //{

            //};

            listener.PeerDisconnectedEvent += (peer, info) =>
            {
                if (peerLookup.TryRemove(peer, out var relayPeer))
                {
                    logger.LogInformation($"Relay peer {clientCountries.LabelOf(relayPeer.ConnectionId)} disconnected ({info.Reason})");
                }
            };

            listener.ConnectionRequestEvent += request =>
            {
                try
                {
                    HandlingConnectionRequest(request);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error handling relay connection request");
                    request.Reject();
                }
            };


            listener.NetworkReceiveEvent += (peer, reader, channel, deliveryMethod) =>
            {
                try
                {
                    if (!peerLookup.TryGetValue(peer, out var relayPeer))
                    {
                        HandlingRelayBinding(peer, reader);
                        return;
                    }

                    var session = relayPeer.Session;
                    var data = reader.GetRemainingBytes();

                    RelayEnvelope envelope;
                    try
                    {
                        envelope = MemoryPackSerializer.Deserialize<RelayEnvelope>(data);
                    }
                    catch (MemoryPackSerializationException)
                    {
                        logger.LogDebug($"Corrupted packet from {LabelOfPeer(peer)}, discarding");
                        return;
                    }

                    if (envelope == null)
                    {
                        logger.LogDebug($"Failed to deserialize RelayEnvelope from {LabelOfPeer(peer)}");
                        return;
                    }

                    if (!relayPeer.IsHost)
                    {
                        SendToHost(session, envelope.Payload, deliveryMethod);
                        return;
                    }

                    if (envelope.HaveTarget)
                    {
                        if (session.Clients.TryGetValue(envelope.TargetConnectionId, out var target))
                        {
                            var netPeer = target.NetPeer;
                            if (netPeer == null)
                            {
                                logger.LogWarning($"Client NetPeer is null for target {clientCountries.LabelOf(envelope.TargetConnectionId)} from host {LabelOfPeer(peer)}");
                                return;
                            }
                            target.NetPeer.Send(envelope.Payload, deliveryMethod);
                        }

                        return;
                    }

                    foreach (var client in session.Clients.Values)
                    {
                        if (envelope.ToFilters.Contains(client.ConnectionId)) continue;

                        var netPeer = client.NetPeer;
                        if (netPeer == null)
                        {
                            logger.LogWarning($"Client NetPeer is null for client {clientCountries.LabelOf(client.ConnectionId)} from host {LabelOfPeer(peer)}");
                            continue;
                        }

                        client.NetPeer.Send(envelope.Payload, deliveryMethod);
                    }
                }
                catch (MemoryPackSerializationException)
                {
                    logger.LogDebug($"Packet corruption detected from {LabelOfPeer(peer)}, discarding");
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, $"Unexpected error handling network receive from {LabelOfPeer(peer)}");
                }
            };

            udpServer.NatPunchModule.Init(natListener);

            hasStarted = udpServer.Start(RENDEZVOUS_PORT);

            if (!hasStarted)
            {
                logger.LogError($"Failed to start UDP Rendezvous server on port {RENDEZVOUS_PORT}");
            }
            else
            {
                logger.LogInformation($"UDP Rendezvous server started on port {RENDEZVOUS_PORT}");
            }
        }

        private void HandlingConnectionRequest(ConnectionRequest request)
        {
            var token = request.Data.GetString();

            string[] parts = token.Split('|');
            if (parts.Length < 3)
            {
                logger.LogWarning("Relay connection request rejected: invalid token format");
                request.Reject();
                return;
            }

            var remoteConnectionId = parts[0];
            var mode = parts[2];

            if (mode != "RELAY")
            {
                logger.LogWarning("Relay connection request rejected: invalid mode, expected RELAY");
                request.Reject();
                return;
            }

            if (!uint.TryParse(remoteConnectionId, out uint connectionId))
            {
                logger.LogWarning("Relay connection request rejected: invalid connection ID");
                request.Reject();
                return;
            }

            logger.LogInformation($"Relay connection request from {clientCountries.LabelOf(connectionId)} ({GetIpVersion(request.RemoteEndPoint)})");

            RelaySession targetSession = null;
            bool isHost = false;
            uint hostConnectionId = 0;

            if (sessions.TryGetValue(connectionId, out var session))
            {
                targetSession = session;
                isHost = true;
                hostConnectionId = connectionId;
                logger.LogInformation($"    -> Connection is for HOST {clientCountries.LabelOf(connectionId)}");
            }
            else
            {
                foreach (var sess in sessions.Values)
                {
                    if (sess.Clients.ContainsKey(connectionId))
                    {
                        targetSession = sess;
                        isHost = false;
                        hostConnectionId = sess.HostConnectionId;
                        logger.LogInformation($"    -> Connection is for CLIENT {clientCountries.LabelOf(connectionId)} in session {clientCountries.LabelOf(hostConnectionId)}");
                        break;
                    }
                }
            }

            if (targetSession == null)
            {
                logger.LogWarning($"  -> No session found for connection ID {clientCountries.LabelOf(connectionId)}, rejecting connection");
                request.Reject();
                return;
            }

            pendingRelayConnections[connectionId] = new PendingRelayConnection
            {
                ConnectionId = connectionId,
                RemoteEndPoint = request.RemoteEndPoint,
                IsHost = isHost,
                HostConnectionId = hostConnectionId
            };

            var peer = request.Accept();
            logger.LogInformation($"    -> Accepted connection for {(isHost ? "HOST" : "CLIENT")} {clientCountries.LabelOf(connectionId)} (peer #{peer?.Id})");
        }

        private void HandlingRelayBinding(NetPeer peer, NetDataReader reader)
        {
            if (!TryReadBindToken(reader, out var connectionIdText))
            {
                if (peer.ConnectionState == ConnectionState.Connected && peer.Tag == null)
                {
                    peer.Tag = this;
                    logger.LogWarning($"Ignoring data from unbound relay peer #{peer.Id}");
                }
                return;
            }

            logger.LogInformation($"Binding relay peer #{peer.Id}");

            if (!uint.TryParse(connectionIdText, out var connectionId))
            {
                logger.LogWarning("    -> Invalid connection ID format");
                peer.Disconnect();
                return;
            }

            if (!pendingRelayConnections.TryRemove(connectionId, out var pending))
            {
                logger.LogWarning($"    -> No pending relay for {clientCountries.LabelOf(connectionId)}");
                peer.Disconnect();
                return;
            }

            if (!sessions.TryGetValue(pending.HostConnectionId, out var pendingSession))
            {
                logger.LogWarning($"    -> Session for host {clientCountries.LabelOf(pending.HostConnectionId)} not found!");
                peer.Disconnect();
                return;
            }

            if (pending.IsHost)
            {
                logger.LogInformation($"    -> Registering HOST {clientCountries.LabelOf(pending.ConnectionId)} for relay");
                peerLookup[peer] = pendingSession.Host;
                var sentCount = pendingSession.BindHost(peer);
                if (sentCount > 0)
                {
                    logger.LogInformation($"    -> Sent {sentCount} pending messages to HOST {clientCountries.LabelOf(pending.ConnectionId)}");
                }
            }
            else
            {
                logger.LogInformation($"    -> Registering CLIENT {clientCountries.LabelOf(pending.ConnectionId)} for relay");
                if (pendingSession.Clients.TryGetValue(pending.ConnectionId, out var clientPeer))
                {
                    clientPeer.NetPeer = peer;
                    peerLookup[peer] = clientPeer;
                }
                else
                {
                    logger.LogWarning($"    -> Client {clientCountries.LabelOf(pending.ConnectionId)} not found in session!");
                    peer.Disconnect();
                }
            }
        }

        private static bool TryReadBindToken(NetDataReader reader, out string connectionId)
        {
            connectionId = null;

            var parseReader = new NetDataReader(reader.GetRemainingBytes());
            string token;
            try
            {
                if (!parseReader.TryGetString(out token))
                {
                    return false;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }

            string[] parts = token.Split('|');
            if (parts.Length < 2 || parts[1] != "RELAY_BIND")
            {
                return false;
            }

            connectionId = parts[0];
            return true;
        }

        private void SendToHost(RelaySession session, byte[] payload, DeliveryMethod deliveryMethod)
        {
            if (!session.SendToHost(payload, deliveryMethod))
            {
                logger.LogWarning($"Host {clientCountries.LabelOf(session.HostConnectionId)} is not bound yet, enqueuing message for later");
            }
        }

        private void HandleHostRegistration(string hostId, IPEndPoint localEndpoint, IPEndPoint remoteEndpoint, bool forceRelay = false)
        {
            registeredHosts[hostId] = new HostInfo
            {
                Local = localEndpoint,
                Remote = remoteEndpoint
            };

            if (forceRelay)
            {
                relayRetryUsedHosts[hostId] = DateTime.UtcNow;
            }

            logger.LogInformation($"HOST registered: {clientCountries.LabelOf(hostId)}");

            if (pendingClients.TryGetValue(hostId, out var waitingClients))
            {
                logger.LogInformation($"Found {waitingClients.Count} pending clients for host {clientCountries.LabelOf(hostId)}, connecting them now");

                var clientsList = waitingClients.ToList();

                foreach (var client in clientsList)
                {
                    ConnectHostAndClient(hostId, client.ClientId, registeredHosts[hostId], client.Local, client.Remote, forceRelay);
                }

                pendingClients.TryRemove(hostId, out _);
            }
            else
            {
                logger.LogInformation($"No pending clients for host {clientCountries.LabelOf(hostId)} yet");
            }
        }

        private void HandleClientRegistration(string hostId, string clientId, IPEndPoint localEndpoint, IPEndPoint remoteEndpoint, bool forceRelay = false)
        {
            if (registeredHosts.TryGetValue(hostId, out var host) && (forceRelay || !host.AwaitingRegistration))
            {
                logger.LogInformation($"{clientCountries.LabelOf(hostId)} already registered, connecting client {clientCountries.LabelOf(clientId)} immediately");
                ConnectHostAndClient(hostId, clientId, host, localEndpoint, remoteEndpoint, forceRelay);
            }
            else
            {
                logger.LogInformation($"HOST {clientCountries.LabelOf(hostId)} not found yet, queueing client {clientCountries.LabelOf(clientId)}");

                var pendingClient = new PendingClient
                {
                    ClientId = clientId,
                    Local = localEndpoint,
                    Remote = remoteEndpoint
                };

                var clientQueue = pendingClients.GetOrAdd(hostId, _ => new ConcurrentBag<PendingClient>());
                clientQueue.Add(pendingClient);
            }
        }

        private void ConnectHostAndClient(string hostId, string clientId, HostInfo host, IPEndPoint clientLocal, IPEndPoint clientRemote, bool forceRelay = false)
        {
            var pairKey = $"{hostId}_{clientId}";

            if (forceRelay)
            {
                pairKey += "_forceRelay";
            }

            if (!processedPairs.TryAdd(pairKey, new ProcessedPair()))
            {
                logger.LogWarning($"Pair {pairKey} already processed, ignoring duplicate");
                return;
            }

            try
            {
                IPEndPoint hostInternal = host.Local;
                IPEndPoint hostExternal = host.Remote;
                IPEndPoint clientInternal = clientLocal;
                IPEndPoint clientExternal = clientRemote;

                if (forceRelay ||
                    hostExternal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ||
                    clientExternal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ||
                    hostInternal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ||
                    clientInternal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                {
                    UseRelayMode(hostId, clientId, hostExternal, clientExternal);
                    return;
                }

                logger.LogInformation($"  -> Introducing CLIENT {clientCountries.LabelOf(clientId)} AND HOST {clientCountries.LabelOf(hostId)}{NoteForSamePublicIpIfNeeded(hostExternal, clientExternal)}");
                udpServer.NatPunchModule.NatIntroduce(
                    clientInternal, clientExternal,
                    hostInternal, hostExternal,
                    pairKey
                );

                udpServer.NatPunchModule.NatIntroduce(
                    hostInternal, hostExternal,
                    clientInternal, clientExternal,
                    pairKey
                );

                logger.LogInformation($"Successfully sent bidirectional NAT introduction for pair {pairKey}");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Failed to send NAT introduction for pair {pairKey}");
                processedPairs.TryRemove(pairKey, out _);
            }
        }

        public bool HoldHostWithSpentRelayRetry(uint hostId)
        {
            var key = hostId.ToString();
            var isSpent = relayRetryUsedHosts.ContainsKey(key) || (sessions.TryGetValue(hostId, out var session) && session.Clients.IsEmpty);
            if (isSpent && registeredHosts.TryGetValue(key, out var host))
            {
                host.AwaitingRegistration = true;
            }
            return isSpent;
        }

        private void UseRelayMode(string hostId, string clientId, IPEndPoint hostExternal, IPEndPoint clientExternal)
        {
            logger.LogInformation($"  -> Using RELAY mode to connect CLIENT {clientCountries.LabelOf(clientId)} ({GetIpVersion(clientExternal)}) TO HOST {clientCountries.LabelOf(hostId)} ({GetIpVersion(hostExternal)}){NoteForSamePublicIpIfNeeded(hostExternal, clientExternal)}");
            var pairKey = $"{hostExternal}_{clientExternal}";

            var writerExternal = new NetDataWriter();
            writerExternal.Put($"USE_RELAY|{clientId}|{clientExternal}");

            var writer = new NetDataWriter();
            writer.Put($"USE_RELAY|{hostId}|{hostExternal}");

            uint hostConnectionId = uint.Parse(hostId);
            uint clientConnectionId = uint.Parse(clientId);

            if (sessions.TryGetValue(hostConnectionId, out var session))
            {
                session.LastJoinedAt = DateTime.UtcNow;
                session.Clients[clientConnectionId] = new RelayPeer
                {
                    ConnectionId = clientConnectionId,
                    NetPeer = null,
                    IsHost = false,
                    EndPoint = clientExternal,
                    Session = session
                };
            }
            else
            {
                session = new RelaySession
                {
                    HostConnectionId = hostConnectionId,
                };

                var hostPeer = new RelayPeer
                {
                    ConnectionId = hostConnectionId,
                    NetPeer = null,
                    IsHost = true,
                    EndPoint = hostExternal,
                    Session = session
                };
                session.Host = hostPeer;

                session.Clients[clientConnectionId] = new RelayPeer
                {
                    ConnectionId = clientConnectionId,
                    NetPeer = null,
                    IsHost = false,
                    EndPoint = clientExternal,
                    Session = session
                };
                sessions[hostConnectionId] = session;
            }

            udpServer.SendUnconnectedMessage(writer, clientExternal);
            udpServer.SendUnconnectedMessage(writerExternal, hostExternal);
        }

        private void CleanupStaleEntries()
        {
            var now = DateTime.UtcNow;
            int hostsRemoved = 0;
            int pendingClientsRemoved = 0;
            int pairsRemoved = 0;
            int pendingRelayConnectionsRemoved = 0;
            int staleSessionsRemoved = 0;

            foreach (var kvp in registeredHosts)
            {
                if (now - kvp.Value.RegisteredAt > HOST_RETENTION)
                {
                    if (registeredHosts.TryRemove(kvp.Key, out _))
                    {
                        hostsRemoved++;
                        logger.LogInformation($"Removed stale host {kvp.Key}");
                    }
                }
            }

            foreach (var kvp in pendingClients)
            {
                var clientBag = kvp.Value;
                var validClients = new ConcurrentBag<PendingClient>();
                int removedFromBag = 0;

                foreach (var client in clientBag)
                {
                    if (now - client.RegisteredAt <= PENDING_CLIENT_RETENTION)
                    {
                        validClients.Add(client);
                    }
                    else
                    {
                        removedFromBag++;
                    }
                }

                if (removedFromBag > 0)
                {
                    if (validClients.IsEmpty)
                    {
                        if (pendingClients.TryRemove(kvp.Key, out _))
                        {
                            pendingClientsRemoved += removedFromBag;
                            logger.LogInformation($"Removed all {removedFromBag} stale pending clients for host {kvp.Key}");
                        }
                    }
                    else
                    {
                        pendingClients[kvp.Key] = validClients;
                        pendingClientsRemoved += removedFromBag;
                        logger.LogInformation($"Removed {removedFromBag} stale pending clients for host {kvp.Key}, {validClients.Count} remain");
                    }
                }
            }

            foreach (var kvp in relayRetryUsedHosts)
            {
                if (now - kvp.Value > RELAY_RETRY_RETENTION)
                {
                    relayRetryUsedHosts.TryRemove(kvp.Key, out _);
                }
            }

            foreach (var kvp in processedPairs)
            {
                if (now - kvp.Value.ProcessedAt > PROCESSED_PAIR_RETENTION)
                {
                    if (processedPairs.TryRemove(kvp.Key, out _))
                    {
                        pairsRemoved++;
                    }
                }
            }

            foreach (var kvp in pendingRelayConnections.ToList())
            {
                if (now - kvp.Value.CreatedAt > PENDING_RELAY_RETENTION)
                {
                    if (pendingRelayConnections.TryRemove(kvp.Key, out _))
                    {
                        pendingRelayConnectionsRemoved++;
                        logger.LogInformation($"Removed stale pending relay connection for {kvp.Value.ConnectionId}");
                    }
                }
            }

            foreach (var kvp in sessions)
            {
                var session = kvp.Value;
                if (now - session.LastJoinedAt <= UNBOUND_SESSION_RETENTION || HasConnectedPeer(session))
                {
                    continue;
                }

                if (sessions.TryRemove(kvp.Key, out _))
                {
                    staleSessionsRemoved++;
                    logger.LogInformation($"Removed stale relay session for host {kvp.Key}");
                    session.PendingToHost.Clear();
                    foreach (var client in session.Clients.Values)
                    {
                        DisconnectRelayPeer(client);
                    }
                    DisconnectRelayPeer(session.Host);
                }
            }

            if (hostsRemoved > 0 || pendingClientsRemoved > 0 || pairsRemoved > 0 || pendingRelayConnectionsRemoved > 0 || staleSessionsRemoved > 0)
            {
                logger.LogInformation($"RendezVous Server Cleanup Report at {now}:");
                logger.LogInformation($"    Cleanup complete: {hostsRemoved} hosts, {pendingClientsRemoved} pending clients, {pairsRemoved} processed pairs, {pendingRelayConnectionsRemoved} pending connections, {staleSessionsRemoved} relay sessions removed");
                logger.LogInformation($"    Current state: {registeredHosts.Count} hosts, {pendingClients.Count} pending queues, {processedPairs.Count} processed pairs, {pendingRelayConnections.Count} pending relay connections, {sessions.Count} relay sessions");
            }
        }

        private static bool HasConnectedPeer(RelaySession session)
        {
            if (session.Host?.NetPeer?.ConnectionState == ConnectionState.Connected)
            {
                return true;
            }

            return session.Clients.Values.Any(c => c.NetPeer?.ConnectionState == ConnectionState.Connected);
        }

        private void Update()
        {
            udpServer?.PollEvents();
            udpServer?.NatPunchModule.PollEvents();
        }

        public void CleanRelaySession(uint connectionId)
        {
            relayRetryUsedHosts.TryRemove(connectionId.ToString(), out _);

            if (sessions.TryRemove(connectionId, out var session))
            {
                logger.LogInformation($"Cleaning relay session for host {clientCountries.LabelOf(connectionId)}");

                session.PendingToHost.Clear();

                foreach (var client in session.Clients.Values)
                {
                    DisconnectRelayPeer(client);
                }

                DisconnectRelayPeer(session.Host);
            }

            foreach (var sess in sessions.Values)
            {
                if (!sess.Clients.TryRemove(connectionId, out var clientPeer))
                {
                    continue;
                }

                logger.LogInformation($"Cleaning relay client {clientCountries.LabelOf(connectionId)} from host {clientCountries.LabelOf(sess.HostConnectionId)}");
                DisconnectRelayPeer(clientPeer);
                NotifyHostClientLeft(sess, connectionId);
            }
        }

        private void NotifyHostClientLeft(RelaySession session, uint connectionId)
        {
            IGameNetworkMessage[] messages = // Order matters
            {
                new PlayerDisconnected { ConnectionId = connectionId },
                new SelectedCharacter { ConnectionId = connectionId }
            };

            foreach (var message in messages)
            {
                SendToHost(session, MemoryPackSerializer.Serialize<IGameNetworkMessage>(message), DeliveryMethod.ReliableOrdered);
            }
        }

        private void DisconnectRelayPeer(RelayPeer peer)
        {
            if (peer?.NetPeer == null) return;

            peerLookup.TryRemove(peer.NetPeer, out _);
            peer.NetPeer.Disconnect();
            peer.NetPeer = null;
        }

        private string LabelOfPeer(NetPeer peer)
        {
            return peerLookup.TryGetValue(peer, out var relayPeer) ? clientCountries.LabelOf(relayPeer.ConnectionId) : $"unbound peer #{peer.Id}";
        }

        private static string GetIpVersion(IPEndPoint endpoint)
        {
            return endpoint.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? "v6" : "v4";
        }

        private static string NoteForSamePublicIpIfNeeded(IPEndPoint first, IPEndPoint second)
        {
            return first.Address.Equals(second.Address) ? ", same public IP" : "";
        }
    }
}
