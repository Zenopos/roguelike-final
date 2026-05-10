using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine.TextCore.Text;

namespace BulletHellTemplate
{
    public partial interface IBackendService
    {
        /*──────────────────── AUTH ────────────────────*/
        UniTask<RequestResult> AccountLogin(string email,string pass);
        UniTask<RequestResult> AccountRegister(string email, string pass, string confirmPass);
        UniTask<RequestResult> PlayAsGuest();
        UniTask<bool> TryAutoLoginAsync();
        UniTask Logout();
        /*──────────────────── LOAD ────────────────────*/
        UniTask<RequestResult> LoadAllAccountDataAsync();

        /*──────────────────── ACCOUNT ────────────────────*/
        UniTask<RequestResult> ChangePlayerNameAsync(string newName);
        UniTask<RequestResult> ChangePlayerIconAsync(string iconId);
        UniTask<RequestResult> ChangePlayerFrameAsync(string frameId);

        /*──────────────────── CURRENCY ───────────────────*/
        UniTask<RequestResult> InitCurrencyRechargeAsync();

        /*──────────────────── CHARACTERS & ITEMS ─────────*/      
        UniTask<RequestResult> UpdateSelectedCharacterAsync(int characterId);
        UniTask<RequestResult> UpdatePlayerCharacterFavouriteAsync(int characterId);
        UniTask<RequestResult> UnlockCharacterSkin(int characterId, int skinId);
        UniTask<RequestResult> UpdateCharacterSkin(int characterId, int skinId);
        UniTask<RequestResult> UpdateCharacterLevelUP(int characterId);
        UniTask<RequestResult> UpdateCharacterStatUpgradeAsync(StatUpgrade statUpgrade,CharacterStatsRuntime stats ,int characterId);

        /*──────────────────── MAP / SCORE ────────────────*/
        UniTask<RequestResult> CompleteGameSessionAsync(EndGameSessionData sessionData);
        UniTask<List<ActiveMapEventDto>> MapEvent_ListActiveAsync();

        /*──────────────────── QUESTS / COUPON ────────────*/
        UniTask<RequestResult> CompleteQuestAsync(int questId);
        UniTask<RequestResult> RefreshQuestLevelProgressAsync();
        UniTask<RequestResult> RedeemCouponAsync(string code);

        /*──────────────────── BATTLE-PASS ───────────────*/                 

        /*──────────────────── INVENTORY ───────────────────*/
        UniTask<RequestResult> UpgradeInventoryItemAsync(string uniqueItemGuid, InventoryItem inventorySO);
        UniTask<RequestResult> SetCharacterItemAsync(int characterId, string slotName, string uniqueItemGuid);     
        UniTask<RequestResult> DeletePurchasedInventoryItemAsync(string uniqueItemGuid);

        /*──────────────────── PURCHASING ───────────────────*/
        UniTask<RequestResult> PurchaseShopItemAsync(ShopItem shopItem);
        UniTask<RequestResult> UnlockBattlePassPremiumAsync();
        UniTask<RequestResult> ClaimBattlePassRewardAsync(BattlePassItem reward);

        /*──────────────────── REWARDS (daily/new) ───────*/
        UniTask<RequestResult> ClaimDailyRewardAsync(int day, BattlePassItem reward);
        UniTask<RequestResult> ClaimNewPlayerRewardAsync(int day, BattlePassItem reward);
        UniTask<RequestResult> ApplyMapRewardsAsync(MapCompletionRewardData mapCompletionData);

