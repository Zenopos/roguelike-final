using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using System;

namespace BulletHellTemplate
{
    /// <summary>
    /// High-level controller for Friends UI: list, search, requests and blocked.
    /// Usa BackendManager.Service e recebe patches do FriendsRoom via WebsocketFriendsHandler.
    /// </summary>
    public sealed class UIFriendsList : MonoBehaviour
    {
        [Header("Panels")]
        public GameObject friendListPanel;
        public GameObject addFriendPanel;
        public GameObject friendSettingPanel;
        public GameObject friendRequestPanel;
        public GameObject blockedPanel;

        [Header("Badges / Open Buttons")]
        public Button openAddFriendButton;
        public Button closeAddFriendButton;
        public Button openRequestsButton; 
        public GameObject requestsBadgeRoot;
        public TextMeshProUGUI requestsBadgeText;
        public Button openBlockedButton;

        [Header("Join Multiplayer")]
        public TextMeshProUGUI joinErrorText;
        public GameObject joinErrorPopup;

        [Header("Join Friend Overlay")]
        [Tooltip("Overlay displayed while trying to join a friend's room.")]
        public GameObject joiningOverlayPanel;
        [Tooltip("Status label used by the joining overlay.")]
        public TextMeshProUGUI joiningOverlayText;

        [Header("List Containers")]
        public Transform friendEntryContainer;       
        public Transform friendEntryAddContainer;     
        public Transform friendEntryRequestContainer; 
        public Transform friendEntryBlockedContainer; 
        public FriendEntry friendEntryPrefab;

        [Header("Empty Objects por painel")]
        public GameObject emptyFriendsObject;
        public GameObject emptySearchObject;
        public GameObject emptyRequestsObject;
        public GameObject emptyBlockedObject;

        [Header("Search")]
        public TMP_InputField searchFriendInput;
        public Button searchFriendButton;

        [Header("Settings")]
        public Button closeFriendSettingButton;
        public GameObject confirmDeleteFriendPanel;
        public Button confirmDeleteFriendButton;
        public GameObject confirmBlockFriendPanel;
        public Button confirmBlockFriendButton;

        [Header("Selected Friend Details (FriendList)")]
        public Transform selectedFriendCharacterContainer;
        public Image selectedFriendIcon;
        public Image selectedFriendFrame;
        public TextMeshProUGUI selectedFriendNickname;

        [Header("Selected Friend Wrapper")]
        public GameObject selectedPlayerObj;

        [Header("Events")]
        public UnityEvent OnShow;
        public UnityEvent OnHide;

        // Runtime
        private readonly Dictionary<int, FriendEntry> _listEntries = new();
        private readonly Dictionary<int, FriendEntry> _searchEntries = new();
        private readonly Dictionary<int, FriendEntry> _requestEntries = new();
        private readonly Dictionary<int, FriendEntry> _blockedEntries = new();

        private int _selectedUserId = 0;
        private int _selectedToBlockUserId = 0;
        private bool _renderingRequests = false;
        private int _lastIncomingCount = -1;
        private bool _subscribed;

