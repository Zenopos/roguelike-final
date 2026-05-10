using System.Collections.Generic;
using UnityEngine;

namespace BulletHellTemplate
{
    public class UILobbyFriendsPanel : MonoBehaviour
    {
        [Header("UI")]
        public Transform container;
        public FriendEntry friendEntryPrefab;
        public GameObject emptyObj;

        private readonly Dictionary<int, FriendEntry> _entries = new();

        private IBackendService Backend => BackendManager.Service;

        private void OnEnable()
        {
            RenderNow();
            WebsocketFriendsHandler.OnFriendAddedOrChanged += OnUpsert;
            WebsocketFriendsHandler.OnFriendRemoved += OnRemove;
        }
        private void OnDisable()
        {
            WebsocketFriendsHandler.OnFriendAddedOrChanged -= OnUpsert;
            WebsocketFriendsHandler.OnFriendRemoved -= OnRemove;
        }

        /// <summary>
        /// Opens the friends list panel for inviting friends into the current COOP room.
        /// </summary>
        public void Show()
        {
            gameObject.SetActive(true);
            RenderNow();
        }

        private async void RenderNow()
        {
            List<FriendSummaryData> list = await Backend.Friends_ListAsync();
            foreach (Transform c in container) Destroy(c.gameObject);
            _entries.Clear();

            if (list == null || list.Count == 0) { if (emptyObj) emptyObj.SetActive(true); return; }
            if (emptyObj) emptyObj.SetActive(false);

            foreach (var f in list) SpawnOrUpdate(f);
        }

        private void OnUpsert(FriendSummaryData f) => SpawnOrUpdate(f);

        private void OnRemove(int id)
        {
            if (_entries.TryGetValue(id, out var e) && e) Destroy(e.gameObject);
            _entries.Remove(id);
            if (emptyObj) emptyObj.SetActive(_entries.Count == 0);
        }

        private void SpawnOrUpdate(FriendSummaryData f)
        {
            if (_entries.TryGetValue(f.userId, out var ex) && ex)
            {
                ex.Bind(f, FriendEntryContext.LobbySidebar, allowAdd: false);
                ex.UpdatePresenceUI();
                ex.SetInviteInteractable(IsInCoop());
                return;
            }

            var e = Instantiate(friendEntryPrefab, container);
            e.Bind(f, FriendEntryContext.LobbySidebar, allowAdd: false);
            e.UpdatePresenceUI();
            e.SetInviteInteractable(IsInCoop());

            e.OnInviteToRoom += HandleInviteClicked; 
            _entries[f.userId] = e;

            if (emptyObj) emptyObj.SetActive(false);
        }

        private void HandleInviteClicked(FriendEntry entry)
        {
#if FUSION2
            var code = FusionLobbyManager.Instance?.CurrentSessionCode;
            if (string.IsNullOrEmpty(code)) return; 

            var map = FusionLobbyManager.Instance?.SelectedMap ?? "";
            var cap = FusionLobbyManager.Instance?.CurrentMaxPlayers ?? 0;

            Backend.Presence_SendCoopInviteAsync(entry.UserId, code, map, cap);
#endif
        }

        private static bool IsInCoop()
        {
#if FUSION2
            var code = FusionLobbyManager.Instance?.CurrentSessionCode;
            var pvpKey = FusionLobbyManager.Instance?.CurrentPvpModeKey;
            return !string.IsNullOrEmpty(code) && string.IsNullOrEmpty(pvpKey);
#else
            return false;
#endif
        }
    }
}