        /*──────────────────── LEADERBOARD ───────────────*/
        UniTask<List<Dictionary<string, object>>> GetTopPlayersAsync(int limit = 20);
        UniTask<int> GetPlayerRankAsync();
        /*──────────────────── DEBUG ───────────────*/
        UniTask<RequestResult> TestAddAccountExpAsync(int exp);
        UniTask<RequestResult> TestAddCharacterExpAsync(int cid, int exp);
        UniTask<RequestResult> TestAddCharacterMasteryExpAsync(int cid, int exp);
        UniTask<RequestResult> TestAddBattlePassXpAsync(int amount);
        /*──────────────────── PRESENCE ───────────────*/
        UniTask<RequestResult> UpdatePlayerPresenceAsync(bool isOnline);
        UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync();
        UniTask<PlayerPresenceData> GetOwnPresenceAsync();
        /*──────────── PRESENCE (Realtime & Invites) ───────────*/
        UniTask<RequestResult> Presence_SetRoomAsync(string roomId, string roomType, string mapName = null);
        UniTask<RequestResult> Presence_ClearRoomAsync();
        UniTask<RequestResult> Presence_SendCoopInviteAsync(int toUserId, string roomId, string mapName, int capacity);
        event Action<CoopInviteData> Presence_OnCoopInvite;
        /*──────────────────── FRIENDS ───────────────────*/
        UniTask<List<FriendSummaryData>> Friends_ListAsync(int limit = 100, int offset = 0);
        UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync();
        UniTask<List<FriendSearchResult>> Friends_SearchByNameAsync(string prefix);
        UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(List<int> ids);
        UniTask<RequestResult> Friends_SendRequestAsync(int toUserId);
        UniTask<RequestResult> Friends_AcceptAsync(int fromUserId);
        UniTask<RequestResult> Friends_RejectAsync(int fromUserId);
        UniTask<RequestResult> Friends_RemoveAsync(int friendUserId);
        UniTask<RequestResult> Friends_BlockAsync(int targetUserId);
        UniTask<RequestResult> Friends_UnblockAsync(int targetUserId);
        UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync();
        UniTask<RequestResult> Friends_StartRealtimeAsync();
        UniTask<RequestResult> Friends_StopRealtimeAsync();
        /*──────────── GLOBAL MESSAGE ───────────*/
        UniTask<(bool hasMessage, string text, int remainingSeconds)> GlobalMessage_GetCurrentAsync();
        UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)> GlobalMessage_FetchCurrentAsync();
        UniTask<RequestResult> GlobalMessage_SetAsync(string title, string text, int durationSeconds, int endsSeconds);
        UniTask<RequestResult> GlobalMessage_ClearAsync();
        event Action<string, int> GlobalMessage_OnShow;
        event Action GlobalMessage_OnClear;
        /*──────────── GM  ───────────*/
        UniTask<bool> IsSupportOrGmAsync();
        UniTask<RequestResult> GM_SendGiftMailAsync(string title, string message, int expiresSeconds, List<GMGiftAttachmentDto> items,
            string audience = "ALL", int? targetUserId = null, bool requiresConfirm = true);
        UniTask<(bool found, GMPlayerProfileDto profile, string error)> GM_FindPlayerByNicknameAsync(string nickname);
        UniTask<RequestResult> GM_BanAsync(int targetUserId, bool permanent = true, string reason = null, DateTime? untilUtc = null);
        UniTask<RequestResult> GM_UnbanAsync(int targetUserId);
        UniTask<RequestResult> MapEvent_StartAsync(int mapId, string eventId, int durationSeconds, string name = null, string description = null);
        UniTask<RequestResult> MapEvent_StopAllAsync();
        event Action<MapEventStartedData> MapEvent_OnStart;
        event Action MapEvent_OnStopAll;

        /*──────────── MAILBOX ───────────*/   
        UniTask<List<MailInboxItemDto>> Mail_ListInboxAsync();
        UniTask<int> Mail_GetUnreadCountAsync();
        UniTask<RequestResult> Mail_MarkReadAsync(long inboxId);
        UniTask<RequestResult> Mail_ClaimAsync(MailInboxItemDto item);
        UniTask<RequestResult> Mail_DeleteAsync(long inboxId);
        event Action<int> Mail_OnBadgeChanged;

    }

    /// <summary>Uniform return for any attempt.</summary>
    public readonly struct RequestResult
    {
        public readonly bool Success;
        public readonly string Reason;     // “Not enough coins”, “Already owned”, etc.

        public static RequestResult Ok() => new(true, null);
        public static RequestResult Ok(string reasonMsg) => new(true, reasonMsg);
        public static RequestResult Fail() => new(false, null);
        public static RequestResult Fail(string reasonMsg) => new(false, reasonMsg);

        private RequestResult(bool success, string reason) { Success = success; Reason = reason; }
    }
}
