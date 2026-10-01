using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using static System.Collections.Specialized.BitVector32;

namespace SLUMBER_PARTY.LobbyUtils
{
    public class TestSessionManager : MonoBehaviour
    {
        public static TestSessionManager Instance { get; private set; }

        public event Action OnSessionUpdated;
        public event Action OnSessionsListUpdated;

        [SerializeField] private bool isRefreshing;
        bool hasStartedClient = false;
        public IList<ISessionInfo> availableSessions { get; private set; } = new List<ISessionInfo>(); 
        [SerializeField] private ISession hostSession;
        [SerializeField] private ISession joinedSession;
        [SerializeField] private float heartbeatTimer;
        [SerializeField] private float lobbyUpdateTimer;
        [SerializeField] private string playerName;
        public string currentSessionCode { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        #region SIGN IN
        private async void Start()
        {
            var options = new InitializationOptions();
            playerName = "Player" + UnityEngine.Random.Range(10, 99);

            options.SetProfile(playerName);

            await UnityServices.InitializeAsync();

            AuthenticationService.Instance.SignedIn += () =>
            {
                Debug.Log($"Profile {playerName} Signed in with ID: {AuthenticationService.Instance.PlayerId}");
            };

            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            await AuthenticationService.Instance.UpdatePlayerNameAsync(playerName);
        }

        private string GetVirtualPlayerName()
        {
            // Default for the main editor instance
            string name = "PrimaryPlayer";

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                // MPPM uses "-name" for the instance identifier
                if (args[i] == "-myProfile" && i + 1 < args.Length)
                {
                    name = args[i + 1];
                    break;
                }
            }
            return name;
        }
        #endregion SIGN IN

        private void Update()
        {

        }

        private async void HandleLobbyHeartbeat()
        {
            if (hostSession != null)
            {
                heartbeatTimer -= Time.deltaTime;
                if (heartbeatTimer <= 0f)
                {
                    float heartbeatTimerMax = 3f;
                    heartbeatTimer = heartbeatTimerMax;

                    await LobbyService.Instance.SendHeartbeatPingAsync(hostSession.Id);
                }
            }
        }

        private async void HandleLobbyPollForUpdates()
        {
            //if (joinedSession == null) return;
            //if (IsSessionHost()) return;

            //lobbyUpdateTimer -= Time.deltaTime;
            //if (lobbyUpdateTimer > 0f) return;
            //lobbyUpdateTimer = 1.5f;

            //Lobby lobby = await LobbyService.Instance.GetLobbyAsync(joinedSession.Id);
            //SetSession(lobby);

            //if (joinedSession.Data.TryGetValue("GameState", out var gameState) && gameState.Value == "Starting")
            //{
            //    if (!hasStartedClient) // only clients
            //    {
            //        hasStartedClient = true;
            //        Debug.Log("Client detected start state. Joining Relay...");
            //        await JoinGameSession(joinedSession.Data["RelayJoinCode"].Value);
            //    }
            //}
        }

        private async void SetSession(ISession sesh)
        {
            joinedSession = sesh;
            OnSessionUpdated?.Invoke();
        }

        public async void RefreshSessionList()
        {
            if (isRefreshing) return;

            Debug.Log("Refreshing lobby list...");

            isRefreshing = true;

            availableSessions = await ListSessionsAsync();

            isRefreshing = false;

            OnSessionsListUpdated?.Invoke();
        }

        public async Task<IList<ISessionInfo>> ListSessionsAsync()
        {
            try
            {
                QuerySessionsOptions options = new QuerySessionsOptions
                {
                    Count = 4,
                };
                
                QuerySessionsResults response = await MultiplayerService.Instance.QuerySessionsAsync(options);
                OnSessionsListUpdated?.Invoke();

                return response.Sessions;

            } catch (Exception e)
            {
                Debug.Log(e.Message);
                return null;
            }
        }

        public async void QuickJoinLobby()
        {
            try
            {
                await LobbyService.Instance.QuickJoinLobbyAsync();
                OnSessionUpdated?.Invoke();
            }
            catch (LobbyServiceException e)
            {
                Debug.Log(e.Message);
            }
        }

