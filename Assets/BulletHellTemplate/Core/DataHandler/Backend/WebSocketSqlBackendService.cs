using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// WebSocket + SQL implementation of IBackendService.
    /// Uses dedicated handler classes to communicate with the backend server.
    /// Keeps API parity with OfflineBackendService to allow easy backend switching.
    /// </summary>
    public sealed partial class WebSocketSqlBackendService : IBackendService
    {
        /*──────────────────── FIELDS & PROPERTIES ─────*/

        private readonly WebsocketAuthHandler _auth;
        public WebsocketAuthHandler Auth => _auth;

        public WebSocketSqlBackendService(BackendSettings cfg)
        {
            _auth = new WebsocketAuthHandler(cfg.serverUrl);
        }

        /*──────────────────── HELPERS ─────────────────*/

        private static UniTask<RequestResult> NotImplementedRequestAsync(string methodName)
        {
            Debug.LogWarning($"[WebSocketSqlBackendService] {methodName} is not implemented on server.");
            return UniTask.FromResult(RequestResult.Fail($"{methodName} not implemented on WebSocket backend."));
        }

        private static UniTask<T> NotImplementedDataAsync<T>(string methodName, T defaultValue = default)
        {
            Debug.LogWarning($"[WebSocketSqlBackendService] {methodName} is not implemented on server.");
            return UniTask.FromResult(defaultValue);
        }

        /*──────────────────── EVENTS ──────────────────*/

        public event Action<CoopInviteData> Presence_OnCoopInvite
        {
            add => WebsocketPresenceHandler.OnCoopInvite += value;
            remove => WebsocketPresenceHandler.OnCoopInvite -= value;
        }

        public event Action<string, int> GlobalMessage_OnShow
        {
            add => WebsocketPresenceHandler.OnGlobalMessage += value;
            remove => WebsocketPresenceHandler.OnGlobalMessage -= value;
        }

        public event Action GlobalMessage_OnClear
        {
            add => WebsocketPresenceHandler.OnGlobalMessageClear += value;
            remove => WebsocketPresenceHandler.OnGlobalMessageClear -= value;
        }

        public event Action<MapEventStartedData> MapEvent_OnStart
        {
            add => WebsocketPresenceHandler.OnMapEventStart += value;
            remove => WebsocketPresenceHandler.OnMapEventStart -= value;
        }

        public event Action MapEvent_OnStopAll
        {
            add => WebsocketPresenceHandler.OnMapEventsStopAll += value;
            remove => WebsocketPresenceHandler.OnMapEventsStopAll -= value;
        }

        public event Action<int> Mail_OnBadgeChanged
        {
            add => WebsocketPresenceHandler.OnMailBadge += value;
            remove => WebsocketPresenceHandler.OnMailBadge -= value;
        }

        /*──────────────────── AUTH ────────────────────*/

        public async UniTask<RequestResult> AccountRegister(string email, string pass, string confirm)
        {
            var result = await WebsocketDataLoadHandler.RegisterAndLoadAsync(this, email, pass, confirm);
            if (result.Success)
                await WebsocketPresenceHandler.SetOnlineAsync(this);
            return result;
        }

        public async UniTask<RequestResult> AccountLogin(string email, string pass)
        {
            var result = await WebsocketDataLoadHandler.LoginAndLoadAsync(this, email, pass);
            if (result.Success)
                await WebsocketPresenceHandler.SetOnlineAsync(this);
            return result;
        }

        public async UniTask<RequestResult> PlayAsGuest()
        {
            var result = await WebsocketDataLoadHandler.GuestAndLoadAsync(this);
            if (result.Success)
                await WebsocketPresenceHandler.SetOnlineAsync(this);
            return result;
        }

        public async UniTask<bool> TryAutoLoginAsync()
        {
            bool success = await WebsocketDataLoadHandler.TryAutoLoginAndLoadAsync(this);
            if (success)
                await WebsocketPresenceHandler.SetOnlineAsync(this);
            return success;
        }

        public async UniTask Logout()
        {
            await WebsocketPresenceHandler.SetOfflineAsync();
            _auth.LogOut();
        }

        /*──────────────────── LOAD ────────────────────*/

        public UniTask<RequestResult> LoadAllAccountDataAsync() =>
            WebsocketDataLoadHandler.ApplyToPlayerSaveAsync(this);

        /*──────────────────── ACCOUNT ─────────────────*/

        public UniTask<RequestResult> ChangePlayerFrameAsync(string frameId) =>
            WebsocketProfileHandler.ChangePlayerFrameAsync(this, frameId);

        public UniTask<RequestResult> ChangePlayerIconAsync(string iconId) =>
            WebsocketProfileHandler.ChangePlayerIconAsync(this, iconId);

        public UniTask<RequestResult> ChangePlayerNameAsync(string newName) =>
            WebsocketProfileHandler.ChangePlayerNameAsync(this, newName);

        /*──────────────────── CURRENCY ────────────────*/

        public UniTask<RequestResult> InitCurrencyRechargeAsync() =>
            NotImplementedRequestAsync(nameof(InitCurrencyRechargeAsync));

        /*──────────────────── CHARACTERS & ITEMS ─────*/

        public UniTask<RequestResult> UpdateSelectedCharacterAsync(int characterId) =>
            WebsocketCharacterHandler.SelectCharacterAsync(this, characterId);

        public UniTask<RequestResult> UpdatePlayerCharacterFavouriteAsync(int characterId) =>
            WebsocketCharacterHandler.FavouriteCharacterAsync(this, characterId);

        public UniTask<RequestResult> UnlockCharacterSkin(int characterId, int skinId) =>
            WebsocketCharacterHandler.UnlockCharacterSkinAsync(this, characterId, skinId);

        public UniTask<RequestResult> UpdateCharacterSkin(int characterId, int skinId) =>
            WebsocketCharacterHandler.SetCharacterSkinAsync(this, characterId, skinId);

        public UniTask<RequestResult> UpdateCharacterLevelUP(int characterId) =>
            WebsocketCharacterHandler.LevelUpCharacterAsync(this, characterId);

        public UniTask<RequestResult> UpdateCharacterStatUpgradeAsync(StatUpgrade stat, CharacterStatsRuntime stats, int characterId) =>
            WebsocketCharacterHandler.TryUpgradeStatAsync(this, stat, stats, characterId);

        public UniTask<RequestResult> SetCharacterItemAsync(int characterId, string slotName, string uniqueItemGuid) =>
            WebsocketCharacterHandler.SetCharacterSlotItemAsync(this, characterId, slotName, uniqueItemGuid);

        /*──────────────────── PURCHASING ──────────────*/

        public UniTask<RequestResult> PurchaseShopItemAsync(ShopItem shopItem) =>
            WebsocketPurchasesHandler.PurchaseShopItemAsync(this, shopItem);

        public UniTask<RequestResult> ClaimBattlePassRewardAsync(BattlePassItem reward) =>
            WebsocketPurchasesHandler.ClaimBattlePassRewardAsync(this, reward);

        public UniTask<RequestResult> DeletePurchasedInventoryItemAsync(string uniqueItemGuid) =>
            WebsocketCharacterHandler.DeletePurchasedItemAsync(this, uniqueItemGuid);

        /*──────────────────── MAP / SCORE ─────────────*/

        public UniTask<RequestResult> CompleteGameSessionAsync(EndGameSessionData data) =>
            WebsocketProgressHandler.CompleteGameSessionAsync(this, data);

        public UniTask<List<ActiveMapEventDto>> MapEvent_ListActiveAsync() =>
            WebsocketGMEventsHandler.GetActiveEventsAsync(this);

        /*──────────────────── QUESTS / COUPON ─────────*/

        public UniTask<RequestResult> CompleteQuestAsync(int questId) =>
            WebsocketProgressHandler.CompleteQuestAsync(this, questId);

        public UniTask<RequestResult> RefreshQuestLevelProgressAsync() =>
            WebsocketProgressHandler.RefreshQuestLevelProgressAsync(this);

        public UniTask<RequestResult> RedeemCouponAsync(string code) =>
            WebsocketRewardsHandler.RedeemCouponAsync(this, code);

        /*──────────────────── BATTLE-PASS ─────────────*/

        public UniTask<RequestResult> UnlockBattlePassPremiumAsync() =>
            WebsocketPurchasesHandler.UnlockBattlePassPremiumAsync(this);

        public UniTask<DateTime> GetSeasonEndUtcAsync() =>
            NotImplementedDataAsync(nameof(GetSeasonEndUtcAsync), DateTime.UtcNow);

        /*──────────────────── INVENTORY ───────────────*/

        public UniTask<RequestResult> UpgradeInventoryItemAsync(string uniqueItemGuid, InventoryItem inventorySO) =>
            WebsocketInventoryHandler.UpgradeInventoryItemAsync(this, uniqueItemGuid, inventorySO);

        /*──────────────────── REWARDS (MAP/DAILY/NEW) ─*/

        public UniTask<RequestResult> ApplyMapRewardsAsync(MapCompletionRewardData mapCompletionData) =>
            WebsocketRewardsHandler.ApplyMapRewardsAsync(this, mapCompletionData);

        public UniTask<RequestResult> ClaimDailyRewardAsync(int day, BattlePassItem reward) =>
            WebsocketRewardsHandler.ClaimDailyRewardAsync(this, day, reward);

        public UniTask<RequestResult> ClaimNewPlayerRewardAsync(int day, BattlePassItem reward) =>
            WebsocketRewardsHandler.ClaimNewPlayerRewardAsync(this, day, reward);

        /*──────────────────── LEADERBOARD ─────────────*/

        public UniTask<int> GetCurrentSeasonAsync() =>
            NotImplementedDataAsync(nameof(GetCurrentSeasonAsync), 1);

        public UniTask<int> GetPlayerRankAsync() =>
            WebsocketProgressHandler.GetPlayerRankAsync(this);

        public UniTask<List<Dictionary<string, object>>> GetTopPlayersAsync(int limit = 20) =>
            WebsocketProgressHandler.GetTopPlayersAsync(this);

        /*──────────────────── DEBUG ───────────────────*/

        public UniTask<RequestResult> TestAddAccountExpAsync(int exp) =>
            WebsocketExpHandler.AddAccountExpAsync(this, exp);

        public UniTask<RequestResult> TestAddCharacterExpAsync(int cid, int exp) =>
            WebsocketExpHandler.AddCharacterExpAsync(this, cid, exp);

        public UniTask<RequestResult> TestAddCharacterMasteryExpAsync(int cid, int exp) =>
            WebsocketExpHandler.AddCharacterMasteryExpAsync(this, cid, exp);

        public UniTask<RequestResult> TestAddBattlePassXpAsync(int amount) =>
            WebsocketExpHandler.AddBattlePassXpAsync(this, amount);

        /*──────────────────── PRESENCE ────────────────*/

        public UniTask<RequestResult> UpdatePlayerPresenceAsync(bool isOnline) =>
            isOnline
                ? WebsocketPresenceHandler.SetOnlineAsync(this)
                : WebsocketPresenceHandler.SetOfflineAsync();

        public UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync() =>
            WebsocketPresenceHandler.GetOnlinePlayersAsync(this);

        public UniTask<PlayerPresenceData> GetOwnPresenceAsync() =>
            WebsocketPresenceHandler.GetOwnPresenceAsync(this);

        public UniTask<RequestResult> Presence_SetRoomAsync(string roomId, string roomType, string mapName = null) =>
            WebsocketPresenceHandler.SetRoomAsync(roomId, roomType, mapName);

        public UniTask<RequestResult> Presence_ClearRoomAsync() =>
            WebsocketPresenceHandler.ClearRoomAsync();

        public UniTask<RequestResult> Presence_SendCoopInviteAsync(int toUserId, string roomId, string mapName, int capacity) =>
            WebsocketPresenceHandler.SendCoopInviteAsync(toUserId.ToString(), roomId, mapName, capacity);

        /*──────────────────── FRIENDS ─────────────────*/

        public UniTask<List<FriendSummaryData>> Friends_ListAsync(int limit = 100, int offset = 0) =>
            WebsocketFriendsHandler.Friends_ListAsync(this, limit, offset);

        public UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync() =>
            WebsocketFriendsHandler.Friends_ListPendingAsync(this);

        public UniTask<List<FriendSearchResult>> Friends_SearchByNameAsync(string prefix) =>
            WebsocketFriendsHandler.Friends_SearchAsync(this, prefix);

        public UniTask<RequestResult> Friends_SendRequestAsync(int toUserId) =>
            WebsocketFriendsHandler.Friends_SendRequestAsync(this, toUserId);

        public UniTask<RequestResult> Friends_AcceptAsync(int fromUserId) =>
            WebsocketFriendsHandler.Friends_AcceptAsync(this, fromUserId);

        public UniTask<RequestResult> Friends_RejectAsync(int fromUserId) =>
            WebsocketFriendsHandler.Friends_RejectAsync(this, fromUserId);

        public UniTask<RequestResult> Friends_RemoveAsync(int friendUserId) =>
            WebsocketFriendsHandler.Friends_RemoveAsync(this, friendUserId);

        public UniTask<RequestResult> Friends_BlockAsync(int targetUserId) =>
            WebsocketFriendsHandler.Friends_BlockAsync(this, targetUserId);

        public UniTask<RequestResult> Friends_UnblockAsync(int targetUserId) =>
            WebsocketFriendsHandler.Friends_UnblockAsync(this, targetUserId);

        public UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync() =>
            WebsocketFriendsHandler.Friends_ListBlockedAsync(this);

        public UniTask<RequestResult> Friends_StartRealtimeAsync() =>
            WebsocketFriendsHandler.StartRealtimeAsync(this);

        public UniTask<RequestResult> Friends_StopRealtimeAsync() =>
            WebsocketFriendsHandler.StopRealtimeAsync();

        public UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(List<int> ids) =>
            WebsocketFriendsHandler.Friends_GetUserSummariesAsync(this, ids);

        /*──────────────────── GLOBAL MESSAGE ──────────*/

        public UniTask<(bool hasMessage, string text, int remainingSeconds)> GlobalMessage_GetCurrentAsync() =>
            WebsocketGlobalHandler.GetCurrentAsync(this);

        public UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)> GlobalMessage_FetchCurrentAsync() =>
            WebsocketGlobalHandler.FetchCurrentAsync(this);

        public UniTask<RequestResult> GlobalMessage_SetAsync(string title, string text, int durationSeconds, int endsSeconds) =>
            WebsocketGlobalHandler.SetAsync(this, title, text, durationSeconds, endsSeconds);

        public UniTask<RequestResult> GlobalMessage_ClearAsync() =>
            WebsocketGlobalHandler.ClearAsync(this);

        /*──────────────────── GM / MAP EVENTS ─────────*/

        public UniTask<bool> IsSupportOrGmAsync() =>
            WebsocketGlobalHandler.IsSupportOrGmAsync(this);

        public UniTask<RequestResult> GM_SendGiftMailAsync(
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> items,
            string audience = "ALL",
            int? targetUserId = null,
            bool requiresConfirm = true) =>
            WebsocketGMGiftsHandler.SendMailAsync(this, title, message, expiresSeconds, items, audience, targetUserId, requiresConfirm);

        public UniTask<(bool found, GMPlayerProfileDto profile, string error)> GM_FindPlayerByNicknameAsync(string nickname) =>
            WebsocketGMPlayerHandler.FindByNicknameAsync(this, nickname);

        public UniTask<RequestResult> GM_BanAsync(int targetUserId, bool permanent = true, string reason = null, DateTime? untilUtc = null) =>
            WebsocketGMPlayerHandler.BanAsync(this, targetUserId, permanent, reason, untilUtc);

        public UniTask<RequestResult> GM_UnbanAsync(int targetUserId) =>
            WebsocketGMPlayerHandler.UnbanAsync(this, targetUserId);

        public UniTask<RequestResult> MapEvent_StartAsync(int mapId, string eventId, int durationSeconds, string name = null, string description = null) =>
            WebsocketGMEventsHandler.StartMapEventAsync(this, mapId, eventId, durationSeconds, name, description);

        public UniTask<RequestResult> MapEvent_StopAllAsync() =>
            WebsocketGMEventsHandler.StopAllMapEventsAsync(this);

        /*──────────────────── MAILBOX ─────────────────*/

        public UniTask<List<MailInboxItemDto>> Mail_ListInboxAsync() =>
            WebsocketMailHandler.ListInboxAsync(this);

        public UniTask<int> Mail_GetUnreadCountAsync() =>
            WebsocketMailHandler.GetUnreadCountAsync(this);

        public UniTask<RequestResult> Mail_MarkReadAsync(long inboxId) =>
            WebsocketMailHandler.MarkReadAsync(this, inboxId);

        public UniTask<RequestResult> Mail_ClaimAsync(MailInboxItemDto item) =>
            WebsocketMailHandler.ClaimAsync(this, item);

        public UniTask<RequestResult> Mail_DeleteAsync(long inboxId) =>
            WebsocketMailHandler.DeleteAsync(this, inboxId);
    }
}
