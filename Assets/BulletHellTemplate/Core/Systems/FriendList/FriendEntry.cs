using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Reusable entry for friends list, search results, incoming requests and blocked list.
    /// Stores bound data so other panels can query favouriteCharacterId etc.
    /// </summary>
    public sealed class FriendEntry : MonoBehaviour
    {
        [Header("Visuals")]
        public Image friendIcon;
        public Image friendFrame;
        public TextMeshProUGUI friendNickname;
        public TextMeshProUGUI presenceLine;   //  optional presence/status
        public Image selected;

        public GameObject[] onlineObj;
        public GameObject[] offlineObj;

        [Header("Buttons")]
        public Button selectFriend;              // FriendList
        public Button sendFriendRequestButton;   // SearchResult
        public Button friendSettingButton;       // FriendList
        public Button joinGameButton;            // FriendList + shows when friend is in COOP
        public Button inviteToRoomButton;        // NEW: LobbySidebar invite

        [Header("Request Buttons")]
        public Button acceptRequestButton;       // IncomingRequest
        public Button rejectRequestButton;       // IncomingRequest

        [Header("Blocked Buttons")]
        public Button unblockButton;             // BlockedList

        // Runtime
        public int UserId { get; private set; }
        public FriendEntryContext Context { get; private set; }
        public FriendSummaryData Data { get; private set; }

        public event Action<FriendEntry> OnSelect;
        public event Action<FriendEntry> OnSendRequest;
        public event Action<FriendEntry> OnOpenSettings;
        public event Action<FriendEntry> OnAcceptRequest;
        public event Action<FriendEntry> OnRejectRequest;
        public event Action<FriendEntry> OnUnblock;

        public event Action<FriendEntry> OnInviteToRoom;    
        public event Action<FriendEntry> OnJoinFriendRoom;  

        /// <summary>Binds data and sets button states for a given context.</summary>
        public void Bind(FriendSummaryData data, FriendEntryContext ctx, bool allowAdd)
        {
            Data = data;
            Context = ctx;
            UserId = data.userId;

            friendNickname.text = string.IsNullOrEmpty(data.displayName) ? $"U{data.userId}" : data.displayName;

            var icon = LookupIcon(data.iconId);
            if (friendIcon)
            {
                friendIcon.sprite = icon;
                friendIcon.enabled = (icon != null);
            }

            var frame = LookupFrame(data.frameId);
            if (friendFrame)
            {
                friendFrame.sprite = frame;
                friendFrame.enabled = (frame != null);
            }

            SetOnline(data.isOnline);

            ToggleAllButtons(false);

            var root = this.gameObject;

            switch (ctx)
            {
                case FriendEntryContext.FriendList:
                    SafeToggleButton(selectFriend, true, root);
                    SafeToggleButton(friendSettingButton, true, root);
                    // joinGameButton visibility/enable is handled by UpdatePresenceUI()
                    break;

                case FriendEntryContext.SearchResult:
                    // allowAdd = can send friend request
                    SafeToggleButton(sendFriendRequestButton, allowAdd, root);
                    break;

                case FriendEntryContext.IncomingRequest:
                    SafeToggleButton(acceptRequestButton, true, root);
                    SafeToggleButton(rejectRequestButton, true, root);
                    break;

                case FriendEntryContext.BlockedList:
                    SafeToggleButton(unblockButton, true, root);
                    break;

                case FriendEntryContext.LobbySidebar:
                    SafeToggleButton(inviteToRoomButton, true, root);
                    break;
            }

            if (selected) selected.enabled = false;

            // Wire listeners
            sendFriendRequestButton?.onClick.RemoveAllListeners();
            selectFriend?.onClick.RemoveAllListeners();
            friendSettingButton?.onClick.RemoveAllListeners();
            acceptRequestButton?.onClick.RemoveAllListeners();
            rejectRequestButton?.onClick.RemoveAllListeners();
            unblockButton?.onClick.RemoveAllListeners();
            inviteToRoomButton?.onClick.RemoveAllListeners();
            joinGameButton?.onClick.RemoveAllListeners();

            sendFriendRequestButton?.onClick.AddListener(() => OnSendRequest?.Invoke(this));
            selectFriend?.onClick.AddListener(() => OnSelect?.Invoke(this));
            friendSettingButton?.onClick.AddListener(() => OnOpenSettings?.Invoke(this));
            acceptRequestButton?.onClick.AddListener(() => OnAcceptRequest?.Invoke(this));
            rejectRequestButton?.onClick.AddListener(() => OnRejectRequest?.Invoke(this));
            unblockButton?.onClick.AddListener(() => OnUnblock?.Invoke(this));
            inviteToRoomButton?.onClick.AddListener(() => OnInviteToRoom?.Invoke(this));  
            joinGameButton?.onClick.AddListener(() => OnJoinFriendRoom?.Invoke(this));

            UpdatePresenceUI();
        }

        /// <summary>Enables/disables the Invite button interactability (used by LobbySidebar).</summary>
        public void SetInviteInteractable(bool interactable)
        {
            if (inviteToRoomButton) inviteToRoomButton.interactable = interactable;
        }

        /// <summary>Refresh presence text + join button visibility from Data.currentRoomType/Id.</summary>
        public void UpdatePresenceUI()
        {
            if (!presenceLine && !joinGameButton) return;

            var (type, map) = ParsePresence(Data?.currentRoomType);
            string text = string.Empty;

            bool canJoin = !string.IsNullOrEmpty(type) &&
                           type.Equals("coop", StringComparison.OrdinalIgnoreCase) &&
                           !string.IsNullOrEmpty(Data?.currentRoomId);

            if (!string.IsNullOrEmpty(type))
            {
                if (string.IsNullOrEmpty(map))
                    text = $"In {type.ToUpperInvariant()}";
                else
                    text = $"In {type.ToUpperInvariant()} – {map}";
            }

            if (presenceLine)
            {
                presenceLine.text = text;
                presenceLine.gameObject.SetActive(!string.IsNullOrEmpty(text));
            }

            if (joinGameButton)
            {
                // Only meaningful in FriendList
                bool showJoin = (Context == FriendEntryContext.FriendList) && canJoin;
                SafeToggleButton(joinGameButton, showJoin, this.gameObject);
                if (joinGameButton) joinGameButton.interactable = showJoin;
            }
        }

        public void SetOnline(bool online)
        {
            foreach (var go in onlineObj) if (go) go.SetActive(online);
            foreach (var go in offlineObj) if (go) go.SetActive(!online);
        }

        private static (string type, string map) ParsePresence(string s)
        {
            if (string.IsNullOrEmpty(s)) return (null, null);
            int ix = s.IndexOf('|');
            if (ix < 0) return (s, null);
            return (s.Substring(0, ix), s.Substring(ix + 1));
        }

        private static void SafeSetActive(Behaviour b, bool v) { if (b) b.gameObject.SetActive(v); }
        private static void SafeToggleButton(Button b, bool visibleOrEnabled, GameObject root)
        {
            if (!b) return;

            if (b.gameObject == root)
            {
                b.interactable = visibleOrEnabled;
                if (!b.gameObject.activeSelf) b.gameObject.SetActive(true);
            }
            else
            {
                b.gameObject.SetActive(visibleOrEnabled);
            }
        }

        private void ToggleAllButtons(bool v)
        {
            var root = this.gameObject;
            SafeToggleButton(selectFriend, v, root);
            SafeToggleButton(sendFriendRequestButton, v, root);
            SafeToggleButton(friendSettingButton, v, root);
            SafeToggleButton(joinGameButton, v, root);
            SafeToggleButton(inviteToRoomButton, v, root);
            SafeToggleButton(acceptRequestButton, v, root);
            SafeToggleButton(rejectRequestButton, v, root);
            SafeToggleButton(unblockButton, v, root);
        }

        // lookups
        private static Sprite LookupIcon(string iconId)
        {
            if (string.IsNullOrEmpty(iconId) || GameInstance.Singleton == null) return null;
            foreach (var icon in GameInstance.Singleton.iconItems)
                if (icon.iconId == iconId) return icon.icon;
            return null;
        }

        private static Sprite LookupFrame(string frameId)
        {
            if (string.IsNullOrEmpty(frameId) || GameInstance.Singleton == null) return null;
            foreach (var frame in GameInstance.Singleton.frameItems)
                if (frame.frameId == frameId) return frame.icon;
            return null;
        }
    }

    public enum FriendEntryContext
    {
        FriendList,
        SearchResult,
        IncomingRequest,
        BlockedList,
        LobbySidebar 
    }
}