        public ISession GetJoinedSession()
        {
            return joinedSession;
        }

        public bool IsSessionHost()
        {
            return joinedSession != null && joinedSession.IsHost;
        }

        public bool IsInSession()
        {
            return joinedSession != null;
        }

        private Player GetPlayer()
        {
            return new Player
            {
                Data = new Dictionary<string, PlayerDataObject> {
                { "PlayerName", new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, playerName) }
             }
            };
        }

        public async void CreateSession(string name)
        {
            if (IsSessionHost()) return;

            //handles Auth, Lobby creation, and Relay allocation
            var options = new SessionOptions
            {
                Name = name,
                MaxPlayers = 4,
                IsPrivate = false,
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { "Map", new SessionProperty("Pillow Fort", VisibilityPropertyOptions.Public) },
                    { "SessionJoinCode", new SessionProperty("", VisibilityPropertyOptions.Public) }
                }
            }
            .WithPlayerName(VisibilityPropertyOptions.Public)
            .WithRelayNetwork();                             

            var session = await MultiplayerService.Instance.CreateSessionAsync(options);

            session.Network.StateChanged += state =>
            {
                Debug.Log($"HOST NETWORK STATE CHANGED: {state:G}");
            };

            session.Network.StartFailed += error =>
            {
                Debug.LogError($"HOST NETWORK START FAILED: {error:G}");
            };

            session.AsHost().SetProperty("SessionJoinCode", new SessionProperty(session.Code));
            await session.AsHost().SavePropertiesAsync();
            hostSession = session;
            SetSession(session);

