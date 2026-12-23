using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using PawPaw.Architecture.Dependency;
using PawPaw.Debug.Multiplayer;
using PawPaw.Game.Services.GameState;
using PawPaw.Game.Services.Network.Modules.Connection.Data;
using PawPaw.Game.Services.Network.Modules.Lobby;
using PawPaw.Game.Services.Network.Modules.Session;
using PawPaw.Game.Services.Platform;
using Unity.Netcode;

namespace CoopLocal;

// Starts the co-op game over a direct connection on this PC, using the developers' multiplayer
// test tool (FastStart):
//  - host  : loads the world selected in the menu (or the last played world on automatic start),
//             opens the game, then signals the other window;
//  - client: waits until the other window has opened a game, then joins it.
public static class Session
{
    private enum Step { Idle, WaitMenu, LoadingWorld, Started, LoadingMap, Done }
    public enum JoinState { Idle, WaitingHost, Connecting, Connected, Failed }

    private const float MenuDelay = 15f;          // automatic start: lets the menu finish loading
    private const float WorldLoadTimeout = 20f;
    private const float WaitHostAuto = 180f;      // automatic start: the host needs ~30 s
    private const float WaitHostMenu = 120f;
    private const float ConnectTimeout = 20f;
    private const int MaxTries = 3;
    private const int Player2Index = 2;           // player 2's character is saved under "0002" in the world

    // Signals visible to the other window (same Windows session).
    private const string HostReadySignal = "Local\\PaoPaoCoopLocalGameOpen";

    private static Step _step = Step.Idle;
    private static float _t;
    private static float _stepT;
    private static UniTask _worldTask;
    private static IGameStateLoader _loader;
    private static EventWaitHandle _readySignal;

    private static bool _autoStarted;
    private static int _tries;
    private static float _joinT;

    public static JoinState Join { get; private set; } = JoinState.Idle;
    public static string Error { get; private set; } = ""; // last error to show the player (empty = none)
    public static bool HostBusy => _step != Step.Idle && _step != Step.Done;

    private static BepInEx.Logging.ManualLogSource Log => Plugin.Instance.Log;

    public static void Tick(float dt)
    {
        _t += dt;
        _stepT += dt;
        _joinT += dt;
        try
        {
            if (Role.AutoStart && _t < 1f) return;
            if (Role.AutoStart && !_autoStarted)
            {
                _autoStarted = true; // once: afterwards, the players use the menu
                if (Role.Current == CoopRole.Host) Go(Step.WaitMenu);
                else StartJoin(WaitHostAuto);
            }
            TickHost();
            TickClient();
        }
        catch (Exception e)
        {
            Log.LogError("Session: " + e);
            Fail("Erreur inattendue : " + e.Message, "Unexpected error: " + e.Message);
            _step = Step.Done;
        }
    }

    public static void ClearError() => Error = "";

    private static void Fail(string fr, string en) { Error = LocalMenu.T(fr, en); Log.LogError(en); }

    private static void Go(Step s) { _step = s; _stepT = 0f; }

    private static bool TimedOut(float limit, string whatFr, string whatEn)
    {
        if (_stepT < limit) return false;
        Fail($"HOTE : abandon, {whatFr} (etape {_step}).", $"HOST: giving up, {whatEn} (step {_step}).");
        Go(Step.Done);
        return true;
    }

    // ---------------------------------------------------------------- host

    // Called by the menu (Local co-op > Host) once the world is selected or created.
    public static bool HostWorld(string worldId, string worldName)
    {
        if (HostBusy || Join == JoinState.Connecting || Join == JoinState.Connected) return false;
        Role.Current = CoopRole.Host;
        Join = JoinState.Idle;
        FastStart.ResolveDependencies();
        var wsm = FastStart._worldStateManager;
        if (wsm == null || FastStart._connectionModule == null) { Fail("HOTE : le jeu n'est pas pret, reessaie dans quelques secondes.", "HOST: the game is not ready, try again in a few seconds."); return false; }
        string file = WorldFile(worldId), account = AccountPayload().PlatformUserId;
        var status = HostCharacter.Check(HostCharacter.Read(file), account);
        if (status == HostCharacter.Status.Ask && !Settings.IsCharacterChosen(worldId))
        {
            LocalMenu.AskCharacter(useOld =>
            {
                if (useOld && !UseOldCharacter(file, account)) return;
                Settings.SetCharacterChosen(worldId);
                LoadWorld(worldId, worldName);
            });
            return true;
        }
        if (status == HostCharacter.Status.MoveOld && !UseOldCharacter(file, account)) return false;
        LoadWorld(worldId, worldName);
        return true;
    }

