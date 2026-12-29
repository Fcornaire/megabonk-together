using Assets.Scripts._Data.Hats;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Menu.Shop;
using BepInEx.Logging;
using MegabonkTogether.Common.Messages;
using MegabonkTogether.Common.Models;
using MegabonkTogether.Extensions;
using MegabonkTogether.Helpers;
using MegabonkTogether.Scripts.NetPlayer;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MegabonkTogether.Services
{
    public interface IPlayerManagerService
    {
        public PlayerUpdate? GetLocalPlayerUpdate();
        public IEnumerable<Player> GetAllNonHostPlayers();
        public IEnumerable<Player> GetAllPlayers();
        public IEnumerable<Player> GetAllPlayersAlive();
        public uint? GetClosestReachablePlayer(Vector3 position);
        public IEnumerable<Player> GetAllPlayersExceptLocal();
        public IEnumerable<NetPlayer> GetAllSpawnedNetPlayers();
        public bool AddPlayer(uint connectionId, bool isHost, bool isSelf, string name = "Player");
        public Player GetPlayer(uint connectionId);
        public void UpdatePlayer(Player player);

        public Player? GetHost();
        public Player? GetLocalPlayer();

        public void SpawnPlayers();

        public NetPlayer GetRandomNetPlayer();
        public void AddProjectileToSpawn(uint connectionId);
        public uint? SpawnTargetId { get; set; }
        public uint? BodyPositionOwnerId { get; set; }
        public void AddGetNetplayerPositionRequest(uint connectionId);
        public bool TryGetProjectileToSpawn(out uint connectionId);
        public uint? PeakNetplayerPositionRequest();
        public bool HasNetplayerPositionRequest { get; }

        public void UnqueueNetplayerPositionRequest();
        public NetPlayer GetNetPlayerByNetplayId(uint connectionId);
        public NetPlayer GetNetPlayerByWeapon(WeaponBase weapon);
        public void ForgetWeaponOwners();

        public void ResetForNextLevel();
        public void AddPlayerInventory(uint connectionId, PlayerInventory inventory, Il2CppSystem.Action<int> levelUpListeners);
        public Il2CppSystem.Action<int> GetLevelUpListeners(uint connectionId);
        public PlayerInventory GetPlayerInventory(uint connectionId);

        public bool IsGameOver();
        public uint? GetRandomPlayerAliveConnectionId();
        public IEnumerable<(uint, Rigidbody)> GetConnectionIdsAndRigidBodies();
        public void Disconnect(uint connectionId);
        public void Reset();

        public void OnSelectedCharacterSet();
        public bool HasSelectedCharacter();
        public bool IsLocalConnectionId(uint ownerId);
        public bool IsRemoteConnectionId(uint value);
        void SetSeed(int seed);
        public int GetSeed();
        public bool IsRemotePlayerHealth(PlayerHealth instance);
        public bool IsRemoteTomeInventory(TomeInventory instance);
        public bool IsANetPlayerAbility(PassiveAbilityBullseye instance);
        public bool IsRemoteItem(ItemGhost instance);
        public uint? GetItemOwnerId(ItemBase item);
        public uint? GetPassiveOwnerId(PassiveAbility passive);
        public uint? GetPlayerHealthOwnerId(PlayerHealth playerHealth);
        public void RemovePlayer(uint clientConnectionId);
    }

    public class PlayerManagerService : IPlayerManagerService
    {
        private readonly ConcurrentDictionary<uint, Player> players = new();
        private readonly ManualLogSource logger;
        private ConcurrentDictionary<uint, NetPlayer> spawnedPlayers = [];
        private uint localConnectionId = 0;
        private bool isLocalPlayerSet = false;
        private bool hasSelectedCharacter = false;
        private int seed = 0;
        private ConcurrentQueue<uint> projectileToSpawnQueue = new();
        private ConcurrentQueue<uint> getNetplayerPositionRequestQueue = new();
        private ConcurrentDictionary<uint, PlayerInventory> playerInventories = new();
        private readonly ConcurrentDictionary<uint, Il2CppSystem.Action<int>> levelUpListenersPerPlayer = new();

        private readonly Dictionary<IntPtr, NetPlayer> weaponOwnersCache = [];
        private readonly Dictionary<IntPtr, uint?> inventoryOwnersCache = [];
        private int ownersFrame = -1;

        public PlayerManagerService(ManualLogSource logger)
        {
            this.logger = logger;
        }

        public bool IsLocalConnectionId(uint ownerId)
        {
            return ownerId == localConnectionId;
        }

        public bool IsRemoteConnectionId(uint value)
        {
            return value != localConnectionId;
        }

        public bool IsRemotePlayerHealth(PlayerHealth instance)
        {
            var player = GameManager.Instance.player;
            if (player == null || player.inventory == null)
            {
                logger.LogWarning("Local player or inventory is null when checking remote PlayerHealth.");
                return false;
            }
            return instance != player.inventory.playerHealth;
        }

        public bool IsRemoteTomeInventory(TomeInventory instance)
        {
            var player = GameManager.Instance.player;
            if (player == null || player.inventory == null)
            {
                logger.LogWarning("Local player or inventory is null when checking remote TomeInventory.");
                return false;
            }
            return instance != player.inventory.tomeInventory;
        }

        public IEnumerable<Player> GetAllNonHostPlayers()
        {
            return players.Where(p => !p.Value.IsHost).Select(p => p.Value).ToList();
        }

        public IEnumerable<Player> GetAllPlayers()
        {
            return [.. players.Values];
        }

        public IEnumerable<Player> GetAllPlayersAlive()
        {
            return [.. players.Where(p => p.Value.Hp > 0).Select(p => p.Value)];
        }

        public uint? GetClosestReachablePlayer(Vector3 position)
        {
            return GetAllPlayersAlive()
                .Select(p => (p.ConnectionId, distance: Vector3.Distance(Quantizer.Dequantize(p.Position), position)))
                .Where(p => p.distance <= GetPickupReach(p.ConnectionId))
                .OrderBy(p => p.distance)
                .Select(p => (uint?)p.ConnectionId)
                .FirstOrDefault();
        }

        private float GetPickupReach(uint connectionId)
        {
            var inventory = IsLocalConnectionId(connectionId) ? GameManager.Instance.player.inventory : GetNetPlayerByNetplayId(connectionId)?.Inventory;
            if (inventory == null)
            {
                return 0f;
            }

            var reach = inventory.playerStats.stats[EStat.PickupRange];
            if (inventory.itemInventory.items.ContainsKey(EItem.SuckyMagnet))
            {
                reach = Mathf.Max(reach, inventory.itemInventory.items[EItem.SuckyMagnet].Cast<ItemSuckyHoof>().range);
            }

            return reach;
        }

        public uint? GetRandomPlayerAliveConnectionId()
        {
            var alivePlayers = players.Where(p => p.Value.Hp > 0).ToList();

            if (alivePlayers.Count == 0)
            {
                logger.LogWarning("No alive players available to select.");
                return null;
            }
            var randomIndex = UnityEngine.Random.Range(0, alivePlayers.Count);
            var randomPlayer = alivePlayers.ElementAt(randomIndex).Value;
            return randomPlayer.ConnectionId;
        }

        public IEnumerable<(uint, Rigidbody)> GetConnectionIdsAndRigidBodies()
        {
            var result = new List<(uint, Rigidbody)>();
            foreach (var kvp in spawnedPlayers)
            {
                var netPlayer = kvp.Value;
                if (netPlayer != null)
                {
                    result.Add((netPlayer.ConnectionId, netPlayer.Rigidbody));
                }
            }

            var localPlayer = GetLocalPlayer();
            if (localPlayer != null)
            {
                var playerGameObject = GameManager.Instance.player.gameObject;
                var rigidbody = playerGameObject.GetComponent<Rigidbody>();
                if (rigidbody != null)
                {
                    result.Add((localPlayer.ConnectionId, rigidbody));
                }
            }

            return result;
        }

        public void OnSelectedCharacterSet()
        {
            hasSelectedCharacter = true;
        }
        public bool HasSelectedCharacter()
        {
            return hasSelectedCharacter;
        }
        public bool AddPlayer(uint connectionId, bool isHost, bool isSelf, string name = "Player")
        {
            var player = new Player
            {
                ConnectionId = connectionId,
                IsHost = isHost,
                Name = isSelf ? Configuration.ModConfig.PlayerName.Value : name
            };

            if (!players.TryAdd(connectionId, player))
            {
                return false;
            }

            logger.LogInfo($"Player added. Total players: {players.Count}");

            if (isSelf)
            {
                localConnectionId = connectionId;
                isLocalPlayerSet = true;
            }

            return true;
        }

        public void RemovePlayer(uint connectionId)
        {
            if (!players.Remove(connectionId, out var removed))
            {
                logger.LogWarning("Attempted to remove a player that does not exist.");
                return;
            }

            if (GameManager.Instance?.player == null)
            {
                return;
            }

            var netPlayer = GetNetPlayerByNetplayId(connectionId);

            if (netPlayer == null)
            {
                logger.LogWarning($"No NetPlayer found for ConnectionId: {connectionId} during disconnect.");
                return;
            }

            if (spawnedPlayers.TryRemove(connectionId, out var toDelete))
            {
                GameObject.Destroy(toDelete.gameObject);
            }

            CleanQueue(projectileToSpawnQueue, connectionId);
            CleanQueue(getNetplayerPositionRequestQueue, connectionId);
        }

        private static void CleanQueue(ConcurrentQueue<uint> queue, uint connectionId)
        {
            var newQueue = queue.Where(id => id != connectionId).ToList();
            queue.Clear();
            foreach (var id in newQueue)
            {
                queue.Enqueue(id);
            }
        }

        public Player GetPlayer(uint connectionId)
        {
            if (players.TryGetValue(connectionId, out var player))
            {
                return player;
            }

            logger.LogWarning("Player not found for ConnectionId: " + connectionId);
            return null;
        }

        public void UpdatePlayer(Player player)
        {
            if (!players.Remove(player.ConnectionId, out _))
            {
                logger.LogWarning("Attempted to update a player that does not exist.");
                return;
            }

            players.TryAdd(player.ConnectionId, player);
        }

        public Player GetHost()
        {
            return players.FirstOrDefault(p => p.Value.IsHost).Value;
        }

        public void SpawnPlayers()
        {
            if (spawnedPlayers.Count > 0)
            {
                logger.LogWarning("Players have already been spawned.");
                return;
            }

            var others = GetAllPlayersExceptLocal();

            foreach (var other in others)
            {
                var go = new GameObject($"NetPlayer-{other.ConnectionId}");
                var player = go.AddComponent<NetPlayer>();
                spawnedPlayers.TryAdd(other.ConnectionId, player);
                player.Initialize((ECharacter)other.Character, other.ConnectionId, other.Skin, (EHat)other.Hat);
            }
        }

        public IEnumerable<NetPlayer> GetAllSpawnedNetPlayers()
        {
            return [.. spawnedPlayers.Values];
        }

        public NetPlayer GetRandomNetPlayer()
        {
            if (spawnedPlayers.Count == 0)
            {
                logger.LogWarning("No spawned players available to select.");
                return null;
            }
            var randomIndex = UnityEngine.Random.Range(0, spawnedPlayers.Count);
            return spawnedPlayers.ElementAt(randomIndex).Value;

        }

        public void AddProjectileToSpawn(uint connectionId)
        {
            projectileToSpawnQueue.Enqueue(connectionId);
        }

        public bool TryGetProjectileToSpawn(out uint connectionId)
        {
            return projectileToSpawnQueue.TryDequeue(out connectionId);
        }

        public NetPlayer GetNetPlayerByNetplayId(uint connectionId)
        {
            if (spawnedPlayers.TryGetValue(connectionId, out var netPlayer))
            {
                return netPlayer;
            }

            return null;
        }

        public uint? SpawnTargetId { get; set; }
        public uint? BodyPositionOwnerId { get; set; }

        public PlayerUpdate? GetLocalPlayerUpdate()
        {
            var player = GameManager.Instance.player;
            var camera = GameManager.Instance.playerCamera;
            if (player == null || camera == null || player.inventory == null)
            {
                return null;
            }

            var position = new Vector3(
                player.transform.position.x,
                player.transform.position.y - Plugin.PLAYER_FEET_OFFSET_Y,
                player.transform.position.z
            );

            if (player.character == ECharacter.TonyMcZoom)
            {
                HoverAnimations hoverAnimations = player.GetComponent<HoverAnimations>();
                if (hoverAnimations != null)
                {
                    position = hoverAnimations.defaultPos;
                }
            }

            var animatorState = player.GetAnimatorState();
            var axisInput = new UnityEngine.Vector2(MyInputManager.GetPlayer().GetAxis("Move Horizontal"), MyInputManager.GetPlayer().GetAxis("Move Vertical"));

            return new PlayerUpdate
            {
                Position = position.ToNumericsVector3(),
                MovementState = new()
                {
                    AxisInput = Quantizer.Quantize(axisInput),
                    CameraForward = Quantizer.Quantize(camera.transform.forward),
                    CameraRight = Quantizer.Quantize(camera.transform.right),
                    Facing = Quantizer.QuantizeYaw(player.playerRenderer.transform.eulerAngles.y)
                },
                AnimatorState = animatorState,
                ConnectionId = localConnectionId,
                Hp = (uint)Math.Max(0, player.inventory.playerHealth.hp),
                MaxHp = (uint)Math.Max(0, player.inventory.playerHealth.maxHp),
                //Xp = (uint)Math.Max(0, player.inventory.playerXp.xp),
                Shield = (uint)Math.Max(0, player.inventory.playerHealth.shield),
                MaxShield = (uint)Math.Max(0, player.inventory.playerHealth.maxShield),
                Inventory = player.inventory.ToInventoryInfos(),
                Name = Configuration.ModConfig.PlayerName.Value
            };
        }

        public Player? GetLocalPlayer()
        {
            if (!isLocalPlayerSet)
            {
                logger.LogWarning("Local connection ID is not set.");
                return null;
            }

            return GetPlayer(localConnectionId);
        }

        public IEnumerable<Player> GetAllPlayersExceptLocal()
        {
            return players
                .Where(p => p.Key != localConnectionId)
                .Select(p => p.Value)
                .ToList();
        }

        public NetPlayer GetNetPlayerByWeapon(WeaponBase weapon)
        {
            if (weapon is null)
            {
                return null;
            }

            ForgetOwnersOnNewFrame();

            if (!weaponOwnersCache.TryGetValue(weapon.Pointer, out var owner))
            {
                owner = spawnedPlayers.Values
                    .FirstOrDefault(np => np.Inventory.weaponInventory.weapons.ContainsValue(weapon));
                weaponOwnersCache[weapon.Pointer] = owner;
            }

            return owner;
        }

        public void ForgetWeaponOwners() => weaponOwnersCache.Clear();

        private void ForgetOwnersOnNewFrame()
        {
            if (ownersFrame != Time.frameCount)
            {
                ForgetWeaponOwners();
                inventoryOwnersCache.Clear();
                ownersFrame = Time.frameCount;
            }
        }

        public void UnqueueNetplayerPositionRequest()
        {
            if (!getNetplayerPositionRequestQueue.TryDequeue(out _))
            {
                //logger.LogWarning("No netplayer position requests to unqueue.");
            }
        }

        public void AddGetNetplayerPositionRequest(uint connectionId)
        {
            getNetplayerPositionRequestQueue.Enqueue(connectionId);
        }


        public bool HasNetplayerPositionRequest => !getNetplayerPositionRequestQueue.IsEmpty;

        public uint? PeakNetplayerPositionRequest()
        {
            if (getNetplayerPositionRequestQueue.TryPeek(out var connectionId))
            {
                return connectionId;
            }

            return null;
        }

        public void ResetForNextLevel()
        {
            players.Values.ToList().ForEach(p =>
            {
                p.IsReady = false;
            });
            spawnedPlayers.ToList().ForEach(p => p.Value.gameObject.SetActive(false));
            spawnedPlayers.Clear();
            projectileToSpawnQueue.Clear();
            getNetplayerPositionRequestQueue.Clear();

        }

        //TODO: cleanup inventories at some point
        public void AddPlayerInventory(uint connectionId, PlayerInventory inventory, Il2CppSystem.Action<int> levelUpListeners)
        {
            if (!playerInventories.TryAdd(connectionId, inventory))
            {
                logger.LogWarning($"Failed to add PlayerInventory for ConnectionId: {connectionId}");
            }

            levelUpListenersPerPlayer[connectionId] = levelUpListeners;
        }

        public Il2CppSystem.Action<int> GetLevelUpListeners(uint connectionId)
        {
            return levelUpListenersPerPlayer.TryGetValue(connectionId, out var listeners) ? listeners : null;
        }

        public PlayerInventory GetPlayerInventory(uint connectionId)
        {
            if (!playerInventories.TryGetValue(connectionId, out var inventory))
            {
                logger.LogWarning($"PlayerInventory not found for ConnectionId: {connectionId}");
                return null;
            }

            return inventory;
        }

        public bool IsGameOver()
        {
            return players.Values.All(p => p.Hp == 0);
        }

        public void Disconnect(uint connectionId)
        {
            RemovePlayer(connectionId);

            var inventory = GetPlayerInventory(connectionId);
            if (inventory != null)
            {
                inventory.Cleanup();
                playerInventories.TryRemove(connectionId, out _);
            }

            levelUpListenersPerPlayer.TryRemove(connectionId, out _);

            Plugin.Instance.NetPlayersDisplayer.RemovePlayer(connectionId);
        }

        public void Reset()
        {
            players.Clear();
            try
            {
                spawnedPlayers.Values.Where(p => p != null).ToList().ForEach(p => GameObject.Destroy(p.gameObject));
            }
            catch (Exception ex)
            {
                logger.LogError($"Error while destroying spawned player game objects during reset: {ex}");
            }
            spawnedPlayers.Clear();
            projectileToSpawnQueue.Clear();
            getNetplayerPositionRequestQueue.Clear();
            playerInventories.ToList().ForEach(kv => kv.Value.Cleanup());
            playerInventories.Clear();
            levelUpListenersPerPlayer.Clear();
            localConnectionId = 0;
            isLocalPlayerSet = false;
            hasSelectedCharacter = false;
            seed = 0;
        }

        public void SetSeed(int seed)
        {
            this.seed = seed;
        }

        public int GetSeed()
        {
            return seed;
        }

        public bool IsANetPlayerAbility(PassiveAbilityBullseye instance)
        {
            return GetAllSpawnedNetPlayers().Any(netPlayer => netPlayer.Inventory.passiveAbility == instance);
        }

        public bool IsRemoteItem(ItemGhost instance)
        {
            return GetAllSpawnedNetPlayers().Any(netPlayer => netPlayer.Inventory.itemInventory.items.ContainsValue(instance));
        }

        public uint? GetItemOwnerId(ItemBase item)
        {
            return GetInventoryOwnerId(item.itemInventoryRef?.Pointer ?? IntPtr.Zero, inventory => inventory.itemInventory?.Pointer);
        }

        public uint? GetPassiveOwnerId(PassiveAbility passive)
        {
            return GetInventoryOwnerId(passive.Pointer, inventory => inventory.passiveAbility?.Pointer);
        }

        public uint? GetPlayerHealthOwnerId(PlayerHealth playerHealth)
        {
            return GetInventoryOwnerId(playerHealth.Pointer, inventory => inventory.playerHealth?.Pointer);
        }

        private uint? GetInventoryOwnerId(IntPtr pointer, Func<PlayerInventory, IntPtr?> getPointer)
        {
            ForgetOwnersOnNewFrame();

            if (!inventoryOwnersCache.TryGetValue(pointer, out var ownerId))
            {
                ownerId = FindInventoryOwnerId(pointer, getPointer);
                inventoryOwnersCache[pointer] = ownerId;
            }

            return ownerId;
        }

        private uint? FindInventoryOwnerId(IntPtr pointer, Func<PlayerInventory, IntPtr?> getPointer)
        {
            if (getPointer(GameManager.Instance.player.inventory) == pointer)
            {
                return localConnectionId;
            }

            return spawnedPlayers.Values.FirstOrDefault(netPlayer => netPlayer.Inventory != null && getPointer(netPlayer.Inventory) == pointer)?.ConnectionId;
        }
    }
}