        private void Awake()
        {
            // Open/close Add
            openAddFriendButton.onClick.AddListener(() => addFriendPanel.SetActive(true));
            closeAddFriendButton.onClick.AddListener(() => addFriendPanel.SetActive(false));

            // Open Requests / Blocked
            openRequestsButton.onClick.AddListener(() =>
            {
                friendRequestPanel.SetActive(true);
                blockedPanel.SetActive(false);
                addFriendPanel.SetActive(false);
                RenderRequestsAsync().Forget();
            });
            openBlockedButton.onClick.AddListener(() =>
            {
                blockedPanel.SetActive(true);
                friendRequestPanel.SetActive(false);
                addFriendPanel.SetActive(false);
                RenderBlockedAsync().Forget();
            });

            // Search
            searchFriendButton.onClick.AddListener(() => SearchAndRenderAsync().Forget());

            // Settings (close + delete + block)
            closeFriendSettingButton.onClick.AddListener(() => friendSettingPanel.SetActive(false));
            confirmDeleteFriendButton.onClick.AddListener(() =>
            {
                if (_selectedUserId != 0)
                {
                    BackendManager.Service.Friends_RemoveAsync(_selectedUserId).Forget();
                    friendSettingPanel.SetActive(false);

                    if (_listEntries.Remove(_selectedUserId, out var ent) && ent) Destroy(ent.gameObject);
                    if (emptyFriendsObject) emptyFriendsObject.SetActive(_listEntries.Count == 0);

                    _selectedUserId = 0;
                    if (selectedPlayerObj) selectedPlayerObj.SetActive(false);
                    RefreshListAsync().Forget();
                }
            });

            confirmBlockFriendButton.onClick.AddListener(() =>
            {
                if (_selectedToBlockUserId != 0)
                {
                    BackendManager.Service.Friends_BlockAsync(_selectedToBlockUserId).Forget();
                    confirmBlockFriendPanel.SetActive(false);
                    friendSettingPanel.SetActive(false);

                    if (_listEntries.Remove(_selectedToBlockUserId, out var ent) && ent) Destroy(ent.gameObject);
                    if (emptyFriendsObject) emptyFriendsObject.SetActive(_listEntries.Count == 0);

                    if (_selectedUserId == _selectedToBlockUserId)
                    {
                        _selectedUserId = 0;
                        if (selectedPlayerObj) selectedPlayerObj.SetActive(false);
                    }

                    RefreshListAsync().Forget();
                    RenderBlockedAsync().Forget();
                }
            });
        }

        private void OnEnable()
        {
            if (emptyFriendsObject) emptyFriendsObject.SetActive(false);
            if (emptySearchObject) emptySearchObject.SetActive(false);
            if (emptyRequestsObject) emptyRequestsObject.SetActive(false);
            if (emptyBlockedObject) emptyBlockedObject.SetActive(false);

            _lastIncomingCount = -1;
            if (selectedPlayerObj) selectedPlayerObj.SetActive(false);

            OnShow.Invoke();

            if (BackendManager.Service is WebSocketSqlBackendService)
                SubscribeRealtimeEvents();

            InitAsync().Forget(); 
        }

        private void OnDisable()
        {
            OnHide.Invoke();
            BackendManager.Service.Friends_StopRealtimeAsync().Forget();
            if (BackendManager.Service is WebSocketSqlBackendService)
                UnsubscribeRealtimeEvents();
        }

        /// <summary>
        /// Load friends with retries and avoid clearing UI on transient empty responses.
        /// Baseline comes from REST; realtime should only upsert presence.
        /// </summary>
        private async UniTask InitAsync()
        {
            // 1) Baseline via REST with retry
            var baseline = await TryLoadFriendsWithRetryAsync(maxSeconds: 12);
            if (baseline != null && baseline.Count() > 0)
            {
                WebsocketFriendsHandler.SeedInitialList(baseline); 
                RenderFriendList(baseline);
            }
            else
            {
                if (_listEntries.Count == 0)
                    RenderFriendList(new List<FriendSummaryData>());
            }

            await BackendManager.Service.Friends_StartRealtimeAsync();
            await UniTask.Delay(TimeSpan.FromMilliseconds(100));           
            await RefreshPendingBadgeAsync();
        }

        /// <summary>Subscribe ONLY when using the WebSocketSql backend.</summary>
        private void SubscribeRealtimeEvents()
        {
            if (_subscribed) return;
            WebsocketFriendsHandler.OnFriendAddedOrChanged += HandleFriendUpsert;
            WebsocketFriendsHandler.OnFriendRemoved += HandleFriendRemove;
            WebsocketFriendsHandler.OnPendingChanged += HandlePendingChanged;
            _subscribed = true;
        }

        /// <summary>Unsubscribe ONLY when using the WebSocketSql backend.</summary>
        private void UnsubscribeRealtimeEvents()
        {
            if (!_subscribed) return;
            WebsocketFriendsHandler.OnFriendAddedOrChanged -= HandleFriendUpsert;
            WebsocketFriendsHandler.OnFriendRemoved -= HandleFriendRemove;
            WebsocketFriendsHandler.OnPendingChanged -= HandlePendingChanged;
            _subscribed = false;
        }