    private static void LoadWorld(string worldId, string worldName)
    {
        Log.LogInfo($"HOST: loading world '{worldName}' ({worldId})");
        _worldTask = FastStart._worldStateManager.SetCurrentWorld(worldId);
        Go(Step.LoadingWorld);
    }

    // ---------------------------------------------------------------- host's character

    // Name and account of this player, exactly as in the solo mode.
    private static ConnectionPayload AccountPayload() => FastStart._networkService.GetModule<NetworkLobbyModule>().GetPayload();

    private static string WorldFile(string worldId) =>
        Path.Combine(UnityEngine.Application.persistentDataPath, "Data", "Worlds", worldId + ".data");

    // Gives the progress made in local co-op before 0.4.0 to the player's account (see HostCharacter).
    private static bool UseOldCharacter(string file, string account)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaoPaoLocalCoop", "backups");
            string backup = HostCharacter.SwapFile(file, account, folder);
            Log.LogInfo("HOST: co-op progress from an older version moved to the player's account. Original world: " + backup);
            return true;
        }
        catch (Exception e)
        {
            // Loading the world anyway would show an empty character.
            Log.LogError("HOST: " + e);
            Fail("HOTE : la progression de ce monde n'a pas pu être récupérée. " + e.Message, "HOST: this world's progress could not be recovered. " + e.Message);
            return false;
        }
    }

    private static void TickHost()
    {
        switch (_step)
        {
            case Step.WaitMenu:
                if (_t < MenuDelay) return;
                FastStart.ResolveDependencies();
                var wsm = FastStart._worldStateManager;
                if (wsm == null || FastStart._connectionModule == null) { _t = MenuDelay - 2f; return; }
                // Read the last played world directly from the save data:
                // the "Nullable" version of WorldStateManager.LastPlayedWorld is mistranslated by
                // the IL2CPP layer (fields are shifted: we received the name instead of the id).
                var world = wsm._worldCollectionData?.LastPlayedWorld;
                if (world == null || string.IsNullOrEmpty(world.WorldId))
                {
                    Log.LogWarning("HOST: no played world found, using the developers' test world.");
                    FastStart.StartServer();
                    _readySignal ??= new EventWaitHandle(false, EventResetMode.ManualReset, HostReadySignal);
                    Go(Step.Done);
                    return;
                }
                string file = WorldFile(world.WorldId), account = AccountPayload().PlatformUserId;
                var status = HostCharacter.Check(HostCharacter.Read(file), account);
                if (status == HostCharacter.Status.MoveOld && !UseOldCharacter(file, account)) { Go(Step.Done); return; }
                if (status == HostCharacter.Status.Ask && !Settings.IsCharacterChosen(world.WorldId))
                    Log.LogWarning("HOST: this world has a solo and an older co-op character: using the solo one. Host it from the menu to choose.");
                LoadWorld(world.WorldId, world.WorldName);
                return;

            case Step.LoadingWorld:
                bool loaded = _worldTask.Status != UniTaskStatus.Pending;
                if (!loaded && _stepT < WorldLoadTimeout) return;
                Log.LogInfo($"HOST: world ready (state={_worldTask.Status}), opening the local co-op game");
                FastStart.SetupConnectionData(0); // connection on this PC, but as the test player "0000"...
                var me = AccountPayload();        // ...replaced by the player's account, which owns the solo progress
                NetworkManager.Singleton.NetworkConfig.ConnectionData = ConnectionPayload.Serialize(me);
                Log.LogInfo($"HOST: playing as '{me.Nickname}' (account {(string.IsNullOrEmpty(me.PlatformUserId) ? "missing" : "found")})");
                FastStart._connectionModule.StartHost();
                Go(Step.Started);
                return;

            case Step.Started:
                var nm = NetworkManager.Singleton;
                var session = nm != null && nm.IsHost ? UnityEngine.Object.FindObjectOfType<NetworkSessionInstance>() : null;
                if (session == null || !session.IsSpawned) { TimedOut(20f, "la partie ne s'est pas ouverte", "the game did not open"); return; }
                // Loads the map, then creates the characters. The map must not be loaded separately: the
                // game would wait for a second loading forever, and "Quit to menu" would no longer work.
                Log.LogInfo("HOST: game open, starting the session (map and characters)");
                session.StartGame();
                Go(Step.LoadingMap);
                return;

            case Step.LoadingMap:
                var started = UnityEngine.Object.FindObjectOfType<NetworkSessionInstance>();
                _loader ??= Container.Resolve<IGameStateLoader>();
                if (started == null || !started.IsGameStarted || _loader.CurrentState != GameStateType.Gameplay || !_loader.Ready) { TimedOut(90f, "la carte ne se charge pas", "the map does not load"); return; }
                // Everything is ready: notify the other window.
                _readySignal ??= new EventWaitHandle(false, EventResetMode.ManualReset, HostReadySignal);
                Log.LogInfo("HOST: map loaded, player 2 can join");
                Go(Step.Done);
                return;

            case Step.Done:
                var net = NetworkManager.Singleton;
                if (_readySignal == null || (net != null && net.IsHost)) return;
                // Back to the menu: stop telling the other window that a game is open, and allow hosting again.
                _readySignal.Dispose();
                _readySignal = null;
                Role.Current = CoopRole.None;
                Log.LogInfo("HOST: game closed");
                return;
        }
    }

    // ---------------------------------------------------------------- client

    public static bool HostAvailable()
    {
        if (!EventWaitHandle.TryOpenExisting(HostReadySignal, out var h)) return false;
        h.Dispose();
        return true;
    }

    // Called by the menu (Local co-op > Join), or on automatic start.
    public static void StartJoin(float waitHost = WaitHostMenu)
    {
        if (HostBusy) return;
        Role.Current = CoopRole.Client;
        _tries = 0;
        _joinT = 0f;
        _waitHost = waitHost;
        Join = JoinState.WaitingHost;
        Log.LogInfo(HostAvailable() ? "CLIENT: local game found" : "CLIENT: waiting for a local game...");
    }

    public static void CancelJoin()
    {
        if (Join != JoinState.WaitingHost && Join != JoinState.Connecting) return;
        Join = JoinState.Idle;
        Role.Current = CoopRole.None;
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsClient && !nm.IsConnectedClient) nm.Shutdown();
        Log.LogInfo("CLIENT: search cancelled");
    }

    private static float _waitHost = WaitHostMenu;

    private static void TickClient()
    {
        var nm = NetworkManager.Singleton;
        switch (Join)
        {
            case JoinState.WaitingHost:
                if (HostAvailable()) { Connect(); return; }
                if (_joinT > _waitHost)
                {
                    Join = JoinState.Failed;
                    Fail("CLIENT : aucune partie locale trouvee.", "CLIENT: no local game found.");
                }
                return;

            case JoinState.Connecting:
                if (nm != null && nm.IsConnectedClient)
                {
                    Log.LogInfo("CLIENT: connected to the host!");
                    Join = JoinState.Connected;
                    return;
                }
                if (_joinT < ConnectTimeout) return;
                if (nm != null && (nm.IsClient || nm.ShutdownInProgress))
                {
                    if (_joinT < ConnectTimeout * 2) return; // attempt still in progress
                    nm.Shutdown();
                    return;
                }
                if (_tries >= MaxTries)
                {
                    Join = JoinState.Failed;
                    Fail("CLIENT : impossible de rejoindre la partie locale.", "CLIENT: could not join the local game.");
                    return;
                }
                Connect();
                return;

            case JoinState.Connected:
                if (nm != null && nm.IsConnectedClient) return;
                // Back to the menu (left the game, or the host closed it): the player can join or host again.
                Log.LogInfo($"CLIENT: no longer connected (reason given by the game: '{nm?.DisconnectReason}')");
                Join = JoinState.Idle;
                Role.Current = CoopRole.None;
                return;
        }
    }

    private static void Connect()
    {
        _tries++;
        _joinT = 0f;
        Join = JoinState.Connecting;
        FastStart.ResolveDependencies();
        PlatformDebug.UserIdOverride = "local-coop-player-2";
        Log.LogInfo($"CLIENT: connection attempt {_tries}/{MaxTries}");
        FastStart.ClientIndex = Player2Index; // the game's tool adds 1 on each attempt, and a new number means a new character
        FastStart.StartClient();
    }
}
