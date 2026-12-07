using UnityEngine;
using Unity.Netcode;
using System.Collections;

/// <summary>
/// Lobby - waiting to ready up (players can shop/move freely, no damage).
/// Countdown - both players readied, 10s countdown before match starts.
/// InProgress - actual 1v1 match, first to winScore kills wins.
/// MatchOver - brief pause showing the winner before returning to Lobby.
/// Solo - single-player practice mode; see soloPracticing for whether
/// the player is actively practicing vs. still in the solo lobby.
/// </summary>
public enum MatchPhase { Lobby, Countdown, InProgress, MatchOver, Solo }

/// <summary>
/// Server-authoritative match state machine. Owns spawn point assignment,
/// ready-up/countdown flow, scoring, win detection, and resetting players
/// (position/health/buffs/hand) between rounds. All state lives in
/// NetworkVariables so every client can read it directly for their own UI.
/// </summary>
public class MatchManager : NetworkBehaviour
{
    public static MatchManager Singleton;

    public Transform lobbySpawnPoint;
    public Transform spawnPointA;
    public Transform spawnPointB;

    [Tooltip("Arena spawn points for 1v1 rounds (e.g. 4 spawns arranged as opposing pairs [0,1] and [2,3]). Falls back to spawnPointA/spawnPointB if fewer than 2 valid entries exist.")]
    public Transform[] arenaSpawnPoints;

    public float countdownDuration = 10f;
    [Tooltip("Seconds players are frozen (can't move, cast or melee) at the start of every multiplayer round.")]
    public float roundStartFreeze = 3f;
    public int winScore = 3;

    [Tooltip("Anyone who falls below this world height (off the edge of the map, into the void) is treated as killed.")]
    public float voidKillY = -20f;

    [Header("Zone Culling")]
    [Tooltip("Optional Lobby root (auto-resolved from Map/Lobby if unset). Renderers/Terrains/Lights/Animators are toggled off during combat without disabling GameObjects or Colliders.")]
    public GameObject lobbyZoneRoot;
    [Tooltip("Optional Arena root (auto-resolved from Map/TownPlazaArena if unset). Renderers/Terrains/Lights/Animators are toggled off while in the Lobby.")]
    public GameObject arenaZoneRoot;

    public NetworkVariable<MatchPhase> phase = new NetworkVariable<MatchPhase>(MatchPhase.Lobby);
    public NetworkVariable<bool> playerAReady = new NetworkVariable<bool>(false);
    public NetworkVariable<bool> playerBReady = new NetworkVariable<bool>(false);
    public NetworkVariable<int> scoreA = new NetworkVariable<int>(0);
    public NetworkVariable<int> scoreB = new NetworkVariable<int>(0);
    public NetworkVariable<float> countdownRemaining = new NetworkVariable<float>(0f);
    public NetworkVariable<bool> isSoloMode = new NetworkVariable<bool>(false);
    public NetworkVariable<bool> soloPracticing = new NetworkVariable<bool>(false);
    public NetworkVariable<int> winner = new NetworkVariable<int>(0); // 0 = none, 1 = A, 2 = B
    // Seconds left of the start-of-round freeze (0 when players can move).
    public NetworkVariable<float> roundFreezeRemaining = new NetworkVariable<float>(0f);

    // clientA/clientB are the server's own working copies of who occupies
    // each slot. clientAId/clientBId are the networked mirrors of the same
    // values, so every client can independently determine "am I A or B?"
    // (needed since clientA/clientB themselves are never synced).
    private ulong clientA = ulong.MaxValue;
    private ulong clientB = ulong.MaxValue;
    public NetworkVariable<ulong> clientAId = new NetworkVariable<ulong>(ulong.MaxValue);
    public NetworkVariable<ulong> clientBId = new NetworkVariable<ulong>(ulong.MaxValue);

    private Coroutine countdownRoutine;
    private Coroutine freezeRoutine;
    private int lastSpawnPairIndex = -1;
    private Transform lastSpawnA;
    private Transform lastSpawnB;

    private struct ZoneCache
    {
        public Renderer[] renderers;
        public Terrain[] terrains;
        public Light[] lights;
        public Animator[] animators;
    }

    private bool zoneCullingInitialized;
    private ZoneCache lobbyCache;
    private ZoneCache arenaCache;

    void Awake()
    {
        Singleton = this;
    }