        // ────────────────────────────── Friends List ──────────────────────────────
        private async UniTask RefreshListAsync()
        {
            var list = await BackendManager.Service.Friends_ListAsync();
            WebsocketFriendsHandler.SeedInitialList(list);
            RenderFriendList(list);
        }
        private async UniTask<List<FriendSummaryData>> TryLoadFriendsWithRetryAsync(int maxSeconds)
        {
            var token = this.GetCancellationTokenOnDestroy();
            var t0 = Time.realtimeSinceStartup;
            var attempt = 0;

            while (!token.IsCancellationRequested)
            {
                attempt++;
                try
                {
                    var list = await BackendManager.Service.Friends_ListAsync();
                    if (list != null && list.Count > 0)
                        return list;
                }
                catch { /* */ }

                if (Time.realtimeSinceStartup - t0 > maxSeconds)
                    break;

                var waitMs = Math.Min(2000, 200 * (1 << Math.Min(4, attempt)));
                await UniTask.Delay(waitMs, cancellationToken: token);
            }
            return new List<FriendSummaryData>(); 
        }

        private void RenderFriendList(List<FriendSummaryData> list)
        {
            ClearContainer(friendEntryContainer, _listEntries);

            bool isEmpty = (list == null || list.Count == 0);
            if (emptyFriendsObject) emptyFriendsObject.SetActive(isEmpty);
            if (isEmpty) return;

            foreach (var f in list)
            {
                var ent = SpawnOrUpdateEntry(friendEntryContainer, _listEntries, f, FriendEntryContext.FriendList, allowAdd: false);
                ent.OnJoinFriendRoom -= HandleJoinFriendRoom;
                ent.OnJoinFriendRoom += HandleJoinFriendRoom;
            }
                
        }

        private void HandleFriendUpsert(FriendSummaryData data)
        {
            var _ent = SpawnOrUpdateEntry(friendEntryContainer, _listEntries, data, FriendEntryContext.FriendList, allowAdd: false);
            _ent.OnJoinFriendRoom -= HandleJoinFriendRoom;
            _ent.OnJoinFriendRoom += HandleJoinFriendRoom;
            if (emptyFriendsObject) emptyFriendsObject.SetActive(_listEntries.Count == 0);

            // Update 
            if (_selectedUserId == data.userId && _listEntries.TryGetValue(data.userId, out var ent) && ent)
            {
                selectedFriendNickname.text = ent.friendNickname.text;
                selectedFriendIcon.sprite = ent.friendIcon?.sprite;
                selectedFriendFrame.sprite = ent.friendFrame?.sprite;
                SpawnFavouriteCharacter(ent.Data?.favouriteCharacterId ?? 0);
            }
        }

        private void HandleFriendRemove(int userId)
        {
            if (_listEntries.TryGetValue(userId, out var entry) && entry)
            {
                Destroy(entry.gameObject);
                _listEntries.Remove(userId);
            }
            if (emptyFriendsObject) emptyFriendsObject.SetActive(_listEntries.Count == 0);

            if (_selectedUserId == userId)
            {
                _selectedUserId = 0;
                if (selectedPlayerObj) selectedPlayerObj.SetActive(false);
            }
        }