            PrintPlayers();
        }

        public async void CreateSessionSingle() {
            var options = new SessionOptions
            {
                Name = "Single",
                MaxPlayers = 1,
                IsPrivate = false,
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { "Map", new SessionProperty("Pillow Fort", VisibilityPropertyOptions.Public) }
                }
            }
            .WithPlayerName(VisibilityPropertyOptions.Public)
            .WithRelayNetwork();

            var session = await MultiplayerService.Instance.CreateSessionAsync(options);
            hostSession = session;
            SetSession(session);
        }


        public async void StartGame() // HEY! Clients can't connect to host session for some odd reason.
        {
            Debug.Log(
                $"StartGame called. " +
                $"IsHost={NetworkManager.Singleton.IsHost}, " +
                $"IsServer={NetworkManager.Singleton.IsServer}, " +
                $"IsClient={NetworkManager.Singleton.IsClient}, " +
                $"IsListening={NetworkManager.Singleton.IsListening}"
            );

            try 
            {
                if (NetworkManager.Singleton.IsServer)
                {

                    bool allClientsReady = false;

                    while (!allClientsReady)
                    {
                        allClientsReady = true;

                        foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClients.Values)
                        {
                            if (client.PlayerObject == null || !client.PlayerObject.IsSpawned)
                            {
                                allClientsReady = false;
                                break;
                            }
                        }

                        if (!allClientsReady)
                        {
                            await Task.Delay(1000);
                        }
                    }

                    Debug.Log("Clients ready! Moving to Game Scene...");
                    NetworkManager.Singleton.SceneManager.LoadScene(SceneID.CharacterSelect.ToString(), LoadSceneMode.Single);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        public async void StartGameSingle()
        {
            try
            {
                CreateSessionSingle();
                SceneManager.LoadScene(SceneID.TestingGrounds.ToString());
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }


        public async Task JoinGameSession(string sessionCode)
        {
            try
            {
                Debug.Log(
                $"JoinGameSession called. " +
                $"IsHost={NetworkManager.Singleton.IsHost}, " +
                $"IsServer={NetworkManager.Singleton.IsServer}, " +
                $"IsClient={NetworkManager.Singleton.IsClient}, " +
                $"IsListening={NetworkManager.Singleton.IsListening}"
                );

                if (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer)
                {
                    Debug.LogWarning("Cannot join session: NetworkManager is already running active client/server operations.");
                    return;
                }

                Debug.Log("CLIENT: Joining session...");

                if (NetworkManager.Singleton.ShutdownInProgress)
                {
                    Debug.LogWarning("Network Manager is currently shutting down. Waiting a frame...");
                    await Task.Yield();
                }


                // handles finding the lobby, joining the relay, and starting the client
                var session =
                    await MultiplayerService.Instance.JoinSessionByCodeAsync(sessionCode); // stuck...?

                // check if the session returned null or invalid data before proceeding
                if (session == null || session.Network == null)
                {
                    Debug.LogError("CLIENT: Join succeeded but session or network payload is null!");
                    return;
                }

                session.Network.StateChanged += state =>
                {
                    Debug.Log($"CLIENT: NETWORK STATE → {state:G}"); // interesting: joiner's network startup sometimes doesn't fail if i pause the game scene.
                };

                session.Network.StartFailed += error =>
                {
                    Debug.LogError($"CLIENT: NETWORK START FAILED → {error:G}");
                };

                SetSession(session);
                OnSessionsListUpdated?.Invoke();
                PrintPlayers();

            }
            catch (Unity.Services.Multiplayer.SessionException sessionEx)
            {
                // This will target errors unique to the Unity Multiplayer Package
                Debug.LogError($"[Session Error] Code: {sessionEx.Error}, Message: {sessionEx.Message}");
                Debug.LogException(sessionEx);
            }
            catch (Exception e)
            {
                Debug.LogError($"[JoinGameSession Exception] Failed to join code {sessionCode}");
                Debug.LogException(e);
            }
        }

        async Task<Dictionary<string, PlayerProperty>> GetPlayerProperties()
        {
            var playerName = AuthenticationService.Instance.GetPlayerNameAsync().Result;
            var playerNameProperty = new PlayerProperty(playerName, VisibilityPropertyOptions.Member);
            var playerProperties = new Dictionary<string, PlayerProperty> { { "m_playerName", playerNameProperty } };
            return playerProperties;
        }

        private void PrintPlayers()
        {
            PrintPlayers(joinedSession);
        }

        private void PrintPlayers(ISession session)
        {
            Debug.Log($"Players in lobby {session.Name}:");

            foreach (IPlayer player in session.Players)
            {
                Debug.Log($"{player.Id} | {player.GetPlayerName()} | {session.Properties["Map"].Value}");
            }
        }

        private async void LeaveSession()
        {
            try
            {
                if (joinedSession == null) return;

                await MultiplayerService.Instance.GetJoinedSessionIdsAsync();

                if (IsSessionHost()) // if the host leaves
                {
                    if (joinedSession.Players.Count > 1) // if there's still players in the lobby
                    {
                        //MigrateLobbyHost();
                        joinedSession = null;
                        OnSessionUpdated?.Invoke();
                        return;
                    }

                    //DeleteSession(); // delete the empty lobby
                    joinedSession = null;
                    return;
                }

                string playerId = AuthenticationService.Instance.PlayerId;
                await LobbyService.Instance.RemovePlayerAsync(joinedSession.Id, playerId);
                OnSessionUpdated?.Invoke();
                joinedSession = null;
            }
            catch (LobbyServiceException e)
            {
                Debug.Log(e.Message);
            }
        }

        public async void Leave()
        {
            LeaveSession();
        }

        private async void KickPlayer()
        {
            try
            {
                // kicks second player as test
                await LobbyService.Instance.RemovePlayerAsync(joinedSession.Id, joinedSession.Players[1].Id);
            }
            catch (LobbyServiceException e)
            {
                Debug.Log(e.Message);
            }
        }

        //private async void MigrateLobbyHost()
        //{
        //    try
        //    {
        //        hostSession = await MultiplayerService.Instance.(hostSession.Id, new UpdateLobbyOptions
        //        {
        //            HostId = joinedSession.Players[1].Id
        //        });
        //        joinedSession = hostSession;
        //    }
        //    catch (LobbyServiceException e)
        //    {
        //        Debug.Log(e.Message);
        //    }
        //}

        private async void DeleteSession()
        {
            try
            {
                //await MultiplayerService.Instance.
                //OnSessionsListUpdated?.Invoke();
                //joinedSession = null;
            }
            catch (LobbyServiceException e)
            {
                Debug.Log(e.Message);
            }
        }
    }
}

