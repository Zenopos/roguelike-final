using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Displays an incoming cooperative room invitation.
    /// Listens to backend presence events and provides Accept/Decline actions.
    /// </summary>
    public sealed class UICoopInvitePopup : MonoBehaviour
    {
        [Header("Popup Root")]
        [Tooltip("Root container for the invite popup UI.")]
        public GameObject root;
        [Header("Lobby Root")]
        public UILobby UILobbyRoot;

        [Header("Text Elements")]
        [Tooltip("Invitation title label.")]
        public TextMeshProUGUI title;
        [Tooltip("Invitation description text.")]
        public TextMeshProUGUI desc;

        [Header("Buttons")]
        [Tooltip("Button to accept and join the invited room.")]
        public Button acceptBtn;
        [Tooltip("Button to decline and hide the popup.")]
        public Button declineBtn;

        [Header("Optional - Join Overlay")]
        public GameObject joiningOverlayPanel;
        public TextMeshProUGUI joiningOverlayText;
        [Header("Optional - Close this on success")]
        public GameObject friendsListGO;

        // Internal state
        private string _roomId;
        private string _mapName;
        private string _fromUsername;

#if FUSION2
        private void Awake()
        {

            if (root != null)
                root.SetActive(false);

            if (acceptBtn != null)
            {
                acceptBtn.onClick.AddListener(() =>
                {
                    if (UILobbyRoot) UILobbyRoot.gameObject.SetActive(true);

                    root.SetActive(false);
                 
                    if (UILobbyRoot == null || string.IsNullOrEmpty(_roomId)) return;
                    if (joiningOverlayPanel) joiningOverlayPanel.SetActive(true);
                    if (joiningOverlayText) joiningOverlayText.text = $"Entering {_fromUsername}'s room…";

                    void OnOk(string _)
                    {
                        if (joiningOverlayPanel) joiningOverlayPanel.SetActive(false);
                        UILobbyRoot.OnRoomJoinSucceeded -= OnOk;
                        UILobbyRoot.OnRoomJoinFailed -= OnFail;
                        if (friendsListGO) friendsListGO.SetActive(false); 
                    }

                    void OnFail(string reason)
                    {
                        if (joiningOverlayPanel) joiningOverlayPanel.SetActive(false);
                        UILobbyRoot.OnRoomJoinSucceeded -= OnOk;
                        UILobbyRoot.OnRoomJoinFailed -= OnFail;
                        if (UILobbyRoot && UILobbyRoot.gameObject.activeSelf) UILobbyRoot.gameObject.SetActive(false);
                    }

                    UILobbyRoot.OnRoomJoinSucceeded += OnOk;
                    UILobbyRoot.OnRoomJoinFailed += OnFail;
                    UILobbyRoot.JoinRoomByCode(_roomId);
                });
            }

            if (declineBtn != null)
                declineBtn.onClick.AddListener(() => root.SetActive(false));
        }

        private void OnEnable()
        {
            if (BackendManager.Service != null)
                BackendManager.Service.Presence_OnCoopInvite += OnCoopInvite;
        }

        private void OnDisable()
        {
            if (BackendManager.Service != null)
                BackendManager.Service.Presence_OnCoopInvite -= OnCoopInvite;
        }

        /// <summary>
        /// Called when a cooperative invite is received from backend.
        /// </summary>
        private void OnCoopInvite(CoopInviteData data)
        {
            Show(data.fromUsername, data.roomId, data.mapName);
        }

        /// <summary>
        /// Displays the invitation popup with provided data.
        /// </summary>
        /// <param name="from">Inviter player name.</param>
        /// <param name="roomId">Room code to join.</param>
        /// <param name="map">Map name, if provided.</param>
        public void Show(string from, string roomId, string map)
        {
            _fromUsername = from;
            _roomId = roomId;
            _mapName = map;

            if (title != null)
                title.text = "CO-OP Invitation";

            if (desc != null)
            {
                string mapText = string.IsNullOrEmpty(map) ? "?" : map;
                desc.text = $"{from} invited you to join room {roomId} (Map: {mapText}).";
            }

            if (root != null)
                root.SetActive(true);
        }
#endif
    }
}