        // ────────────────────────────── Search ──────────────────────────────
        private async UniTaskVoid SearchAndRenderAsync()
        {
            string q = (searchFriendInput?.text ?? "").Trim();
            if (string.IsNullOrEmpty(q))
                return;

            Debug.Log($"[UIFriendsList] Searching friends with query: '{q}'");

            var results = await BackendManager.Service.Friends_SearchByNameAsync(q);

            ClearContainer(friendEntryAddContainer, _searchEntries);

            if (results == null || results.Count == 0)
            {
                if (emptySearchObject) emptySearchObject.SetActive(true);
                Debug.Log("[UIFriendsList] No search results.");
                return;
            }

            if (emptySearchObject) emptySearchObject.SetActive(false);

            foreach (var r in results)
            {
                if (r == null || r.userId == 0)
                    continue;

                var data = new FriendSummaryData
                {
                    userId = r.userId,
                    displayName = r.displayName ?? $"U{r.userId}",
                    iconId = r.iconId ?? string.Empty,
                    frameId = r.frameId ?? string.Empty,
                    favouriteCharacterId = r.favouriteCharacterId,
                    isOnline = r.isOnline,
                    currentRoomId = r.currentRoomId ?? string.Empty,
                    currentRoomType = r.currentRoomType ?? string.Empty
                };

                bool alreadyFriend = false;
                bool pendingIn = false;
                bool pendingOut = false;
                bool blocked = false;

                // SQL / WebSocket backend: usa cache do WebsocketFriendsHandler
                if (BackendManager.Service is WebSocketSqlBackendService)
                {
                    alreadyFriend = WebsocketFriendsHandler.IsAlreadyFriend(r.userId);
                    pendingOut = WebsocketFriendsHandler.IsPendingOutgoing(r.userId);
                    pendingIn = WebsocketFriendsHandler.IsPendingIncoming(r.userId);
                    blocked = WebsocketFriendsHandler.IsBlocked(r.userId);
                }
                // Firebase backend: usa cache do FirebaseFriendsHandler
#if FIREBASE
                else if (BackendManager.Service is FirebaseBackendService)
                {
                    alreadyFriend = FirebaseFriendsHandler.IsFriend(r.userId);
                    pendingOut = FirebaseFriendsHandler.IsPendingOutgoing(r.userId);
                    pendingIn = FirebaseFriendsHandler.IsPendingIncoming(r.userId);
                    blocked = FirebaseFriendsHandler.IsBlocked(r.userId);
                }
#endif

                bool allowAdd = !alreadyFriend && !pendingIn && !pendingOut && !blocked;

                var ent = SpawnOrUpdateEntry(
                    friendEntryAddContainer,
                    _searchEntries,
                    data,
                    FriendEntryContext.SearchResult,
                    allowAdd
                );

                ent.OnSendRequest -= OnSearchEntrySendRequest;
                ent.OnSendRequest += OnSearchEntrySendRequest;
            }
        }

        private void OnSearchEntrySendRequest(FriendEntry entry)
        {
            if (entry == null) return;

            BackendManager.Service.Friends_SendRequestAsync(entry.UserId).Forget();

            if (entry.sendFriendRequestButton)
                entry.sendFriendRequestButton.interactable = false;

            RefreshPendingBadgeAsync().Forget();
        }

        // ────────────────────────────── Requests (incoming) ──────────────────────────────
        private async UniTaskVoid RenderRequestsAsync()
        {
            if (_renderingRequests) return;
            _renderingRequests = true;

            try
            {
                ClearContainer(friendEntryRequestContainer, _requestEntries);

                var pending = await BackendManager.Service.Friends_ListPendingAsync();
                var inc = pending.incoming ?? new List<int>();

                _lastIncomingCount = inc.Count; 

                if (emptyRequestsObject) emptyRequestsObject.SetActive(inc.Count == 0);
                if (inc.Count == 0) return;

                var profiles = await BackendManager.Service.Friends_GetUserSummariesAsync(inc);
                var byId = profiles.ToDictionary(p => p.userId);

                foreach (var uid in inc)
                {
                    var data = byId.TryGetValue(uid, out var full) ? full : MinimalFriendData(uid);

                    var ent = SpawnOrUpdateEntry(
                        friendEntryRequestContainer,
                        _requestEntries,
                        data,
                        FriendEntryContext.IncomingRequest,
                        allowAdd: false
                    );

                    ent.OnAcceptRequest += e =>
                    {
                        if (e.acceptRequestButton) e.acceptRequestButton.interactable = false;
                        if (e.rejectRequestButton) e.rejectRequestButton.interactable = false;

                        if (_requestEntries.Remove(e.UserId) && e) Destroy(e.gameObject);
                        if (emptyRequestsObject) emptyRequestsObject.SetActive(_requestEntries.Count == 0);

                        BackendManager.Service.Friends_AcceptAsync(e.UserId).Forget();
                        RefreshListAsync().Forget();
                        RefreshPendingBadgeAsync().Forget();
                    };

                    ent.OnRejectRequest += e =>
                    {
                        if (e.acceptRequestButton) e.acceptRequestButton.interactable = false;
                        if (e.rejectRequestButton) e.rejectRequestButton.interactable = false;

                        if (_requestEntries.Remove(e.UserId) && e) Destroy(e.gameObject);
                        if (emptyRequestsObject) emptyRequestsObject.SetActive(_requestEntries.Count == 0);

                        BackendManager.Service.Friends_RejectAsync(e.UserId).Forget();
                        RefreshPendingBadgeAsync().Forget();
                    };
                }
            }
            finally
            {
                _renderingRequests = false;
            }
        }

