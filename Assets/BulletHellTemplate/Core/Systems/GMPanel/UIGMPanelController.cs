using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Controls the Game Master (GM) panel for global announcements and map events.
    /// Provides runtime tools for managing server-side global announcements and event maps.
    /// </summary>
    public sealed class UIGMPanelController : MonoBehaviour
    {
        [Header("View")]
        public UIGMPanel view;

        [Header("Optional Preview Panel (shows announcement like in-game)")]
        public GlobalAnnouncementPanel previewPanel;
        
        private readonly List<MapEventGMEntry> _entries = new();
        private readonly List<ItemGMEntry> _gmEntries = new();
        private readonly HashSet<ItemGMEntry> _gmSelected = new();

        // ───────── Player-specific runtime ─────────
        private GMPlayerProfileDto _currentFoundPlayer;
        private readonly List<ItemGMEntry> _playerGmEntries = new();
        private readonly HashSet<ItemGMEntry> _playerGmSelected = new();

        // Runtime state for Map Events tab
        private MapEventGMEntry _selectedEntry;

        private static readonly Color OnlineGreen = new Color(0.22f, 0.82f, 0.33f); 
        private static readonly Color OfflineGray = new Color(0.60f, 0.60f, 0.60f); 
        private static readonly Color StatusGreen = new Color(0.22f, 0.82f, 0.33f);
        private static readonly Color StatusRed = new Color(0.90f, 0.20f, 0.20f);

        private void Awake()
        {
            SafeSet(view.globalPlayersPanel, true);
            SafeSet(view.searchPlayersPanel, false);
            SafeSet(view.playerMailPanel, false);
            SafeSet(view.eventPanel, false);
            SafeSet(view.globalMessagePanel, false);         

            WireToggles();
            WireButtons();

            BuildGMItemsList();

            // Populate DurationType dropdown

            if (view.gmMailDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType)).ToList();
                view.gmMailDurationType.ClearOptions();
                view.gmMailDurationType.AddOptions(names);
                if (view.gmMailDurationType.value < 0) view.gmMailDurationType.value = 0;
            }

            if (view.playerMailDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType)).ToList();
                view.playerMailDurationType.ClearOptions();
                view.playerMailDurationType.AddOptions(names);
                if (view.playerMailDurationType.value < 0) view.playerMailDurationType.value = 0;
            }            

            if (view.eventDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType)).ToList();
                view.eventDurationType.ClearOptions();
                view.eventDurationType.AddOptions(names);
                if (view.eventDurationType.value < 0) view.eventDurationType.value = 0;
            }

            if (view.messageEndsDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType)).ToList();
                view.messageEndsDurationType.ClearOptions();
                view.messageEndsDurationType.AddOptions(names);
                if (view.messageEndsDurationType.value < 0) view.messageEndsDurationType.value = 0;
            }
        }

        private void OnEnable()
        {
            if (BackendManager.Service != null)
            {
                BackendManager.Service.GlobalMessage_OnShow += OnGlobalMessage;
                BackendManager.Service.GlobalMessage_OnClear += OnGlobalMessageClear;
            }
            _ = RefreshCurrentAsync();
        }

        private void OnDisable()
        {
            if (BackendManager.Service != null)
            {
                BackendManager.Service.GlobalMessage_OnShow -= OnGlobalMessage;
                BackendManager.Service.GlobalMessage_OnClear -= OnGlobalMessageClear;
            }
        }

        #region UI Wiring

        private void WireToggles()
        {
            if (view.openGlobalPlayersPanel)
                view.openGlobalPlayersPanel.onValueChanged.AddListener(on =>
                {
                    if (!on) return;
                    OpenOnly(view.globalPlayersPanel);
                    BuildGMItemsList();
                });

            if (view.openSearchPlayersPanel)
                view.openSearchPlayersPanel.onValueChanged.AddListener(on =>
                {
                    if (!on) return;
                    OpenOnly(view.searchPlayersPanel);
                });

            if (view.openEventPanel)
                view.openEventPanel.onValueChanged.AddListener(on =>
                {
                    if (!on) return;
                    OpenOnly(view.eventPanel);
                    BuildEventMapList(); // Build dynamically when tab opens
                });

            if (view.openGlobalMessagePanel)
                view.openGlobalMessagePanel.onValueChanged.AddListener(on =>
                {
                    if (!on) return;
                    OpenOnly(view.globalMessagePanel);
                });

            if (view.openGlobalPlayersPanel) view.openGlobalPlayersPanel.isOn = true;
        }

        private void WireButtons()
        {
            if (view.sendGmMailButton)
                view.sendGmMailButton.onClick.AddListener(() => _ = SendGmGiftMailAsync());

            if (view.removeAllGmMailButton)
                view.removeAllGmMailButton.onClick.AddListener(() =>
                    _ = SetStatusAsync(view.statusSendGift, "Remove not implemented yet.", 2f));

            if (view.searchProfileButton)
                view.searchProfileButton.onClick.AddListener(() => _ = SearchPlayerAsync());

            if (view.banPlayerButton)
                view.banPlayerButton.onClick.AddListener(() => _ = BanCurrentPlayerAsync(permanent: true)); // permanent by default

            if (view.unbanPlayerButton)
                view.unbanPlayerButton.onClick.AddListener(() => _ = UnbanCurrentPlayerAsync());

            if (view.openPlayerMailButton)
                view.openPlayerMailButton.onClick.AddListener(OpenPlayerMailPanel);

            if (view.sendPlayerMailButton)
                view.sendPlayerMailButton.onClick.AddListener(() => _ = SendPlayerMailAsync());

            if (view.removeAllPlayerMailButton)
                view.removeAllPlayerMailButton.onClick.AddListener(RebuildPlayerGMItemsList);

            if (view.sendGlobalMessageButton)
                view.sendGlobalMessageButton.onClick.AddListener(() => _ = SendGlobalAsync());

            if (view.removeGlobalMessageButton)
                view.removeGlobalMessageButton.onClick.AddListener(() => _ = RemoveGlobalAsync());

            if (view.startMapEventButton)
                view.startMapEventButton.onClick.AddListener(() => _ = StartSelectedMapEventAsync());

            if (view.stopAllMapEventsButton)
                view.stopAllMapEventsButton.onClick.AddListener(() => _ = StopAllMapEventsAsync());
        }

        #endregion

        #region GM Gift Mail
        public void OnGMItemClicked(ItemGMEntry entry, bool selected)
        {
            bool isPlayerList = view.itemGMPlayerEntryContainer &&
                                entry && entry.transform &&
                                entry.transform.IsChildOf(view.itemGMPlayerEntryContainer);

            var set = isPlayerList ? _playerGmSelected : _gmSelected;

            if (selected) set.Add(entry);
            else set.Remove(entry);
        }

        private void BuildGMItemsList()
        {
            // limpa
            foreach (var e in _gmEntries)
                if (e) Destroy(e.gameObject);
            _gmEntries.Clear();
            _gmSelected.Clear();

            if (!view.itemGMEntryContainer || !view.itemGMEntryPrefab || GameInstance.Singleton == null) return;
            var gi = GameInstance.Singleton;

            // 1) Currencies
            foreach (var c in gi.currencyData)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMEntryContainer);
                card.Setup(this, GMItemType.Currency, c.coinID, c.coinID, c.icon, true);
                _gmEntries.Add(card);
            }

            // 2) Icons
            foreach (var ic in gi.iconItems)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMEntryContainer);
                card.Setup(this, GMItemType.Icon, ic.iconId, ic.iconId, ic.icon, false);
                _gmEntries.Add(card);
            }

            // 3) Frames
            foreach (var fr in gi.frameItems)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMEntryContainer);
                card.Setup(this, GMItemType.Frame, fr.frameId, fr.frameId, fr.icon, false);
                _gmEntries.Add(card);
            }

            // 4) Characters
            foreach (var ch in gi.characterData)
            {
                var title = string.IsNullOrWhiteSpace(ch.characterName) ? $"Char {ch.characterId}" : ch.characterName;
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMEntryContainer);
                card.Setup(this, GMItemType.Character, ch.characterId.ToString(), title, ch.icon, false);
                _gmEntries.Add(card);
            }

            // 5) Inventory Items
            foreach (var inv in gi.inventoryItems)
            {
                var title = string.IsNullOrWhiteSpace(inv.title) ? inv.itemId : inv.title;
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMEntryContainer);
                card.Setup(this, GMItemType.InventoryItem, inv.itemId, title, inv.itemIcon, false);
                _gmEntries.Add(card);
            }
        }

        private async UniTaskVoid SendGmGiftMailAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null)
            {
                await SetStatusAsync(view.statusSendGift, "Backend not ready.", 2f);
                return;
            }

            if (_gmSelected.Count == 0)
            {
                await SetStatusAsync(view.statusSendGift, "Select one or more items.", 2f);
                return;
            }

            string title = view.gmMailTitleInput ? view.gmMailTitleInput.text : "GM Gift";
            string body = view.gmMailMessageInput ? view.gmMailMessageInput.text : "";

            int amount = 1;
            if (view.gmMailDurationInput) int.TryParse(view.gmMailDurationInput.text, out amount);
            var unit = DurationType.Seconds;
            if (view.gmMailDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType));
                int index = Mathf.Clamp(view.gmMailDurationType.value, 0, names.Length - 1);
                unit = Enum.Parse<DurationType>(names[index]);
            }
            int expiresSeconds = ToSeconds(Mathf.Max(1, amount), unit);

            // monta anexos
            var attachments = new System.Collections.Generic.List<GMGiftAttachmentDto>();
            foreach (var e in _gmSelected)
                attachments.Add(e.ToDto());

            await SetStatusAsync(view.statusSendGift, "Sending GM mail...", 1.2f);

            var res = await svc.GM_SendGiftMailAsync(
                title: title,
                message: body,
                expiresSeconds: expiresSeconds,
                items: attachments,    
                audience: "ALL",
                targetUserId: null
            );

            if (res.Success)
                await SetStatusAsync(view.statusSendGift, "Mail sent to ALL players.", 2f);
            else
                await SetStatusAsync(view.statusSendGift, $"Failed: {res.Reason ?? "error"}", 2f);
        }

        // ───────── Search & Render Profile ─────────
        private async UniTaskVoid SearchPlayerAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null) return;

            string nick = (view.playerNickInput?.text ?? "").Trim();
            if (string.IsNullOrEmpty(nick))
            {
                await SetStatusAsync(view.statusPlayerAccountChange, "Enter a nickname.", 2f);
                return;
            }

            _currentFoundPlayer = null;
            SafeSet(view.playerProfileObj, false);
            ClearTransform(view.playerSearchCharacterContainer);

            var (found, profile, error) = await svc.GM_FindPlayerByNicknameAsync(nick);
            if (!found || profile == null)
            {
                await SetStatusAsync(view.statusPlayerAccountChange, error ?? "Player not found.", 2f);
                return;
            }

            _currentFoundPlayer = profile;
            await RenderFoundProfileAsync(profile);
        }

        private async UniTask RenderFoundProfileAsync(GMPlayerProfileDto p)
        {
            // Icon & frame
            if (view.playerIcon) view.playerIcon.sprite = FindIconSprite(p.iconId);
            if (view.playerFrame) view.playerFrame.sprite = FindFrameSprite(p.frameId);

            if (view.playerNickname) view.playerNickname.text = p.displayName;
            if (view.playerId) view.playerId.text = $"ID: {p.userId}";

            // Rank
            if (view.playerRanking)
            {
                var rank = p.rank?.rank ?? 0;
                var score = p.rank?.score ?? 0;
                view.playerRanking.text = (rank > 0) ? $"Rank #{rank} (Score {score})" : "(Unranked)";
            }

            // Presence
            if (view.playerPresenceStatus) view.playerPresenceStatus.text = p.isOnline ? "Online" : "Offline";
            SetPresenceVisual(p.isOnline);
            if (view.playerActivity) view.playerActivity.text = DescribeActivity(p);

            // Account
            var accStatus = p.account?.status ?? "REGULAR";
            if (view.playerAccountStatus) view.playerAccountStatus.text = accStatus;
            SetAccountStatusVisual(accStatus);

            // Ban/Unban buttons
            if (view.banPlayerButton) view.banPlayerButton.interactable = string.Equals(p.account?.status, "REGULAR", StringComparison.OrdinalIgnoreCase);
            if (view.unbanPlayerButton) view.unbanPlayerButton.interactable = string.Equals(p.account?.status, "BANNED", StringComparison.OrdinalIgnoreCase);

            // Favorite character preview
            SpawnFavouriteCharacterIn(view.playerSearchCharacterContainer, p.favouriteCharacterId);

            SafeSet(view.playerProfileObj, true);
            await UniTask.Yield();
        }

        private string DescribeActivity(GMPlayerProfileDto p)
        {
            if (!p.isOnline) return "Offline";
            if (!string.IsNullOrEmpty(p.currentRoomId))
            {
                if (!string.IsNullOrEmpty(p.currentRoomType))
                    return $"{p.currentRoomType} ({p.currentRoomId})";
                return $"In Room ({p.currentRoomId})";
            }
            return "Online (Idle)";
        }

        // ───────── Ban / Unban ─────────
        private async UniTaskVoid BanCurrentPlayerAsync(bool permanent)
        {
            if (_currentFoundPlayer == null)
            {
                await SetStatusAsync(view.statusPlayerAccountChange, "No player selected.", 2f);
                return;
            }

            var svc = BackendManager.Service;
            await SetStatusAsync(view.statusPlayerAccountChange, "Banning...", 1.0f);
            var res = await svc.GM_BanAsync(_currentFoundPlayer.userId, permanent, "GM Panel");

            if (res.Success)
            {
                view.playerAccountStatus.text = "BANNED";
                SetAccountStatusVisual("BANNED");
                if (view.banPlayerButton) view.banPlayerButton.interactable = false;
                if (view.unbanPlayerButton) view.unbanPlayerButton.interactable = true;
                await SetStatusAsync(view.statusPlayerAccountChange, "Player banned.", 2f);
            }
            else
            {
                await SetStatusAsync(view.statusPlayerAccountChange, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        private async UniTaskVoid UnbanCurrentPlayerAsync()
        {
            if (_currentFoundPlayer == null)
            {
                await SetStatusAsync(view.statusPlayerAccountChange, "No player selected.", 2f);
                return;
            }

            var svc = BackendManager.Service;
            await SetStatusAsync(view.statusPlayerAccountChange, "Unbanning...", 1.0f);
            var res = await svc.GM_UnbanAsync(_currentFoundPlayer.userId);

            if (res.Success)
            {
                view.playerAccountStatus.text = "REGULAR";
                SetAccountStatusVisual("REGULAR");
                if (view.banPlayerButton) view.banPlayerButton.interactable = true;
                if (view.unbanPlayerButton) view.unbanPlayerButton.interactable = false;
                await SetStatusAsync(view.statusPlayerAccountChange, "Player unbanned.", 2f);
            }
            else
            {
                await SetStatusAsync(view.statusPlayerAccountChange, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        // ───────── Player Mail Panel ─────────
        private void OpenPlayerMailPanel()
        {
            if (_currentFoundPlayer == null) return;
            SafeSet(view.playerMailPanel, true);
            RebuildPlayerGMItemsList();
        }

        private void RebuildPlayerGMItemsList()
        {
            // clear
            foreach (var e in _playerGmEntries)
                if (e) Destroy(e.gameObject);
            _playerGmEntries.Clear();
            _playerGmSelected.Clear();
            ClearTransform(view.itemGMPlayerEntryContainer);

            if (!view.itemGMPlayerEntryContainer || !view.itemGMEntryPrefab || GameInstance.Singleton == null) return;
            var gi = GameInstance.Singleton;

            // Currencies
            foreach (var c in gi.currencyData)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMPlayerEntryContainer);
                card.Setup(this, GMItemType.Currency, c.coinID, c.coinID, c.icon, true);
                _playerGmEntries.Add(card);
            }
            // Icons
            foreach (var ic in gi.iconItems)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMPlayerEntryContainer);
                card.Setup(this, GMItemType.Icon, ic.iconId, ic.iconId, ic.icon, false);
                _playerGmEntries.Add(card);
            }
            // Frames
            foreach (var fr in gi.frameItems)
            {
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMPlayerEntryContainer);
                card.Setup(this, GMItemType.Frame, fr.frameId, fr.frameId, fr.icon, false);
                _playerGmEntries.Add(card);
            }
            // Characters
            foreach (var ch in gi.characterData)
            {
                var title = string.IsNullOrWhiteSpace(ch.characterName) ? $"Char {ch.characterId}" : ch.characterName;
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMPlayerEntryContainer);
                card.Setup(this, GMItemType.Character, ch.characterId.ToString(), title, ch.icon, false);
                _playerGmEntries.Add(card);
            }
            // Inventory Items
            foreach (var inv in gi.inventoryItems)
            {
                var title = string.IsNullOrWhiteSpace(inv.title) ? inv.itemId : inv.title;
                var card = Instantiate(view.itemGMEntryPrefab, view.itemGMPlayerEntryContainer);
                card.Setup(this, GMItemType.InventoryItem, inv.itemId, title, inv.itemIcon, false);
                _playerGmEntries.Add(card);
            }
        }

        private async UniTaskVoid SendPlayerMailAsync()
        {
            if (_currentFoundPlayer == null)
            {
                await SetStatusAsync(view.statusPlayerMailSend, "No player selected.", 2f);
                return;
            }

            var svc = BackendManager.Service;
            if (svc == null)
            {
                await SetStatusAsync(view.statusPlayerMailSend, "Backend not ready.", 2f);
                return;
            }

            if (_playerGmSelected.Count == 0)
            {
                await SetStatusAsync(view.statusPlayerMailSend, "Select one or more items.", 2f);
                return;
            }

            string title = view.playerMailTitleInput ? view.playerMailTitleInput.text : "GM Gift";
            string body = view.playerMailMessageInput ? view.playerMailMessageInput.text : "";

            int amount = 1;
            if (view.playerMailDurationInput) int.TryParse(view.playerMailDurationInput.text, out amount);
            var unit = DurationType.Seconds;
            if (view.playerMailDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType));
                int index = Mathf.Clamp(view.playerMailDurationType.value, 0, names.Length - 1);
                unit = Enum.Parse<DurationType>(names[index]);
            }
            int expiresSeconds = ToSeconds(Mathf.Max(1, amount), unit);

            var attachments = new List<GMGiftAttachmentDto>();
            foreach (var e in _playerGmSelected)
                attachments.Add(e.ToDto());

            await SetStatusAsync(view.statusPlayerMailSend, "Sending mail...", 1.0f);

            var res = await svc.GM_SendGiftMailAsync(
                title: title,
                message: body,
                expiresSeconds: expiresSeconds,
                items: attachments,
                audience: "USER",
                targetUserId: _currentFoundPlayer.userId,
                requiresConfirm: true
            );

            if (res.Success)
            {
                await SetStatusAsync(view.statusPlayerMailSend, "Mail sent.", 2f);
                SafeSet(view.playerMailPanel, false); // close panel on success
            }
            else
            {
                await SetStatusAsync(view.statusPlayerMailSend, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        #endregion

        #region Global Announcements

        private async UniTask RefreshCurrentAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null) return;

            var cur = await svc.GlobalMessage_FetchCurrentAsync();

            if (cur.has && cur.remainingSeconds > 0)
            {
                int secs = Mathf.Max(1, Mathf.Min(cur.remainingSeconds, cur.durationSeconds));
                SetCurrentLabel($"{cur.title}: {cur.text}");
                previewPanel?.ShowAnnouncement(cur.title, cur.text, secs);
            }
            else
            {
                SetCurrentLabel("(no current global announcement)");
                previewPanel?.HideNow();
            }
        }

        private async UniTaskVoid SendGlobalAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null) return;

            string title = view.newTitleMessageInput ? view.newTitleMessageInput.text : "Announcement";
            string body = view.newGlobalMessageInput ? view.newGlobalMessageInput.text : "";

            int.TryParse(view.messageDurationInput ? view.messageDurationInput.text : "5", out var popupSeconds);
            popupSeconds = Mathf.Max(1, popupSeconds);

            int.TryParse(view.messageEndsInput ? view.messageEndsInput.text : "1", out var amount);
            amount = Mathf.Max(1, amount);

            var unit = DurationType.Seconds;
            if (view.messageEndsDurationType)
            {
                var names = Enum.GetNames(typeof(DurationType));
                int index = Mathf.Clamp(view.messageEndsDurationType.value, 0, names.Length - 1);
                unit = Enum.Parse<DurationType>(names[index]);
            }

            var endsSeconds = ToSeconds(amount, unit);

            await SetStatusAsync(view.statusSendGlobalMessage, "Sending announcement...", 1.5f);

            var res = await svc.GlobalMessage_SetAsync(title, body, popupSeconds, endsSeconds);

            if (res.Success)
            {
                await SetStatusAsync(view.statusSendGlobalMessage, "Announcement sent successfully.", 2f);
                SetCurrentLabel($"{title}: {body}");
                previewPanel?.ShowAnnouncement(title, body, popupSeconds);
            }
            else
            {
                await SetStatusAsync(view.statusSendGlobalMessage, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        private async UniTaskVoid RemoveGlobalAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null) return;

            await SetStatusAsync(view.statusSendGlobalMessage, "Removing...", 1.5f);
            var res = await svc.GlobalMessage_ClearAsync();

            if (res.Success)
            {
                await SetStatusAsync(view.statusSendGlobalMessage, "Removed successfully.", 2f);
                SetCurrentLabel("(no current global announcement)");
                previewPanel?.HideNow();
            }
            else
            {
                await SetStatusAsync(view.statusSendGlobalMessage, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        private void OnGlobalMessage(string text, int durationSeconds)
        {
            SetCurrentLabel(text);
            previewPanel?.ShowAnnouncement("Announcement", text, durationSeconds);
        }

        private void OnGlobalMessageClear()
        {
            SetCurrentLabel("(no current global announcement)");
            previewPanel?.HideNow();
        }

        #endregion

        #region Map Events

        private void BuildEventMapList()
        {
            foreach (var e in _entries)
            {
                if (e) Destroy(e.gameObject);
            }
            _entries.Clear();
            _selectedEntry = null;

            if (!view.mapEventGMEntryContainer || !view.mapEventGMEntryPrefab) return;

            var source = (GameInstance.Singleton.mapInfoData)
                .Where(m => m != null && m.isEventMap)
                .ToArray();

            foreach (var map in source)
            {
                var entry = Instantiate(view.mapEventGMEntryPrefab, view.mapEventGMEntryContainer);
                entry.Setup(map, OnEntrySelected);
                _entries.Add(entry);
            }
        }

        private void OnEntrySelected(MapEventGMEntry entry)
        {
            _selectedEntry = entry;
            foreach (var e in _entries)
                e.SetSelected(e == entry);
        }

        private async UniTaskVoid StartSelectedMapEventAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null)
            {
                await SetStatusAsync(view.statusMapEvent, "Backend not ready.", 2f);
                return;
            }

            if (_selectedEntry == null || _selectedEntry.Data == null)
            {
                await SetStatusAsync(view.statusMapEvent, "Select an event map first.", 2f);
                return;
            }

            int.TryParse(view.eventDurationInput ? view.eventDurationInput.text : "1", out var amount);
            amount = Mathf.Max(1, amount);

            var unit = DurationType.Seconds;
            if (view.eventDurationType)
            {
                unit = (DurationType)Mathf.Clamp(view.eventDurationType.value, 0,
                    Enum.GetValues(typeof(DurationType)).Length - 1);
            }

            var durationSeconds = ToSeconds(amount, unit);
            var map = _selectedEntry.Data;
            var eventId = string.IsNullOrWhiteSpace(map.eventIdName)
                ? $"map-{map.mapId}"
                : map.eventIdName.Trim();

            await SetStatusAsync(view.statusMapEvent, "Starting event...", 1.5f);
            var res = await svc.MapEvent_StartAsync(
                map.mapId,
                eventId,
                durationSeconds,
                map.mapName,
                map.mapDescription
            );

            if (res.Success)
            {
                Debug.Log($"[GMPanel] Event started: {eventId} for map {map.mapId} ({durationSeconds}s)");
                await SetStatusAsync(view.statusMapEvent, $"Event '{eventId}' started.", 2f);
            }
            else
            {
                Debug.LogError($"[GMPanel] Start failed: {res.Reason}");
                await SetStatusAsync(view.statusMapEvent, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        private async UniTaskVoid StopAllMapEventsAsync()
        {
            var svc = BackendManager.Service;
            if (svc == null)
            {
                await SetStatusAsync(view.statusMapEvent, "Backend not ready.", 2f);
                return;
            }

            await SetStatusAsync(view.statusMapEvent, "Stopping all events...", 1.5f);
            var res = await svc.MapEvent_StopAllAsync();

            if (res.Success)
            {
                Debug.Log("[GMPanel] All events stopped.");
                await SetStatusAsync(view.statusMapEvent, "All events stopped.", 2f);
            }
            else
            {
                Debug.LogError($"[GMPanel] Stop all failed: {res.Reason}");
                await SetStatusAsync(view.statusMapEvent, $"Failed: {res.Reason ?? "error"}", 2f);
            }
        }

        #endregion

        #region Utilities

        private static int ToSeconds(int amount, DurationType unit)
        {
            return unit switch
            {
                DurationType.Seconds => Mathf.Max(1, amount),
                DurationType.Minutes => Mathf.Max(1, amount) * 60,
                DurationType.Hours => Mathf.Max(1, amount) * 3600,
                DurationType.Days => Mathf.Max(1, amount) * 86400,
                DurationType.Months => Mathf.Max(1, amount) * 2592000, // 30 days
                _ => Mathf.Max(1, amount)
            };
        }

        private void SetCurrentLabel(string text)
        {
            if (view.currentGlobalMessage) view.currentGlobalMessage.text = text ?? "";
        }

        public static async UniTask SetStatusAsync(TextMeshProUGUI target, string text, float durationSeconds)
        {
            if (target == null) return;
            target.text = text ?? string.Empty;

            await UniTask.Delay((int)(durationSeconds * 1000), cancellationToken: target.GetCancellationTokenOnDestroy());
            if (target != null) target.text = string.Empty;
        }

        private static void SafeSet(GameObject go, bool on)
        {
            if (go && go.activeSelf != on)
                go.SetActive(on);
        }

        private void OpenOnly(GameObject panelToOpen)
        {
            SafeSet(view.globalPlayersPanel, panelToOpen == view.globalPlayersPanel);
            SafeSet(view.searchPlayersPanel, panelToOpen == view.searchPlayersPanel);
            SafeSet(view.eventPanel, panelToOpen == view.eventPanel);
            SafeSet(view.globalMessagePanel, panelToOpen == view.globalMessagePanel);
        }

        private void SetPresenceVisual(bool isOnline)
        {
            if (view.playerPresenceStatus)
                view.playerPresenceStatus.color = isOnline ? OnlineGreen : OfflineGray;
        }

        private void SetAccountStatusVisual(string status)
        {
            bool banned = string.Equals(status, "BANNED", StringComparison.OrdinalIgnoreCase);

            if (view.playerAccountStatus)
                view.playerAccountStatus.color = banned ? StatusRed : StatusGreen;

            if (view.statusPlayerAccountChange)
                view.statusPlayerAccountChange.color = banned ? StatusRed : StatusGreen;
        }

        // ───────── Helpers (icons/frames/characters/containers) ─────────
        private Sprite FindIconSprite(string iconId)
        {
            if (string.IsNullOrEmpty(iconId) || GameInstance.Singleton == null) return null;
            var def = GameInstance.Singleton.iconItems.FirstOrDefault(i => i.iconId == iconId);
            return def ? def.icon : null;
        }
        private Sprite FindFrameSprite(string frameId)
        {
            if (string.IsNullOrEmpty(frameId) || GameInstance.Singleton == null) return null;
            var def = GameInstance.Singleton.frameItems.FirstOrDefault(f => f.frameId == frameId);
            return def ? def.icon : null;
        }
        private void SpawnFavouriteCharacterIn(Transform container, int favouriteCharacterId)
        {
            if (!container) return;
            ClearTransform(container);

            if (GameInstance.Singleton == null) return;
            var data = GameInstance.Singleton.GetCharacterDataById(favouriteCharacterId);
            if (data?.characterModel)
                Instantiate(data.characterModel, container);
        }
        private void ClearTransform(Transform t)
        {
            if (!t) return;
            foreach (Transform c in t) Destroy(c.gameObject);
        }

        #endregion
    }
}
