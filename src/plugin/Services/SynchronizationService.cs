using Actors.Enemies;
using Assets.Scripts._Data.Hats;
using Assets.Scripts._Data.Tomes;
using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Camera;
using Assets.Scripts.Game.Combat;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Game.Combat.EnemySpecialAttacks;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Game.Spawning.New.Timelines;
using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Attacks;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using Assets.Scripts.Managers;
using Assets.Scripts.Menu.Shop;
using Assets.Scripts.Utility;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using MegabonkTogether.Common.Messages;
using MegabonkTogether.Common.Messages.GameNetworkMessages;
using MegabonkTogether.Common.Models;
using MegabonkTogether.Extensions;
using MegabonkTogether.Helpers;
using MegabonkTogether.Patches;
using MegabonkTogether.Patches.Enemies;
using MegabonkTogether.Patches.Unity;
using MegabonkTogether.Scripts.Interactables;
using MegabonkTogether.Scripts.Snapshot;
using MonoMod.Utils;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace MegabonkTogether.Services
{
    public enum GameEvent
    {
        Loading,
        Ready,
        Start,
        PortalOpened,
        FinalPortalOpened,
        GameOver,
    }

    public enum State
    {
        None,
        Loading,
        Ready,
        Started,
        LoadingNextLevel,
        Endgame,
        GameOver,
    }

    public interface ISynchronizationService
    {
        public bool IsLobbyReady();
        public void TransitionToState(GameEvent gameEvent);
        public bool? IsServerMode();
        public void OnSpawnedObject(GameObject obj);
        public void StartGame();

        public bool HasNetplaySessionStarted();
        public bool HasNetplaySessionInitialized();
        public bool IsDeathPrevented();

        public void Reset();

        public bool IsLoading();

        public void OnSpawnedEnemy(Enemy enemy, EEnemy enemyName, Vector3 position, int waveNumber, bool forceSpawn, EEnemyFlag flag, bool canBeElite, float extraSizeMultiplier);
        public void SendSpawnedEnemies();
        public void OnSelectedCharacter();
        public void OnEnemyDied(Enemy instance, DamageContainer dc = null, uint? ownerId = null);
        public void OnSpawnedProjectile(Il2CppObjectBase instance, uint? owner = null);
        public void OnProjectileDone(ProjectileBase instance);
        public void OnPickupOrbSpawned(EPickup ePickup, Vector3 pos);
        public void OnPickupApplied(Pickup instance);
        public void OnSpawnedChest(Vector3 position, Quaternion rotation, UnityEngine.Object obj);
        public void OnChestOpened(OpenChest instance);
        public void OnWeaponAdded(WeaponInventory instance, WeaponData weaponData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer);
        public void OnInteractableUsed(BaseInteractable instance);
        public bool OnStartingToChargingShrine(uint shrineNetplayId);
        public bool OnStoppingChargingShrine(uint shrineNetplayId);
        public void OnPickupSpawned(Pickup result, EPickup ePickup, Vector3 pos, int value);
        public void OnEnemyExploder(Enemy enemy);
        public void OnEnemyDamaged(Enemy instance, DamageContainer damageContainer);
        public void OnEnemyDebuffed(Enemy enemy, EDebuff debuff, float duration, int stacks);
        public void SendEnemyHits();
        public void OnSpawnedEnemySpecialAttack(Enemy enemy, EnemySpecialAttack attack);

        public void PrepareForNextLevel();
        public bool IsLoadingNextLevel();
        public bool OnStartingToChargingPylon(uint pylonNetplayId);
        public bool OnStoppingChargingPylon(uint pylonNetplayId);
        public void OnFinalBossOrbsSpawned(Orb orb);
        public void OnFinalBossOrbDestroyed(uint removed);
        public void OnSwarmEvent(TimelineEvent currentEvent);
        public void OnPlayerDied();
        public void OnRunStarted(RunConfig newRunConfig);
        public void OnTomeAdded(TomeInventory instance, TomeData tomeData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer, ERarity rarity);
        public void OnStatChanged(StatModifier stat, bool permanent, float timeout);
        public void OnLightningStrike(Enemy enemy, int bounces, DamageContainer dc, float bounceRange, float bounceProcCoefficient);
        public void OnTornadoesSpawned(int amount);
        public void OnStormStarted(DesertStorm instance);
        public void OnStormStopped();
        public void OnTumbleWeedSpawned(InteractableTumbleWeed instance);
        public void OnTumbleWeedDespawned(InteractableTumbleWeed instance);
        public void OnInteractableFightEnemySpawned(InteractableCharacterFight instance);
        public void OnWantToStartFollowingPickup(Pickup instance);
        public void OnPickupsMerged(Pickup from, Pickup into);
        public void SendPickupsFollowingPlayer(uint playerId, List<uint> pickupIds);
        public void OnItemAdded(EItem item);
        public void OnItemRemoved(EItem item);
        public void OnWeaponToggled(WeaponInventory instance, EWeapon eWeapon, bool enable);
        public void OnSpawnedObjectInCrypt(GameObject obj);
        public bool OnStartingToChargingLamp(uint value);
        public bool OnStoppingChargingLamp(uint value);
        public void OnLampStateChanged(uint lampNetplayId, bool isOn);
        public void OnLevelUp(int level);
        public void OnEncounterOpened();
        public void OnTimerStarted();
        public void OnHatChanged(EHat eHat);
        public void OnRespawn(uint ownerId, Vector3 position);
        public bool IsSharedExperienceEnabled();
        public void PlayerXpAddXp(int amount);
        public void RewardFinished(bool hadWindow = true);
        public void OnChangeGold(int amount);
    }
    internal class SynchronizationService : ISynchronizationService
    {
        private readonly IUdpClientService udpClientService;
        private readonly IPlayerManagerService playerManagerService;
        private readonly IProjectileManagerService projectileManagerService;
        private readonly IEnemyManagerService enemyManagerService;
        private readonly IPickupManagerService pickupManagerService;
        private readonly IChestManagerService chestManagerService;
        private readonly ISpawnedObjectManagerService spawnedObjectManagerService;
        private readonly IFinalBossOrbManagerService finalBossOrbManagerService;
        private readonly IGameBalanceService gameBalanceService;
        private readonly IEncounterService encounterService;
        private readonly ITrackerService trackerService;
        private readonly ManualLogSource logger;
        private readonly ConcurrentBag<SpawnedObject> toSpawns = [];
        private readonly ConcurrentBag<SpawnedObjectInCrypt> toUpdate = [];
        private readonly ConcurrentQueue<SpawnedEnemy> pendingEnemySpawns = new();
        private readonly HashSet<uint> enemiesDiedBeforeSpawn = [];
        private readonly List<(Enemy enemy, SpawnedEnemy message)> enemySpawnsToSend = [];
        private readonly EnemyHitBuffer enemyHitBuffer = new();
        private readonly Dictionary<EEnemy, Material> clonedExtraEnemyMaterials = [];
        private Coroutine newObjectToSpawnRoutine;
        private Coroutine pendingEnemySpawnRoutine;
        private Coroutine sendSettledObjectsRoutine;
        private readonly List<(uint id, Rigidbody body)> settlingObjects = [];
        private const int MAX_ENEMY_SPAWNS_PER_FRAME = 32;
        private const float SETTLE_MAX_DURATION = 30f;
        private const float SETTLE_REST_DURATION = 2f;
        private const float SETTLE_REST_SPEED = 0.1f;
        private const float SETTLE_MIN_HEIGHT = -500f;
        private readonly ConcurrentDictionary<uint, HashSet<uint>> shrineChargingPlayers = new();
        private readonly ConcurrentDictionary<uint, HashSet<uint>> pylonChargingPlayers = new();
        private readonly ConcurrentDictionary<uint, HashSet<uint>> lampsChargingPlayers = new();
        private bool hasReportedEncounter;
        private const float MAX_CLOCK_GAP = 0.5f;
        private readonly List<GameObject> specificDesertGraves = [];
        private InteractableCoffin currentCoffin = null;

        private CancellationTokenSource cancellationTokenSource = new();
        private CancellationToken cancellationToken = default;

        private State currentState = State.None;

        public SynchronizationService(
            IPlayerManagerService playerManagerService,
            IEnemyManagerService enemyManagerService,
            ManualLogSource logger,
            IUdpClientService udpClientService,
            IProjectileManagerService projectileManagerService,
            IPickupManagerService pickupManagerService,
            IChestManagerService chestManagerService,
            ISpawnedObjectManagerService spawnedObjectManagerService,
            IFinalBossOrbManagerService finalBossOrbManagerService,
            IGameBalanceService gameBalanceService,
            IEncounterService encounterService,
            ITrackerService trackerService
            )
        {
            this.playerManagerService = playerManagerService;
            this.enemyManagerService = enemyManagerService;
            this.projectileManagerService = projectileManagerService;
            this.pickupManagerService = pickupManagerService;
            this.chestManagerService = chestManagerService;
            this.spawnedObjectManagerService = spawnedObjectManagerService;
            this.finalBossOrbManagerService = finalBossOrbManagerService;
            this.gameBalanceService = gameBalanceService;
            this.encounterService = encounterService;
            this.trackerService = trackerService;
            this.logger = logger;

            EventManager.SubscribeSpawnedObjectsEvents(OnNewObjectToSpawn);
            EventManager.SubscribePlayerUpdatesEvents(OnPlayerUpdate);
            EventManager.SubscribeSpawnedEnemyEvents(OnReceivedSpawnedEnemy);
            EventManager.SubscribeSelectedCharacterEvents(OnReceivedSelectedCharacter);
            EventManager.SubscribeEnemiesUpdateEvents(OnReceivedEnemiesUpdate);
            EventManager.SubscribeEnemyDiedEvents(OnReceivedEnemyDied);
            EventManager.SubscribeSpawnedProjectileEvents(OnReceivedSpawnedProjectile);
            EventManager.SubscribeProjectileDoneEvents(OnReceivedProjectileDone);
            EventManager.SubscribeSpawnedPickupOrbEvents(OnReceivedSpawnedOrbPickup);
            EventManager.SubscribeSpawnedPickupEvents(OnReceivedSpawnedPickup);
            EventManager.SubscribePickupAppliedEvents(OnReceivedPickupApplied);
            EventManager.SubscribePickupFollowingPlayerEvents(OnReceivedPickupFollowingPlayer);
            EventManager.SubscribePickupsMergedEvents(OnReceivedPickupsMerged);
            EventManager.SubscribeSpawnedChestEvents(OnReceivedSpawnedChest);
            EventManager.SubscribeChestOpenedEvents(OnReceivedChestOpened);
            EventManager.SubscribeWeaponAddedEvents(OnReceivedWeaponAdded);
            EventManager.SubscribeInteractableUsedEvents(OnReceivedInteractableUsed);
            EventManager.SubscribeStartingChargingShrineEvents(OnReceivedStartingToChargingShrine);
            EventManager.SubscribeStoppingChargingShrineEvents(OnReceivedStoppingChargingShrine);
            EventManager.SubscribeEnemyExploderEvents(OnReceivedEnemyExploder);
            EventManager.SubscribeEnemyHitsEvents(OnReceivedEnemyHits);
            EventManager.SubscribeKillingHitEvents(OnReceivedKillingHit);
            EventManager.SubscribeSpawnedEnemySpecialAttackEvents(OnReceivedSpawnedEnemySpecialAttack);
            EventManager.SubscribeStartingChargingPylonEvents(OnReceivedStartingToChargingPylon);
            EventManager.SubscribeStoppingChargingPylonEvents(OnReceivedStoppingChargingPylon);
            EventManager.SubscribeFinalBossOrbSpawnedEvents(OnReceivedFinalBossOrbsSpawned);
            EventManager.SubscribeFinalBossOrbsUpdateEvents(OnReceivedFinalBossOrbsUpdate);
            EventManager.SubscribeFinalBossOrbDestroyedEvents(OnReceivedFinalBossOrbDestroyed);
            EventManager.SubscribeStartedSwarmEventEvents(OnReceivedSwarmEvent);
            EventManager.SubscribeGameOverEvents(OnReceivedGameOver);
            EventManager.SubscribePlayerDiedEvents(OnReceivedPlayerDied);
            EventManager.SubscribeRetargetedEnemiesEvents(OnReceivedRetargetedEnemies);
            EventManager.SubscribeRunStartedEvents(OnReceivedRunStarted);
            EventManager.SubscribePlayerDisconnectedEvents(OnReceivedPlayerDisconnected);
            EventManager.SubscribeProjectilesUpdateEvents(OnReceivedProjectilesUpdate);
            EventManager.SubscribeTomeAddedEvents(OnReceivedTomeAdded);
            EventManager.SubscribeStatChangedEvents(OnReceivedStatChanged);
            EventManager.SubscribeTornadoesSpawnedEvents(OnReceivedTornadoesSpawned);
            EventManager.SubscribeStormStartedEvents(OnReceivedStormStarted);
            EventManager.SubscribeStormStoppedEvents(OnReceivedStormStopped);
            EventManager.SubscribeTumbleWeedSpawnedEvents(OnReceivedTumbleWeedSpawned);
            EventManager.SubscribeTumbleWeedsUpdateEvents(OnReceivedTumbleWeedsUpdate);
            EventManager.SubscribeTumbleWeedDespawnedEvents(OnReceivedTumbleWeedDespawned);
            EventManager.SubscribeTornadoesUpdateEvents(OnReceivedTornadoesUpdate);
            EventManager.SubscribeBouldersUpdateEvents(OnReceivedBouldersUpdate);
            EventManager.SubscribeInteractableCharacterFightEnemySpawnedEvents(OnReceivedInteractableFightEnemySpawned);
            EventManager.SubscribeWantToStartFollowingPickupEvents(OnReceivedWantToStartFollowingPickup);
            EventManager.SubscribeItemAddedEvents(OnReceivedItemAdded);
            EventManager.SubscribeItemRemovedEvents(OnReceivedItemRemoved);
            EventManager.SubscribeWeaponToggledEvents(OnReceivedWeaponToggled);
            EventManager.SubscribeSpawnedObjectInCryptEvents(OnReceivedSpawnedObjectInCrypt);
            EventManager.SubscribeStartingChargingLampEvents(OnReceivedStartingToChargingLamp);
            EventManager.SubscribeStoppingChargingLampEvents(OnReceivedStoppingChargingLamp);
            EventManager.SubscribeLampStateChangedEvents(OnReceivedLampStateChanged);
            EventManager.SubscribePlayerLevelUpEvents(OnReceivedPlayerLevelUp);
            EventManager.SubscribeClockUpdateEvents(OnReceivedClockUpdate);
            EventManager.SubscribeTimerStartedEvents(OnReceivedTimerStarted);
            EventManager.SubscribeHatChangedEvents(OnReceivedHatChanged);
            EventManager.SubscribeSpawnedReviverEvents(OnReceivedSpawnedReviver);
            EventManager.SubscribePlayerRespawnedEvents(OnReceivedPlayerRespawned);
            EventManager.SubscribeAddXpEvents(OnReceivedAddXp);
            EventManager.SubscribeCloseEncounterEvents(OnReceivedCloseEncounter);
            EventManager.SubscribeGoldChangedEvents(OnReceivedChangeGold);

            cancellationToken = cancellationTokenSource.Token;
            this.udpClientService = udpClientService;
        }

        public bool IsLoading()
        {
            return currentState == State.Loading;
        }

        public bool IsLobbyReady()
        {
            var host = playerManagerService.GetHost();
            if (host == null)
            {
                logger.LogWarning("No host found when checking if lobby is ready.");
                return false;
            }

            var allPlayers = playerManagerService.GetAllPlayers();

            if (allPlayers.Count() < 2)
            {
                logger.LogInfo("Not enough players to start the game.");
                return false;
            }

            return playerManagerService.GetAllPlayers().All(p => p.IsReady) && udpClientService.HasAllPeersConnected();
        }

        public bool? IsServerMode()
        {
            return udpClientService.IsHost();
        }

        public void Reset()
        {
            currentState = State.None;
            toSpawns.Clear();
            toUpdate.Clear();

            cancellationTokenSource.Cancel();
            cancellationTokenSource = new CancellationTokenSource();
            cancellationToken = cancellationTokenSource.Token;
            PrepareForNextLevel();
            encounterService.ClearClosedEncounters();
            hasReportedEncounter = false;
            playerManagerService.Reset();
            enemyManagerService.ResetReviverSpawnCounts();

            Plugin.Instance.HasDungeonTimerStarted = false;
        }

        public void OnSpawnedObject(GameObject obj)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return; //Game not started yet, ignore menu interactables !
            }
            var id = spawnedObjectManagerService.AddSpawnedObject(obj);

            var boulder = obj.GetComponent<Boulder>();
            if (boulder != null)
            {
                BouldersHelper.RegisterOnHost(id, boulder);
                SendSpawnedObject(id, obj);
                return;
            }

            var body = obj.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                settlingObjects.Add((id, body));
                sendSettledObjectsRoutine ??= CoroutineRunner.Instance.Run(SendObjectsOnceSettled());
                return;
            }

            SendSpawnedObject(id, obj);
        }

        private IEnumerator SendObjectsOnceSettled()
        {
            while (currentState != State.Started)
            {
                yield return null;
            }

            var deadline = Time.time + SETTLE_MAX_DURATION;
            var restingSince = Time.time;
            while (Time.time - restingSince < SETTLE_REST_DURATION && Time.time < deadline)
            {
                yield return new WaitForSeconds(0.1f);

                settlingObjects.RemoveAll(o => o.body == null || o.body.position.y < SETTLE_MIN_HEIGHT);
                if (settlingObjects.Any(o => o.body.velocity.magnitude > SETTLE_REST_SPEED))
                {
                    restingSince = Time.time;
                }
            }

            foreach (var (id, body) in settlingObjects)
            {
                if (body != null)
                {
                    SendSpawnedObject(id, body.gameObject);
                }
            }

            settlingObjects.Clear();
            sendSettledObjectsRoutine = null;
        }

        public void OnNewObjectToSpawn(SpawnedObject toSpawn)
        {
            toSpawns.Add(toSpawn);
        }

        public void OnPlayerUpdate(PlayerUpdate playerUpdate)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (playerUpdate == null)
            {
                logger.LogWarning("Received null PlayerUpdate.");
                return;
            }

            if (playerUpdate.ConnectionId == playerManagerService.GetLocalPlayer().ConnectionId) // Ignore updates for local player
            {
                return;
            }

            var netplayer = playerManagerService.GetNetPlayerByNetplayId(playerUpdate.ConnectionId);

            if (netplayer == null)
            {
                logger.LogWarning($"NetPlayer not found for ConnectionId: {playerUpdate.ConnectionId}");
                return;
            }

            netplayer.AddUpdate(playerUpdate);

            netplayer.Inventory.playerHealth.hp = (int)playerUpdate.Hp;
            netplayer.Inventory.playerHealth.maxHp = (int)playerUpdate.MaxHp;
            //netplayer.Inventory.playerXp.xp = (int)playerUpdate.Xp;
            netplayer.Inventory.playerHealth.shield = (int)playerUpdate.Shield;
            netplayer.Inventory.playerHealth.maxShield = (int)playerUpdate.MaxShield;

            Plugin.Instance.NetPlayersDisplayer.OnUpdate(playerUpdate);
        }

        private void OnReceivedProjectilesUpdate(IEnumerable<Projectile> projectiles)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (projectiles == null || !projectiles.Any())
            {
                return;
            }

            var projectileSnapshots = new List<ProjectileSnapshot>();
            foreach (var proj in projectiles)
            {
                projectileSnapshots.Add(new ProjectileSnapshot
                {
                    Timestamp = Time.timeAsDouble,
                    Id = proj.Id,
                    Position = Quantizer.Dequantize(proj.Position),
                    Rotation = Quantizer.Dequantize(proj.FordwardVector)
                });
            }

            projectileManagerService.UpdateProjectileSnapshots(projectileSnapshots);
        }

        private bool SpawnObject(SpawnedObject toSpawn)
        {
            var prefab = Plugin.Instance.GetPrefab(toSpawn.PrefabName);
            if (prefab == null)
            {
                return false;
            }

            var spawned = HandleSpawn(prefab);

            if (spawned == null)
            {
                logger.LogWarning($"Failed to instantiate prefab: {toSpawn.PrefabName}");
                return false;
            }

            spawned.transform.position = toSpawn.Position.ToUnityVector3();
            spawned.transform.rotation = toSpawn.Rotation.ToUnityQuaternion();
            spawned.transform.localScale = toSpawn.Scale.ToUnityVector3();
            PhysicsBodies.AlignWithTransform(spawned);

            var boulder = spawned.GetComponent<Boulder>();
            if (boulder != null)
            {
                BouldersHelper.RegisterOnClient(toSpawn.Id, boulder);
            }

            spawnedObjectManagerService.SetSpawnedObject(toSpawn.Id, spawned);

            if (toSpawn.SpecificData != null && toSpawn.SpecificData.ShadyGuyRarity >= 0)
            {
                var shadyGuy = spawned.GetComponentInChildren<InteractableShadyGuy>();
                if (shadyGuy != null)
                {
                    DynamicData.For(shadyGuy).Set("rarity", (EItemRarity)toSpawn.SpecificData.ShadyGuyRarity);
                }

                var microWave = spawned.GetComponentInChildren<InteractableMicrowave>();
                if (microWave != null)
                {
                    DynamicData.For(microWave).Set("rarity", (EItemRarity)toSpawn.SpecificData.ShadyGuyRarity);
                }
            }

            DynamicData.For(spawned).Set("netplayId", toSpawn.Id);
            return true;
        }

        private bool UpdateObject(SpawnedObjectInCrypt toUpdate)
        {
            var allPieces = RsgController.Instance.allPieces;
            var position = toUpdate.Position;

            if (toUpdate.IsCryptLeave)
            {
                spawnedObjectManagerService.SetSpawnedObject(toUpdate.NetplayId, RsgController.Instance.rsgEnd.gameObject);
                DynamicData.For(RsgController.Instance.rsgEnd.gameObject).Set("netplayId", toUpdate.NetplayId);
                return true;
            }

            foreach (var piece in allPieces)
            {
                var children = Il2CppFindHelper.RuntimeGetComponentsInChildren<Component>(piece.children);

                foreach (var child in children)
                {
                    var quantizedPos = Quantizer.Quantize(child.transform.position);
                    if (quantizedPos.QuantizedX == position.QuantizedX &&
                        quantizedPos.QuantizedY == position.QuantizedY &&
                        quantizedPos.QuantizedZ == position.QuantizedZ)
                    {
                        spawnedObjectManagerService.SetSpawnedObject(toUpdate.NetplayId, child.gameObject);
                        DynamicData.For(child.gameObject).Set("netplayId", toUpdate.NetplayId);

                        return true;
                    }
                }
            }

            return false;
        }

        private GameObject HandleSpawn(GameObject toSpawn)
        {
            if (!toSpawn.name.Contains("DesertGrave") && !toSpawn.name.Contains("SkeletonKingStatue"))
            {
                return GameObject.Instantiate(toSpawn);
            }

            if (toSpawn.name == "SkeletonKingStatue")
            {
                var skeletonKingStatue = GameObject.Instantiate(toSpawn);
                specificDesertGraves.Add(skeletonKingStatue);
                skeletonKingStatue.gameObject.SetActive(false);
                return skeletonKingStatue;
            }

            if (toSpawn.name.EndsWith("4"))
            {
                var skeletonKingStatue = specificDesertGraves.FirstOrDefault(g => g.name.Contains("SkeletonKingStatue"));
                if (skeletonKingStatue != null)
                {
                    var desertGrave4 = GameObject.Instantiate(toSpawn);
                    desertGrave4.GetComponent<InteractableDesertGrave>().nextShrine = skeletonKingStatue.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave4);
                    desertGrave4.gameObject.SetActive(false);
                    return desertGrave4;
                }

                return null;
            }

            if (toSpawn.name.EndsWith("3"))
            {
                var desertGrave4 = specificDesertGraves.FirstOrDefault(g => g.name.Contains("DesertGrave4"));
                if (desertGrave4 != null)
                {
                    var desertGrave3 = GameObject.Instantiate(toSpawn);
                    desertGrave3.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave4.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave3);
                    desertGrave3.gameObject.SetActive(false);
                    return desertGrave3;
                }
                return null;
            }

            if (toSpawn.name.EndsWith("2"))
            {
                var desertGrave3 = specificDesertGraves.FirstOrDefault(g => g.name.Contains("DesertGrave3"));
                if (desertGrave3 != null)
                {
                    var desertGrave2 = GameObject.Instantiate(toSpawn);
                    desertGrave2.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave3.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave2);
                    desertGrave2.gameObject.SetActive(false);
                    return desertGrave2;
                }
                return null;
            }

            if (toSpawn.name.EndsWith("1"))
            {
                var desertGrave2 = specificDesertGraves.FirstOrDefault(g => g.name.Contains("DesertGrave2"));
                if (desertGrave2 != null)
                {
                    var desertGrave1 = GameObject.Instantiate(toSpawn);
                    desertGrave1.GetComponent<InteractableDesertGrave>().nextShrine = desertGrave2.GetComponent<ShrineSpawnAnimation>();
                    specificDesertGraves.Add(desertGrave1);
                    return desertGrave1;
                }
                return null;
            }

            return null;
        }

        public void StartGame()
        {
            if (currentState >= State.Started)
            {
                logger.LogWarning("Game has already started.");
                return;
            }

            currentState = State.Started;
            PlayerTransformRedirect.Install();
            PlayerInventoryRedirect.Install();
            EnemyTargetRedirect.Install();
            if (IsServerMode() != true)
            {
                ClientEnemyPatches.Install();
            }
            EventManager.OnGameStarted();

            var pause = UiManager.Instance.pause; //Disable restart buttons in pause menu
            var buttons = Il2CppFindHelper.RuntimeGetComponentsInChildren<MyButton>(pause);
            foreach (var button in buttons)
            {
                if (button.name == "B_Restart") //If one day we want to disable setting : button.name == "B_Settings" 
                {
                    button.state = MyButton.EButtonState.Inactive;
                    button.RefreshState();
                }
            }

            PickupManager.Instance.xpList.maxObjects = 10000; //Increase max Xp pickup since on netplay, there are more enemies
            PickupManager.Instance.goldList.maxObjects = 10000; //Increase max Gold pickup since on netplay, there are more enemies

            var allNetPlayers = playerManagerService.GetAllPlayersExceptLocal();
            var minimapCamera = GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            foreach (var netPlayer in allNetPlayers)
            {
                Plugin.Instance.NetPlayersDisplayer.AddPlayer(netPlayer);
                var spawnedPlayer = playerManagerService.GetNetPlayerByNetplayId(netPlayer.ConnectionId);
                var playerColor = Plugin.Instance.NetPlayersDisplayer.GetPlayerColor(netPlayer.ConnectionId);
                minimapCamera.AddArrow(spawnedPlayer.Model.transform, playerColor);
            }

            gameBalanceService.Initialize();
        }

        private void SendSpawnedObject(uint netplayId, GameObject obj)
        {
            DynamicData.For(obj).Set("netplayId", netplayId);

            var characterFight = obj.GetComponentInChildren<InteractableCharacterFight>();
            if (characterFight != null)
            {
                DynamicData.For(characterFight.gameObject).Set("netplayId", netplayId);
            }

            var shadyGuy = obj.GetComponentInChildren<InteractableShadyGuy>();
            EItemRarity? rarity = null;
            if (shadyGuy != null)
            {
                rarity = shadyGuy.rarity;
            }

            var microWave = obj.GetComponentInChildren<InteractableMicrowave>();
            if (microWave != null)
            {
                rarity = microWave.rarity;
            }

            var prefabName = obj.name.Split('(').FirstOrDefault();

            IGameNetworkMessage message = new SpawnedObject
            {
                Id = netplayId,
                PrefabName = prefabName,
                Position = obj.transform.position.ToNumericsVector3(),
                Rotation = obj.transform.rotation.ToNumericsQuaternion(),
                Scale = obj.transform.localScale.ToNumericsVector3(),
                SpecificData = new Specific
                {
                    ShadyGuyRarity = rarity.HasValue ? (int)rarity.Value : -1
                }
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableUnordered);

        }

        public void TransitionToState(GameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case GameEvent.Loading:
                    PickupManager.maxXpObjects = 10000;
                    PickupManager.maxGoldObjects = 10000;
                    PickupManager.maxPowerupsOnMap = 1000;

                    currentState = State.Loading;
                    break;
                case GameEvent.Ready:
                    if (currentState == State.Ready)
                    {
                        logger.LogWarning("Client is already in Ready state.");
                        break;
                    }
                    currentState = State.Ready;

                    Plugin.Instance.HasDungeonTimerStarted = false;

                    var isServer = IsServerMode() ?? false;
                    Player player = isServer ? playerManagerService.GetHost() : playerManagerService.GetLocalPlayer();

                    logger.LogInfo($"Players in lobby: {string.Join(", ", playerManagerService.GetAllPlayers().Select(p => p.ConnectionId.ToString()))}");

                    if (player == null)
                    {
                        logger.LogWarning("no player not found when transitioning to Ready state.");
                        break;
                    }

                    player.IsReady = true;
                    playerManagerService.UpdatePlayer(player);

                    if (!isServer)
                    {
                        HandleGameEvent(gameEvent);
                    }

                    break;
                case GameEvent.Start:
                    if (currentState < State.Ready)
                    {
                        logger.LogWarning("Cannot start game when not in Ready state.");
                        break;
                    }
                    if (!IsLobbyReady())
                    {
                        logger.LogWarning("Cannot start game when lobby is not ready.");
                        break;
                    }

                    playerManagerService.SpawnPlayers();

                    StartGame();

                    if (IsServerMode() == false)
                    {
                        CoroutineRunner.Instance.Stop(newObjectToSpawnRoutine);
                        newObjectToSpawnRoutine = CoroutineRunner.Instance.Run(NewObjectToSpawnRoutine());

                        CoroutineRunner.Instance.Stop(pendingEnemySpawnRoutine);
                        pendingEnemySpawnRoutine = CoroutineRunner.Instance.Run(PendingEnemySpawnRoutine());

                        SkipTimelineEvents();
                    }
                    break;
                case GameEvent.PortalOpened:
                    currentState = State.LoadingNextLevel;
                    playerManagerService.ResetForNextLevel();
                    PrepareForNextLevel();
                    Plugin.Instance.ClearPrefabs();
                    Plugin.Instance.CameraSwitcher.ResetToLocalPlayer();
                    CoroutineRunner.Instance.Stop(LevelUpScreenPatches.CurrentRoutine);
                    //CoroutineRunner.Instance.Stop(EncounterUiPatches.CurrentRoutine);
                    CoroutineRunner.Instance.Stop(ChestWindowUiPatches.CurrentRoutine);

                    EventManager.OnPortalOpened();

                    break;
                case GameEvent.FinalPortalOpened:
                    currentState = State.Endgame;
                    break;
                case GameEvent.GameOver:
                    currentState = State.GameOver;
                    Plugin.Instance.ShowGameOver();
                    break;
                default:
                    logger.LogWarning($"Unhandled client event: {gameEvent}");
                    break;
            }
        }

        public void PrepareForNextLevel()
        {
            CoroutineRunner.Instance.Stop(sendSettledObjectsRoutine);
            sendSettledObjectsRoutine = null;
            settlingObjects.Clear();
            BouldersHelper.Clear();
            TornadoesHelper.Clear();
            shrineChargingPlayers.Clear();
            pylonChargingPlayers.Clear();
            lampsChargingPlayers.Clear();

            spawnedObjectManagerService.ResetForNextLevel();
            enemyManagerService.ResetForNextLevel();
            projectileManagerService.ResetForNextLevel();
            pickupManagerService.ResetForNextLevel();
            chestManagerService.ResetForNextLevel();
            trackerService.ResetForNextLevel();
            specificDesertGraves.Clear();
            currentCoffin = null;

            pendingEnemySpawns.Clear();
            enemiesDiedBeforeSpawn.Clear();
            enemySpawnsToSend.Clear();
            enemyHitBuffer.Clear();
            Patches.Enemies.EnemyPatch.EnemiesDistanceThrottler.ClearAll();

            Plugin.Instance.NetPlayersDisplayer.ResetCards();
            Plugin.Instance.ClearMapEventsManager();
        }

        private void HandleGameEvent(GameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case GameEvent.Ready:
                    IGameNetworkMessage message = new ClientInGameReady
                    {
                        ConnectionId = playerManagerService.GetLocalPlayer().ConnectionId
                    };
                    udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                    break;
                case GameEvent.Start:
                    break;
                default:
                    logger.LogWarning($"Unhandled game event: {gameEvent}");
                    break;
            }
        }
        private IEnumerator NewObjectToSpawnRoutine() //TODO: add a auto cancel after X seconds
        {
            var token = cancellationToken;
            while (!token.IsCancellationRequested)
            {
                if (currentState == State.Started)
                {
                    var canSpawn = toSpawns.Count > 0;
                    var hasNewObjects = canSpawn;
                    var unspawnedYet = new List<SpawnedObject>();
                    while (canSpawn)
                    {
                        if (toSpawns.TryTake(out var toSpawn))
                        {
                            if (!SpawnObject(toSpawn))
                            {
                                unspawnedYet.Add(toSpawn);
                            }
                        }
                        canSpawn = !toSpawns.IsEmpty;
                    }

                    foreach (var item in unspawnedYet) //Add back to retry later
                    {
                        logger.LogWarning($"Retrying spawn for object: {item.PrefabName}");
                        toSpawns.Add(item);
                    }

                    if (hasNewObjects)
                    {
                        PlayerSpawnArea.MoveIfCovered();
                    }

                    var canUpdate = toUpdate.Count > 0;
                    var unupdatedYet = new List<SpawnedObjectInCrypt>();
                    while (canUpdate)
                    {
                        if (toUpdate.TryTake(out var toUpd))
                        {
                            var success = UpdateObject(toUpd);
                            if (!success)
                            {
                                unupdatedYet.Add(toUpd);
                            }
                        }
                        canUpdate = toUpdate.Count > 0;
                    }

                    foreach (var item in unupdatedYet) //Add back to retry later
                    {
                        logger.LogWarning($"Retrying update for object in crypt at position: x:{item.Position.QuantizedX} y:{item.Position.QuantizedY} z:{item.Position.QuantizedZ}");
                        toUpdate.Add(item);
                    }
                }

                yield return new WaitForSeconds(0.5f);
            }
        }

        public bool HasNetplaySessionStarted()
        {
            return currentState == State.Started;
        }

        public bool IsDeathPrevented()
        {
            return currentState is State.Started or State.Endgame;
        }

        public bool HasNetplaySessionInitialized()
        {
            return Plugin.Instance.NetworkHandler.HasFoundMatch.HasValue && Plugin.Instance.NetworkHandler.HasFoundMatch.Value;
        }

        public void OnSpawnedEnemy(Enemy enemy, EEnemy enemyName, Vector3 position, int waveNumber, bool forceSpawn, EEnemyFlag flag, bool canBeElite, float extraSizeMultiplier)
        {
            if (enemy == null)
            {
                logger.LogWarning("Enemy is null ?? when processing OnSpawnedEnemy.");
                return;
            }

            var targetId = EnemyTargets.Get(enemy);

            if (!targetId.HasValue)
            {
                logger.LogWarning("Enemy targetId not found in DynamicData when processing OnSpawnedEnemy.");
                EnemyManager.Instance.RemoveEnemy(enemy);
            }

            var netplayId = enemyManagerService.AddSpawnedEnemy(enemy);

            enemyManagerService.RebalanceIfNeededReviverEnemy(enemy, Plugin.Instance.CurrentReviver, Plugin.Instance.CurrentReviverOwner);

            var message = new SpawnedEnemy
            {
                Flag = enemy.IsElite() ? (int)EEnemyFlag.Elite : (int)flag,
                Id = netplayId,
                TargetId = targetId.Value,
                Name = (int)enemyName,
                ShouldForce = forceSpawn,
                Position = position.ToNumericsVector3(),
                Wave = waveNumber,
                CanBeElite = enemy.IsElite(),
                Hp = enemy.hp,
                ExtraSizeMultiplier = extraSizeMultiplier,
                ReviverId = Plugin.Instance.CurrentReviver
            };

            enemySpawnsToSend.Add((enemy, message));
        }

        public void SendSpawnedEnemies()
        {
            foreach (var (enemy, message) in enemySpawnsToSend)
            {
                if (enemy != null)
                {
                    message.Hp = enemy.maxHp;
                }

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableUnordered);
            }

            enemySpawnsToSend.Clear();
        }

        private void OnReceivedSpawnedEnemy(SpawnedEnemy spawnedEnemy)
        {
            if (currentState != State.Ready && currentState != State.Started)
            {
                return;
            }

            pendingEnemySpawns.Enqueue(spawnedEnemy);
        }

        private IEnumerator PendingEnemySpawnRoutine()
        {
            var token = cancellationToken;
            while (!token.IsCancellationRequested)
            {
                var budget = MAX_ENEMY_SPAWNS_PER_FRAME;
                while (budget-- > 0 && currentState == State.Started && pendingEnemySpawns.TryDequeue(out var spawnedEnemy))
                {
                    if (enemiesDiedBeforeSpawn.Remove(spawnedEnemy.Id))
                    {
                        continue; //Death message already arrived, don't spawn a ghost
                    }

                    try
                    {
                        ProcessSpawnedEnemy(spawnedEnemy);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning($"Failed to process spawned enemy {spawnedEnemy.Id}: {ex}");
                    }
                }

                yield return null;
            }
        }

        private void ProcessSpawnedEnemy(SpawnedEnemy spawnedEnemy)
        {
            var enemy = EnemyManager.Instance.SpawnEnemy
                (DataManager.Instance.GetEnemyData((EEnemy)spawnedEnemy.Name),
                spawnedEnemy.Position.ToUnityVector3(),
                spawnedEnemy.Wave,
                true,
                (EEnemyFlag)spawnedEnemy.Flag,
                spawnedEnemy.CanBeElite,
                spawnedEnemy.ExtraSizeMultiplier
            );

            if (enemy == null)
            {
                logger.LogWarning($"Failed to spawn enemy: {(EEnemy)spawnedEnemy.Name} at position: {spawnedEnemy.Position.ToUnityVector3()}");
                return;
            }

            var enemyName = enemy.enemyData.enemyName;
            var extraMaterial = spawnedObjectManagerService.GetExtraEnemyMaterial(enemyName);
            if (extraMaterial != null)
            {
                var original = enemy.renderer.sharedMaterial;

                if (!clonedExtraEnemyMaterials.TryGetValue(enemyName, out var clone) || clone == null)
                {
                    clone = new Material(extraMaterial);
                    clonedExtraEnemyMaterials[enemyName] = clone;
                }

                Il2CppFindHelper.RuntimeSetSharedMaterials(enemy.renderer, [original, clone]);
            }

            if (spawnedEnemy.ReviverId.HasValue)
            {
                var reviver = spawnedObjectManagerService.GetSpawnedObject(spawnedEnemy.ReviverId.Value).GetComponent<InteractableReviver>();
                reviver?.SetSpawnedEnemy(enemy);
                enemyManagerService.AddReviverEnemy_Name(enemy, reviver.GetFullName());
            }

            enemy.hp = spawnedEnemy.Hp;
            enemy.controlHp = spawnedEnemy.Hp;
            enemy.maxHp = spawnedEnemy.Hp;
            enemy._hp_k__BackingField = spawnedEnemy.Hp;

            if (enemy.IsFinalBoss())
            {
                MusicController.Instance.finalFightController.boss = enemy;
                MusicController.Instance.finalFightController.numWeaponsToTake = GameManager.Instance.player.inventory.weaponInventory.GetNumWeapons();
                MusicController.Instance.finalFightController.takeWeaponAtTime = MyTime.time + 4.0f;
            }

            if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Desert) //TODO to test
            {
                if (enemy.enemyData.enemyName == EEnemy.Ghost)
                {
                    InteractableDesertGrave grave = specificDesertGraves.FirstOrDefault(go => go.name.Contains("DesertGrave1"))?.GetComponent<InteractableDesertGrave>();
                    if (grave != null) grave.myEnemy = enemy;
                }

                if (enemy.enemyData.enemyName == EEnemy.GreaterGhost)
                {
                    InteractableDesertGrave grave = specificDesertGraves.FirstOrDefault(go => go.name.Contains("DesertGrave2"))?.GetComponent<InteractableDesertGrave>();
                    if (grave != null) grave.myEnemy = enemy;
                }

                if (enemy.enemyData.enemyName == EEnemy.GhostPurple)
                {
                    InteractableDesertGrave grave = specificDesertGraves.FirstOrDefault(go => go.name.Contains("DesertGrave3"))?.GetComponent<InteractableDesertGrave>();
                    if (grave != null) grave.myEnemy = enemy;
                }

                if (enemy.enemyData.enemyName == EEnemy.GhostRed)
                {
                    InteractableDesertGrave grave = specificDesertGraves.FirstOrDefault(go => go.name.Contains("DesertGrave4"))?.GetComponent<InteractableDesertGrave>();
                    if (grave != null) grave.myEnemy = enemy;
                }

                if (enemy.enemyData.enemyName == EEnemy.CalciumDad)
                {
                    InteractableSkeletonKingStatue skeletonStatue = specificDesertGraves.FirstOrDefault(go => go.name.Contains("SkeletonKingStatue"))?.GetComponent<InteractableSkeletonKingStatue>();
                    if (skeletonStatue == null)
                    {
                        logger.LogWarning("SkeletonKingStatue not found for CalciumDad enemy.");
                    }

                    if (skeletonStatue != null) skeletonStatue.myEnemy = enemy;
                }
            }

            if (MapController.currentMap.eMap == Assets.Scripts._Data.MapsAndStages.EMap.Graveyard) //TODO to test
            {
                if (enemy.enemyData.enemyName == EEnemy.GhostGrave1
                || enemy.enemyData.enemyName == EEnemy.GhostGrave2
                || enemy.enemyData.enemyName == EEnemy.GhostGrave3
                || enemy.enemyData.enemyName == EEnemy.GhostGrave4)
                {
                    currentCoffin.minibossEnemies.Add(enemy);
                }

                if (enemy.enemyData.enemyName == EEnemy.GhostKing)
                {
                    var roomBoss = RsgController.Instance.roomBoss;
                    roomBoss.bossEnemy = enemy;
                    roomBoss.hasSpawnedBoss = true;
                    roomBoss.RefreshBossArmor();
                    MusicController.Instance.PlayMusicTrack(roomBoss.musicTrackBoss);
                    UiManager.Instance.objective.OnBossSpawned();
                }
            }

            var interpolator = enemy.GetComponent<EnemyInterpolator>() ?? enemy.gameObject.AddComponent<EnemyInterpolator>();
            interpolator.Initialize(enemy);
            enemyManagerService.SetSpawnedEnemy(spawnedEnemy.Id, enemy);

            EnemyTargets.Set(enemy, spawnedEnemy.TargetId);
        }

        public void OnSpawnedProjectile(Il2CppObjectBase proj, uint? owner = null)
        {
            var instance = IL2CPP.PointerToValueGeneric<ProjectileBase>(proj.Pointer, false, false);

            OnProjectileDone(instance);

            var netplayId = projectileManagerService.AddSpawnedProjectile(instance);
            var ownerId = owner ?? playerManagerService.GetLocalPlayer().ConnectionId;

            IGameNetworkMessage message;

            switch (instance.weaponBase.weaponData.eWeapon)
            {
                case EWeapon.Shotgun:
                    var shotgun = IL2CPP.PointerToValueGeneric<ProjectileShotgun>(proj.Pointer, false, false);
                    var muzzle = shotgun.weaponAttack.muzzle;
                    message = new SpawnedShotgunProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(muzzle.transform.position),
                        MuzzleRotation = Quantizer.QuantizeAngles(muzzle.transform.eulerAngles)
                    };
                    break;
                case EWeapon.Revolver:
                    var revolver = IL2CPP.PointerToValueGeneric<ProjectileBasic>(proj.Pointer, false, false);
                    message = new SpawnedRevolverProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(revolver.weaponAttack.muzzle.transform.position),
                        MuzzleRotation = Quantizer.QuantizeAngles(revolver.weaponAttack.muzzle.transform.eulerAngles)
                    };
                    break;
                case EWeapon.Axe:
                    var axe = IL2CPP.PointerToValueGeneric<ProjectileAxe>(proj.Pointer, false, false);
                    message = new SpawnedAxeProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        StartPosition = Quantizer.Quantize(axe.startPosition),
                        DesiredPosition = Quantizer.Quantize(axe.desiredPosition),
                    };
                    break;
                case EWeapon.BlackHole:
                    var blackHole = IL2CPP.PointerToValueGeneric<ProjectileBlackHole>(proj.Pointer, false, false);
                    message = new SpawnedBlackHoleProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        StartPosition = Quantizer.Quantize(blackHole.startPosition),
                        DesiredPosition = Quantizer.Quantize(blackHole.desiredPosition),
                        StartScaleSize = Quantizer.Quantize(blackHole.startScaleSize)
                    };
                    break;
                case EWeapon.CorruptSword:
                    var cringeSword = IL2CPP.PointerToValueGeneric<ProjectileCringeSword>(proj.Pointer, false, false);
                    message = new SpawnedCringeSwordProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MovingProjectilePosition = Quantizer.Quantize(cringeSword.movingProjectilePosition),
                        MovingProjectileRotation = Quantizer.Quantize(cringeSword.movingProjectileRotation)
                    };
                    break;
                case EWeapon.Flamewalker:
                    var flameWalker = IL2CPP.PointerToValueGeneric<ProjectileFirefield>(proj.Pointer, false, false);
                    message = new SpawnedFireFieldProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        ExpirationTime = flameWalker.expirationTime
                    };
                    break;
                case EWeapon.HeroSword:
                    var heroSword = IL2CPP.PointerToValueGeneric<ProjectileHeroSword>(proj.Pointer, false, false);
                    message = new SpawnedHeroSwordProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MovingProjectilePosition = Quantizer.Quantize(heroSword.movingProjectilePosition),
                        MovingProjectileRotation = Quantizer.Quantize(heroSword.movingProjectileRotation)
                    };
                    break;
                case EWeapon.Rockets:
                    var rocketProj = IL2CPP.PointerToValueGeneric<ProjectileRocket>(proj.Pointer, false, false);
                    message = new SpawnedRocketProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        RocketPosition = Quantizer.Quantize(rocketProj.rocket.transform.position),
                        RocketRotation = Quantizer.QuantizeAngles(rocketProj.rocket.transform.eulerAngles)
                    };
                    break;
                case EWeapon.Dexecutioner:
                    var dexecutionerProj = IL2CPP.PointerToValueGeneric<ProjectileDexecutioner>(proj.Pointer, false, false);
                    message = new SpawnedDexecutionerProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        AttackDir = Quantizer.Quantize(dexecutionerProj.attackDir),
                        Chance = dexecutionerProj.executionChance,
                        ForwardOffset = dexecutionerProj.forwardOffset,
                        ProjectileDistance = dexecutionerProj.projectileDistance,
                        UpOffset = dexecutionerProj.upOffset,
                        UseAudio = dexecutionerProj.useAudio
                    };
                    break;
                case EWeapon.Sniper:
                    var sniperProj = IL2CPP.PointerToValueGeneric<ProjectileSniper>(proj.Pointer, false, false);
                    message = new SpawnedSniperProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon,
                        MuzzlePosition = Quantizer.Quantize(sniperProj.weaponAttack.muzzle.transform.position),
                        MuzzleRotation = Quantizer.QuantizeAngles(sniperProj.weaponAttack.muzzle.transform.eulerAngles),
                    };
                    break;
                default:
                    message = new SpawnedProjectile
                    {
                        Id = netplayId,
                        OwnerId = ownerId,
                        Rotation = Quantizer.QuantizeAngles(instance.transform.eulerAngles),
                        Position = Quantizer.Quantize(instance.transform.position),
                        Weapon = (int)instance.weaponBase.weaponData.eWeapon
                    };
                    break;
            }

            DynamicData.For(instance).Set("netplayId", netplayId);
            DynamicData.For(instance).Set("ownerId", ownerId);

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedProjectile(AbstractSpawnedProjectile projectile)
        {
            try
            {
                PlayerInventory owner =
                    playerManagerService.IsLocalConnectionId(projectile.OwnerId) ?
                        GameManager.Instance.player.inventory :
                        playerManagerService.GetNetPlayerByNetplayId(projectile.OwnerId).Inventory;

                var weapons = owner.weaponInventory.weapons;
                var eweapon = (EWeapon)projectile.Weapon;
                if (weapons.TryGetValue(eweapon, out var weapon))
                {
                    var attack = weapon.weaponData.attack.GetComponent<WeaponAttack>();
                    attack.weaponBase = weapon;
                    var proj = GameObject.Instantiate(attack.prefabProjectile);

                    PoolHelper.EnsureWeaponPoolExists(eweapon);

                    switch ((EWeapon)projectile.Weapon)
                    {
                        case EWeapon.Axe:
                            var axeProjectile = projectile as SpawnedAxeProjectile;
                            var axeProjectileInstance = proj.GetComponent<ProjectileAxe>();
                            axeProjectileInstance.startPosition = Quantizer.Dequantize(axeProjectile.StartPosition);
                            axeProjectileInstance.desiredPosition = Quantizer.Dequantize(axeProjectile.DesiredPosition);
                            axeProjectileInstance.weaponBase = weapon;
                            axeProjectileInstance.weaponAttack = attack;
                            axeProjectileInstance.hitEnemies = new();

                            axeProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            axeProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(axeProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(axeProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.BlackHole:
                            var blackHoleProjectile = projectile as SpawnedBlackHoleProjectile;
                            var blackHoleProjectileInstance = proj.GetComponent<ProjectileBlackHole>();
                            blackHoleProjectileInstance.startPosition = Quantizer.Dequantize(blackHoleProjectile.StartPosition);
                            blackHoleProjectileInstance.desiredPosition = Quantizer.Dequantize(blackHoleProjectile.DesiredPosition);
                            blackHoleProjectileInstance.weaponBase = weapon;
                            blackHoleProjectileInstance.weaponAttack = attack;
                            blackHoleProjectileInstance.hitEnemies = new();
                            blackHoleProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            blackHoleProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            blackHoleProjectileInstance.startScaleSize = Quantizer.Dequantize(blackHoleProjectile.StartScaleSize);

                            DynamicData.For(blackHoleProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(blackHoleProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.CorruptSword:
                            var cringeSwordProjectile = projectile as SpawnedCringeSwordProjectile;
                            var cringeSwordProjectileInstance = proj.GetComponent<ProjectileCringeSword>();
                            cringeSwordProjectileInstance.weaponBase = weapon;
                            cringeSwordProjectileInstance.weaponAttack = attack;
                            cringeSwordProjectileInstance.hitEnemies = new();
                            cringeSwordProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            cringeSwordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            cringeSwordProjectileInstance.movingProjectile.transform.position = Quantizer.Dequantize(cringeSwordProjectile.MovingProjectilePosition);
                            cringeSwordProjectileInstance.movingProjectile.transform.rotation = Quantizer.Dequantize(cringeSwordProjectile.MovingProjectileRotation);
                            DynamicData.For(cringeSwordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(cringeSwordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Flamewalker:
                            var fireFieldProjectile = projectile as SpawnedFireFieldProjectile;
                            var fireFieldProjectileInstance = proj.GetComponent<ProjectileFirefield>();
                            fireFieldProjectileInstance.expirationTime = fireFieldProjectile.ExpirationTime;
                            fireFieldProjectileInstance.weaponBase = weapon;
                            fireFieldProjectileInstance.weaponAttack = attack;
                            fireFieldProjectileInstance.hitEnemies = new();
                            fireFieldProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            fireFieldProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            fireFieldProjectileInstance.TryInit(0);
                            DynamicData.For(fireFieldProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(fireFieldProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.HeroSword:
                            var heroSwordProjectile = projectile as SpawnedHeroSwordProjectile;
                            var heroSwordProjectileInstance = proj.GetComponent<ProjectileHeroSword>();
                            heroSwordProjectileInstance.weaponBase = weapon;
                            heroSwordProjectileInstance.weaponAttack = attack;
                            heroSwordProjectileInstance.hitEnemies = new();
                            heroSwordProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            heroSwordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            heroSwordProjectileInstance.movingProjectile.transform.position = Quantizer.Dequantize(heroSwordProjectile.MovingProjectilePosition);
                            heroSwordProjectileInstance.movingProjectile.transform.rotation = Quantizer.Dequantize(heroSwordProjectile.MovingProjectileRotation);
                            DynamicData.For(heroSwordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(heroSwordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Rockets:
                            var rocketProjectile = projectile as SpawnedRocketProjectile;
                            var rocketProjectileInstance = proj.GetComponent<ProjectileRocket>();
                            rocketProjectileInstance.weaponBase = weapon;
                            rocketProjectileInstance.weaponAttack = attack;
                            rocketProjectileInstance.hitEnemies = new();
                            rocketProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            rocketProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            rocketProjectileInstance.rocket.transform.position = Quantizer.Dequantize(rocketProjectile.RocketPosition);
                            rocketProjectileInstance.rocket.transform.eulerAngles = Quantizer.Dequantize(rocketProjectile.RocketRotation);
                            DynamicData.For(rocketProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(rocketProjectileInstance.rocket).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Shotgun:
                            var message = projectile as SpawnedShotgunProjectile;
                            var projectileShotgun = proj.GetComponent<ProjectileShotgun>();
                            projectileShotgun.weaponBase = weapon;
                            projectileShotgun.weaponAttack = attack;
                            projectileShotgun.hitEnemies = new();
                            projectileShotgun.TryInit(0);
                            projectileShotgun.psBullets.transform.position = Quantizer.Dequantize(projectile.Position);
                            projectileShotgun.psBullets.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(projectileShotgun).Set("netplayId", projectile.Id);
                            DynamicData.For(projectileShotgun).Set("ownerId", projectile.OwnerId);

                            if (attack.prefabMuzzle != null)
                            {
                                var muzzle = GameObject.Instantiate(attack.prefabMuzzle);
                                AttackMuzzle attMuzzle = muzzle.GetComponent<AttackMuzzle>();
                                attMuzzle.transform.position = Quantizer.Dequantize(message.MuzzlePosition);
                                attMuzzle.transform.eulerAngles = Quantizer.Dequantize(message.MuzzleRotation);
                                attMuzzle.Set(1, WeaponUtility.GetBurstInterval(weapon));
                                attMuzzle.Play();

                                RandomSfx muzzleSfx = muzzle.GetComponent<RandomSfx>();
                                if (muzzleSfx != null)
                                {
                                    muzzleSfx.Play();
                                }
                            }
                            break;
                        case EWeapon.Sword:
                            var swordProjectileInstance = proj.GetComponent<ProjectileMelee>();
                            swordProjectileInstance.weaponBase = weapon;
                            swordProjectileInstance.weaponAttack = attack;
                            swordProjectileInstance.hitEnemies = new();
                            swordProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(swordProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(swordProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Dexecutioner:
                            var dexecutionerProjectile = projectile as SpawnedDexecutionerProjectile;
                            var dexecutionerProjectileInstance = proj.GetComponent<ProjectileDexecutioner>();
                            dexecutionerProjectileInstance.attackDir = Quantizer.Dequantize(dexecutionerProjectile.AttackDir);
                            dexecutionerProjectileInstance.executionChance = dexecutionerProjectile.Chance;
                            dexecutionerProjectileInstance.forwardOffset = dexecutionerProjectile.ForwardOffset;
                            dexecutionerProjectileInstance.projectileDistance = dexecutionerProjectile.ProjectileDistance;
                            dexecutionerProjectileInstance.useAudio = dexecutionerProjectile.UseAudio;
                            dexecutionerProjectileInstance.weaponBase = weapon;
                            dexecutionerProjectileInstance.weaponAttack = attack;
                            dexecutionerProjectileInstance.hitEnemies = new();
                            dexecutionerProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            dexecutionerProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(dexecutionerProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(dexecutionerProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Bananarang:
                            var bananarangProjectileInstance = proj.GetComponent<ProjectileBanana>();
                            bananarangProjectileInstance.weaponBase = weapon;
                            bananarangProjectileInstance.weaponAttack = attack;
                            bananarangProjectileInstance.hitEnemies = new();
                            bananarangProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            bananarangProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            bananarangProjectileInstance.rb.velocity = new Vector3(10, 10, 10); //Hack to avoid staying stuck at 0,0,0
                            DynamicData.For(bananarangProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(bananarangProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Scythe:
                            var scytheProjectileInstance = proj.GetComponent<ProjectileScythe>();
                            scytheProjectileInstance.weaponBase = weapon;
                            scytheProjectileInstance.weaponAttack = attack;
                            scytheProjectileInstance.hitEnemies = new();
                            scytheProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            scytheProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            scytheProjectileInstance.expirationTime = 5f; //Hack to avoid staying stuck at 0,0,0
                            DynamicData.For(scytheProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(scytheProjectileInstance).Set("ownerId", projectile.OwnerId);
                            break;
                        case EWeapon.Revolver:
                            var messageRevolver = projectile as SpawnedRevolverProjectile;
                            var revolverProjectileInstance = proj.GetComponent<ProjectileBasic>();
                            revolverProjectileInstance.weaponBase = weapon;
                            revolverProjectileInstance.weaponAttack = attack;
                            revolverProjectileInstance.hitEnemies = new();
                            revolverProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            revolverProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(revolverProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(revolverProjectileInstance).Set("ownerId", projectile.OwnerId);

                            if (attack.prefabMuzzle != null)
                            {
                                var muzzle = GameObject.Instantiate(attack.prefabMuzzle);
                                AttackMuzzle attMuzzle = muzzle.GetComponent<AttackMuzzle>();
                                attMuzzle.transform.position = Quantizer.Dequantize(messageRevolver.MuzzlePosition);
                                attMuzzle.transform.eulerAngles = Quantizer.Dequantize(messageRevolver.MuzzleRotation);
                                attMuzzle.Set(1, WeaponUtility.GetBurstInterval(weapon));
                                attMuzzle.Play();

                                RandomSfx muzzleSfx = muzzle.GetComponent<RandomSfx>();
                                if (muzzleSfx != null)
                                {
                                    muzzleSfx.Play();
                                }
                            }
                            break;
                        case EWeapon.Sniper:
                            var messageSniper = projectile as SpawnedSniperProjectile;
                            var sniperProjectileInstance = proj.GetComponent<ProjectileSniper>();
                            sniperProjectileInstance.weaponBase = weapon;
                            sniperProjectileInstance.weaponAttack = attack;
                            sniperProjectileInstance.hitEnemies = new();
                            sniperProjectileInstance.transform.position = Quantizer.Dequantize(projectile.Position);
                            sniperProjectileInstance.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(sniperProjectileInstance).Set("netplayId", projectile.Id);
                            DynamicData.For(sniperProjectileInstance).Set("ownerId", projectile.OwnerId);
                            if (attack.prefabMuzzle != null)
                            {
                                var muzzle = GameObject.Instantiate(attack.prefabMuzzle);
                                AttackMuzzle attMuzzle = muzzle.GetComponent<AttackMuzzle>();
                                attMuzzle.transform.position = Quantizer.Dequantize(messageSniper.MuzzlePosition);
                                attMuzzle.transform.eulerAngles = Quantizer.Dequantize(messageSniper.MuzzleRotation);
                                attMuzzle.Set(1, WeaponUtility.GetBurstInterval(weapon));
                                attMuzzle.Play();

                                RandomSfx muzzleSfx = muzzle.GetComponent<RandomSfx>();
                                if (muzzleSfx != null)
                                {
                                    muzzleSfx.Play();
                                }
                            }
                            break;

                        default:
                            var projectileBase = proj.GetComponent<ProjectileBase>();
                            projectileBase.weaponBase = weapon;
                            projectileBase.weaponAttack = attack;
                            projectileBase.hitEnemies = new();

                            projectileBase.transform.position = Quantizer.Dequantize(projectile.Position);
                            projectileBase.transform.eulerAngles = Quantizer.Dequantize(projectile.Rotation);
                            DynamicData.For(projectileBase).Set("netplayId", projectile.Id);
                            DynamicData.For(projectileBase).Set("ownerId", projectile.OwnerId);
                            break;
                    }

                    if (attack.prefabMuzzle == null)
                    {
                        RandomSfx sfx = proj.GetComponentInChildren<RandomSfx>();
                        if (sfx != null)
                        {
                            sfx.Play();
                        }
                    }


                    projectileManagerService.RegisterProjectileForInterpolation(projectile.Id, proj);

                }
            }
            catch (Exception ex)
            {
                logger.LogError($"Error in OnReceivedSpawnedProjectile: {ex}");
            }
        }


        public void OnSelectedCharacter()
        {
            ECharacter character = CharacterMenu.selectedCharacter;

            var preferences = SaveManager.Instance.config.preferences;

            var localPlayer = playerManagerService.GetLocalPlayer();
            localPlayer.Character = (uint)character;
            localPlayer.Skin = DataManager.Instance.GetSkin(character, preferences.characterSkins[character]).name;
            localPlayer.Hat = (int)preferences.GetCharacterHat(character);
            playerManagerService.UpdatePlayer(localPlayer);

            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new SelectedCharacter
            {
                ConnectionId = localPlayer.ConnectionId,
                Skin = localPlayer.Skin,
                Hat = localPlayer.Hat,
                Character = (uint)character
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                playerManagerService.OnSelectedCharacterSet();
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedSelectedCharacter(SelectedCharacter character)
        {
            var localPlayer = playerManagerService.GetLocalPlayer();
            if (localPlayer.ConnectionId == character.ConnectionId)
            {
                return;
            }

            var player = playerManagerService.GetPlayer(character.ConnectionId);
            if (player == null)
            {
                logger.LogWarning($"Player not found for ConnectionId: {character.ConnectionId}");
                return;
            }

            player.Character = character.Character;
            player.Skin = character.Skin;
            player.Hat = character.Hat;
            playerManagerService.UpdatePlayer(player);
        }

        private void OnReceivedEnemiesUpdate(IEnumerable<EnemyModel> enemiesModel)
        {
            foreach (var enemyModel in enemiesModel)
            {
                var enemy = enemyManagerService.GetEnemyById(enemyModel.Id);
                if (enemy == null)
                {
                    continue;
                }

                var interpolator = enemy.GetComponent<EnemyInterpolator>();
                if (interpolator == null)
                {
                    continue;
                }

                var snapshot = enemyModel.ToSnapshot(Time.timeAsDouble);

                interpolator.AddSnapshot(snapshot);
            }
        }

        public void OnEnemyDamaged(Enemy instance, DamageContainer damageContainer)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(instance);
            if (enemySpawned.Value == null)
            {
                return; //Might already be dead
            }

            var isHostAttacking = (IsServerMode() ?? false) && trackerService.IsLocalHit();
            enemyHitBuffer.Add(CreateEnemyDamaged(enemySpawned.Key, damageContainer), isSourceNeeded: !isHostAttacking);
        }

        public void SendEnemyHits()
        {
            var isHost = IsServerMode() ?? false;
            if (!isHost && udpClientService.IsSendQueueFull())
            {
                return;
            }

            foreach (var hits in enemyHitBuffer.TakeAll())
            {
                if (isHost)
                {
                    udpClientService.SendToAllClients(hits, LiteNetLib.DeliveryMethod.Unreliable);
                }
                else
                {
                    udpClientService.SendToHost(hits, LiteNetLib.DeliveryMethod.ReliableOrdered);
                }
            }
        }

        private void OnReceivedEnemyHits(EnemyHits hits)
        {
            hits.Damages.ForEach(OnReceivedEnemyDamaged);
            hits.Debuffs.ForEach(OnReceivedEnemyDebuffed);
            hits.Strikes.ForEach(OnReceivedLightningStrike);
        }

        private EnemyDamaged CreateEnemyDamaged(uint enemyId, DamageContainer damageContainer)
        {
            var isHost = IsServerMode() ?? false;

            return new EnemyDamaged
            {
                EnemyId = enemyId,
                Damage = damageContainer.damage,
                DamageEffect = (int)damageContainer.damageEffect,
                DamageBlockedByArmor = damageContainer.damageBlockedByArmor,
                DamageSource = damageContainer.damageSource,
                DamageIsCrit = damageContainer.crit,
                DamageProcCoefficient = damageContainer.procCoefficient,
                DamageElement = (int)damageContainer.element,
                DamageFlags = (int)damageContainer.flags,
                DamageKnockback = damageContainer.knockback,
                AttackerId = (isHost ? trackerService.CurrentAttackerId : null) ?? playerManagerService.GetLocalPlayer().ConnectionId
            };
        }

        private static DamageContainer CreateDamageContainer(Enemy enemy, EnemyDamaged damaged)
        {
            return new DamageContainer(damaged.DamageProcCoefficient, damaged.DamageSource)
            {
                enemy = enemy,
                damage = damaged.Damage,
                damageEffect = (EDamageEffect)damaged.DamageEffect,
                damageBlockedByArmor = damaged.DamageBlockedByArmor,
                crit = damaged.DamageIsCrit,
                element = (EElement)damaged.DamageElement,
                flags = (DcFlags)damaged.DamageFlags,
                knockback = damaged.DamageKnockback,
                damageSource = damaged.DamageSource
            };
        }

        private void OnReceivedEnemyDamaged(EnemyDamaged damaged)
        {
            var enemy = enemyManagerService.GetEnemyById(damaged.EnemyId);
            if (enemy == null)
            {
                return;
            }

            var damageContainer = CreateDamageContainer(enemy, damaged);

            Plugin.Instance.CAN_DAMAGE_ENEMIES = true;
            playerManagerService.AddGetNetplayerPositionRequest(damaged.AttackerId);
            var previousAttacker = trackerService.SetAttacker(damaged.AttackerId);
            trackerService.ReplayedDamage = damageContainer;

            try
            {
                enemy.Damage(damageContainer);

                Plugin.Instance.CAN_DAMAGE_ENEMIES = false;
                ProcOnHitItems(damageContainer);
            }
            finally
            {
                trackerService.ReplayedDamage = null;
                trackerService.RestoreAttacker(previousAttacker);
                playerManagerService.UnqueueNetplayerPositionRequest();
                Plugin.Instance.CAN_DAMAGE_ENEMIES = false;
            }
        }

        private void OnReceivedKillingHit(KillingHit killingHit)
        {
            var enemy = enemyManagerService.GetEnemyById(killingHit.Hit.EnemyId);
            if (enemy == null || !playerManagerService.IsLocalConnectionId(killingHit.Hit.AttackerId))
            {
                return;
            }

            var damageContainer = CreateDamageContainer(enemy, killingHit.Hit);
            damageContainer.isExecute = killingHit.IsExecute;

            var previousAttacker = trackerService.SetAttacker(killingHit.Hit.AttackerId);
            trackerService.ReplayedDamage = damageContainer;

            try
            {
                if (!enemy.IsFinalBoss())
                {
                    Enemy.A_Damage?.Invoke(enemy, damageContainer);
                }

                ProcOnHitItems(damageContainer);
            }
            finally
            {
                trackerService.ReplayedDamage = null;
                trackerService.RestoreAttacker(previousAttacker);
            }
        }

        private void ProcOnHitItems(DamageContainer damageContainer)
        {
            if (damageContainer.procCoefficient > 0f && trackerService.IsLocalHit())
            {
                Plugin.CAN_SEND_DEBUFFS = true;

                try
                {
                    GameManager.Instance.player.inventory.itemInventory.PostDamage(damageContainer);
                }
                finally
                {
                    Plugin.CAN_SEND_DEBUFFS = false;
                }
            }
        }

        public void OnEnemyDebuffed(Enemy enemy, EDebuff debuff, float duration, int stacks)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                return;
            }

            enemyHitBuffer.Add(new EnemyDebuffed
            {
                EnemyId = enemySpawned.Key,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Debuff = (int)debuff,
                Duration = duration,
                Stacks = stacks
            });
        }

        private void OnReceivedEnemyDebuffed(EnemyDebuffed debuffed)
        {
            var enemy = enemyManagerService.GetEnemyById(debuffed.EnemyId);
            if (enemy == null)
            {
                return;
            }

            var previousAttacker = trackerService.SetAttacker(debuffed.OwnerId);

            try
            {
                enemy.AddDebuff((EDebuff)debuffed.Debuff, null, debuffed.Duration, debuffed.Stacks);
            }
            finally
            {
                trackerService.RestoreAttacker(previousAttacker);
            }
        }

        public void OnEnemyDied(Enemy enemy, DamageContainer dc = null, uint? diedByOwnerId = null)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                logger.LogWarning("Enemy not found in EnemyManagerService when processing OnEnemyDied.");
                return;
            }

            enemyManagerService.RemoveEnemyById(enemySpawned.Key);

            var procCoefficient = dc != null ? dc.procCoefficient : 0f;

            IGameNetworkMessage message = new EnemyDied
            {
                EnemyId = enemySpawned.Key,
                DiedByOwnerId = diedByOwnerId ?? playerManagerService.GetLocalPlayer().ConnectionId,
                DamageProcCoefficient = procCoefficient,
                DamageSource = dc != null ? dc.damageSource : string.Empty
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                var pendingHits = enemyHitBuffer.Take(enemySpawned.Key);
                if (pendingHits != null)
                {
                    udpClientService.SendToAllClients(pendingHits, LiteNetLib.DeliveryMethod.Unreliable);
                }

                if (dc?.damage > 0 && diedByOwnerId.HasValue && playerManagerService.IsRemoteConnectionId(diedByOwnerId.Value))
                {
                    udpClientService.SendToAllClients(new KillingHit
                    {
                        Hit = CreateEnemyDamaged(enemySpawned.Key, dc),
                        IsExecute = dc.isExecute
                    }, LiteNetLib.DeliveryMethod.ReliableOrdered);
                }

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                if (enemy.IsStageBoss() && !enemy.IsFinalBoss()) //Manually invoke boss defeated event client side
                {
                    OnBossDefeated();
                }

                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedEnemyDied(EnemyDied died)
        {
            var enemy = enemyManagerService.GetEnemyById(died.EnemyId);
            if (enemy == null)
            {
                //don't spawn a ghost :/
                enemiesDiedBeforeSpawn.Add(died.EnemyId);
                return;
            }

            var damageContainer = new DamageContainer(0.0f, died.DamageSource)
            {
                damage = enemy.hp + 1,
                enemy = enemy
            }; //TODO track dmgContainer ?

            damageContainer.procCoefficient = died.DamageProcCoefficient;

            Plugin.CAN_SEND_MESSAGES = false;
            var previousAttacker = trackerService.SetAttacker(died.DiedByOwnerId);

            try
            {
                enemy.EnemyDied(damageContainer);
            }
            finally
            {
                trackerService.RestoreAttacker(previousAttacker);
                Plugin.CAN_SEND_MESSAGES = true;
            }

            var isHost = IsServerMode() ?? false;
            if (!isHost)
            {
                if (enemy.IsStageBoss() && !enemy.IsFinalBoss()) //Manually invoke boss defeated event client side
                {
                    OnBossDefeated();
                }
            }

            if (enemy.enemyData.enemyName != EEnemy.BoomerSpider) //Will be removed when exploding
            {
                enemyManagerService.RemoveEnemyById(died.EnemyId);
            }
        }

        /// <summary>
        /// Manually invoke boss defeated event client side
        /// </summary>
        private void OnBossDefeated()
        {
            logger.LogInfo("Boss defeated, activating portal.");
            var cam = GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            cam.arrowDict.Clear(); //Prevent sometimes double add for portal arrow

            var bossSpawner = spawnedObjectManagerService.GetSpecific<InteractableBossSpawner>();
            if (bossSpawner != null)
            {
                bossSpawner.portal.SetActive(true);
            }
            InteractableBossSpawner.A_BossDefeated?.Invoke(true);
        }

        public void OnProjectileDone(ProjectileBase instance)
        {
            var projectileSpawned = projectileManagerService.GetProjectileByReference(instance);
            if (projectileSpawned.Value == null)
            {
                return;
            }

            projectileManagerService.RemoveProjectileById(projectileSpawned.Key);

            IGameNetworkMessage message = new ProjectileDone
            {
                ProjectileId = projectileSpawned.Key,
                SenderConnectionId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedProjectileDone(ProjectileDone done)
        {
            projectileManagerService.UnregisterProjectileFromInterpolation(done.ProjectileId);
        }

        public void OnPickupSpawned(Pickup pickup, EPickup ePickup, Vector3 pos, int value)
        {
            if (IsServerMode() == false)
            {
                return;
            }

            var netplayId = pickupManagerService.GetPickupByReference(pickup).Key;
            var isMerged = netplayId != 0;

            if (ePickup == EPickup.Xp && !IsSharedExperienceEnabled())
            {
                var boostedValue = value * gameBalanceService.GetPickupXpValue();
                pickup.AddValue(boostedValue - value);
                value = boostedValue;
            }

            if (!isMerged)
            {
                DynamicData.For(pickup).Data.Clear();
                pickup.readyForPickupTime += 0.3f; //Attempt to compensate for network delay ?
                netplayId = pickupManagerService.AddSpawnedPickup(pickup);
            }

            IGameNetworkMessage message = new SpawnedPickup
            {
                Id = netplayId,
                Pickup = (int)ePickup,
                Position = pos.ToNumericsVector3(),
                Value = value
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedPickup(SpawnedPickup pickup)
        {
            var mergedPickup = pickupManagerService.GetSpawnedPickupById(pickup.Id);
            if (mergedPickup != null)
            {
                mergedPickup.AddValue(pickup.Value);
                return;
            }

            Plugin.CAN_SPAWN_PICKUPS = true;
            var spawnedPickup = PickupManager.Instance.SpawnPickup((EPickup)pickup.Pickup, pickup.Position.ToUnityVector3(), pickup.Value, false);
            Plugin.CAN_SPAWN_PICKUPS = false;

            //if (spawnedPickup.ePickup == EPickup.Xp && !IsSharedExperienceEnabled())
            //{
            //    spawnedPickup.value = gameBalanceService.GetPickupXpValue();
            //}

            DynamicData.For(spawnedPickup).Data.Clear();
            pickupManagerService.SetSpawnedPickup(pickup.Id, spawnedPickup);
        }

        public void OnPickupsMerged(Pickup from, Pickup into)
        {
            var fromId = pickupManagerService.GetPickupByReference(from).Key;
            if (fromId == 0)
            {
                return;
            }

            pickupManagerService.UnregisterPickup(fromId);
            DynamicData.For(from).Data.Clear();

            IGameNetworkMessage message = new PickupsMerged
            {
                FromId = fromId,
                IntoId = pickupManagerService.GetPickupByReference(into).Key
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedPickupsMerged(PickupsMerged merged)
        {
            var from = pickupManagerService.GetSpawnedPickupById(merged.FromId);
            if (from == null)
            {
                return;
            }

            var into = pickupManagerService.GetSpawnedPickupById(merged.IntoId);
            if (into != null)
            {
                into.AddValue(from);
            }

            DespawnPickup(merged.FromId, from);
        }

        private void DespawnPickup(uint pickupId, Pickup pickup)
        {
            pickupManagerService.RemoveSpawnedPickupById(pickupId);
            DynamicData.For(pickup).Data.Clear();
            PickupManager.Instance.DespawnPickup(pickup);
        }

        public void OnPickupOrbSpawned(EPickup ePickup, Vector3 pos)
        {
            IGameNetworkMessage message = new SpawnedPickupOrb
            {
                Pickup = (int)ePickup,
                Position = pos.ToNumericsVector3(),
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedOrbPickup(SpawnedPickupOrb pickup)
        {
            Plugin.CAN_SPAWN_PICKUPS = true;
            EffectManager.Instance.SpawnPickupOrb((EPickup)pickup.Pickup, pickup.Position.ToUnityVector3());
            Plugin.CAN_SPAWN_PICKUPS = false;
        }

        public void OnPickupApplied(Pickup instance)
        {
            (var pickupId, var pickupSpawned) = pickupManagerService.GetPickupByReference(instance);
            if (pickupSpawned == null)
            {
                logger.LogWarning($"Pickup {pickupId} not found in PickupManagerService when processing OnPickupApplied");
                DynamicData.For(instance).Data.Clear();

                return;
            }

            pickupManagerService.RemoveSpawnedPickupById(pickupId);
            DynamicData.For(instance).Data.Clear();

            IGameNetworkMessage message = new PickupApplied
            {
                PickupId = pickupId,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedPickupApplied(PickupApplied applied)
        {
            var pickup = pickupManagerService.GetSpawnedPickupById(applied.PickupId);
            if (pickup == null)
            {
                logger.LogWarning($"Pickup {applied.PickupId} for owner {applied.OwnerId} not found in PickupManagerService when processing OnReceivedPickupApplied.");
                return;
            }

            if (pickup.ePickup == EPickup.Time || pickup.ePickup == EPickup.Magnet) //Apply for all clients
            {
                pickupManagerService.RemoveSpawnedPickupById(applied.PickupId);
                DynamicData.For(pickup).Data.Clear();

                Plugin.CAN_SEND_MESSAGES = false;
                pickup.ApplyPickup();
                Plugin.CAN_SEND_MESSAGES = true;
                return;
            }
            //else if (pickup.ePickup == EPickup.Xp && IsSharedExperienceEnabled()) //Apply xp pickup for all clients if shared xp enabled
            //{
            //    Plugin.CAN_SEND_MESSAGES = false;
            //    pickup.ApplyPickup();
            //    Plugin.CAN_SEND_MESSAGES = true;

            //    logger.LogInfo($"received Current player XP : {MyPlayer.Instance.inventory.playerXp.GetXpInt()} , Pending XP : {MyPlayer.Instance.inventory.pendingXp}");
            //}
            else
            {
                var isServer = IsServerMode() ?? false;
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(applied.OwnerId);

                if (isServer && pickup.ePickup == EPickup.Rage) //Apply rage on server since projectiles are spawned server side
                {
                    playerManagerService.AddGetNetplayerPositionRequest(applied.OwnerId);
                    netPlayer.Inventory.statusEffects.OnPickupTriggered(pickup);
                    playerManagerService.UnqueueNetplayerPositionRequest();
                }

                try
                {
                    playerManagerService.AddGetNetplayerPositionRequest(applied.OwnerId);
                    switch (pickup.ePickup)
                    {
                        case EPickup.Rage:
                            var rage = EffectManager.Instance.ragePickup;
                            var copiedPickup = GameObject.Instantiate(rage).GetComponent<StatusEffectPickup>();
                            copiedPickup.useFeetPosition = false;
                            copiedPickup.Set();
                            break;
                        case EPickup.Shield:
                            var shield = EffectManager.Instance.shieldPickup;
                            var copiedShieldPickup = GameObject.Instantiate(shield).GetComponent<StatusEffectPickup>();
                            copiedShieldPickup.useFeetPosition = false;
                            copiedShieldPickup.Set();
                            var y = copiedShieldPickup.transform.position.y;
                            y += Plugin.PLAYER_FEET_OFFSET_Y;
                            copiedShieldPickup.transform.position = new Vector3(copiedShieldPickup.transform.position.x, y, copiedShieldPickup.transform.position.z);
                            break;
                        case EPickup.Haste:
                            var haste = EffectManager.Instance.hastePickup;
                            var copiedHastePickup = GameObject.Instantiate(haste).GetComponent<StatusEffectPickup>();
                            copiedHastePickup.useFeetPosition = false;
                            copiedHastePickup.Set();
                            break;
                        case EPickup.Nuke:
                            var nuke = EffectManager.Instance.nukePickup;
                            var explosion = GameObject.Instantiate(nuke).GetComponent<Explosion>();
                            explosion.transform.position = netPlayer.Model.transform.position;
                            break;
                        default:
                            break;
                    }
                }
                catch (Exception ex)
                {
                    logger.LogError($"Error applying pickup {pickup.ePickup} for player {applied.OwnerId}: {ex}");
                }
                finally
                {
                    playerManagerService.UnqueueNetplayerPositionRequest();
                }
            }

            DespawnPickup(applied.PickupId, pickup);
        }

        private void OnReceivedPickupFollowingPlayer(PickupFollowingPlayer player)
        {
            Transform target;
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(player.PlayerId);
            if (netPlayer == null)
            {
                if (player.PlayerId == playerManagerService.GetLocalPlayer().ConnectionId)
                {
                    target = GameManager.Instance.player.transform;
                }
                else
                {
                    logger.LogWarning("NetPlayer not found in PlayerManager when processing OnReceivedPickupFollowingPlayer.");
                    return;
                }
            }
            else
            {
                target = netPlayer.Model.transform;
            }

            Plugin.CAN_SEND_MESSAGES = false;
            foreach (var pickupId in player.PickupIds)
            {
                var pickup = pickupManagerService.GetSpawnedPickupById(pickupId);
                if (pickup == null)
                {
                    logger.LogWarning($"Pickup {pickupId} not found in PickupManagerService when processing OnReceivedPickupFollowingPlayer by player {player.PlayerId}");
                    continue;
                }

                DynamicData.For(pickup).Set("ownerId", player.PlayerId);
                pickup.StartFollowingPlayer(target);
            }
            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnWantToStartFollowingPickup(Pickup instance)
        {
            var isServer = IsServerMode() ?? false;
            var pickupId = pickupManagerService.GetPickupByReference(instance).Key;
            var ownerId = playerManagerService.PeakNetplayerPositionRequest() ?? playerManagerService.GetLocalPlayer().ConnectionId;

            if (isServer)
            {
                HandleWantToStartFollowingPickup(ownerId, pickupId);
                return;
            }

            if (playerManagerService.IsRemoteConnectionId(ownerId))
            {
                return;
            }

            DynamicData.For(instance).Set("hasSentAlready", true);

            IGameNetworkMessage message = new WantToStartFollowingPickup
            {
                PickupId = pickupId,
                OwnerId = ownerId
            };

            udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void HandleWantToStartFollowingPickup(uint ownerId, uint pickupId)
        {
            var pickup = pickupManagerService.GetSpawnedPickupById(pickupId);
            if (pickup == null)
            {
                logger.LogWarning($"Pickup {pickupId} not found in PickupManagerService when processing HandleWantToStartFollowingPickup.");
                return;
            }

            var currentOwnerId = DynamicData.For(pickup).Get<uint?>("ownerId");
            if (currentOwnerId.HasValue)
            {
                if (currentOwnerId.Value != ownerId)
                {
                    IGameNetworkMessage msg = new PickupFollowingPlayer
                    {
                        PlayerId = currentOwnerId.Value,
                        PickupIds = [pickupId]
                    };
                    udpClientService.SendToAllClients(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
                }

                return;
            }

            if (pickup.ePickup == EPickup.Xp)
            {
                ownerId = playerManagerService.GetClosestReachablePlayer(pickup.transform.position) ?? ownerId;
            }

            DynamicData.For(pickup).Set("ownerId", ownerId);

            IGameNetworkMessage message = new PickupFollowingPlayer
            {
                PlayerId = ownerId,
                PickupIds = [pickupId]
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            OnReceivedPickupFollowingPlayer((PickupFollowingPlayer)message);
        }

        private void OnReceivedWantToStartFollowingPickup(WantToStartFollowingPickup pickupMessage)
        {
            HandleWantToStartFollowingPickup(pickupMessage.OwnerId, pickupMessage.PickupId);
        }

        public void SendPickupsFollowingPlayer(uint playerId, List<uint> pickupIds)
        {
            IGameNetworkMessage message = new PickupFollowingPlayer
            {
                PlayerId = playerId,
                PickupIds = pickupIds
            };
            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        public void OnSpawnedChest(Vector3 position, Quaternion rotation, UnityEngine.Object obj)
        {
            var chestId = chestManagerService.AddChest(obj);

            IGameNetworkMessage message = new SpawnedChest
            {
                Position = position.ToNumericsVector3(),
                Rotation = rotation.ToNumericsQuaternion(),
                ChestId = chestId
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedChest(SpawnedChest chest)
        {
            chestManagerService.PushNextChestId(chest.ChestId);
            Plugin.CAN_SPAWN_CHESTS = true;
            EffectManager.Instance.SpawnChest(EffectManager.Instance.openChestNormal, chest.Position.ToUnityVector3());
            Plugin.CAN_SPAWN_CHESTS = false;
        }

        public void OnChestOpened(OpenChest instance)
        {
            var chestSpawned = chestManagerService.GetChestByReference(instance);

            if (chestSpawned.Value == null)
            {
                logger.LogWarning("Chest not found in ChestManagerService when processing OnChestOpened.");
                return;
            }
            IGameNetworkMessage message = new ChestOpened
            {
                ChestId = chestSpawned.Key,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };
            var isHost = IsServerMode() ?? false;

            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedChestOpened(ChestOpened opened)
        {
            var chestObject = chestManagerService.GetChest(opened.ChestId);
            if (chestObject == null)
            {
                logger.LogWarning("Chest object not found in ChestManagerService when processing OnReceivedChestOpened.");
                return;
            }

            if (IsSharedExperienceEnabled())
            {
                UiManager.Instance.encounterWindows.AddEncounter(Assets.Scripts.UI.InGame.Rewards.EEncounter.ChestNormal);
            }

            GameObject.DestroyImmediate(chestObject);
            chestManagerService.RemoveChest(opened.ChestId);
        }

        public void OnWeaponAdded(WeaponInventory instance, WeaponData weaponData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer)
        {
            var upgrades = new List<StatModifierModel>();

            if (upgradeOffer != null)
            {
                foreach (var modifier in upgradeOffer)
                {
                    upgrades.Add(new StatModifierModel
                    {
                        StatType = (int)modifier.stat,
                        Value = modifier.modification,
                        ModificationType = (int)modifier.modifyType
                    });
                }
            }

            IGameNetworkMessage msg = new WeaponAdded
            {
                Weapon = (int)weaponData.eWeapon,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Upgrades = upgrades
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedWeaponAdded(WeaponAdded added)
        {
            var player = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (player == null)
            {
                logger.LogWarning($"Player not found for ConnectionId: {added.OwnerId} when processing OnReceivedWeaponAdded.");
                return;
            }

            if (DataManager.Instance.weapons.TryGetValue((EWeapon)added.Weapon, out var weaponData))
            {
                var upgradeModifiers = new Il2CppSystem.Collections.Generic.List<StatModifier>();
                foreach (var upgrade in added.Upgrades)
                {
                    var modifier = new StatModifier
                    {
                        stat = (EStat)upgrade.StatType,
                        modification = upgrade.Value,
                        modifyType = (EStatModifyType)upgrade.ModificationType
                    };
                    upgradeModifiers.Add(modifier);
                }

                Plugin.CAN_SEND_MESSAGES = false;
                Plugin.Instance.SavePlayerInventoryActions();
                player.Inventory.weaponInventory.AddWeapon(weaponData, upgradeModifiers);
                player.RefreshConstantAttack(upgradeModifiers);
                Plugin.Instance.RestorePlayerInventoryActions();
                Plugin.CAN_SEND_MESSAGES = true;
            }
        }

        public void OnTomeAdded(TomeInventory instance, TomeData tomeData, Il2CppSystem.Collections.Generic.List<StatModifier> upgradeOffer, ERarity rarity)
        {
            var upgrades = new List<StatModifierModel>();
            foreach (var modifier in upgradeOffer)
            {
                upgrades.Add(new StatModifierModel
                {
                    StatType = (int)modifier.stat,
                    Value = modifier.modification,
                    ModificationType = (int)modifier.modifyType
                });
            }

            if (tomeData.eTome == ETome.Xp)
            {
                var xpMult = GameManager.Instance.player.inventory.playerStats.GetStat(EStat.XpIncreaseMultiplier);
                logger.LogInfo($"Adding tome {tomeData.eTome} , current player XP : {xpMult}");
            }

            IGameNetworkMessage msg = new TomeAdded
            {
                Tome = (int)tomeData.eTome,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Upgrades = upgrades,
                Rarity = (int)rarity
            };
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedTomeAdded(TomeAdded added)
        {
            var player = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (player == null)
            {
                logger.LogWarning($"Player not found for ConnectionId: {added.OwnerId} when processing OnReceivedTomeAdded.");
                return;
            }

            if (DataManager.Instance.tomeData.TryGetValue((ETome)added.Tome, out var tomeData))
            {
                var upgradeModifiers = new Il2CppSystem.Collections.Generic.List<StatModifier>();
                foreach (var upgrade in added.Upgrades)
                {
                    var modifier = new StatModifier
                    {
                        stat = (EStat)upgrade.StatType,
                        modification = upgrade.Value,
                        modifyType = (EStatModifyType)upgrade.ModificationType
                    };
                    upgradeModifiers.Add(modifier);
                }
                Plugin.CAN_SEND_MESSAGES = false;

                var callbacks = TomeInventory.A_TomeUpgrade;
                TomeInventory.A_TomeUpgrade = null;
                player.Inventory.tomeInventory.AddTome(tomeData, upgradeModifiers, (ERarity)added.Rarity);
                TomeInventory.A_TomeUpgrade = callbacks;
                player.RefreshStat(tomeData.statModifier.stat);

                Plugin.CAN_SEND_MESSAGES = true;
            }
        }

        public void OnStatChanged(StatModifier stat, bool permanent, float timeout)
        {
            IGameNetworkMessage msg = new StatChanged
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Modifier = new StatModifierModel
                {
                    StatType = (int)stat.stat,
                    Value = stat.modification,
                    ModificationType = (int)stat.modifyType
                },
                Permanent = permanent,
                Timeout = timeout
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(msg, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedStatChanged(StatChanged changed)
        {
            var player = playerManagerService.GetNetPlayerByNetplayId(changed.OwnerId);
            if (player == null)
            {
                logger.LogWarning($"Player not found for ConnectionId {changed.OwnerId} when processing OnReceivedStatChanged");
                return;
            }

            var isHost = IsServerMode() ?? false;
            if (!changed.Permanent && !isHost)
            {
                return;
            }

            var modifier = new StatModifier
            {
                stat = (EStat)changed.Modifier.StatType,
                modification = changed.Modifier.Value,
                modifyType = (EStatModifyType)changed.Modifier.ModificationType
            };

            player.Inventory.statInventory.ChangeStat(modifier, changed.Permanent, changed.Timeout, false);
            player.RefreshStat(modifier.stat);
        }

        public void OnLevelUp(int level)
        {
            IGameNetworkMessage message = new PlayerLevelUp
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                Level = level
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedPlayerLevelUp(PlayerLevelUp levelUp)
        {
            playerManagerService.GetNetPlayerByNetplayId(levelUp.OwnerId)?.LevelUp(levelUp.Level);
        }

        public void OnInteractableUsed(BaseInteractable instance)
        {
            var netplayId = DynamicData.For(instance.gameObject).Get<uint?>("netplayId");

            if (!netplayId.HasValue)
            {
                try
                {
                    var id = spawnedObjectManagerService.GetByReferenceInChildren<InteractableCharacterFight>(instance.gameObject);
                    if (id.HasValue)
                    {
                        netplayId = id;
                    }

                    var boomBox = spawnedObjectManagerService.GetByReferenceInChildren<InteractableBoombox>(instance.gameObject);
                    if (boomBox.HasValue)
                    {
                        netplayId = boomBox;
                    }

                    var coffin = spawnedObjectManagerService.GetByReferenceInChildren<InteractableCoffin>(instance.gameObject);
                    if (coffin.HasValue)
                    {
                        netplayId = coffin;
                    }

                    var present = spawnedObjectManagerService.GetByReferenceInChildren<InteractableGift>(instance.gameObject);
                    if (present.HasValue)
                    {
                        netplayId = present;
                    }

                    var crypt = spawnedObjectManagerService.GetByReferenceInChildren<InteractableCrypt>(instance.gameObject);
                    if (crypt.HasValue)
                    {
                        netplayId = crypt;
                    }

                    var tumbleWeed = spawnedObjectManagerService.GetByReferenceInChildren<InteractableTumbleWeed>(instance.gameObject);
                    if (tumbleWeed.HasValue)
                    {
                        netplayId = tumbleWeed;
                    }

                    var reviver = spawnedObjectManagerService.GetByReferenceInChildren<InteractableReviver>(instance.gameObject);
                    if (reviver.HasValue)
                    {
                        netplayId = reviver;
                    }

                    var egg = spawnedObjectManagerService.GetByReferenceInChildren<InteractableEgg>(instance.gameObject);
                    if (egg.HasValue)
                    {
                        netplayId = egg;
                    }

                    var shadyGuy = spawnedObjectManagerService.GetByReferenceInChildren<InteractableShadyGuy>(instance.gameObject);
                    if (shadyGuy.HasValue)
                    {
                        netplayId = shadyGuy;
                    }

                    var moai = spawnedObjectManagerService.GetByReferenceInChildren<InteractableShrineMoai>(instance.gameObject);
                    if (moai.HasValue)
                    {
                        netplayId = moai;
                    }

                    var microwave = spawnedObjectManagerService.GetByReferenceInChildren<InteractableMicrowave>(instance.gameObject);
                    if (microwave.HasValue)
                    {
                        netplayId = microwave;
                    }
                }
                catch (Exception ex)
                {
                    logger.LogWarning($"Error while getting netplayId for InteractableCharacterFight: {ex}");
                }
            }

            var isPortal = instance.GetComponentInChildren<InteractablePortal>() != null;
            var isFinalPortal = instance.GetComponentInChildren<InteractablePortalFinal>() != null;
            var isCryptKey = instance.GetComponentInChildren<InteractableCageKey>() != null && instance.name.Contains("CryptKeyPickup");

            if (!isPortal && !isFinalPortal && !isCryptKey)
            {
                if (!netplayId.HasValue)
                {
                    if (!instance.name.Contains("ShadyGuy") && !instance.name.Contains("Microwave")) //TODO: those guys are so shady that they don't work on client side for some reason ¯\_(ツ)_/¯ (edit, they might work like interactable character fight ?)
                    {
                        logger.LogWarning("Interactable does not have a netplayId when processing OnInteractableUsed.");
                    }
                    return;
                }

                var interactable = spawnedObjectManagerService.GetSpawnedObject(netplayId.Value);

                if (interactable == null)
                {
                    logger.LogWarning("Interactable not found in SpawnedObjectManagerService when processing OnInteractableUsed.");
                    return;
                }
            }

            IGameNetworkMessage message = new InteractableUsed
            {
                NetplayId = netplayId.HasValue ? netplayId.Value : 0,
                Action = IsSharedExperienceEnabled() ? InteractableAction.Interact : GetActionByInteractable(instance),
                IsPortal = isPortal,
                IsFinalPortal = isFinalPortal,
                IsCryptKey = isCryptKey,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                IsMicrowaveAndHaveItem = instance.GetComponentInChildren<InteractableMicrowave>()?.hasItem ?? false
            };

            var isHost = IsServerMode() ?? false;

            if (instance.GetComponentInChildren<InteractableCoffin>() != null)
            {
                currentCoffin = instance.GetComponentInChildren<InteractableCoffin>();
            }

            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                if (instance.GetComponentInChildren<InteractableCoffin>() != null)
                {
                    currentCoffin.minibossEnemies = new Il2CppSystem.Collections.Generic.HashSet<Enemy>();
                }

                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }

            if (isPortal || instance.GetComponentInChildren<InteractableBossSpawnerFinal>() != null)
            {
                TransitionToState(GameEvent.PortalOpened);
            }

            if (isFinalPortal)
            {
                TransitionToState(GameEvent.FinalPortalOpened);
            }
        }

        private static InteractableAction GetActionByInteractable(BaseInteractable interactable)
        {
            if (interactable == null) return InteractableAction.Used;

            if (interactable.GetComponentInChildren<InteractableCharacterFight>() != null)
            {
                return InteractableAction.Interact;
            }

            if (interactable.GetComponentInChildren<InteractableChest>() != null)
            {
                return InteractableAction.Destroy;
            }

            if (
                interactable.GetComponentInChildren<InteractableShrineCursed>() != null ||
                interactable.GetComponentInChildren<InteractableShrineGreed>() != null ||
                interactable.GetComponentInChildren<InteractableShrineChallenge>() != null ||
                interactable.GetComponentInChildren<InteractableShrineMagnet>() != null ||
                interactable.GetComponentInChildren<InteractableBossSpawner>() != null ||
                interactable.GetComponentInChildren<InteractablePortal>() != null ||
                interactable.GetComponentInChildren<InteractableBossSpawnerFinal>() != null ||
                interactable.GetComponentInChildren<InteractablePortalFinal>() != null ||
                interactable.GetComponentInChildren<InteractableTumbleWeed>() != null ||
                interactable.GetComponentInChildren<InteractablePot>() != null ||
                interactable.GetComponentInChildren<InteractableBoombox>() != null ||
                interactable.GetComponentInChildren<InteractableDesertGrave>() != null ||
                interactable.GetComponentInChildren<InteractableSkeletonKingStatue>() != null ||
                interactable.GetComponentInChildren<InteractableCryptLeave>() != null ||
                interactable.GetComponentInChildren<InteractableCoffin>() != null ||
                interactable.GetComponentInChildren<InteractableCageKey>() != null ||
                interactable.GetComponentInChildren<InteractableCrypt>() != null ||
                interactable.GetComponentInChildren<InteractableGhostBossLeave>() != null ||
                interactable.GetComponentInChildren<InteractableGift>() != null ||
                interactable.GetComponentInChildren<InteractableGravestone>() != null ||
                interactable.GetComponentInChildren<InteractableReviver>() != null ||
                interactable.GetComponentInChildren<InteractableEgg>() != null
            )
            {
                return InteractableAction.Interact;
            }

            return InteractableAction.Used;
        }

        private void OnReceivedInteractableUsed(InteractableUsed used)
        {
            if (used.IsPortal)
            {
                var bossSpawner = spawnedObjectManagerService.GetSpecific<InteractableBossSpawner>();
                if (bossSpawner != null)
                {
                    if (!bossSpawner.portal.activeSelf || !bossSpawner.portal.activeInHierarchy)
                    {
                        bossSpawner.portal.SetActive(true); //We might not received boss death yet, so...
                    }

                    var portal = bossSpawner.portal.GetComponent<InteractablePortal>();
                    if (portal != null)
                    {
                        Plugin.CAN_SEND_MESSAGES = false;
                        portal.Interact();
                        TransitionToState(GameEvent.PortalOpened);
                        Plugin.CAN_SEND_MESSAGES = true;
                    }
                }

                return;
            }

            if (used.IsFinalPortal)
            {
                var finalPortal = Il2CppFindHelper.FindAllGameObjects().FirstOrDefault(go => go.GetComponent<InteractablePortalFinal>() != null).GetComponent<InteractablePortalFinal>(); //Find the componnt somehow instead of whole gameobject search
                if (finalPortal != null)
                {
                    Plugin.CAN_SEND_MESSAGES = false;
                    finalPortal.Interact();
                    TransitionToState(GameEvent.FinalPortalOpened);
                    Plugin.CAN_SEND_MESSAGES = true;
                }
                else
                {
                    logger.LogWarning("Final Portal not found ?");
                    return;
                }
            }

            if (used.IsCryptKey)
            {
                var key = currentCoffin.keyPickup.GetComponentInChildren<InteractableCageKey>();
                if (key != null)
                {
                    currentCoffin.OnInteracted(key, key.Interact());
                }
                else
                {
                    logger.LogWarning("Crypt Key not found ?");
                }
                return;
            }

            var interactableObj = spawnedObjectManagerService.GetSpawnedObject(used.NetplayId);

            if (interactableObj == null)
            {
                if (IsSharedExperienceEnabled())
                {
                    MyTime.Pause();
                    ScreenTextHelper.Show("Waiting for other player(s) choices...", new Vector2(0, -350));
                    RewardFinished();
                }
                else
                {
                    logger.LogWarning("Interactable object not found in SpawnedObjectManagerService when processing OnReceivedInteractableUsed.");
                }

                return;
            }

            Plugin.CAN_SEND_MESSAGES = false;

            switch (used.Action)
            {
                case InteractableAction.Destroy:
                    //var chest = interactableObj.GetComponent<InteractableChest>();
                    GameObject.DestroyImmediate(interactableObj);
                    break;
                case InteractableAction.Used:
                    logger.LogInfo($"Net player used interactable with ID: {used.NetplayId}");
                    break;
                case InteractableAction.Interact:
                    var microwave = interactableObj.GetComponentInChildren<InteractableMicrowave>();
                    if (microwave != null)
                    {

                        if (used.IsMicrowaveAndHaveItem && !microwave.hasItem)
                        {
                            break;
                        }

                        if (microwave.hasItem && !used.IsMicrowaveAndHaveItem)
                        {
                            microwave.Interact();
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices in Microwave...", new Vector2(0, -350));
                            break;
                        }

                        var uniqueItemsInRarity = GameManager.Instance.player.inventory.itemInventory.GetUniqueItemsInRarity(microwave.rarity);

                        if (!microwave.hasItem && (GameManager.Instance.player.IsDead() || !microwave.CanInteract() || uniqueItemsInRarity < 2))
                        {
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices in Microwave...", new Vector2(0, -350));
                        }
                        else
                        {
                            microwave.Interact();
                        }
                        break;
                    }

                    var shrineBalance = interactableObj.GetComponentInChildren<InteractableShrineBalance>();
                    if (shrineBalance != null)
                    {
                        if (GameManager.Instance.player.IsDead())
                        {
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices in Balance Shrine...", new Vector2(0, -350));
                        }
                        else
                        {
                            shrineBalance.Interact();
                        }
                        break;
                    }

                    var moai = interactableObj.GetComponentInChildren<InteractableShrineMoai>();
                    if (moai != null)
                    {
                        if (GameManager.Instance.player.IsDead())
                        {
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices in Moai Shrine...", new Vector2(0, -350));
                        }
                        else
                        {
                            moai.Interact();
                        }
                        break;
                    }

                    var chest = interactableObj.GetComponent<InteractableChest>();
                    if (chest != null)
                    {
                        if (GameManager.Instance.player.IsDead() || !chest.CanAfford())
                        {
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices in Chest...", new Vector2(0, -350));
                        }
                        else
                        {
                            chest.Interact();
                        }
                        break;
                    }

                    var shadyGuy = interactableObj.GetComponentInChildren<InteractableShadyGuy>();
                    if (shadyGuy != null)
                    {
                        if (GameManager.Instance.player.IsDead())
                        {
                            MyTime.Pause();
                            RewardFinished();
                            ScreenTextHelper.Show("Waiting for other player(s) choices with Shady Guy...", new Vector2(0, -350));
                        }
                        else
                        {
                            shadyGuy.Interact();
                        }
                        break;
                    }

                    var shrineCursed = interactableObj.GetComponent<InteractableShrineCursed>();
                    if (shrineCursed != null)
                    {
                        shrineCursed.Interact();
                        break;
                    }

                    var shrineGreed = interactableObj.GetComponent<InteractableShrineGreed>();
                    if (shrineGreed != null)
                    {
                        shrineGreed.Interact();
                        break;
                    }

                    var shrineChallenge = interactableObj.GetComponent<InteractableShrineChallenge>();
                    if (shrineChallenge != null)
                    {
                        var isHost = IsServerMode() ?? false;
                        if (isHost)
                        {
                            shrineChallenge.Interact();
                        }
                        else
                        {
                            shrineChallenge.done = true;
                            shrineChallenge.hasGivenReward = true;
                            shrineChallenge.fx.SetActive(true);
                            GameObject.Destroy(shrineChallenge.alertIcon);
                        }

                        break;
                    }

                    var shrineMagnet = interactableObj.GetComponent<InteractableShrineMagnet>();
                    if (shrineMagnet != null)
                    {
                        shrineMagnet.Interact();
                        break;
                    }

                    var bossSpawner = interactableObj.GetComponent<InteractableBossSpawner>();
                    if (bossSpawner != null)
                    {
                        bossSpawner.Interact();
                        break;
                    }

                    var finalBossSpawner = interactableObj.GetComponent<InteractableBossSpawnerFinal>();
                    if (finalBossSpawner != null)
                    {
                        finalBossSpawner.Interact();
                        TransitionToState(GameEvent.PortalOpened);
                        break;
                    }

                    var characterFight = interactableObj.GetComponentInChildren<InteractableCharacterFight>();
                    if (characterFight != null)
                    {
                        characterFight.chargeFx.SetActive(true);
                        interactableObj.SetActive(false);
                        break;
                    }

                    var interactableTumbleWeed = interactableObj.GetComponent<InteractableTumbleWeed>();
                    if (interactableTumbleWeed != null)
                    {
                        playerManagerService.AddGetNetplayerPositionRequest(used.OwnerId);
                        interactableTumbleWeed.Interact();
                        playerManagerService.UnqueueNetplayerPositionRequest();
                        break;
                    }

                    var interactablePot = interactableObj.GetComponent<InteractablePot>();
                    if (interactablePot != null)
                    {
                        playerManagerService.AddGetNetplayerPositionRequest(used.OwnerId);
                        interactablePot.Interact();
                        playerManagerService.UnqueueNetplayerPositionRequest();
                        break;
                    }

                    var interactableBoombox = interactableObj.GetComponentInChildren<InteractableBoombox>();
                    if (interactableBoombox != null)
                    {
                        interactableBoombox.Interact();
                        break;
                    }

                    var interactableDesertGrave = interactableObj.GetComponentInChildren<InteractableDesertGrave>();
                    if (interactableDesertGrave != null)
                    {
                        interactableDesertGrave.Interact();
                        interactableObj.SetActive(false);
                        break;
                    }

                    var interactableSkeletonKingStatue = interactableObj.GetComponentInChildren<InteractableSkeletonKingStatue>();
                    if (interactableSkeletonKingStatue != null)
                    {
                        interactableSkeletonKingStatue.Interact();
                        interactableObj.SetActive(false);
                        break;
                    }

                    var interactableCryptLeave = interactableObj.GetComponentInChildren<InteractableCryptLeave>();
                    if (interactableCryptLeave != null)
                    {
                        interactableCryptLeave.Interact();
                        break;
                    }

                    var interactableCoffin = interactableObj.GetComponentInChildren<InteractableCoffin>();
                    if (interactableCoffin != null)
                    {
                        interactableCoffin.Interact();
                        currentCoffin = interactableCoffin;

                        if (IsServerMode() == false)
                        {
                            currentCoffin.minibossEnemies = new Il2CppSystem.Collections.Generic.HashSet<Enemy>();
                        }
                        break;
                    }

                    var interactableCrypt = interactableObj.GetComponentInChildren<InteractableCrypt>();
                    if (interactableCrypt != null)
                    {
                        interactableCrypt.Interact();
                        break;
                    }

                    var interactableGhostBossLeave = interactableObj.GetComponentInChildren<InteractableGhostBossLeave>();
                    if (interactableGhostBossLeave != null)
                    {
                        interactableGhostBossLeave.Interact();
                        break;
                    }

                    var interactableGift = interactableObj.GetComponentInChildren<InteractableGift>();
                    if (interactableGift != null)
                    {
                        interactableGift.Interact();
                        break;
                    }

                    var interactableGravestone = interactableObj.GetComponentInChildren<InteractableGravestone>();
                    if (interactableGravestone != null)
                    {
                        interactableGravestone.Interact();
                        break;
                    }

                    var interactableReviver = interactableObj.GetComponentInChildren<InteractableReviver>();
                    if (interactableReviver != null)
                    {
                        interactableReviver.Interact();
                        break;
                    }

                    var interactableEgg = interactableObj.GetComponentInChildren<InteractableEgg>();
                    if (interactableEgg != null)
                    {
                        var isHost = IsServerMode() ?? false;
                        if (isHost)
                        {
                            interactableEgg.Interact();
                        }
                        else
                        {
                            interactableEgg.done = true;
                            interactableEgg.breakFx.SetActive(true);
                            GameObject.Destroy(interactableObj);
                        }
                        break;
                    }

                    logger.LogWarning("Interactable type for Interact action not recognized.");

                    break;
            }

            Plugin.CAN_SEND_MESSAGES = true;
        }

        private bool AddCharger(ConcurrentDictionary<uint, HashSet<uint>> chargers, uint netplayId, uint playerId)
        {
            var players = GetChargers(chargers, netplayId);
            players.Add(playerId);
            return players.Count == 1;
        }

        private bool RemoveCharger(ConcurrentDictionary<uint, HashSet<uint>> chargers, uint netplayId, uint playerId)
        {
            var players = GetChargers(chargers, netplayId);
            players.Remove(playerId);
            return players.Count == 0;
        }

        private HashSet<uint> GetChargers(ConcurrentDictionary<uint, HashSet<uint>> chargers, uint netplayId)
        {
            var players = chargers.GetOrAdd(netplayId, _ => []);
            players.IntersectWith(playerManagerService.GetAllPlayersAlive().Select(p => p.ConnectionId));
            return players;
        }

        public bool OnStartingToChargingShrine(uint shrineNetplayId)
        {
            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new StartingChargingShrine
            {
                ShrineNetplayId = shrineNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!AddCharger(shrineChargingPlayers, shrineNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is already charging this shrine. Preventing re trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStartingToChargingShrine(StartingChargingShrine shrine)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!AddCharger(shrineChargingPlayers, shrine.ShrineNetplayId, shrine.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                shrineObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(shrine, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                shrineObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

            }
        }

        public bool OnStoppingChargingShrine(uint shrineNetplayId)
        {
            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new StoppingChargingShrine
            {
                ShrineNetplayId = shrineNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!RemoveCharger(shrineChargingPlayers, shrineNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is still charging this shrine. Preventing stop trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStoppingChargingShrine(StoppingChargingShrine shrine)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!RemoveCharger(shrineChargingPlayers, shrine.ShrineNetplayId, shrine.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                shrineObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(shrine, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(shrine.ShrineNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                var shrineObj = spawnedObj.GetComponent<ChargeShrine>();
                if (shrineObj == null)
                {
                    logger.LogWarning("ChargeShrine component not found on spawned object when processing OnReceivedStartingToChargingShrine.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                shrineObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;

            }
        }

        public void OnEnemyExploder(Enemy enemy)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                logger.LogWarning("Enemy not found in EnemyManagerService when processing OnEnemyExploder.");
                return;
            }

            IGameNetworkMessage message = new EnemyExploder
            {
                EnemyId = enemySpawned.Key,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedEnemyExploder(EnemyExploder exploder)
        {
            var enemy = enemyManagerService.GetEnemyById(exploder.EnemyId);
            if (enemy == null)
            {
                enemiesDiedBeforeSpawn.Add(exploder.EnemyId);
                return;
            }

            Plugin.CAN_ENEMY_EXPLODE = true;
            EffectManager.Instance.ExploderEnemy(enemy);
            Plugin.CAN_ENEMY_EXPLODE = false;
            enemyManagerService.RemoveEnemyById(exploder.EnemyId);
        }

        public void OnSpawnedEnemySpecialAttack(Enemy enemy, EnemySpecialAttack attack)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                return;
            }

            var targetId = EnemyTargets.Get(enemy);
            if (targetId == null)
            {
                logger.LogWarning("Enemy has no targetId when processing OnSpawnedEnemySpecialAttack.");
                return;
            }


            var rand = UnityEngine.Random.Range(0, playerManagerService.GetAllPlayersAlive().Count());
            var randomPlayer = playerManagerService.GetAllPlayersAlive().ElementAt(rand);
            EnemyTargets.Set(enemy, randomPlayer.ConnectionId); //Random target

            IGameNetworkMessage message = new SpawnedEnemySpecialAttack
            {
                EnemyId = enemySpawned.Key,
                AttackName = attack.attackName,
                TargetId = randomPlayer.ConnectionId
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedEnemySpecialAttack(SpawnedEnemySpecialAttack attack)
        {
            var enemy = enemyManagerService.GetEnemyById(attack.EnemyId);
            if (enemy == null)
            {
                logger.LogWarning("Enemy not found in EnemyManagerService when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            if (enemy.specialAttackController == null)
            {
                logger.LogWarning("EnemySpecialAttackController is null on enemy when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            EnemySpecialAttack specialAttack = null;
            foreach (var specialAtt in enemy.specialAttackController.attacks)
            {
                if (specialAtt.attackName == attack.AttackName)
                {
                    specialAttack = specialAtt;
                    break;
                }
            }

            if (specialAttack == null)
            {
                logger.LogWarning("EnemySpecialAttack not found on enemy when processing OnReceivedSpawnedEnemySpecialAttack.");
                return;
            }

            EnemyTargets.Set(enemy, attack.TargetId); //Target might have changed

            Plugin.CAN_ENEMY_USE_SPECIAL_ATTACK = true;
            enemy.specialAttackController.UseSpecialAttack(specialAttack);
            Plugin.CAN_ENEMY_USE_SPECIAL_ATTACK = false;
        }

        public bool IsLoadingNextLevel()
        {
            return currentState == State.LoadingNextLevel;
        }

        public bool OnStartingToChargingPylon(uint pylonNetplayId)
        {
            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new StartingChargingPylon
            {
                PylonNetplayId = pylonNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!AddCharger(pylonChargingPlayers, pylonNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is already charging this shrine. Preventing re trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStartingToChargingPylon(StartingChargingPylon pylon)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!AddCharger(pylonChargingPlayers, pylon.PylonNetplayId, pylon.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Pylon object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStartingToChargingPylon.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                pylonObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(pylon, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Pylon object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStartingToChargingPylon.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                pylonObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

            }
        }

        public bool OnStartingToChargingLamp(uint lampNetplayId) //TODO: this is ass, pylon and lamp should be refactored to use the same logic, but i'm in holidays and lazy right now zzzz
        {
            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new StartingChargingLamp
            {
                LampNetplayId = lampNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!AddCharger(lampsChargingPlayers, lampNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is already charging this lamp. Preventing re trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStartingToChargingLamp(StartingChargingLamp lamp)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!AddCharger(lampsChargingPlayers, lamp.LampNetplayId, lamp.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Lamp object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStartingToChargingLamp.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                lampObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(lamp, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Lamp object not found in SpawnedObjectManagerService when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStartingToChargingLamp.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                lampObj.OnTriggerEnter();
                Plugin.CAN_SEND_MESSAGES = true;

            }
        }

        public bool OnStoppingChargingPylon(uint pylonNetplayId)
        {
            var isHost = IsServerMode() ?? false;

            logger.LogInfo($"Player {playerManagerService.GetLocalPlayer().ConnectionId} stopping charging pylon {pylonNetplayId}");

            IGameNetworkMessage message = new StoppingChargingPylon
            {
                PylonNetplayId = pylonNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!RemoveCharger(pylonChargingPlayers, pylonNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is still charging this pylon. Preventing stop trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStoppingChargingPylon(StoppingChargingPylon pylon)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!RemoveCharger(pylonChargingPlayers, pylon.PylonNetplayId, pylon.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned Pylon not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStoppingChargingPylon.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                pylonObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(pylon, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(pylon.PylonNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned pylon not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                var pylonObj = spawnedObj.GetComponent<BossPylon>();
                if (pylonObj == null)
                {
                    logger.LogWarning("Pylon component not found on spawned object when processing OnReceivedStoppingChargingPylon.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                pylonObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;
            }
        }

        public bool OnStoppingChargingLamp(uint lampNetplayId)
        {
            var isHost = IsServerMode() ?? false;

            IGameNetworkMessage message = new StoppingChargingLamp
            {
                LampNetplayId = lampNetplayId,
                PlayerChargingId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
                return false;
            }

            if (!RemoveCharger(lampsChargingPlayers, lampNetplayId, playerManagerService.GetLocalPlayer().ConnectionId))
            {
                logger.LogInfo("Another player is still charging this lamp. Preventing stop trigger.");
                return false;
            }

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            return true;
        }

        private void OnReceivedStoppingChargingLamp(StoppingChargingLamp lamp)
        {
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                if (!RemoveCharger(lampsChargingPlayers, lamp.LampNetplayId, lamp.PlayerChargingId))
                {
                    return;
                }

                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned Lamp not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStoppingChargingLamp.");
                    return;
                }


                Plugin.CAN_SEND_MESSAGES = false;
                lampObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;

                udpClientService.SendToAllClients(lamp, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(lamp.LampNetplayId);

                if (spawnedObj == null)
                {
                    logger.LogWarning("Spawned lamp not found in SpawnedObjectManagerService when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                var lampObj = spawnedObj.GetComponent<BossLamp>();
                if (lampObj == null)
                {
                    logger.LogWarning("Lamp component not found on spawned object when processing OnReceivedStoppingChargingLamp.");
                    return;
                }

                Plugin.CAN_SEND_MESSAGES = false;
                lampObj.OnTriggerExit();
                Plugin.CAN_SEND_MESSAGES = true;
            }
        }

        public void OnLampStateChanged(uint lampNetplayId, bool isOn)
        {
            IGameNetworkMessage message = new LampStateChanged
            {
                LampNetplayId = lampNetplayId,
                IsOn = isOn
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedLampStateChanged(LampStateChanged changed)
        {
            var lamp = spawnedObjectManagerService.GetSpawnedObject(changed.LampNetplayId)?.GetComponent<BossLamp>();
            if (lamp == null)
            {
                logger.LogWarning("Lamp not found when processing OnReceivedLampStateChanged.");
                return;
            }

            Plugin.CAN_SEND_MESSAGES = false;
            if (!changed.IsOn)
            {
                lamp.Deactivate();
            }
            else if (!lamp.isTurnedOn)
            {
                lamp.chargeProgress = 1f;
                lamp.Complete();
            }
            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnFinalBossOrbsSpawned(Orb orb)
        {
            var nexts = finalBossOrbManagerService.GetNextTargetAndOrbId();

            if (nexts == null)
            {
                logger.LogWarning("No target found for final boss orb spawn.");
                return;
            }

            while (nexts != null)
            {
                (var nextTarget, var orbId) = nexts;

                IGameNetworkMessage message = new FinalBossOrbSpawned
                {
                    OrbType = orb,
                    Target = nextTarget,
                    OrbId = orbId
                };

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

                nexts = finalBossOrbManagerService.GetNextTargetAndOrbId();
            }

            finalBossOrbManagerService.ClearQueueNextTarget();
        }

        private void OnReceivedFinalBossOrbsSpawned(FinalBossOrbSpawned spawned)
        {
            var bossPosition = MusicController.Instance.finalFightController.boss.transform.position;

            switch (spawned.OrbType)
            {
                case Orb.Bleed:
                    var gameObject = GameObject.Instantiate(MusicController.Instance.finalFightController.orbBleed);
                    gameObject.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbBleed = gameObject.GetComponent<BossOrbBleed>();
                    orbBleed.isFired = false;
                    orbBleed.Set(MusicController.Instance.finalFightController.boss, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.currentPhase + 1, 1);

                    var interpolator = gameObject.AddComponent<BossOrbInterpolator>();
                    interpolator.Initialize(gameObject);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObject, spawned.OrbId);

                    break;
                case Orb.Following:
                    var gameObjectF = GameObject.Instantiate(MusicController.Instance.finalFightController.orbFollowing);
                    gameObjectF.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbFollowing = gameObjectF.GetComponent<BossOrb>();
                    orbFollowing.isFired = false;
                    orbFollowing.Set(1, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.boss, 1, 1);

                    var interpolatorF = gameObjectF.AddComponent<BossOrbInterpolator>();
                    interpolatorF.Initialize(gameObjectF);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObjectF, spawned.OrbId);

                    break;
                case Orb.Shooty:
                    var gameObjectS = GameObject.Instantiate(MusicController.Instance.finalFightController.orbShooty);
                    gameObjectS.transform.position = new Vector3(bossPosition.x, bossPosition.y, bossPosition.z);
                    var orbShooty = gameObjectS.GetComponent<BossOrbShooty>();
                    orbShooty.isFired = false;
                    orbShooty.Set(MusicController.Instance.finalFightController.boss, MusicController.Instance.finalFightController.currentPhase, MusicController.Instance.finalFightController.currentPhase + 1, 1);

                    var interpolatorS = gameObjectS.AddComponent<BossOrbInterpolator>();
                    interpolatorS.Initialize(gameObjectS);
                    finalBossOrbManagerService.SetOrbTarget(spawned.Target, gameObjectS, spawned.OrbId);

                    break;
            }
        }


        private void OnReceivedFinalBossOrbsUpdate(IEnumerable<BossOrbModel> bossOrbs)
        {
            foreach (var bossOrb in bossOrbs)
            {
                var obj = finalBossOrbManagerService.GetOrbById(bossOrb.Id);
                if (obj == null)
                {
                    continue;
                }

                var interpolator = obj.GetComponent<BossOrbInterpolator>();
                if (interpolator == null)
                {
                    continue;
                }

                var snapshot = new BossOrbSnapshot
                {
                    Timestamp = Time.timeAsDouble,
                    Position = Quantizer.Dequantize(bossOrb.Position),
                };

                interpolator.AddSnapshot(snapshot);
            }
        }

        public void OnFinalBossOrbDestroyed(uint removed)
        {
            IGameNetworkMessage message = new FinalBossOrbDestroyed
            {
                OrbId = removed,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedFinalBossOrbDestroyed(FinalBossOrbDestroyed destroyed)
        {
            var orbObj = finalBossOrbManagerService.GetOrbById(destroyed.OrbId);
            if (orbObj != null)
            {
                finalBossOrbManagerService.RemoveOrbTarget(orbObj);
                GameObject.Destroy(orbObj);
            }
            else
            {
                logger.LogWarning($"Failed to destroy orb with id {destroyed.OrbId} as its not found");
            }
        }

        private void SkipTimelineEvents()
        {
            var summonerController = EnemyManager.Instance.summonerController;
            var events = summonerController?.timeline?.events;
            if (events != null)
            {
                summonerController.currentTimelineEvent = events.Count - 1;
            }
        }

        public void OnSwarmEvent(TimelineEvent currentEvent)
        {
            IGameNetworkMessage message = new StartedSwarmEvent
            {
                Duration = currentEvent.duration,
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSwarmEvent(StartedSwarmEvent startedSwarmEvent)
        {
            var timeline = new TimelineEvent
            {
                duration = startedSwarmEvent.Duration,
                enemies = new Il2CppSystem.Collections.Generic.List<EEnemy>(),
                eTimelineEvent = ETimelineEvent.ESwarm
            };
            EnemyManager.Instance.summonerController.EventSwarm(timeline);
        }

        private void OnReceivedGameOver(GameOver over)
        {
            udpClientService.GameOver();
            TransitionToState(GameEvent.GameOver);
        }

        public void OnPlayerDied()
        {
            var localPlayer = playerManagerService.GetLocalPlayer();

            if (localPlayer.Hp == 0)
            {
                return;
            }

            localPlayer.Hp = 0;
            playerManagerService.UpdatePlayer(localPlayer);
            GameManager.Instance.player.playerRenderer.gameObject.SetActive(false);

            var isHost = IsServerMode() ?? false;
            var playerId = localPlayer.ConnectionId;

            IGameNetworkMessage diedMessage = new PlayerDied
            {
                PlayerId = localPlayer.ConnectionId
            };

            if (!isHost)
            {
                udpClientService.SendToHost(diedMessage, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToAllClients(diedMessage, LiteNetLib.DeliveryMethod.ReliableOrdered);

                var allPlayersAliveIdWithout = playerManagerService.GetAllPlayersAlive().Where(p => p.ConnectionId != playerId).Select(p => p.ConnectionId).ToList();
                if (allPlayersAliveIdWithout.Count == 0)
                {
                    return;
                }

                var updated = enemyManagerService.ReTargetEnemies(playerId, allPlayersAliveIdWithout);

                IGameNetworkMessage message = new RetargetedEnemies
                {
                    Enemy_NewTargetids = updated
                };

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

                SpawnReviver(GameManager.Instance.player.transform.position, GameManager.Instance.player.playerRenderer.activeMaterials, localPlayer.ConnectionId);
            }
        }

        private void OnReceivedPlayerDied(PlayerDied died)
        {
            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                var diedPlayer = playerManagerService.GetPlayer(died.PlayerId);
                if (diedPlayer == null)
                {
                    logger.LogWarning("Died player not found in PlayerManagerService when processing OnReceivedPlayerDied.");
                    return;
                }

                diedPlayer.Hp = 0;
                playerManagerService.UpdatePlayer(diedPlayer);
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(died.PlayerId);
                if (netPlayer == null)
                {
                    logger.LogWarning("Died netplayer not found in PlayerManagerService when processing OnReceivedPlayerDied.");
                    return;
                }

                netPlayer.OnDied();

                IGameNetworkMessage diedMessage = new PlayerDied
                {
                    PlayerId = died.PlayerId
                };

                udpClientService.SendToAllClients(diedMessage, LiteNetLib.DeliveryMethod.ReliableOrdered);


                var allPlayersAliveIdWithout = playerManagerService.GetAllPlayersAlive().Where(p => p.ConnectionId != died.PlayerId).Select(p => p.ConnectionId).ToList();
                if (allPlayersAliveIdWithout.Count == 0)
                {
                    return;
                }

                var updated = enemyManagerService.ReTargetEnemies(died.PlayerId, allPlayersAliveIdWithout);

                IGameNetworkMessage message = new RetargetedEnemies
                {
                    Enemy_NewTargetids = updated
                };

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

                SpawnReviver(netPlayer.Model.transform.position, netPlayer.GetActiveMaterials(), diedPlayer.ConnectionId);
            }
            else
            {
                var diedNetPlayer = playerManagerService.GetNetPlayerByNetplayId(died.PlayerId);
                if (diedNetPlayer == null)
                {
                    return;
                }

                diedNetPlayer.OnDied();
            }
        }

        private void SpawnReviver(Vector3 position, Material[] materials, uint ownerConnectionId, uint reviverId = 0)
        {
            var desertGraves = EffectManager.Instance.desertGraves;
            Plugin.CAN_SEND_MESSAGES = false;
            var desertGraveInstance = GameObject.Instantiate(desertGraves[0], position, Quaternion.Euler(-90, 0, 0));
            Plugin.CAN_SEND_MESSAGES = true;
            var interactable = desertGraveInstance.GetComponent<InteractableDesertGrave>();
            var chargeFx = GameObject.Instantiate(interactable.chargeFx, desertGraveInstance.transform);
            var explodeFx = GameObject.Instantiate(interactable.explodeFx, desertGraveInstance.transform);

            var isHost = IsServerMode() ?? false;
            var netplayId = reviverId;

            if (isHost)
            {
                netplayId = spawnedObjectManagerService.AddSpawnedObject(desertGraveInstance);

                IGameNetworkMessage message = new SpawnedReviver
                {
                    Position = position.ToNumericsVector3(),
                    OwnerConnectionId = ownerConnectionId,
                    ReviverId = netplayId
                };

                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                spawnedObjectManagerService.SetSpawnedObject(netplayId, desertGraveInstance);
            }

            var reviver = desertGraveInstance.AddComponent<InteractableReviver>();
            reviver.Initialize(chargeFx, explodeFx, materials[0], netplayId, ownerConnectionId);


            GameObject.Destroy(interactable);

        }

        private void OnReceivedSpawnedReviver(SpawnedReviver reviver)
        {
            var player = playerManagerService.GetNetPlayerByNetplayId(reviver.OwnerConnectionId);
            if (player != null)
            {
                SpawnReviver(reviver.Position.ToUnityVector3(), player.GetActiveMaterials(), reviver.OwnerConnectionId, reviver.ReviverId);

            }
            else if (reviver.OwnerConnectionId == playerManagerService.GetLocalPlayer().ConnectionId)
            {
                SpawnReviver(reviver.Position.ToUnityVector3(), GameManager.Instance.player.playerRenderer.activeMaterials, reviver.OwnerConnectionId, reviver.ReviverId);
            }
            else
            {
                logger.LogWarning("Owner player not found in PlayerManagerService when processing OnReceivedSpawnedRviver.");
            }
        }

        private void OnReceivedRetargetedEnemies(RetargetedEnemies enemies)
        {
            var isServer = IsServerMode() ?? false;
            if (!isServer)
            {
                var playerId_rigidbody = playerManagerService.GetConnectionIdsAndRigidBodies();
                enemyManagerService.ApplyRetargetedEnemies(enemies.Enemy_NewTargetids, playerId_rigidbody);
            }
        }

        public void OnRunStarted(RunConfig runConfig)
        {
            TransitionToState(GameEvent.Loading);

            IGameNetworkMessage message = new RunStarted
            {
                MapData = (int)runConfig.mapData.eMap,
                StageData = runConfig.stageData.name,
                MapTierIndex = runConfig.mapTierIndex,
                MusicTrackIndex = runConfig.musicTrackIndex,
                ChallengeName = runConfig.challenge?.name ?? ""
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                PhysicsRate.UseHostRate();
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }
        private void OnReceivedRunStarted(RunStarted started)
        {
            var mapData = (Assets.Scripts._Data.MapsAndStages.EMap)started.MapData;
            var stageDataName = started.StageData;

            var map = DataManager.Instance.GetMap(mapData);
            var stageData = map.stages.FirstOrDefault(s => s.name == stageDataName);

            if (stageData == null)
            {
                logger.LogWarning($"Stage data {stageDataName} not found in map {mapData} when processing OnReceivedRunStarted.");
                return;
            }

            var runConfig = new RunConfig
            {
                mapData = map,
                stageData = stageData,
                mapTierIndex = started.MapTierIndex,
                musicTrackIndex = started.MusicTrackIndex,
            };

            ChallengeData currentChallenge = stageData.challenges.FirstOrDefault(c => c.name == started.ChallengeName);

            if (currentChallenge != null)
            {
                runConfig.challenge = currentChallenge;
            }

            logger.LogInfo($"Received RunStarted message. Starting new map {mapData} with stage {stageDataName} at index {runConfig.mapTierIndex} with challenge {started.ChallengeName}.");

            TransitionToState(GameEvent.Loading);

            Plugin.Instance.HideModal();
            MapController.StartNewMap(runConfig);
        }

        private void OnReceivedPlayerDisconnected(PlayerDisconnected disconnected)
        {
            var disconnectedPeer = playerManagerService.GetPlayer(disconnected.ConnectionId);
            if (disconnectedPeer == null)
            {
                logger.LogWarning("Disconnected player not found in PlayerManagerService when processing OnReceivedPlayerDisconnected.");
                return;
            }

            Plugin.StartNotification(
                ("MegabonkTogether", "PlayerDisconnected"),
                ("MegabonkTogether", "PlayerDisconnected_Description"),
                [disconnectedPeer.Name],
                AudioManager.Instance.uiAbort,
                item: EItem.BobDead
            );

            playerManagerService.Disconnect(disconnected.ConnectionId);
            projectileManagerService.RemoveProjectilesByOwnerId(disconnected.ConnectionId);

            var isHost = IsServerMode() ?? false;

            if (!isHost)
            {
                return;
            }

            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                return;
            }

            foreach (var (pickupId, pickup) in pickupManagerService.GetPickupsOwnedBy(disconnected.ConnectionId))
            {
                DynamicData.For(pickup).Data.Clear();
                HandleWantToStartFollowingPickup(playerManagerService.GetLocalPlayer().ConnectionId, pickupId);
            }

            if (IsSharedExperienceEnabled() && encounterService.IsClosable()) //Making sure to unblock people if somemone leave and we can close
            {
                IGameNetworkMessage closeMessage = new CloseEncounter
                {
                    HadWindow = encounterService.HadWindow
                };

                udpClientService.SendToAllClients(closeMessage, LiteNetLib.DeliveryMethod.ReliableOrdered);
                OnCloseEncounter(encounterService.HadWindow);
            }

            var allPlayersAliveIdWithout = playerManagerService.GetAllPlayersAlive().Where(p => p.ConnectionId != disconnected.ConnectionId).Select(p => p.ConnectionId).ToList();
            if (allPlayersAliveIdWithout.Count == 0)
            {
                return;
            }

            var updated = enemyManagerService.ReTargetEnemies(disconnected.ConnectionId, allPlayersAliveIdWithout);

            IGameNetworkMessage message = new RetargetedEnemies
            {
                Enemy_NewTargetids = updated
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        public void OnLightningStrike(Enemy enemy, int bounces, DamageContainer dc, float bounceRange, float bounceProcCoefficient)
        {
            var enemySpawned = enemyManagerService.GetEnemyByReference(enemy);
            if (enemySpawned.Value == null)
            {
                //logger.LogWarning("Enemy not found in EnemyManagerService when processing OnLightningStrike.");
                return;
            }

            var ownerId = trackerService.CurrentAttackerId ?? playerManagerService.GetLocalPlayer().ConnectionId;

            enemyHitBuffer.Add(new LightningStrike
            {
                EnemyId = enemySpawned.Key,
                Bounces = bounces,
                Damage = dc.damage,
                DamageEffect = (int)dc.damageEffect,
                DamageBlockedByArmor = dc.damageBlockedByArmor,
                DamageSource = dc.damageSource,
                DamageIsCrit = dc.crit,
                DamageProcCoefficient = dc.procCoefficient,
                DamageElement = (int)dc.element,
                DamageFlags = (int)dc.flags,
                DamageKnockback = dc.knockback,
                BounceRange = bounceRange,
                BounceProcCoefficient = bounceProcCoefficient,
                OwnerId = ownerId
            });
        }

        private void OnReceivedLightningStrike(LightningStrike lightningStrike)
        {
            var enemy = enemyManagerService.GetEnemyById(lightningStrike.EnemyId);
            if (enemy == null)
            {
                //logger.LogWarning("Enemy not found in EnemyManagerService when processing OnReceivedLightningStrike.");
                return;
            }

            var damageContainer = new DamageContainer(lightningStrike.DamageProcCoefficient, lightningStrike.DamageSource)
            {
                damage = lightningStrike.Damage,
                damageEffect = (EDamageEffect)lightningStrike.DamageEffect,
                damageBlockedByArmor = lightningStrike.DamageBlockedByArmor,
                crit = lightningStrike.DamageIsCrit,
                element = (EElement)lightningStrike.DamageElement,
                flags = (DcFlags)lightningStrike.DamageFlags,
                knockback = lightningStrike.DamageKnockback,
                damageSource = lightningStrike.DamageSource,
                procCoefficient = lightningStrike.DamageProcCoefficient
            };

            Plugin.CAN_SEND_MESSAGES = false;
            var previousAttacker = trackerService.SetAttacker(lightningStrike.OwnerId);

            try
            {
                WeaponUtility.LightningStrike(
                    enemy,
                    lightningStrike.Bounces,
                    damageContainer,
                    lightningStrike.BounceRange,
                    lightningStrike.BounceProcCoefficient
                );
            }
            finally
            {
                trackerService.RestoreAttacker(previousAttacker);
                Plugin.CAN_SEND_MESSAGES = true;
            }
        }

        public void OnTornadoesSpawned(int amount)
        {
            IGameNetworkMessage message = new TornadoesSpawned
            {
                Amount = amount
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedTornadoesSpawned(TornadoesSpawned spawned)
        {
            Plugin.Instance.CAN_SPAWN_TORNADOES = true;
            EffectManager.Instance.SpawnTornadoes(spawned.Amount);
            Plugin.Instance.CAN_SPAWN_TORNADOES = false;
        }

        private void OnReceivedTornadoesUpdate(IEnumerable<TornadoModel> tornadoes)
        {
            foreach (var tornado in tornadoes)
            {
                TornadoesHelper.Follow(tornado);
            }
        }

        private void OnReceivedBouldersUpdate(IEnumerable<BoulderModel> boulders)
        {
            foreach (var boulder in boulders)
            {
                BouldersHelper.SetTarget(boulder);
            }
        }

        public void OnStormStarted(DesertStorm desertStorm)
        {
            var stormOverAtTime = desertStorm.fadeOverTime;
            IGameNetworkMessage message = new StormStarted
            {
                StormOverAtTime = stormOverAtTime
            };
            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedStormStarted(StormStarted started)
        {
            Plugin.Instance.CAN_START_STOP_STORMS = true;
            var desertEvent = Plugin.Instance.GetMapEventsDesert();
            desertEvent.StartStorm();
            desertEvent.stormOverAtTime = started.StormOverAtTime;
            Plugin.Instance.CAN_START_STOP_STORMS = false;
        }

        public void OnStormStopped()
        {
            IGameNetworkMessage message = new StormStopped();
            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedStormStopped(StormStopped stopped)
        {
            Plugin.Instance.CAN_START_STOP_STORMS = true;
            Plugin.Instance.GetMapEventsDesert().StopStorm();
            Plugin.Instance.CAN_START_STOP_STORMS = false;
        }

        public void OnTumbleWeedSpawned(InteractableTumbleWeed tumbleWeed)
        {
            var netplayId = spawnedObjectManagerService.AddSpawnedObject(tumbleWeed.gameObject);

            IGameNetworkMessage message = new TumbleWeedSpawned
            {
                NetplayId = netplayId,
                Position = Quantizer.Quantize(tumbleWeed.transform.position),
                Velocity = Quantizer.Quantize(tumbleWeed.rb.velocity),
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            DynamicData.For(tumbleWeed).Set("netplayId", netplayId);
        }

        private void OnReceivedTumbleWeedSpawned(TumbleWeedSpawned spawned)
        {
            var tumbleWeedObj = GameObject.Instantiate(EffectManager.Instance.tumbleweed);
            var interactable = tumbleWeedObj.GetComponent<InteractableTumbleWeed>();
            spawnedObjectManagerService.SetSpawnedObject(spawned.NetplayId, tumbleWeedObj);
            interactable.transform.position = Quantizer.Dequantize(spawned.Position);
            interactable.rb.velocity = Quantizer.Dequantize(spawned.Velocity);

            spawnedObjectManagerService.RegisterTumbleWeedForInterpolation(spawned.NetplayId, tumbleWeedObj);
        }

        private void OnReceivedTumbleWeedsUpdate(IEnumerable<TumbleWeedModel> tumbles)
        {
            if (currentState < State.Started)
            {
                return;
            }

            if (tumbles == null || !tumbles.Any())
            {
                return;
            }

            var tumbleWeedSnapshots = new List<TumbleWeedSnapshot>();

            foreach (var model in tumbles)
            {

                var snapshot = new TumbleWeedSnapshot
                {
                    Timestamp = Time.timeAsDouble,
                    Position = Quantizer.Dequantize(model.Position),
                    Id = model.NetplayId
                };
                tumbleWeedSnapshots.Add(snapshot);
            }

            spawnedObjectManagerService.UpdateTumbleWeedSnapshots(tumbleWeedSnapshots);
        }

        public void OnTumbleWeedDespawned(InteractableTumbleWeed instance)
        {
            var netplayId = spawnedObjectManagerService.GetByReference(instance.gameObject);
            if (!netplayId.HasValue)
            {
                netplayId = DynamicData.For(instance).Get<uint?>("netplayId"); //Second attempt
                if (!netplayId.HasValue)
                {
                    logger.LogWarning("TumbleWeed not found in SpawnedObjectManagerService when processing OnTumbleWeedDespawned.");

                    return;
                }
            }

            spawnedObjectManagerService.RemoveSpawnedObject(netplayId.Value, instance.gameObject, false);

            IGameNetworkMessage message = new TumbleWeedDespawned
            {
                NetplayId = netplayId.Value
            };
            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedTumbleWeedDespawned(TumbleWeedDespawned despawned)
        {
            var tumbleWeedObj = spawnedObjectManagerService.GetSpawnedObject(despawned.NetplayId);
            if (tumbleWeedObj == null)
            {
                logger.LogWarning("TumbleWeed not found in SpawnedObjectManagerService when processing OnReceivedTumbleWeedDespawned.");
                return;
            }

            spawnedObjectManagerService.UnregisterTumbleWeedFromInterpolation(despawned.NetplayId);
            spawnedObjectManagerService.RemoveSpawnedObject(despawned.NetplayId, tumbleWeedObj);
        }

        public void OnInteractableFightEnemySpawned(InteractableCharacterFight instance)
        {
            var netplayId = spawnedObjectManagerService.GetByReferenceInChildren<InteractableCharacterFight>(instance.gameObject);

            if (!netplayId.HasValue)
            {
                logger.LogWarning("InteractableCharacterFight has no id when processing OnInteractableFightEnemySpawned.");
                return;
            }

            IGameNetworkMessage message = new InteractableCharacterFightEnemySpawned
            {
                NetplayId = netplayId.Value,
            };

            udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedInteractableFightEnemySpawned(InteractableCharacterFightEnemySpawned spawned)
        {
            var spawnedObj = spawnedObjectManagerService.GetSpawnedObject(spawned.NetplayId);
            if (spawnedObj == null)
            {
                logger.LogWarning("InteractableCharacterFight not found in SpawnedObjectManagerService when processing OnReceivedInteractableFightEnemySpawned.");
                return;
            }
            var interactable = spawnedObj.GetComponentInChildren<InteractableCharacterFight>();
            interactable.SpawnEnemy();
        }

        public void OnItemAdded(EItem item)
        {
            IGameNetworkMessage message = new ItemAdded
            {
                EItem = (int)item,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedItemAdded(ItemAdded added)
        {
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(added.OwnerId);
            if (netPlayer == null)
            {
                logger.LogWarning("NetPlayer not found in PlayerManagerService when processing OnReceivedItemAdded.");
                return;
            }

            var item = (EItem)added.EItem;
            Plugin.CAN_SEND_MESSAGES = false;
            netPlayer.AddItem(item);
            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnItemRemoved(EItem item)
        {
            IGameNetworkMessage message = new ItemRemoved
            {
                EItem = (int)item,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedItemRemoved(ItemRemoved removed)
        {
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(removed.OwnerId);
            if (netPlayer == null)
            {
                logger.LogWarning("NetPlayer not found in PlayerManagerService when processing OnReceivedItemRemoved.");
                return;
            }

            var item = (EItem)removed.EItem;
            Plugin.CAN_SEND_MESSAGES = false;
            netPlayer.RemoveItem(item);
            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnWeaponToggled(WeaponInventory instance, EWeapon eWeapon, bool enable)
        {
            IGameNetworkMessage message = new WeaponToggled
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                EWeapon = (int)eWeapon,
                Enabled = enable
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedWeaponToggled(WeaponToggled toggled)
        {
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(toggled.OwnerId);
            if (netPlayer == null)
            {
                logger.LogWarning("NetPlayer not found in PlayerManagerService when processing OnReceivedWeaponToggled.");
                return;
            }
            var weaponInventory = netPlayer.Inventory.weaponInventory;
            if (weaponInventory == null)
            {
                logger.LogWarning("WeaponInventory not found on NetPlayer when processing OnReceivedWeaponToggled.");
                return;
            }
            Plugin.CAN_SEND_MESSAGES = false;

            netPlayer.ToggleWeapon((EWeapon)toggled.EWeapon, toggled.Enabled);

            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnSpawnedObjectInCrypt(GameObject obj)
        {
            var exist = spawnedObjectManagerService.GetByReference(obj);
            if (exist.HasValue)
            {
                return; //already registered
            }

            var netplayId = spawnedObjectManagerService.AddSpawnedObject(obj);
            DynamicData.For(obj).Set("netplayId", netplayId);

            var isCryptLeave = obj == RsgController.Instance.rsgEnd.gameObject;

            IGameNetworkMessage message = new SpawnedObjectInCrypt
            {
                NetplayId = netplayId,
                Position = Quantizer.Quantize(obj.transform.position),
                IsCryptLeave = isCryptLeave
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedSpawnedObjectInCrypt(SpawnedObjectInCrypt crypt)
        {
            toUpdate.Add(crypt);
        }

        public void OnTimerStarted()
        {
            IGameNetworkMessage message = new TimerStarted
            {
                IsDungeonTimer = true,
                SenderId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedTimerStarted(TimerStarted started)
        {
            if (started.IsDungeonTimer)
            {
                Plugin.Instance.HasDungeonTimerStarted = true;
                GameManager.Instance.StartDungeonTimer();
            }
        }

        private void OnReceivedClockUpdate(ClockUpdate clock)
        {
            if (!HasNetplaySessionStarted() || clock.StageIndex != MapController.index || clock.IsCrypt != GameManager.Instance.isCrypt)
            {
                return;
            }

            MyTime.stageTimer = FollowClock(MyTime.stageTimer, clock.StageTimer);
            MyTime.runTimer = FollowClock(MyTime.runTimer, clock.RunTimer);
            MyTime.difficultyTimer = FollowClock(MyTime.difficultyTimer, clock.DifficultyTimer);
            MyTime.finalSwarmTimer = FollowClock(MyTime.finalSwarmTimer, clock.FinalSwarmTimer);
            MyTime.cryptTimer = FollowClock(MyTime.cryptTimer, clock.CryptTimer);
        }

        private static float FollowClock(float local, float host)
        {
            return Mathf.Abs(local - host) > MAX_CLOCK_GAP ? host : local;
        }

        public void OnHatChanged(EHat eHat)
        {
            IGameNetworkMessage message = new HatChanged
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                EHat = (int)eHat
            };

            var isServer = IsServerMode() ?? false;
            if (isServer)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedHatChanged(HatChanged changed)
        {
            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(changed.OwnerId);
            if (netPlayer == null)
            {
                logger.LogWarning("NetPlayer not found in PlayerManagerService when processing OnReceivedHatChanged.");
                return;
            }

            var hatData = DataManager.Instance.GetHat((EHat)changed.EHat);

            Plugin.CAN_SEND_MESSAGES = false;
            netPlayer.SetHat(hatData);
            Plugin.CAN_SEND_MESSAGES = true;
        }

        public void OnRespawn(uint ownerId, Vector3 position)
        {
            var netplayer = playerManagerService.GetNetPlayerByNetplayId(ownerId);
            if (netplayer != null)
            {
                netplayer.Respawn(position);
                var player = playerManagerService.GetPlayer(ownerId);
                player.Hp = player.MaxHp;
                playerManagerService.UpdatePlayer(player);
            }
            else
            {
                GameManager.Instance.player.transform.position = position;
                GameManager.Instance.player.inventory.playerHealth.hp = GameManager.Instance.player.inventory.playerHealth.maxHp;
                var localPlayer = playerManagerService.GetLocalPlayer();
                localPlayer.Hp = localPlayer.MaxHp;
                playerManagerService.UpdatePlayer(localPlayer);
                Plugin.Instance.CameraSwitcher.ResetToLocalPlayer();
                GameManager.Instance.player.playerRenderer.gameObject.SetActive(true);
            }

            IGameNetworkMessage message = new PlayerRespawned
            {
                OwnerId = ownerId,
                Position = Quantizer.Quantize(position)
            };

            udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }


        private void OnReceivedPlayerRespawned(PlayerRespawned respawned)
        {
            var netplayer = playerManagerService.GetNetPlayerByNetplayId(respawned.OwnerId);
            if (netplayer != null)
            {
                netplayer.Respawn(Quantizer.Dequantize(respawned.Position));
            }
            else
            {
                GameManager.Instance.player.transform.position = Quantizer.Dequantize(respawned.Position);
                GameManager.Instance.player.inventory.playerHealth.hp = GameManager.Instance.player.inventory.playerHealth.maxHp;

                var localPlayer = playerManagerService.GetLocalPlayer();
                localPlayer.Hp = localPlayer.MaxHp;
                playerManagerService.UpdatePlayer(localPlayer);

                Plugin.Instance.CameraSwitcher.ResetToLocalPlayer();

                GameManager.Instance.player.playerRenderer.gameObject.SetActive(true);
            }
        }

        public bool IsSharedExperienceEnabled()
        {
            var sharedExperienceEnabled = Plugin.Instance.Mode.EnabledSharedExperience;
            if (sharedExperienceEnabled.HasValue)
            {
                return sharedExperienceEnabled.Value;
            }

            return false;
        }

        public void PlayerXpAddXp(int amount)
        {
            IGameNetworkMessage message = new AddXp
            {
                Amount = amount,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);

            }
        }

        private void OnReceivedAddXp(AddXp xp)
        {
            var playerXp = GameManager.Instance.player.inventory.playerXp;
            playerXp.xp += xp.Amount;
            playerXp.AddXp(0);
        }

        public void RewardFinished(bool hadWindow = true)
        {
            hasReportedEncounter = true;

            IGameNetworkMessage message = new EncounterClosed
            {
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId,
                HadWindow = hadWindow,
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                encounterService.AddClosedEncounterForPlayer(playerManagerService.GetLocalPlayer().ConnectionId, hadWindow);

                if (encounterService.IsClosable())
                {
                    IGameNetworkMessage closeMessage = new CloseEncounter
                    {
                        HadWindow = encounterService.HadWindow
                    };

                    udpClientService.SendToAllClients(closeMessage, LiteNetLib.DeliveryMethod.ReliableOrdered);
                    OnCloseEncounter(encounterService.HadWindow);
                }
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        public void OnEncounterOpened()
        {
            if (!hasReportedEncounter)
            {
                return;
            }

            hasReportedEncounter = false;
            ScreenTextHelper.Clear();

            var localId = playerManagerService.GetLocalPlayer().ConnectionId;
            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                encounterService.RemoveClosedEncounterForPlayer(localId);
                return;
            }

            IGameNetworkMessage message = new EncounterReopened
            {
                OwnerId = localId
            };
            udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
        }

        private void OnReceivedCloseEncounter(CloseEncounter close)
        {
            if (close.HadWindow)
            {
                encounterService.Close();
            }

            OnCloseEncounter(close.HadWindow);
        }

        private void OnCloseEncounter(bool hadWindow)
        {
            hasReportedEncounter = false;

            var encounterWindows = UiManager.Instance.encounterWindows;
            if (encounterWindows.encounterInProgress && hadWindow)
            {
                encounterWindows.RewardFinished();
                return;
            }

            encounterService.ClearClosedEncounters();

            if (!encounterWindows.encounterInProgress)
            {
                MyTime.Unpause();
            }
        }

        public void OnChangeGold(int amount)
        {
            IGameNetworkMessage message = new GoldChanged
            {
                Amount = amount,
                OwnerId = playerManagerService.GetLocalPlayer().ConnectionId
            };

            var isHost = IsServerMode() ?? false;
            if (isHost)
            {
                udpClientService.SendToAllClients(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
            else
            {
                udpClientService.SendToHost(message, LiteNetLib.DeliveryMethod.ReliableOrdered);
            }
        }

        private void OnReceivedChangeGold(GoldChanged changed)
        {
            Plugin.CAN_SEND_MESSAGES = false;
            GameManager.Instance.player.inventory.ChangeGold(changed.Amount);
            Plugin.CAN_SEND_MESSAGES = true;
        }
    }
}