        // ────────────────────────────── Blocked ──────────────────────────────
        private async UniTaskVoid RenderBlockedAsync()
        {
            ClearContainer(friendEntryBlockedContainer, _blockedEntries);

            var blocked = await BackendManager.Service.Friends_ListBlockedAsync();
            if (emptyBlockedObject) emptyBlockedObject.SetActive(blocked == null || blocked.Count() == 0);
            if (blocked == null) return;

            foreach (var f in blocked)
            {
                var ent = SpawnOrUpdateEntry(friendEntryBlockedContainer, _blockedEntries, f, FriendEntryContext.BlockedList, allowAdd: false);
                ent.OnUnblock += e =>
                {
                    BackendManager.Service.Friends_UnblockAsync(e.UserId).Forget();
                    RenderBlockedAsync().Forget();
                };
            }
        }

        private FriendSummaryData MinimalFriendData(int userId) => new()
        {
            userId = userId,
            displayName = $"U{userId}",
            iconId = "",
            frameId = "",
            favouriteCharacterId = 0,
            isOnline = false
        };

        // ────────────────────────────── Entry events (FriendList) ──────────────────────────────
        private void OnSelectFriend(FriendEntry entry)
        {
            _selectedUserId = entry.UserId;

            if (selectedPlayerObj && !selectedPlayerObj.activeSelf)
                selectedPlayerObj.SetActive(true);

            selectedFriendNickname.text = entry.friendNickname.text;
            selectedFriendIcon.sprite = entry.friendIcon?.sprite;
            selectedFriendFrame.sprite = entry.friendFrame?.sprite;
            SpawnFavouriteCharacter(entry.Data?.favouriteCharacterId ?? 0);
        }

        private void OnOpenFriendSettings(FriendEntry entry)
        {
            _selectedUserId = entry.UserId;
            _selectedToBlockUserId = entry.UserId;
            friendSettingPanel.SetActive(true);
        }

        // ────────────────────────────── Badge ──────────────────────────────
        private async UniTask RefreshPendingBadgeAsync()
        {
            var pending = await BackendManager.Service.Friends_ListPendingAsync();
            var count = pending.incoming?.Count ?? 0;
            ApplyBadge(count);
        }

        private void HandlePendingChanged(int incomingCount, int outgoingCount)
        {
            ApplyBadge(incomingCount);
            if (friendRequestPanel && friendRequestPanel.activeInHierarchy)
            {
                if (!_renderingRequests && incomingCount != _lastIncomingCount)
                {
                    _lastIncomingCount = incomingCount;
                    RenderRequestsAsync().Forget();
                }
            }
        }

        private void ApplyBadge(int incomingCount)
        {
            if (requestsBadgeRoot) requestsBadgeRoot.SetActive(incomingCount > 0);
            if (requestsBadgeText) requestsBadgeText.text = incomingCount.ToString();
        }


        /// <summary>Shows the overlay while attempting to join a friend's room.</summary>
        private void ShowJoiningOverlay(string message)
        {
            if (joiningOverlayText) joiningOverlayText.text = message;
            if (joiningOverlayPanel) joiningOverlayPanel.SetActive(true);
        }

        /// <summary>Hides the joining overlay.</summary>
        private void HideJoiningOverlay()
        {
            if (joiningOverlayPanel) joiningOverlayPanel.SetActive(false);
        }

