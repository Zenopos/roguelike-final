using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// Thin Firebase-backed implementation of IBackendService.
    /// Delegates operations to specialized Firebase handler classes.
    /// When FIREBASE is not defined, this behaves as a MonoBehaviour stub.
    /// </summary>
    public sealed partial class FirebaseBackendService :
#if FIREBASE
        IBackendService
#else
        MonoBehaviour
#endif
    {
        /*──────────────────── EVENTS ───────────────────*/

#pragma warning disable CS0067 // Events declared for IBackendService compatibility in offline backend.

        /// <summary>
        /// Invoked when a coop invite is received (not used in offline mode).
        /// </summary>
        public event Action<CoopInviteData> Presence_OnCoopInvite;

        /// <summary>
        /// Invoked when a global message should be shown (not used in offline mode).
        /// </summary>
        public event Action<string, int> GlobalMessage_OnShow;

        /// <summary>
        /// Invoked when a global message should be cleared (not used in offline mode).
        /// </summary>
        public event Action GlobalMessage_OnClear;

        /// <summary>
        /// Invoked when a map event starts (not used in offline mode).
        /// </summary>
        public event Action<MapEventStartedData> MapEvent_OnStart;

        /// <summary>
        /// Invoked when all map events are stopped (not used in offline mode).
        /// </summary>
        public event Action MapEvent_OnStopAll;

        /// <summary>
        /// Invoked when the mail unread badge changes (not used in offline mode).
        /// </summary>
        public event Action<int> Mail_OnBadgeChanged;

#pragma warning restore CS0067

#if FIREBASE
        /*──────────────────── HELPERS ─────────────────*/

        private static UniTask<RequestResult> NotImplementedRequestAsync(string methodName)
        {
            Debug.LogWarning($"[FirebaseBackendService] {methodName} is not implemented.");
            return UniTask.FromResult(RequestResult.Fail($"{methodName} not implemented in Firebase backend."));
        }

        private static UniTask<T> NotImplementedDataAsync<T>(string methodName, T defaultValue = default)
        {
            Debug.LogWarning($"[FirebaseBackendService] {methodName} is not implemented.");
            return UniTask.FromResult(defaultValue);
        }

        /*──────────────────── AUTH ────────────────────*/

        public UniTask<RequestResult> AccountLogin(string email, string pass) =>
            FirebaseAuthHandler.LoginWithEmailAsync(email, pass);

        public UniTask<RequestResult> AccountRegister(string email, string pass, string confirmPass) =>
            FirebaseAuthHandler.RegisterWithEmailAsync(email, pass, confirmPass);

        public UniTask<RequestResult> PlayAsGuest() =>
            FirebaseAuthHandler.SignInAnonymouslyAsync();

        public UniTask<bool> TryAutoLoginAsync() =>
            FirebaseAuthHandler.TryAutoLoginAsync();

        public UniTask Logout() =>
            FirebaseAuthHandler.LogoutAsync();

        /*──────────────────── LOAD ────────────────────*/

        public UniTask<RequestResult> LoadAllAccountDataAsync() =>
            FirebaseAuthHandler.LoadAllAccountDataAsync();

        /*──────────────────── ACCOUNT ─────────────────*/

        public UniTask<RequestResult> ChangePlayerNameAsync(string newName) =>
            FirebaseProfileHandler.ChangePlayerNameAsync(newName);

        public UniTask<RequestResult> ChangePlayerIconAsync(string iconId) =>
            FirebaseProfileHandler.ChangePlayerIconAsync(iconId);

        public UniTask<RequestResult> ChangePlayerFrameAsync(string frameId) =>
            FirebaseProfileHandler.ChangePlayerFrameAsync(frameId);

        /*──────────────────── CURRENCY ────────────────*/

        public UniTask<RequestResult> InitCurrencyRechargeAsync() =>
            NotImplementedRequestAsync(nameof(InitCurrencyRechargeAsync));

        /*──────────────────── CHARACTERS & ITEMS ─────*/

        public UniTask<RequestResult> UpdateSelectedCharacterAsync(int characterId) =>
            FirebaseCharacterHandler.TrySelectCharacterAsync(characterId);

        public UniTask<RequestResult> UpdatePlayerCharacterFavouriteAsync(int characterId) =>
            FirebaseCharacterHandler.UpdatePlayerCharacterFavouriteAsync(characterId);

        public UniTask<RequestResult> UnlockCharacterSkin(int characterId, int skinId) =>
            FirebaseCharacterHandler.TryUnlockCharacterSkinAsync(characterId, skinId);

        public UniTask<RequestResult> UpdateCharacterSkin(int characterId, int skinId) =>
            FirebaseCharacterHandler.UpdateCharacterSkinAsync(characterId, skinId);

        public UniTask<RequestResult> UpdateCharacterLevelUP(int characterId) =>
            FirebaseCharacterHandler.TryCharacterLevelUpAsync(characterId);

        public UniTask<RequestResult> UpdateCharacterStatUpgradeAsync(StatUpgrade stat, CharacterStatsRuntime stats, int characterId) =>
            FirebaseCharacterHandler.TryUpgradeStatAsync(stat, stats, characterId);

        public UniTask<RequestResult> SetCharacterItemAsync(int characterId, string slotName, string uniqueItemGuid) =>
            FirebaseCharacterHandler.SetCharacterSlotItemAsync(characterId, slotName, uniqueItemGuid);

        /*──────────────────── PURCHASING ──────────────*/

        public UniTask<RequestResult> PurchaseShopItemAsync(ShopItem shopItem) =>
            FirebasePurchasesHandler.PurchaseShopItemAsync(shopItem);

        public UniTask<RequestResult> UpgradeInventoryItemAsync(string uniqueItemGuid, InventoryItem inventorySO) =>
            FirebasePurchasesHandler.UpgradeInventoryItemAsync(uniqueItemGuid, inventorySO);

        public UniTask<RequestResult> DeletePurchasedInventoryItemAsync(string uniqueItemGuid) =>
            FirebasePurchasesHandler.DeletePurchasedInventoryItemAsync(uniqueItemGuid);

        public UniTask<RequestResult> UnlockBattlePassPremiumAsync() =>
            FirebasePurchasesHandler.TryUnlockBattlePassPremiumAsync();

        public UniTask<RequestResult> ClaimBattlePassRewardAsync(BattlePassItem reward) =>
            FirebasePurchasesHandler.ClaimBattlePassRewardAsync(reward);

        /*──────────────────── MAP / SCORE ─────────────*/

        public UniTask<RequestResult> CompleteGameSessionAsync(EndGameSessionData sessionData) =>
            FirebaseProgressHandler.CompleteGameSessionAsync(sessionData);

        public UniTask<List<ActiveMapEventDto>> MapEvent_ListActiveAsync() =>
            FirebaseGMEventsHandler.GetActiveEventsAsync();

        /*──────────────────── QUESTS / COUPON ─────────*/

        public UniTask<RequestResult> CompleteQuestAsync(int questId) =>
            FirebaseProgressHandler.TryCompleteQuestAsync(questId);

        public UniTask<RequestResult> RefreshQuestLevelProgressAsync() =>
            FirebaseProgressHandler.RefreshLevelBasedProgressAsync();

        public UniTask<RequestResult> RedeemCouponAsync(string code) =>
            FirebaseRewardsHandler.RedeemCouponAsync(code);

        /*──────────────────── BATTLE-PASS ─────────────*/

        public UniTask<RequestResult> ApplyMapRewardsAsync(MapCompletionRewardData data) =>
            FirebaseRewardsHandler.ApplyMapRewardsAsync(data);

        public UniTask<RequestResult> ClaimDailyRewardAsync(int day, BattlePassItem reward) =>
            FirebaseRewardsHandler.ClaimDailyRewardAsync(day, reward);

        public UniTask<RequestResult> ClaimNewPlayerRewardAsync(int day, BattlePassItem reward) =>
            FirebaseRewardsHandler.ClaimNewPlayerRewardAsync(day, reward);

        public UniTask<DateTime> GetSeasonEndUtcAsync() =>
            NotImplementedDataAsync(nameof(GetSeasonEndUtcAsync), DateTime.UtcNow);

        /*──────────────────── INVENTORY ───────────────*/

        // Already covered via Upgrade/Delete in purchasing section (kept as-is for IBackendService parity).

        /*──────────────────── LEADERBOARD ─────────────*/

        public UniTask<int> GetPlayerRankAsync() =>
            FirebaseRankingHandler.GetPlayerRankAsync();

        public UniTask<List<Dictionary<string, object>>> GetTopPlayersAsync(int limit = 20) =>
            FirebaseRankingHandler.GetTopPlayersAsync(limit);

        public UniTask<int> GetCurrentSeasonAsync() =>
            NotImplementedDataAsync(nameof(GetCurrentSeasonAsync), 1);

        /*──────────────────── DEBUG ───────────────────*/

        public UniTask<RequestResult> TestAddAccountExpAsync(int exp) =>
            FirebaseExpHandler.AddAccountExpAsync(exp);

        public UniTask<RequestResult> TestAddCharacterExpAsync(int cid, int exp) =>
            FirebaseExpHandler.AddCharacterExpAsync(cid, exp);

        public UniTask<RequestResult> TestAddCharacterMasteryExpAsync(int cid, int exp) =>
            FirebaseExpHandler.AddCharacterMasteryExpAsync(cid, exp);

        public UniTask<RequestResult> TestAddBattlePassXpAsync(int amount) =>
            FirebaseExpHandler.AddBattlePassXpAsync(amount);

        /*──────────────────── PRESENCE (FIREBASE) ─────────────────*/

        public UniTask<RequestResult> UpdatePlayerPresenceAsync(bool isOnline) =>
            isOnline
                ? FirebasePresenceHandler.SetOnlineAsync()
                : FirebasePresenceHandler.SetOfflineAsync();

        public UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync() =>
            FirebasePresenceHandler.GetOnlinePlayersAsync();

        public UniTask<PlayerPresenceData> GetOwnPresenceAsync() =>
            FirebasePresenceHandler.GetOwnPresenceAsync();

        public UniTask<RequestResult> Presence_SetRoomAsync(string roomId, string roomType, string mapName = null) =>
            FirebasePresenceHandler.SetRoomAsync(roomId, roomType, mapName);

        public UniTask<RequestResult> Presence_ClearRoomAsync() =>
            FirebasePresenceHandler.ClearRoomAsync();

        public UniTask<RequestResult> Presence_SendCoopInviteAsync(int toUserId, string roomId, string mapName, int capacity) =>
            FirebasePresenceHandler.SendCoopInviteAsync(toUserId, roomId, mapName, capacity);

        /*──────────────────── FRIENDS ─────────────────*/

        public UniTask<List<FriendSummaryData>> Friends_ListAsync(int limit = 100, int offset = 0) =>
            FirebaseFriendsHandler.Friends_ListAsync(limit, offset);

        public async UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync() =>
            await FirebaseFriendsHandler.Friends_ListPendingAsync();

        public UniTask<List<FriendSearchResult>> Friends_SearchByNameAsync(string prefix) =>
            FirebaseFriendsHandler.Friends_SearchByNameAsync(prefix);

        public UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(List<int> ids) =>
            FirebaseFriendsHandler.Friends_GetUserSummariesAsync(ids);

        public UniTask<RequestResult> Friends_SendRequestAsync(int toUserId) =>
            FirebaseFriendsHandler.Friends_SendRequestAsync(toUserId);

        public UniTask<RequestResult> Friends_AcceptAsync(int fromUserId) =>
            FirebaseFriendsHandler.Friends_AcceptAsync(fromUserId);

        public UniTask<RequestResult> Friends_RejectAsync(int fromUserId) =>
            FirebaseFriendsHandler.Friends_RejectAsync(fromUserId);

        public UniTask<RequestResult> Friends_RemoveAsync(int friendUserId) =>
            FirebaseFriendsHandler.Friends_RemoveAsync(friendUserId);

        public UniTask<RequestResult> Friends_BlockAsync(int targetUserId) =>
            FirebaseFriendsHandler.Friends_BlockAsync(targetUserId);

        public UniTask<RequestResult> Friends_UnblockAsync(int targetUserId) =>
            FirebaseFriendsHandler.Friends_UnblockAsync(targetUserId);

        public UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync() =>
            FirebaseFriendsHandler.Friends_ListBlockedAsync();

        public UniTask<RequestResult> Friends_StartRealtimeAsync() =>
            UniTask.FromResult(RequestResult.Ok()); 

        public UniTask<RequestResult> Friends_StopRealtimeAsync() =>
            UniTask.FromResult(RequestResult.Ok()); 

        /*──────────────────── GLOBAL MESSAGE ──────────*/

        public UniTask<(bool hasMessage, string text, int remainingSeconds)> GlobalMessage_GetCurrentAsync() =>
            FirebaseGlobalMessageHandler.GetCurrentAsync();

        public UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)>
            GlobalMessage_FetchCurrentAsync() =>
            FirebaseGlobalMessageHandler.FetchCurrentAsync();

        public UniTask<RequestResult> GlobalMessage_SetAsync(string title, string text, int durationSeconds, int endsSeconds) =>
            FirebaseGlobalMessageHandler.SetAsync(title, text, durationSeconds, endsSeconds);

        public UniTask<RequestResult> GlobalMessage_ClearAsync() =>
            FirebaseGlobalMessageHandler.ClearAsync();

        /*──────────────────── GM / MAP EVENTS ─────────*/

        public UniTask<RequestResult> GM_SendGiftMailAsync(
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> items,
            string audience = "ALL",
            int? targetUserId = null,
            bool requiresConfirm = true) =>
            FirebaseGMGiftsHandler.SendMailAsync(title, message, expiresSeconds, items, audience, targetUserId, requiresConfirm);

        public UniTask<(bool found, GMPlayerProfileDto profile, string error)> GM_FindPlayerByNicknameAsync(string nickname) =>
            FirebaseGMPlayerHandler.FindByNicknameAsync(nickname);

        public UniTask<RequestResult> GM_BanAsync(int targetUserId, bool permanent = true, string reason = null, DateTime? untilUtc = null) =>
            FirebaseGMPlayerHandler.BanAsync(targetUserId, permanent, reason, untilUtc);

        public UniTask<RequestResult> GM_UnbanAsync(int targetUserId) =>
            FirebaseGMPlayerHandler.UnbanAsync(targetUserId);

        public UniTask<RequestResult> MapEvent_StartAsync(
            int mapId,
            string eventId,
            int durationSeconds,
            string name = null,
            string description = null) =>
            FirebaseGMEventsHandler.StartMapEventAsync(mapId, eventId, durationSeconds, name, description);

        public UniTask<RequestResult> MapEvent_StopAllAsync() =>
            FirebaseGMEventsHandler.StopAllMapEventsAsync();

        public UniTask<bool> IsSupportOrGmAsync() =>
            FirebaseGlobalHandler.IsSupportOrGmAsync();

        /*──────────────────── MAILBOX ─────────────────*/

        public UniTask<List<MailInboxItemDto>> Mail_ListInboxAsync() =>
            FirebaseMailHandler.ListInboxAsync();

        public UniTask<int> Mail_GetUnreadCountAsync() =>
            FirebaseMailHandler.GetUnreadCountAsync();

        public UniTask<RequestResult> Mail_MarkReadAsync(long inboxId) =>
            FirebaseMailHandler.MarkReadAsync(inboxId);

        public UniTask<RequestResult> Mail_ClaimAsync(MailInboxItemDto item) =>
            FirebaseMailHandler.ClaimAsync(item);

        public UniTask<RequestResult> Mail_DeleteAsync(long inboxId) =>
            FirebaseMailHandler.DeleteAsync(inboxId);

#endif
    }
}
