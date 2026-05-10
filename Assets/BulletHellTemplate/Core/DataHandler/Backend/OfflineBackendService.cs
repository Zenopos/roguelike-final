using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// Offline/local implementation of IBackendService.
    /// Uses PlayerSave and Offline* handlers to simulate backend behavior without any network calls.
    /// Unimplemented features will only log a short warning instead of throwing exceptions.
    /// </summary>
    public sealed class OfflineBackendService : IBackendService
    {
        /*──────────────────── HELPERS ──────────────────*/

        private static UniTask<RequestResult> NotImplementedRequestAsync(string methodName)
        {
            Debug.LogWarning($"[OfflineBackendService] {methodName} is not implemented.");
            return UniTask.FromResult(RequestResult.Fail($"{methodName} not implemented in offline backend."));
        }

        private static UniTask<T> NotImplementedDataAsync<T>(string methodName, T defaultValue = default)
        {
            Debug.LogWarning($"[OfflineBackendService] {methodName} is not implemented.");
            return UniTask.FromResult(defaultValue);
        }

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

        /*──────────────────── AUTH ────────────────────*/

        public UniTask<RequestResult> AccountLogin(string email, string pass) =>
            NotImplementedRequestAsync(nameof(AccountLogin));

        public UniTask<RequestResult> AccountRegister(string email, string pass, string confirmPass) =>
            NotImplementedRequestAsync(nameof(AccountRegister));

        public UniTask<RequestResult> PlayAsGuest() =>
            UniTask.FromResult(RequestResult.Ok());

        public async UniTask<bool> TryAutoLoginAsync()
        {
            var playerName = PlayerSave.GetPlayerName();
            if (string.IsNullOrWhiteSpace(playerName))
            {
                string guestName = $"Guest-{UnityEngine.Random.Range(10000, 99999)}";
                PlayerSave.SetPlayerName(guestName);

                var unlockedIcon = GameInstance.Singleton.iconItems.FirstOrDefault(icon => icon.isUnlocked);
                if (unlockedIcon != null)
                    PlayerSave.SetPlayerIcon(unlockedIcon.iconId);

                var unlockedFrame = GameInstance.Singleton.frameItems.FirstOrDefault(frame => frame.isUnlocked);
                if (unlockedFrame != null)
                    PlayerSave.SetPlayerFrame(unlockedFrame.frameId);

                foreach (var currency in GameInstance.Singleton.currencyData)
                {
                    MonetizationManager.SetCurrency(currency.coinID, currency.initialAmount);
                }
            }

            await UniTask.Yield();
            return true;
        }

        public UniTask Logout()
        {
            Debug.LogWarning("[OfflineBackendService] Logout is not implemented.");
            return UniTask.CompletedTask;
        }

        /*──────────────────── LOAD ────────────────────*/

        public UniTask<RequestResult> LoadAllAccountDataAsync() =>
            UniTask.FromResult(RequestResult.Ok());

        /*──────────────────── ACCOUNT ─────────────────*/

        public UniTask<RequestResult> ChangePlayerNameAsync(string newName) =>
            UniTask.FromResult(OfflineProfileHandler.ChangePlayerName(newName));

        public UniTask<RequestResult> ChangePlayerIconAsync(string iconId) =>
            UniTask.FromResult(OfflineProfileHandler.ChangePlayerIcon(iconId));

        public UniTask<RequestResult> ChangePlayerFrameAsync(string frameId) =>
            UniTask.FromResult(OfflineProfileHandler.ChangePlayerFrame(frameId));

        /*──────────────────── CURRENCY ────────────────*/

        public UniTask<RequestResult> InitCurrencyRechargeAsync() =>
            OfflineRechargeHandler.StartAsync();

        /*──────────────────── CHARACTERS & ITEMS ─────*/

        public UniTask<RequestResult> UpdateSelectedCharacterAsync(int characterId) =>
            UniTask.FromResult(OfflineCharacterHandler.TrySelectCharacterAsync(characterId));

        public UniTask<RequestResult> UpdatePlayerCharacterFavouriteAsync(int characterId) =>
            UniTask.FromResult(OfflineCharacterHandler.UpdatePlayerCharacterFavouriteAsync(characterId));

        public UniTask<RequestResult> UnlockCharacterSkin(int characterId, int skinId) =>
            UniTask.FromResult(OfflineCharacterHandler.TryUnlockCharacterSkin(characterId, skinId));

        public UniTask<RequestResult> UpdateCharacterSkin(int characterId, int skinId) =>
            UniTask.FromResult(OfflineCharacterHandler.UpdateCharacterSkin(characterId, skinId));

        public UniTask<RequestResult> UpdateCharacterLevelUP(int characterId) =>
            UniTask.FromResult(OfflineCharacterHandler.TryCharacterLevelUp(characterId));

        public UniTask<RequestResult> UpdateCharacterStatUpgradeAsync(StatUpgrade stat, CharacterStatsRuntime stats, int characterId) =>
            UniTask.FromResult(OfflineCharacterHandler.TryUpgradeStat(stat, stats, characterId));

        public UniTask<RequestResult> SetCharacterItemAsync(int characterId, string slotName, string uniqueItemGuid) =>
            UniTask.FromResult(OfflineCharacterHandler.SetCharacterSlotItem(characterId, slotName, uniqueItemGuid));

        /*──────────────────── PURCHASING ──────────────*/

        public UniTask<RequestResult> PurchaseShopItemAsync(ShopItem shopItem) =>
            UniTask.FromResult(OfflinePurchasesHandler.PurchaseShopItem(shopItem));

        public UniTask<RequestResult> ClaimBattlePassRewardAsync(BattlePassItem reward) =>
            UniTask.FromResult(OfflinePurchasesHandler.ClaimBattlePassReward(reward));

        public UniTask<RequestResult> DeletePurchasedInventoryItemAsync(string uniqueItemGuid) =>
            UniTask.FromResult(OfflineCharacterHandler.DeletePurchasedItem(uniqueItemGuid));

        /*──────────────────── MAP / SCORE ─────────────*/

        public UniTask<RequestResult> CompleteGameSessionAsync(EndGameSessionData sessionData) =>
            UniTask.FromResult(OfflineProgressHandler.CompleteGameSession(sessionData));

        /*──────────────────── QUESTS / COUPON ─────────*/

        public UniTask<RequestResult> CompleteQuestAsync(int questId) =>
            UniTask.FromResult(OfflineProgressHandler.TryCompleteQuest(questId));

        public UniTask<RequestResult> RefreshQuestLevelProgressAsync()
        {
            OfflineProgressHandler.RefreshLevelBasedProgress();
            return UniTask.FromResult(RequestResult.Ok());
        }

        public UniTask<RequestResult> RedeemCouponAsync(string code) =>
            UniTask.FromResult(OfflineRewardsHandler.RedeemCoupon(code));

        /*──────────────────── BATTLE-PASS ─────────────*/

        public UniTask<RequestResult> UnlockBattlePassPremiumAsync() =>
            UniTask.FromResult(OfflinePurchasesHandler.TryUnlockBattlePassPremium());

        public UniTask<DateTime> GetSeasonEndUtcAsync() =>
            UniTask.FromResult(OfflineProgressHandler.GetSeasonEndUtc());

        /*──────────────────── INVENTORY ───────────────*/

        public UniTask<RequestResult> UpgradeInventoryItemAsync(string uniqueItemGuid, InventoryItem inventorySO) =>
            UniTask.FromResult(OfflinePurchasesHandler.TryUpgradeItem(uniqueItemGuid, inventorySO));

        /*──────────────────── REWARDS (MAP/DAILY/NEW) ─*/

        public UniTask<RequestResult> ApplyMapRewardsAsync(MapCompletionRewardData mapCompletionData) =>
            UniTask.FromResult(OfflineRewardsHandler.ApplyMapRewards(mapCompletionData));

        public UniTask<RequestResult> ClaimDailyRewardAsync(int day, BattlePassItem reward) =>
            UniTask.FromResult(OfflineRewardsHandler.ClaimDailyReward(day, reward));

        public UniTask<RequestResult> ClaimNewPlayerRewardAsync(int day, BattlePassItem reward) =>
            UniTask.FromResult(OfflineRewardsHandler.ClaimNewPlayerReward(day, reward));

        /*──────────────────── LEADERBOARD ─────────────*/

        public UniTask<int> GetCurrentSeasonAsync() =>
            UniTask.FromResult(1);

        public UniTask<List<Dictionary<string, object>>> GetTopPlayersAsync(int limit = 20)
        {
            var entry = new Dictionary<string, object>
            {
                ["PlayerName"] = PlayerSave.GetPlayerName(),
                ["PlayerIcon"] = PlayerSave.GetPlayerIcon(),
                ["PlayerFrame"] = PlayerSave.GetPlayerFrame(),
                ["PlayerCharacterFavourite"] = PlayerSave.GetFavouriteCharacter(),
                ["score"] = PlayerSave.GetScore()
            };

            return UniTask.FromResult(new List<Dictionary<string, object>> { entry });
        }

        public UniTask<int> GetPlayerRankAsync() =>
            UniTask.FromResult(1);

        /*──────────────────── DEBUG ───────────────────*/

        public UniTask<RequestResult> TestAddAccountExpAsync(int exp) =>
            UniTask.FromResult(OfflineExpHandler.AddAccountExp(exp));

        public UniTask<RequestResult> TestAddCharacterExpAsync(int cid, int exp) =>
            UniTask.FromResult(OfflineExpHandler.AddCharacterExp(cid, exp));

        public UniTask<RequestResult> TestAddCharacterMasteryExpAsync(int cid, int exp) =>
            UniTask.FromResult(OfflineExpHandler.AddCharacterMasteryExp(cid, exp));

        public UniTask<RequestResult> TestAddBattlePassXpAsync(int amount) =>
            UniTask.FromResult(OfflineExpHandler.AddBattlePassXp(amount));

        /*──────────────────── PRESENCE ────────────────*/

        public UniTask<RequestResult> UpdatePlayerPresenceAsync(bool isOnline) =>
            NotImplementedRequestAsync(nameof(UpdatePlayerPresenceAsync));

        public UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync() =>
            NotImplementedDataAsync(nameof(GetOnlinePlayersAsync), new List<PlayerPresenceData>());

        public UniTask<PlayerPresenceData> GetOwnPresenceAsync() =>
            NotImplementedDataAsync<PlayerPresenceData>(nameof(GetOwnPresenceAsync));

        public UniTask<RequestResult> Presence_SetRoomAsync(string roomId, string roomType, string mapName = null) =>
            NotImplementedRequestAsync(nameof(Presence_SetRoomAsync));

        public UniTask<RequestResult> Presence_ClearRoomAsync() =>
            NotImplementedRequestAsync(nameof(Presence_ClearRoomAsync));

        public UniTask<RequestResult> Presence_SendCoopInviteAsync(int toUserId, string roomId, string mapName, int capacity) =>
            NotImplementedRequestAsync(nameof(Presence_SendCoopInviteAsync));

        /*──────────────────── FRIENDS ─────────────────*/

        public UniTask<List<FriendSummaryData>> Friends_ListAsync(int limit = 100, int offset = 0) =>
            NotImplementedDataAsync(nameof(Friends_ListAsync), new List<FriendSummaryData>());

        public UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync() =>
            NotImplementedDataAsync(nameof(Friends_ListPendingAsync), (new List<int>(), new List<int>()));

        public UniTask<List<FriendSearchResult>> Friends_SearchByNameAsync(string prefix) =>
            NotImplementedDataAsync(nameof(Friends_SearchByNameAsync), new List<FriendSearchResult>());

        public UniTask<RequestResult> Friends_SendRequestAsync(int toUserId) =>
            NotImplementedRequestAsync(nameof(Friends_SendRequestAsync));

        public UniTask<RequestResult> Friends_AcceptAsync(int fromUserId) =>
            NotImplementedRequestAsync(nameof(Friends_AcceptAsync));

        public UniTask<RequestResult> Friends_RejectAsync(int fromUserId) =>
            NotImplementedRequestAsync(nameof(Friends_RejectAsync));

        public UniTask<RequestResult> Friends_RemoveAsync(int friendUserId) =>
            NotImplementedRequestAsync(nameof(Friends_RemoveAsync));

        public UniTask<RequestResult> Friends_BlockAsync(int targetUserId) =>
            NotImplementedRequestAsync(nameof(Friends_BlockAsync));

        public UniTask<RequestResult> Friends_UnblockAsync(int targetUserId) =>
            NotImplementedRequestAsync(nameof(Friends_UnblockAsync));

        public UniTask<RequestResult> Friends_StartRealtimeAsync() =>
            NotImplementedRequestAsync(nameof(Friends_StartRealtimeAsync));

        public UniTask<RequestResult> Friends_StopRealtimeAsync() =>
            NotImplementedRequestAsync(nameof(Friends_StopRealtimeAsync));

        public UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync() =>
            NotImplementedDataAsync(nameof(Friends_ListBlockedAsync), new List<FriendSummaryData>());

        public UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(List<int> ids) =>
            NotImplementedDataAsync(nameof(Friends_GetUserSummariesAsync), new List<FriendSummaryData>());

        /*──────────────────── GLOBAL MESSAGE ──────────*/

        public UniTask<(bool hasMessage, string text, int remainingSeconds)> GlobalMessage_GetCurrentAsync() =>
            NotImplementedDataAsync(nameof(GlobalMessage_GetCurrentAsync), (false, string.Empty, 0));

        public UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)> GlobalMessage_FetchCurrentAsync() =>
            NotImplementedDataAsync(nameof(GlobalMessage_FetchCurrentAsync), (false, string.Empty, string.Empty, 0, 0));

        public UniTask<RequestResult> GlobalMessage_SetAsync(string title, string text, int durationSeconds, int endsSeconds) =>
            NotImplementedRequestAsync(nameof(GlobalMessage_SetAsync));

        public UniTask<RequestResult> GlobalMessage_ClearAsync() =>
            NotImplementedRequestAsync(nameof(GlobalMessage_ClearAsync));

        /*──────────────────── GM / MAP EVENTS ─────────*/

        public UniTask<bool> IsSupportOrGmAsync() =>
            NotImplementedDataAsync(nameof(IsSupportOrGmAsync), false);

        public UniTask<RequestResult> MapEvent_StartAsync(int mapId, string eventId, int durationSeconds, string name = null, string description = null) =>
            NotImplementedRequestAsync(nameof(MapEvent_StartAsync));

        public UniTask<RequestResult> MapEvent_StopAllAsync() =>
            NotImplementedRequestAsync(nameof(MapEvent_StopAllAsync));

        public UniTask<List<ActiveMapEventDto>> MapEvent_ListActiveAsync() =>
            NotImplementedDataAsync(nameof(MapEvent_ListActiveAsync), new List<ActiveMapEventDto>());

        public UniTask<RequestResult> GM_SendGiftMailAsync(
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> items,
            string audience = "ALL",
            int? targetUserId = null,
            bool requiresConfirm = true) =>
            NotImplementedRequestAsync(nameof(GM_SendGiftMailAsync));

        public UniTask<(bool found, GMPlayerProfileDto profile, string error)> GM_FindPlayerByNicknameAsync(string nickname) =>
            NotImplementedDataAsync(nameof(GM_FindPlayerByNicknameAsync), (false, default(GMPlayerProfileDto), "Not implemented in offline backend."));

        public UniTask<RequestResult> GM_BanAsync(int targetUserId, bool permanent = true, string reason = null, DateTime? untilUtc = null) =>
            NotImplementedRequestAsync(nameof(GM_BanAsync));

        public UniTask<RequestResult> GM_UnbanAsync(int targetUserId) =>
            NotImplementedRequestAsync(nameof(GM_UnbanAsync));

        /*──────────────────── MAILBOX ─────────────────*/

        public UniTask<List<MailInboxItemDto>> Mail_ListInboxAsync() =>
            NotImplementedDataAsync(nameof(Mail_ListInboxAsync), new List<MailInboxItemDto>());

        public UniTask<int> Mail_GetUnreadCountAsync() =>
            NotImplementedDataAsync(nameof(Mail_GetUnreadCountAsync), 0);

        public UniTask<RequestResult> Mail_MarkReadAsync(long inboxId) =>
            NotImplementedRequestAsync(nameof(Mail_MarkReadAsync));

        public UniTask<RequestResult> Mail_ClaimAsync(MailInboxItemDto item) =>
            NotImplementedRequestAsync(nameof(Mail_ClaimAsync));

        public UniTask<RequestResult> Mail_DeleteAsync(long inboxId) =>
            NotImplementedRequestAsync(nameof(Mail_DeleteAsync));
    }
}