        /// <summary>
        /// Handles the "Join Room" action from a friend entry:
        /// - Shows a "joining..." overlay
        /// - Ensures UILobby is active
        /// - Calls UILobby.JoinRoomByCode
        /// - Closes FriendsList on success; closes Lobby on failure
        /// </summary>
        private void HandleJoinFriendRoom(FriendEntry entry)
        {
#if FUSION2
            var code = entry?.Data?.currentRoomId;
            if (string.IsNullOrEmpty(code))
            {
                ShowJoinErrorAsync("Room unavailable").Forget();
                return;
            }

            // Ensure Lobby is active/visible
            var lobby = UILobby.Instance ?? GameObject.FindFirstObjectByType<UILobby>(FindObjectsInactive.Include);
            if (lobby == null)
            {
                ShowJoinErrorAsync("Lobby not available").Forget();
                return;
            }

            if (!lobby.gameObject.activeSelf)
                lobby.gameObject.SetActive(true);

            ShowJoiningOverlay($"Joining {entry.friendNickname.text}…");

            // Local handlers so we can unsubscribe cleanly after first response
            void OnSuccess(string roomCode)
            {
                HideJoiningOverlay();
                lobby.OnRoomJoinSucceeded -= OnSuccess;
                lobby.OnRoomJoinFailed -= OnFail;

                // Close this FriendsList UI on success
                this.gameObject.SetActive(false);
            }

            void OnFail(string reason)
            {
                HideJoiningOverlay();
                lobby.OnRoomJoinSucceeded -= OnSuccess;
                lobby.OnRoomJoinFailed -= OnFail;

                // Close the Lobby on failure (as requested)
                if (lobby && lobby.gameObject.activeSelf)
                    lobby.gameObject.SetActive(false);

                // Optional: show an error banner on top of the Friends UI
                ShowJoinErrorAsync(string.IsNullOrEmpty(reason) ? "Failed to join friend's room" : reason).Forget();
            }

            // Subscribe then call join
            lobby.OnRoomJoinSucceeded += OnSuccess;
            lobby.OnRoomJoinFailed += OnFail;

            lobby.JoinRoomByCode(code);
#endif
        }

        // ────────────────────────────── Utils ──────────────────────────────
        private FriendEntry SpawnOrUpdateEntry(Transform container, Dictionary<int, FriendEntry> dict,
                                               FriendSummaryData data, FriendEntryContext ctx, bool allowAdd)
        {
            if (dict.TryGetValue(data.userId, out var existing) && existing)
            {
                existing.Bind(data, ctx, allowAdd);
                return existing;
            }

            var ent = Instantiate(friendEntryPrefab, container);
            ent.Bind(data, ctx, allowAdd);


            ent.OnSelect -= OnSelectFriend;     
            ent.OnOpenSettings -= OnOpenFriendSettings;

            if (ctx == FriendEntryContext.FriendList)
            {
                ent.OnSelect += OnSelectFriend;
                ent.OnOpenSettings += OnOpenFriendSettings;
            }

            dict[data.userId] = ent;
            return ent;
        }

        private void ClearContainer(Transform container, Dictionary<int, FriendEntry> dict)
        {
            foreach (Transform c in container) Destroy(c.gameObject);
            dict.Clear();
        }

        private void SpawnFavouriteCharacter(int favouriteCharacterId)
        {
            Debug.Log(favouriteCharacterId);

            foreach (Transform child in selectedFriendCharacterContainer)
                Destroy(child.gameObject);

            if (GameInstance.Singleton == null) return;

            var data = GameInstance.Singleton.GetCharacterDataById(favouriteCharacterId);
            var go = Instantiate(data.characterModel, selectedFriendCharacterContainer);        
        }

        private async UniTaskVoid ShowJoinErrorAsync(string msg)
        {
            joinErrorText.text = msg;
            joinErrorPopup.SetActive(true);
            await UniTask.Delay(TimeSpan.FromSeconds(3)); 
            joinErrorPopup.SetActive(false);
        }
    }
}