    public override void OnNetworkSpawn()
    {
        // Phase-based zone culling runs on EVERY client (host + remote clients) so each
        // machine only renders the zone players are currently occupying.
        phase.OnValueChanged += OnPhaseChangedForCulling;
        soloPracticing.OnValueChanged += OnSoloPracticingChangedForCulling;
        ApplyZoneCulling();

        if (!IsServer) return;

        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

        // Catches the host's own connection, which happens before this
        // object spawns and would otherwise never fire OnClientConnected.
        foreach (var clientId in NetworkManager.Singleton.ConnectedClientsIds)
            OnClientConnected(clientId);
    }

    // Frees the disconnecting player's slot so a future connection can
    // claim it, and drops an in-progress match back to Lobby since a 1v1
    // can't continue with only one player.
    void OnClientDisconnected(ulong clientId)
    {
        if (clientId == clientA)
        {
            clientA = ulong.MaxValue;
            clientAId.Value = ulong.MaxValue;
            playerAReady.Value = false;
        }
        else if (clientId == clientB)
        {
            clientB = ulong.MaxValue;
            clientBId.Value = ulong.MaxValue;
            playerBReady.Value = false;
        }

        if (phase.Value == MatchPhase.InProgress || phase.Value == MatchPhase.Countdown)
            phase.Value = MatchPhase.Lobby;
    }

    // Assigns the first two connecting clients to slots A/B in order; any
    // further connection attempt while both slots are full is ignored.
    void OnClientConnected(ulong clientId)
    {
        if (clientA == ulong.MaxValue)
        {
            clientA = clientId;
            clientAId.Value = clientId;
        }
        else if (clientB == ulong.MaxValue && clientId != clientA)
        {
            clientB = clientId;
            clientBId.Value = clientId;
        }
        else
        {
            return;
        }

        TeleportPlayer(clientId, lobbySpawnPoint);

        Health h = GetHealthForClient(clientId);
        if (h != null) h.ResetHealth();
        ResetManaForClient(clientId);
    }

    public void EnterSoloMode()
    {
        if (!IsServer) return;
        isSoloMode.Value = true;
        soloPracticing.Value = false;
        phase.Value = MatchPhase.Solo;
    }

    // Used by Health/CardCountdown to gate damage and card drawing.
    public bool IsMatchInProgress()
    {
        if (isSoloMode.Value) return soloPracticing.Value;
        return phase.Value == MatchPhase.InProgress;
    }

    // True during the short countdown at the start of each multiplayer
    // round. PlayerMovement, SelectCard and MeleeAttack check this so
    // nobody can move, cast or melee until it reaches zero.
    public bool IsRoundFrozen()
    {
        return !isSoloMode.Value && phase.Value == MatchPhase.InProgress && roundFreezeRemaining.Value > 0f;
    }

    public static bool RoundFrozenNow()
    {
        return Singleton != null && Singleton.IsRoundFrozen();
    }

    void StartRoundFreeze()
    {
        if (freezeRoutine != null) StopCoroutine(freezeRoutine);
        if (roundStartFreeze <= 0f) { roundFreezeRemaining.Value = 0f; return; }
        freezeRoutine = StartCoroutine(RunRoundFreeze());
    }

    IEnumerator RunRoundFreeze()
    {
        roundFreezeRemaining.Value = roundStartFreeze;
        while (roundFreezeRemaining.Value > 0f && phase.Value == MatchPhase.InProgress)
        {
            roundFreezeRemaining.Value = Mathf.Max(0f, roundFreezeRemaining.Value - Time.deltaTime);
            yield return null;
        }
        roundFreezeRemaining.Value = 0f;
        freezeRoutine = null;
    }

    public bool IsClientReady(ulong clientId)
    {
        if (clientId == clientAId.Value) return playerAReady.Value;
        if (clientId == clientBId.Value) return playerBReady.Value;
        return false;
    }

