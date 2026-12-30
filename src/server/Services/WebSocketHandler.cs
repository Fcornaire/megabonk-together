using MegabonkTogether.Common.Extensions;
using MegabonkTogether.Common.Messages;
using MegabonkTogether.Common.Messages.WsMessages;
using MegabonkTogether.Common.Models;
using MegabonkTogether.Server.Models;
using MegabonkTogether.Server.Pools;
using MemoryPack;
using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace MegabonkTogether.Server.Services
{
    public class WebSocketHandler
    {
        private const int MinPlayers = 2;
        private const int MaxPlayers = 6;
        private const int MinWaitTimeSeconds = 10;
        private const int AdditionalTimePerPlayerSeconds = 3;
        private const int MaxWaitTimeSeconds = 15;
        private const int MatchmakingIntervalMs = 1000;
        private static readonly TimeSpan HostMatchInfoDelay = TimeSpan.FromSeconds(2);

        private readonly ConcurrentDictionary<uint, ClientInfo> clients = new();
        private readonly ConcurrentDictionary<uint, ClientInfo> randomQueue = new();
        private readonly ConcurrentDictionary<string, Lobby> friendliesLobbies = new();
        private readonly ConcurrentDictionary<uint, bool> randomMatchHosts = new();
        private readonly ILogger<WebSocketHandler> logger;
        private readonly IMetricsService metricsService;
        private readonly IRendezVousServer rendezVousServer;
        private readonly ClientCountries clientCountries;
        private readonly object queueLock = new();

        private DateTime? queueStartTime;
        private DateTime? queueDeadline;

        public WebSocketHandler(ILogger<WebSocketHandler> logger, IMetricsService metricsService, IRendezVousServer rendezVousServer, ClientCountries clientCountries)
        {
            this.logger = logger;
            this.metricsService = metricsService;
            this.rendezVousServer = rendezVousServer;
            this.clientCountries = clientCountries;
            metricsService.RegisterConnectedClientsProvider(() => clients.Count);
            metricsService.RegisterClientsBySourceProvider(() => clients.Values.GroupBy(c => c.Source).ToDictionary(group => group.Key, group => group.Count()));
            metricsService.RegisterLobbiesProvider(() =>
            {
                var shared = randomMatchHosts.Values.Count(isShared => isShared) + friendliesLobbies.Values.Count(l => l.Host.EnabledSharedExperience);
                var total = randomMatchHosts.Count + friendliesLobbies.Count;

                return (shared, total - shared);
            });
            metricsService.RegisterMatchmakingQueueProvider(() =>
            {
                var shared = randomQueue.Values.Count(c => c.EnabledSharedExperience);

                return (shared, randomQueue.Count - shared);
            });
            metricsService.RegisterRelaySessionsProvider(() => rendezVousServer.ActiveRelaySessionCount);
            StartMatchmakingLoop();
        }

        private void StartMatchmakingLoop()
        {
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    try
                    {
                        await Task.Delay(MatchmakingIntervalMs);

                        lock (queueLock)
                        {
                            EnsureQueueIsStillConnected();

                            if (queueDeadline.HasValue && DateTime.UtcNow >= queueDeadline.Value)
                            {
                                var sharedExpGroup = randomQueue.Values.Where(c => c.EnabledSharedExperience).ToList();
                                var normalGroup = randomQueue.Values.Where(c => !c.EnabledSharedExperience).ToList();

                                bool anyMatchCreated = false;

                                if (sharedExpGroup.Count >= MinPlayers)
                                {
                                    logger.LogInformation($"Queue timer expired, creating shared experience match ({sharedExpGroup.Count} players).");
                                    CreateMatch(sharedExpGroup);
                                    anyMatchCreated = true;
                                }

                                if (normalGroup.Count >= MinPlayers)
                                {
                                    logger.LogInformation($"Queue timer expired, creating normal match ({normalGroup.Count} players).");
                                    CreateMatch(normalGroup);
                                    anyMatchCreated = true;
                                }

                                if (!anyMatchCreated)
                                {
                                    if (randomQueue.Count > 0)
                                    {
                                        logger.LogInformation($"Queue timer expired with {randomQueue.Count} player(s) but no group has enough players, restarting timer...");
                                        queueStartTime = DateTime.UtcNow;
                                        queueDeadline = queueStartTime.Value.AddSeconds(MinWaitTimeSeconds);
                                    }
                                    else
                                    {
                                        logger.LogInformation("Queue timer expired with no players, stopping timer.");
                                        queueStartTime = null;
                                        queueDeadline = null;
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Error in matchmaking loop");
                    }
                }
            });
        }

        private void EnsureQueueIsStillConnected()
        {
            var disconnectedClients = randomQueue.Values.Where(c => c.Socket.State != WebSocketState.Open).ToList();
            foreach (var client in disconnectedClients)
            {
                randomQueue.TryRemove(client.Id, out _);
                logger.LogInformation($"Client {client.Label} removed from queue due to disconnection, queue size: {randomQueue.Count}");
            }
        }

        public async Task HandleRandomClientAsync(WebSocket ws, string? remoteAddress, int remoteWSPort, bool enabledSharedExperience, ClientSource source, CancellationToken token)
        {
            var id = ConnectionIdPool.NewId();
            clientCountries.Add(id, remoteAddress);
            var label = clientCountries.LabelOf(id);

            var client = new ClientInfo
            {
                Socket = ws,
                QueueId = "random",
                Id = id,
                Label = label,
                EnabledSharedExperience = enabledSharedExperience,
                Source = source
            };

            clients[id] = client;
            metricsService.ClientConnected(remoteAddress);

            logger.LogInformation($"Client connected (random): {label}");

            var buffer = new byte[4096];

            try
            {
                IWsMessage connectedMsg = new MatchmakingServerConnectionStatus
                {
                    ConnectionId = id,
                    HasJoined = true
                };
                await ws.SendMessageAsync(connectedMsg);

                while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
                {
                    var result = await ws.ReceiveAsync(buffer, token);

                    if (result.MessageType == WebSocketMessageType.Close)
                        break;

                    var msg = MemoryPackSerializer.Deserialize<IWsMessage>(buffer.AsSpan(0, result.Count));
                    logger.LogInformation($"Received message from {label}: {msg}");

                    switch (msg)
                    {
                        case ClientReadyMessage readyMsg:
                            logger.LogInformation($"Client {label} ready");
                            AddToQueue(client);
                            break;
                        case RunStatistics runStats:
                            metricsService.RunStarted(runStats.PlayerCount, runStats.MapName, runStats.StageLevel, runStats.Characters);
                            break;
                    }
                }
            }
            catch (OperationCanceledException e)
            {
                logger.LogWarning($"Client operation cancelled: {e.Message}");
            }
            catch (WebSocketException e)
            {
                logger.LogWarning($"Client operation cancelled: {e.Message}");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Client error for {label}");
            }
            finally
            {
                logger.LogInformation($"Client disconnected: {label}");
                clients.TryRemove(id, out _);
                rendezVousServer.CleanRelaySession(id);

                randomMatchHosts.TryRemove(id, out _);

                RemoveFromQueue(client);
                clientCountries.Remove(id);
                ConnectionIdPool.Release(id);

                if (ws.State == WebSocketState.Open)
                {
                    try
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Bye", CancellationToken.None);
                    }
                    catch (WebSocketException)
                    {
                        // Socket already closed or in invalid state
                    }
                }

                ws.Dispose();
            }
        }

        public async Task HandleFriendliesClientAsync(
            WebSocket ws,
            string? remoteAddress,
            int remoteWSPort,
            Role role,
            string code,
            string name,
            bool enabledSharedExperience,
            ClientSource source,
            CancellationToken token)
        {
            var id = ConnectionIdPool.NewId();
            clientCountries.Add(id, remoteAddress);
            var label = clientCountries.LabelOf(id);
            string roomCode = code.ToUpperInvariant();

            if (role == Role.Host)
            {
                roomCode = RoomCodePool.NewCode();
            }

            var client = new ClientInfo
            {
                Socket = ws,
                QueueId = roomCode,
                Id = id,
                Label = label,
                Role = role,
                Name = name,
                EnabledSharedExperience = enabledSharedExperience,
                Source = source
            };

            clients[id] = client;
            metricsService.ClientConnected(remoteAddress);


            logger.LogInformation($"Client connected (friendlies): {label}, role: {role}, code: {roomCode}");

            try
            {
                if (role == Role.Host)
                {
                    await HandleFriendliesHost(client, roomCode, token);
                }
                else
                {
                    await HandleFriendliesClient(client, roomCode, token);
                }
            }
            catch (OperationCanceledException e)
            {
                logger.LogWarning($"Friendlies client operation cancelled: {e.Message}");
            }
            catch (WebSocketException e)
            {
                logger.LogWarning($"Friendlies client WebSocket error: {e.Message}");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Friendlies client error for {label}");
            }
            finally
            {
                logger.LogInformation($"Friendlies client disconnected: {label}");
                clients.TryRemove(id, out _);
                rendezVousServer.CleanRelaySession(id);

                if (role == Role.Host)
                {
                    if (friendliesLobbies.TryGetValue(roomCode, out var lobby))
                    {
                        logger.LogInformation($"Host {label} disconnected from lobby {roomCode}, notifying {lobby.Clients.Count} clients");

                        IWsMessage hostDisconnectedMsg = new HostDisconnected
                        {
                            RoomCode = roomCode,
                            HostConnectionId = id
                        };

                        foreach (var lobbyClient in lobby.Clients.ToList())
                        {
                            if (lobbyClient.Socket.State == WebSocketState.Open)
                            {
                                try
                                {
                                    await lobbyClient.Socket.SendMessageAsync(hostDisconnectedMsg);
                                    logger.LogInformation($"Sent host disconnection notification to client {lobbyClient.Label}");
                                }
                                catch (Exception ex)
                                {
                                    logger.LogError(ex, $"Failed to notify client {lobbyClient.Label} about host disconnection");
                                }
                            }
                        }

                        friendliesLobbies.TryRemove(roomCode, out _);
                    }

                    RoomCodePool.Release(roomCode);
                }
                else
                {
                    if (friendliesLobbies.TryGetValue(roomCode, out var lobby))
                    {
                        lobby.Clients.Remove(client);

                        logger.LogInformation($"Client {label} disconnected from lobby {roomCode}, notifying host and {lobby.Clients.Count} other clients");

                        IWsMessage clientDisconnectedMsg = new ClientDisconnected
                        {
                            RoomCode = roomCode,
                            ClientConnectionId = id,
                        };

                        foreach (var otherClient in lobby.Clients.ToList())
                        {
                            if (otherClient.Id != id && otherClient.Socket.State == WebSocketState.Open)
                            {
                                try
                                {
                                    await otherClient.Socket.SendMessageAsync(clientDisconnectedMsg);
                                }
                                catch (Exception ex)
                                {
                                    logger.LogError(ex, $"Failed to notify client {otherClient.Label} about client disconnection");
                                }
                            }
                        }
                    }
                }

                clientCountries.Remove(id);
                ConnectionIdPool.Release(id);

                if (ws.State == WebSocketState.Open)
                {
                    try
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Bye", CancellationToken.None);
                    }
                    catch (WebSocketException)
                    {
                        // Socket already closed or in invalid state
                    }
                }

                ws.Dispose();
            }
        }

        private async Task HandleFriendliesHost(ClientInfo host, string roomCode, CancellationToken token)
        {
            friendliesLobbies[roomCode] = new Lobby
            {
                Host = host,
                RoomCode = roomCode,
                Seed = (uint)Random.Shared.Next(),
            };

            logger.LogInformation($"Host {host.Label} created lobby with code: {roomCode}");

            IWsMessage connectedMsg = new MatchmakingServerConnectionStatus
            {
                ConnectionId = host.Id,
                HasJoined = true,
                RoomCode = roomCode
            };
            await host.Socket.SendMessageAsync(connectedMsg);

            var buffer = new byte[4096];
            while (host.Socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var result = await host.Socket.ReceiveAsync(buffer, token);

                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                var msg = MemoryPackSerializer.Deserialize<IWsMessage>(buffer.AsSpan(0, result.Count));

                switch (msg)
                {
                    case RunStatistics runStats:
                        metricsService.RunStarted(runStats.PlayerCount, runStats.MapName, runStats.StageLevel, runStats.Characters);
                        break;
                    case GameStarting gameStarting:
                        if (friendliesLobbies.TryGetValue(roomCode, out var lobby))
                        {
                            lobby.GameStarted = true;
                            logger.LogInformation($"Game started for lobby {roomCode}");
                            IWsMessage ack = new GameStartingResponse { IsSuccess = true };
                            await host.Socket.SendMessageAsync(ack);
                        }
                        break;
                }
            }
        }

        private async Task HandleFriendliesClient(ClientInfo client, string roomCode, CancellationToken token)
        {
            // Find host in lobby
            if (!friendliesLobbies.TryGetValue(roomCode, out var lobby))
            {
                logger.LogWarning($"Client {client.Label} tried to join non-existent room: {roomCode}");
                IWsMessage errorMsg = new MatchmakingServerConnectionStatus
                {
                    ConnectionId = client.Id,
                    HasJoined = false,
                    RoomCode = roomCode,
                    Message = "Lobby does not exist"
                };
                await client.Socket.SendMessageAsync(errorMsg);
                return;
            }

            // Reject if game has already started
            if (lobby.GameStarted)
            {
                logger.LogWarning($"Client {client.Label} tried to join room {roomCode} but game has already started");
                IWsMessage errorMsg = new MatchmakingServerConnectionStatus
                {
                    ConnectionId = client.Id,
                    HasJoined = false,
                    RoomCode = roomCode,
                    Message = "Game has already started"
                };
                await client.Socket.SendMessageAsync(errorMsg);
                return;
            }

            //Reject if lobby is full
            if (lobby.Clients.Count >= MaxPlayers - 1)
            {
                logger.LogWarning($"Client {client.Label} tried to join room {roomCode} but lobby is full");
                IWsMessage errorMsg = new MatchmakingServerConnectionStatus
                {
                    ConnectionId = client.Id,
                    HasJoined = false,
                    RoomCode = roomCode,
                    Message = "Lobby is full"
                };
                await client.Socket.SendMessageAsync(errorMsg);
                return;
            }

            if (lobby.Host.Socket.State != WebSocketState.Open)
            {
                logger.LogWarning($"Client {client.Label} tried to join room {roomCode} but host is disconnected");
                friendliesLobbies.TryRemove(roomCode, out _);
                IWsMessage errorMsg = new MatchmakingServerConnectionStatus
                {
                    ConnectionId = client.Id,
                    HasJoined = false,
                    RoomCode = roomCode,
                    Message = "Lobby host is disconnected"
                };
                await client.Socket.SendMessageAsync(errorMsg);
                return;
            }

            IWsMessage connectedMsg = new MatchmakingServerConnectionStatus
            {
                ConnectionId = client.Id,
                HasJoined = true,
                RoomCode = roomCode
            };
            await client.Socket.SendMessageAsync(connectedMsg);

            logger.LogInformation($"Client {client.Label} joined lobby {roomCode}, creating match with host {lobby.Host.Label}");

            lobby.Clients.Add(client);

            logger.LogInformation($"Friendlies match created: host={lobby.Host.Label}, client={client.Label}, seed={lobby.Seed}");

            var shouldDelayHost = lobby.Clients.Count == 1 && rendezVousServer.HoldHostWithSpentRelayRetry(lobby.Host.Id);
            if (shouldDelayHost)
            {
                logger.LogInformation($"Host {lobby.Host.Label} already used its relay retry, delaying its match info");
            }

            var matchMsg = BuildMatchInfo(lobby);

            foreach (var c in new[] { lobby.Host }.Concat(lobby.Clients).ToList())
            {
                if (shouldDelayHost && c == lobby.Host) continue;

                await SendMatchInfo(c, matchMsg);
            }

            if (shouldDelayHost)
            {
                _ = SendMatchInfoToHostLater(lobby, client);
            }

            var buffer = new byte[4096];
            while (client.Socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var result = await client.Socket.ReceiveAsync(buffer, token);

                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                var msg = MemoryPackSerializer.Deserialize<IWsMessage>(buffer.AsSpan(0, result.Count));
                logger.LogInformation($"Received message from client {client.Label}: {msg}");

                switch (msg)
                {
                    case RunStatistics runStats: //TODO: useless right now, client does not send RunStatistics
                        metricsService.RunStarted(runStats.PlayerCount, runStats.MapName, runStats.StageLevel, runStats.Characters);
                        break;
                }
            }
        }

        private static IWsMessage BuildMatchInfo(Lobby lobby)
        {
            var matchedClients = new List<ClientInfo> { lobby.Host };
            matchedClients.AddRange(lobby.Clients);

            return new MatchInfo
            {
                Peers = matchedClients.Select(c => new PeerInfo
                {
                    ConnectionId = c.Id,
                    IsHost = c.Id == lobby.Host.Id,
                    HostConnectionId = lobby.Host.Id,
                    Name = c.Name
                }).ToList(),
                Seed = lobby.Seed,
                EnabledSharedExperience = lobby.Host.EnabledSharedExperience
            };
        }

        private async Task SendMatchInfo(ClientInfo target, IWsMessage matchMsg)
        {
            if (target.Socket.State != WebSocketState.Open) return;

            try
            {
                await target.Socket.SendMessageAsync(matchMsg);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"Failed to send match info to {target.Label}");
            }
        }

        private async Task SendMatchInfoToHostLater(Lobby lobby, ClientInfo client)
        {
            await Task.Delay(HostMatchInfoDelay);
            if (!lobby.Clients.Contains(client)) return;

            await SendMatchInfo(lobby.Host, BuildMatchInfo(lobby));
        }

        private void AddToQueue(ClientInfo client)
        {
            lock (queueLock)
            {
                if (randomQueue.ContainsKey(client.Id))
                {
                    logger.LogWarning($"Client {client.Label} is already in queue");
                    return;
                }

                randomQueue[client.Id] = client;
                var queueCount = randomQueue.Count;
                var groupCount = randomQueue.Values.Count(c => c.EnabledSharedExperience == client.EnabledSharedExperience);

                logger.LogInformation($"Client {client.Label} added to queue (sharedExp={client.EnabledSharedExperience}), queue size: {queueCount}, group size: {groupCount}");

                if (queueStartTime == null)
                {
                    queueStartTime = DateTime.UtcNow;
                    queueDeadline = queueStartTime.Value.AddSeconds(MinWaitTimeSeconds);
                    logger.LogInformation($"Queue timer started, deadline: {queueDeadline}");
                }
                else if (groupCount > MinPlayers && queueDeadline.HasValue)
                {
                    var newDeadline = queueDeadline.Value.AddSeconds(AdditionalTimePerPlayerSeconds);
                    var maxDeadline = queueStartTime.Value.AddSeconds(MaxWaitTimeSeconds);

                    queueDeadline = newDeadline > maxDeadline ? maxDeadline : newDeadline;
                    logger.LogInformation($"Queue deadline extended to: {queueDeadline}");
                }

                EnsureQueueIsStillConnected();

                if (groupCount >= MaxPlayers)
                {
                    logger.LogInformation($"Queue group (sharedExp={client.EnabledSharedExperience}) reached max capacity ({MaxPlayers}), creating match...");
                    var group = randomQueue.Values.Where(c => c.EnabledSharedExperience == client.EnabledSharedExperience).ToList();
                    CreateMatch(group);
                }
            }
        }

        private void RemoveFromQueue(ClientInfo client)
        {
            lock (queueLock)
            {
                randomQueue.TryRemove(client.Id, out _);

                logger.LogInformation($"Client {client.Label} removed from queue, queue size: {randomQueue.Count}");

                if (randomQueue.Count < MinPlayers)
                {
                    queueStartTime = null;
                    queueDeadline = null;
                    logger.LogInformation("Queue below minimum players, timer reset.");
                }
            }
        }

        private void CreateMatch(List<ClientInfo> candidates)
        {
            var playersToMatch = Math.Min(MaxPlayers, candidates.Count);
            var matchedClients = candidates.Take(playersToMatch).ToList();

            foreach (var client in matchedClients)
            {
                randomQueue.TryRemove(client.Id, out _);
            }

            if (matchedClients.Count < MinPlayers)
            {
                foreach (var client in matchedClients)
                {
                    randomQueue[client.Id] = client;
                }

                if (matchedClients.Count > 0)
                {
                    queueStartTime = DateTime.UtcNow;
                    queueDeadline = queueStartTime.Value.AddSeconds(MinWaitTimeSeconds);
                    logger.LogInformation($"Not enough players ({matchedClients.Count}), timer restarted and waiting for more players...");
                }
                else
                {
                    queueStartTime = null;
                    queueDeadline = null;
                    logger.LogInformation("No players in queue, timer stopped.");
                }
                return;
            }

            queueStartTime = null;
            queueDeadline = null;

            if (randomQueue.Count > 0)
            {
                queueStartTime = DateTime.UtcNow;
                queueDeadline = queueStartTime.Value.AddSeconds(MinWaitTimeSeconds);
                logger.LogInformation($"Remaining {randomQueue.Count} player(s) in queue, timer started.");
            }

            var host = matchedClients[Random.Shared.Next(matchedClients.Count)];

            randomMatchHosts[host.Id] = host.EnabledSharedExperience;
            metricsService.MatchCreated(host.EnabledSharedExperience, matchedClients.Count);

            logger.LogInformation($"Match created with {matchedClients.Count} players: {string.Join(",", matchedClients.Select(c => c.Label))}, host: {host.Label}");

            IWsMessage msg = new MatchInfo
            {
                Peers = matchedClients.Select(match => new PeerInfo
                {
                    ConnectionId = match.Id,
                    IsHost = match.Id == host.Id,
                    HostConnectionId = host.Id
                }).ToList(),
                Seed = (uint)Random.Shared.Next(),
                EnabledSharedExperience = host.EnabledSharedExperience
            };

            foreach (var c in matchedClients)
            {
                if (c.Socket.State == WebSocketState.Open)
                {
                    try
                    {
                        c.Socket.SendMessageAsync(msg).GetAwaiter().GetResult();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, $"Failed to send match info to {c.Label}");
                    }
                }
            }
        }
    }
}