    // Called by ReadyToggle (lobby HUD) or DeckBuilderUI (deck shop) when the
    // player presses the Ready key (R by default). Ready requests are
    // rejected (with a message back to the requester) unless their deck
    // is full, so both players always compete with an equal deck size.
    public void SetReady(ulong clientId, bool ready)
    {
        if (!IsServer) { SetReadyServerRpc(clientId, ready); return; }
        if (phase.Value != MatchPhase.Lobby && phase.Value != MatchPhase.Countdown && phase.Value != MatchPhase.Solo) return;

        if (ready && !HasFullDeck(clientId))
        {
            ClientRpcParams targetParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new ulong[] { clientId } }
            };
            ReadyRejectedClientRpc("Deck must be full to ready up", targetParams);
            return;
        }

        if (clientId == clientA) playerAReady.Value = ready;
        else if (clientId == clientB) playerBReady.Value = ready;

        if (isSoloMode.Value)
        {
            if (ready && playerAReady.Value)
            {
                StartSoloPractice();
            }
            else if (!ready && soloPracticing.Value)
            {
                // Un-readying mid-practice sends the player back to the
                // lobby, same cleanup as dying.
                EndSoloPractice();
            }
        }
        else
        {
            CheckBothReady();
        }
    }

    [ServerRpc(RequireOwnership = false)]
    void SetReadyServerRpc(ulong clientId, bool ready)
    {
        SetReady(clientId, ready);
    }

    [ClientRpc]
    void ReadyRejectedClientRpc(string message, ClientRpcParams rpcParams = default)
    {
        ReadyToggle.ShowRejectionMessage(message);
    }

    // Deck.deckList only exists on the owning client, so this checks the
    // synced Hand.deckSize instead of reading the deck directly.
    bool HasFullDeck(ulong clientId)
    {
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return false;
        if (client.PlayerObject == null) return false;

        Hand hand = client.PlayerObject.GetComponent<Hand>();
        if (hand == null || hand.deck == null) return false;

        return hand.deckSize.Value >= hand.deck.maxDeckSize;
    }

    // Solo has no countdown - readying up starts practice immediately.
    void StartSoloPractice()
    {
        soloPracticing.Value = true;
        RebuildDeckForClient(clientA);
        Transform soloSpawn = PickSoloSpawn();
        lastSpawnA = soloSpawn;
        TeleportPlayer(clientA, soloSpawn);
        Health h = GetHealthForClient(clientA);
        if (h != null) h.ResetHealth();
        ResetManaForClient(clientA);
    }

    /// <summary>
    /// Solo only: stops practice and sends the player back to the solo lobby
    /// with the same cleanup as dying (health, buffs, hand, mana), and
    /// un-readies them so they ready up again to start a new round.
    /// Used by the pause menu's "Return to Lobby" button. Does nothing in a
    /// multiplayer match.
    /// </summary>
    public void ReturnSoloToLobby()
    {
        if (!IsServer) { ReturnSoloToLobbyServerRpc(); return; }
        if (!isSoloMode.Value || phase.Value != MatchPhase.Solo) return;

        playerAReady.Value = false;
        if (soloPracticing.Value) EndSoloPractice();
    }

    [ServerRpc(RequireOwnership = false)]
    void ReturnSoloToLobbyServerRpc()
    {
        ReturnSoloToLobby();
    }

    // Shared solo cleanup: back to the lobby spawn with a fresh player.
    void EndSoloPractice()
    {
        soloPracticing.Value = false;
        TeleportPlayer(clientA, lobbySpawnPoint);
        Health h = GetHealthForClient(clientA);
        if (h != null) { h.ResetHealth(); h.ClearBuffs(); }
        ClearHandForClient(clientA);
        ResetManaForClient(clientA);
    }

    void CheckBothReady()
    {
        if (clientA == ulong.MaxValue || clientB == ulong.MaxValue) return;
        if (playerAReady.Value && playerBReady.Value && countdownRoutine == null)
            countdownRoutine = StartCoroutine(RunCountdown());
    }

    // Ticks the countdown down each frame; aborts back to Lobby if either
    // player un-readies before it completes.
    IEnumerator RunCountdown()
    {
        phase.Value = MatchPhase.Countdown;
        countdownRemaining.Value = countdownDuration;

        while (countdownRemaining.Value > 0)
        {
            if (!playerAReady.Value || !playerBReady.Value)
            {
                phase.Value = MatchPhase.Lobby;
                countdownRoutine = null;
                yield break;
            }
            countdownRemaining.Value -= Time.deltaTime;
            yield return null;
        }

        StartMatch();
        countdownRoutine = null;
    }

    void StartMatch()
    {
        scoreA.Value = 0;
        scoreB.Value = 0;
        winner.Value = 0;
        phase.Value = MatchPhase.InProgress;
        RebuildDeckForClient(clientA);
        RebuildDeckForClient(clientB);
        ResetPositionsAndHealth();
    }

    void RebuildDeckForClient(ulong clientId)
    {
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return;
        if (client.PlayerObject == null) return;

        Hand hand = client.PlayerObject.GetComponent<Hand>();
        if (hand == null || hand.deck == null) return;

        hand.deck.RequestRebuild();
    }

    // Called by Health when a player's health hits zero. Solo deaths just
    // send the player back to the lobby with no scoring; real matches
    // credit the attacker and check for a win.
    public void ReportKill(ulong attackerId, ulong victimId)
    {
        if (!IsServer) return;

        if (phase.Value == MatchPhase.Solo)
        {
            soloPracticing.Value = false;
            TeleportPlayer(victimId, lobbySpawnPoint);
            Health h = GetHealthForClient(victimId);
            if (h != null) { h.ResetHealth(); h.ClearBuffs(); }
            ClearHandForClient(victimId);
            ResetManaForClient(victimId);
            return;
        }

        if (phase.Value != MatchPhase.InProgress) return;

        if (attackerId == clientA) scoreA.Value++;
        else if (attackerId == clientB) scoreB.Value++;

        if (scoreA.Value >= winScore || scoreB.Value >= winScore)
        {
            winner.Value = scoreA.Value >= winScore ? 1 : 2;
            phase.Value = MatchPhase.MatchOver;
            StartCoroutine(ReturnToLobbyAfterDelay(4f));
        }
        else
        {
            ResetPositionsAndHealth();
        }
    }

    // Called by Health (server-side) when a player falls below voidKillY.
    // In a live duel it counts as a death credited to the opponent, so
    // jumping off the map can't be used to dodge losing a round; in solo
    // practice it's the same as dying. Anywhere else (lobby, countdown,
    // winner screen) it just puts the player back on solid ground.
    public void ReportVoidFall(ulong victimId)
    {
        if (!IsServer) return;

        bool inSlot = victimId == clientA || victimId == clientB;
        if (inSlot && IsMatchInProgress())
        {
            ulong opponent = victimId == clientA ? clientB : clientA;
            ReportKill(opponent, victimId);

            // ReportKill only repositions players when the round resets, so
            // a match-winning fall would leave the victim falling through
            // the winner screen - park them on their spawn until everyone
            // returns to the lobby.
            if (phase.Value == MatchPhase.MatchOver)
            {
                Transform parkPoint = victimId == clientA
                    ? (lastSpawnA != null ? lastSpawnA : PickSoloSpawn())
                    : (lastSpawnB != null ? lastSpawnB : PickSoloSpawn());
                TeleportPlayer(victimId, parkPoint);
            }
            return;
        }

        TeleportPlayer(victimId, lobbySpawnPoint);
    }

    // Shows the winner for a few seconds, then resets both players and
    // returns everyone to the lobby to ready up again.
    IEnumerator ReturnToLobbyAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        playerAReady.Value = false;
        playerBReady.Value = false;
        winner.Value = 0;
        phase.Value = MatchPhase.Lobby;

        TeleportPlayer(clientA, lobbySpawnPoint);
        TeleportPlayer(clientB, lobbySpawnPoint);

        Health ha = GetHealthForClient(clientA);
        if (ha != null) { ha.ResetHealth(); ha.ClearBuffs(); }

        Health hb = GetHealthForClient(clientB);
        if (hb != null) { hb.ResetHealth(); hb.ClearBuffs(); }

        ClearHandForClient(clientA);
        ClearHandForClient(clientB);
        ResetManaForClient(clientA);
        ResetManaForClient(clientB);
    }

    // Shared between "match just started" and "someone just got a kill" -
    // teleports both players to a fair opposing spawn pair and resets
    // health/buffs/hand/mana for a clean start to the round.
    void ResetPositionsAndHealth()
    {
        PickDuelSpawnPair(out Transform targetA, out Transform targetB);
        lastSpawnA = targetA;
        lastSpawnB = targetB;

        TeleportPlayer(clientA, targetA);
        TeleportPlayer(clientB, targetB);

        Health ha = GetHealthForClient(clientA);
        if (ha != null) { ha.ResetHealth(); ha.ClearBuffs(); }

        Health hb = GetHealthForClient(clientB);
        if (hb != null) { hb.ResetHealth(); hb.ClearBuffs(); }

        ClearHandForClient(clientA);
        ClearHandForClient(clientB);
        ResetManaForClient(clientA);
        ResetManaForClient(clientB);

        if (phase.Value == MatchPhase.InProgress) StartRoundFreeze();
    }

    // Collects valid non-null entries from arenaSpawnPoints; returns false if fewer than 2 exist.
    int CollectValidArenaSpawns(Transform[] buffer)
    {
        if (arenaSpawnPoints == null) return 0;
        int count = 0;
        for (int i = 0; i < arenaSpawnPoints.Length && count < buffer.Length; i++)
        {
            if (arenaSpawnPoints[i] != null)
                buffer[count++] = arenaSpawnPoints[i];
        }
        return count;
    }

    // Chooses a fair, varied opposing pair of spawns for clientA and clientB.
    // Assumes arenaSpawnPoints are grouped as opposing pairs ([0,1], [2,3], ...);
    // falls back cleanly to spawnPointA/spawnPointB when fewer than 2 entries exist.
    void PickDuelSpawnPair(out Transform targetA, out Transform targetB)
    {
        int capacity = arenaSpawnPoints != null ? arenaSpawnPoints.Length : 0;
        if (capacity >= 2)
        {
            Transform[] valid = new Transform[capacity];
            int count = CollectValidArenaSpawns(valid);
            if (count >= 2)
            {
                Transform p0;
                Transform p1;

                if (count >= 4)
                {
                    int pairCount = count / 2;
                    int pairIdx = Random.Range(0, pairCount);
                    // Prefer alternating pairs across consecutive rounds so all spawns see play.
                    if (pairCount > 1 && pairIdx == lastSpawnPairIndex && Random.value < 0.75f)
                        pairIdx = (pairIdx + Random.Range(1, pairCount)) % pairCount;

                    lastSpawnPairIndex = pairIdx;
                    p0 = valid[pairIdx * 2];
                    p1 = valid[pairIdx * 2 + 1];
                }
                else if (count == 3)
                {
                    int i0 = Random.Range(0, count);
                    int i1 = (i0 + Random.Range(1, count)) % count;
                    p0 = valid[i0];
                    p1 = valid[i1];
                }
                else
                {
                    p0 = valid[0];
                    p1 = valid[1];
                }

                if (Random.value < 0.5f)
                {
                    targetA = p0;
                    targetB = p1;
                }
                else
                {
                    targetA = p1;
                    targetB = p0;
                }
                return;
            }
        }

        targetA = spawnPointA != null ? spawnPointA : spawnPointB;
        targetB = spawnPointB != null ? spawnPointB : spawnPointA;
    }

    // Picks a valid arena spawn for solo practice (or MatchOver fallback).
    Transform PickSoloSpawn()
    {
        int capacity = arenaSpawnPoints != null ? arenaSpawnPoints.Length : 0;
        if (capacity > 0)
        {
            Transform[] valid = new Transform[capacity];
            int count = CollectValidArenaSpawns(valid);
            if (count > 0)
                return valid[Random.Range(0, count)];
        }

        return spawnPointA != null ? spawnPointA : spawnPointB;
    }

    void ClearHandForClient(ulong clientId)
    {
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return;
        if (client.PlayerObject == null) return;

        PlayerHand playerHand = client.PlayerObject.GetComponent<PlayerHand>();
        if (playerHand == null) return;

        // PlayerHand.hand[] only exists on the owning client - ClearHand()
        // routes this through a ClientRpc rather than touching it directly.
        playerHand.ClearHand();
    }

    void ResetManaForClient(ulong clientId)
    {
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return;
        if (client.PlayerObject == null) return;

        PlayerMana mana = client.PlayerObject.GetComponent<PlayerMana>();
        if (mana == null) return;

        // Mana is written by the owning client (see PlayerMana), so this
        // routes through a ClientRpc rather than setting it directly.
        mana.ResetMana();
    }

    void TeleportPlayer(ulong clientId, Transform point)
    {
        if (point == null) return;
        Health h = GetHealthForClient(clientId);
        if (h != null) h.TeleportTo(point.position);
    }

    Health GetHealthForClient(ulong clientId)
    {
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return null;
        if (client.PlayerObject == null) return null;
        return client.PlayerObject.GetComponent<Health>();
    }

    void OnPhaseChangedForCulling(MatchPhase previous, MatchPhase current)
    {
        ApplyZoneCulling();
    }

    void OnSoloPracticingChangedForCulling(bool previous, bool current)
    {
        ApplyZoneCulling();
    }

    void EnsureZoneCaches()
    {
        if (zoneCullingInitialized) return;
        zoneCullingInitialized = true;

        if (lobbyZoneRoot == null || arenaZoneRoot == null)
        {
            GameObject mapRoot = GameObject.Find("Map");
            if (mapRoot != null)
            {
                if (lobbyZoneRoot == null)
                {
                    Transform t = mapRoot.transform.Find("Lobby");
                    if (t != null) lobbyZoneRoot = t.gameObject;
                }
                if (arenaZoneRoot == null)
                {
                    Transform t = mapRoot.transform.Find("TownPlazaArena");
                    if (t != null) arenaZoneRoot = t.gameObject;
                }
            }
            if (lobbyZoneRoot == null) lobbyZoneRoot = GameObject.Find("Lobby");
            if (arenaZoneRoot == null) arenaZoneRoot = GameObject.Find("TownPlazaArena");
        }

        if (lobbyZoneRoot != null && arenaZoneRoot != null)
        {
            lobbyCache = BuildZoneCache(lobbyZoneRoot);
            arenaCache = BuildZoneCache(arenaZoneRoot);
        }
    }

    static ZoneCache BuildZoneCache(GameObject root)
    {
        // Only capture components that are initially enabled so intentionally disabled
        // objects are never accidentally enabled on zone toggle.
        Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(false);
        Terrain[] allTerrains = root.GetComponentsInChildren<Terrain>(false);
        Light[] allLights = root.GetComponentsInChildren<Light>(false);
        Animator[] allAnimators = root.GetComponentsInChildren<Animator>(false);

        return new ZoneCache
        {
            renderers = FilterEnabled(allRenderers),
            terrains = FilterEnabled(allTerrains),
            lights = FilterEnabled(allLights),
            animators = FilterEnabled(allAnimators)
        };
    }

    static T[] FilterEnabled<T>(T[] source) where T : Behaviour
    {
        int count = 0;
        for (int i = 0; i < source.Length; i++)
            if (source[i] != null && source[i].enabled) count++;

        T[] result = new T[count];
        int idx = 0;
        for (int i = 0; i < source.Length; i++)
            if (source[i] != null && source[i].enabled) result[idx++] = source[i];
        return result;
    }

    static Renderer[] FilterEnabled(Renderer[] source)
    {
        int count = 0;
        for (int i = 0; i < source.Length; i++)
            if (source[i] != null && source[i].enabled) count++;

        Renderer[] result = new Renderer[count];
        int idx = 0;
        for (int i = 0; i < source.Length; i++)
            if (source[i] != null && source[i].enabled) result[idx++] = source[i];
        return result;
    }

    static void SetZoneVisible(in ZoneCache cache, bool visible)
    {
        if (cache.renderers != null)
        {
            for (int i = 0; i < cache.renderers.Length; i++)
                if (cache.renderers[i] != null) cache.renderers[i].enabled = visible;
        }
        if (cache.terrains != null)
        {
            for (int i = 0; i < cache.terrains.Length; i++)
            {
                if (cache.terrains[i] != null)
                {
                    cache.terrains[i].enabled = visible;
                    cache.terrains[i].drawTreesAndFoliage = visible;
                }
            }
        }
        if (cache.lights != null)
        {
            for (int i = 0; i < cache.lights.Length; i++)
                if (cache.lights[i] != null) cache.lights[i].enabled = visible;
        }
        if (cache.animators != null)
        {
            for (int i = 0; i < cache.animators.Length; i++)
                if (cache.animators[i] != null) cache.animators[i].enabled = visible;
        }
    }

    void ApplyZoneCulling()
    {
        EnsureZoneCaches();

        // Only cull when BOTH zones exist so standalone test scenes never hide the only map.
        if (lobbyZoneRoot == null || arenaZoneRoot == null) return;

        bool inArena = phase.Value == MatchPhase.InProgress
                    || phase.Value == MatchPhase.MatchOver
                    || (phase.Value == MatchPhase.Solo && soloPracticing.Value);

        SetZoneVisible(in lobbyCache, !inArena);
        SetZoneVisible(in arenaCache, inArena);
    }

    // Unsubscribe from NetworkManager events on despawn so a destroyed
    // MatchManager can't have a stale callback fire later (this caused a
    // UI glitch on the host's return to the main menu before it was added).
    public override void OnNetworkDespawn()
    {
        phase.OnValueChanged -= OnPhaseChangedForCulling;
        soloPracticing.OnValueChanged -= OnSoloPracticingChangedForCulling;

        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }

    void OnDestroy()
    {
        if (Singleton == this) Singleton = null;
    }
}