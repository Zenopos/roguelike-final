using UnityEngine;
using System.Linq;
using BulletHellTemplate.PVP;
using Cysharp.Threading.Tasks;


#if FUSION2
using Fusion;
#endif

namespace BulletHellTemplate
{
#if FUSION2
    [RequireComponent(typeof(NetworkObject))]
#endif
    public class PvpSync :
#if FUSION2
        NetworkBehaviour
#else
        MonoBehaviour
#endif
    {
        public static PvpSync Instance { get; private set; }


#if FUSION2
  /// <summary>
        /// Fired on every peer whenever the networked RulesReady flag flips.
        /// </summary>
        public static event System.Action<bool> RulesReadyChanged;
        /* -------------------- Config -------------------- */
        [Networked, OnChangedRender(nameof(OnRulesReadyChanged))]
        public NetworkBool RulesReady { get; private set; }
        [Networked] public NetworkBool TeamsAssigned { get; private set; }
        [Networked] public PvpModeType Mode { get; private set; }

        public PvpModeData ModeData { get; private set; }

        [Networked] public int TeamCount { get; private set; }
        [Networked] public int PlayersPerTeam { get; private set; }

        [Networked] public int MatchTimeSeconds { get; private set; }     // TDM
        [Networked] public int PointsPerKill { get; private set; }        // TDM
        [Networked] public int KillLimit { get; private set; }            // Arena
        [Networked] public int TimeLeft { get; private set; }             // TDM

        [Networked, Capacity(128)]
        public NetworkDictionary<byte, int> TeamScores => default;

        [Networked] public int Team0Kills { get; set; }                    // Arena
        [Networked] public int Team1Kills { get; set; }                    // Arena

        private TickTimer _tickTimer;

        [Networked] public float PlayerDamageTakenMultiplier { get; private set; }

        /// <summary>
        /// Network-wide announced queued bots (visible on all clients during matchmaking).
        /// </summary>
        [Networked] public int QueuedBotsCount { get; private set; }

        public static bool IsSpawnedReady =>
            Instance != null && Instance.Object != null && Instance.Object.IsValid;
#endif

        public float ReviveDelay { get; private set; } = 3f;


        private void Awake()
        {
            // Prefer the already-existing authoritative instance
#if FUSION2
            if (Instance && Instance != this)
            {
                bool otherHasAuthority = Instance.Object && Instance.Object.IsValid && Instance.Object.HasStateAuthority;
                bool thisHasAuthority = Object && Object.IsValid && Object.HasStateAuthority;

                if (otherHasAuthority && !thisHasAuthority)
                {
                    Destroy(gameObject);
                    return;
                }
            }
#endif
            Instance = this;
        }

#if FUSION2


        public override void Spawned()
        {
            // Enforce singleton also on network spawn
            if (Instance && Instance != this)
            {
                bool otherHasAuthority = Instance.Object && Instance.Object.IsValid && Instance.Object.HasStateAuthority;
                bool thisHasAuthority = Object && Object.IsValid && Object.HasStateAuthority;

                if (otherHasAuthority && thisHasAuthority)
                {
                    // Two authoritative instances? Despawn the newest one.
                    if (Object && Object.IsValid) Runner.Despawn(Object);
                    else Destroy(gameObject);
                    return;
                }
                Instance = this;
            }

            //if (HasStateAuthority)
            //{
            //    RulesReady = false;
            //    TeamsAssigned = false;
            //    QueuedBotsCount = 0;
            //}
        }

        private void OnRulesReadyChanged()
        {
            Debug.Log($"[PVP] RulesReady changed => {RulesReady}");
            RulesReadyChanged?.Invoke(RulesReady);
        }

        /// <summary>
        /// State-authority safety: if teams are assigned but RulesReady is false (due to any late init),
        /// force RulesReady back to true. Use after batch spawns or on suspicious oscillations.
        /// </summary>
        public void ForceRulesReadyIfNeeded()
        {
            if (!HasStateAuthority) return;
            if (TeamsAssigned && !RulesReady) RulesReady = true;
        }

        /// <summary>State-authority setter for announced queued bots.</summary>
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_SetQueuedBotsCount(int value)
        {
            QueuedBotsCount = Mathf.Max(0, value);
        }

        /// <summary>Public helper to set queued bots from host or clients.</summary>
        public void SetQueuedBotsCount(int value)
        {
            if (Object && Object.HasStateAuthority) QueuedBotsCount = Mathf.Max(0, value);
            else RPC_SetQueuedBotsCount(value);
        }

        /// <summary>Initialize PvP rules from ScriptableObject.</summary>
        public async void InitializeFrom(PvpModeData data)
        {
            if (!HasStateAuthority) return;

            Mode = data.ModeType;
            ModeData = data;

            // Defaults
            TeamCount = data.GetTeamCount();
            PlayersPerTeam = data.GetPlayersPerTeam();
            PlayerDamageTakenMultiplier = data.playerDamageTakenMultiplier;
            ReviveDelay = 3f;

            // Prepare scoreboard slots
            for (byte i = 0; i < Mathf.Max(1, TeamCount); i++)
                TeamScores.Set(i, 0);

            switch (Mode)
            {
                case PvpModeType.TeamDeathmatch:
                    {
                        var tdm = (TdmModeData)data;
                        MatchTimeSeconds = Mathf.Max(30, tdm.matchTimeSeconds);
                        PointsPerKill = Mathf.Max(1, tdm.pointsPerKill);
                        TimeLeft = MatchTimeSeconds;
                        _tickTimer = TickTimer.CreateFromSeconds(Runner, 1f);
                        break;
                    }

                case PvpModeType.Arena:
                    {
                        var arena = (ArenaModeData)data;
                        KillLimit = Mathf.Max(1, arena.killLimit);
                        ReviveDelay = Mathf.Max(0f, arena.reviveDelay);
                        Team0Kills = 0;
                        Team1Kills = 0;
                        break;
                    }

                case PvpModeType.BattleRoyale:
                    {
                        var br = (BattleRoyaleModeData)data;

                        // IMPORTANT: BR uses 1 player per team and TeamCount must equal the mode capacity
                        TeamCount = br.GetMaxPlayers();     // e.g., 10
                        PlayersPerTeam = 1;

                        // Spawn safe zone on host
                        if (br.zonePrefab)
                        {
                            var safeObj = await Runner.SpawnAsync(br.zonePrefab.gameObject);
                            var safe = safeObj.GetComponent<SafeZoneController>();
                            safe.InitializeFrom(br, Vector3.zero);
                        }

                        break;
                    }
            }

            // Publish base flags
            //TeamsAssigned = false;
            //RulesReady = false;
            //QueuedBotsCount = 0;

            GameplayManager.Singleton?.SetPvpSession(true);
            RPC_SetPvpFlag(true);
        }

        public int GetTeamScore(byte team)
           => TeamScores.TryGet(team, out var s) ? s : 0;

        public void MarkTeamsAssignedAndReady()
        {
            if (!HasStateAuthority) return;
            TeamsAssigned = true;
            RulesReady = true;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_SetPvpFlag(bool enabled)
        {
            GameplayManager.Singleton?.SetPvpSession(enabled);
        }


        public void SetTeamScore(byte team, int value)
        {
            if (Object && Object.HasStateAuthority)
                TeamScores.Set(team, value);
            else
                RPC_SetTeamScore(team, value);
        }

        public void AddTeamScore(byte team, int delta)
        {
            if (Object && Object.HasStateAuthority)
                AddTeamScoreAuthority(team, delta);
            else
                RPC_AddTeamScore(team, delta);
        }

        public void ReportKill(byte killerTeam)
        {
            RPC_ReportKill(killerTeam);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_NotifyKill(byte killerCid, NetworkString<_32> killerNick,
                           byte victimCid, NetworkString<_32> victimNick,
                           byte killerTeam)
        {
            switch (Mode)
            {
                case PvpModeType.TeamDeathmatch:
                    AddTeamScoreAuthority(killerTeam, Mathf.Max(1, PointsPerKill));
                    break;

                case PvpModeType.Arena:
                    AddTeamScoreAuthority(killerTeam, 1);
                    if (killerTeam == 0) Team0Kills++; else Team1Kills++;
                    if (GetTeamScore(killerTeam) >= KillLimit)
                        EndMatchWithWinner(killerTeam);
                    break;

                case PvpModeType.BattleRoyale:
                    AddTeamScoreAuthority(killerTeam, 1);
                    break;
            }
            RPC_AnnounceKill(killerCid, killerNick, victimCid, victimNick);

            if (Mode == PvpModeType.BattleRoyale)
                CheckAliveAndMaybeEnd();
        }

        private void EnsureTeamSlot(byte team)
        {
            if (!TeamScores.TryGet(team, out _))
            {
                TeamScores.Set(team, 0);             
            }
        }

        public async UniTaskVoid ScheduleRevive(CharacterEntity who)
        {
            if (!HasStateAuthority || !who) return;
            if (Mode == PvpModeType.BattleRoyale) return;
            await UniTask.Delay(System.TimeSpan.FromSeconds(ReviveDelay));
            if (who && who.IsDead) who.CharacterRevive();
        }

        /* ----------------------------- RPCs ---------------------------- */

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestMarkTeamsReady()
        {
            TeamsAssigned = true;
            RulesReady = true;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_SetTeamScore(byte team, int value)
            => AddTeamScoreAuthority(team, value - (TeamScores.TryGet(team, out var s) ? s : 0));

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_AddTeamScore(byte team, int delta)
            => AddTeamScoreAuthority(team, delta);

        private void AddTeamScoreAuthority(byte team, int delta)
        {
            EnsureTeamSlot(team);           
            var cur = TeamScores.TryGet(team, out var s) ? s : 0;
            TeamScores.Set(team, cur + delta);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_ReportKill(byte killerTeam)
        {
            if (killerTeam >= TeamCount) return;

            switch (Mode)
            {
                case PvpModeType.TeamDeathmatch:
                    AddTeamScoreAuthority(killerTeam, Mathf.Max(1, PointsPerKill));
                    break;

                case PvpModeType.Arena:
                    AddTeamScoreAuthority(killerTeam, 1);

                    if (killerTeam == 0) Team0Kills++; else Team1Kills++;

                    if (GetTeamScore(killerTeam) >= KillLimit)
                        EndMatchWithWinner(killerTeam);
                    break;

                case PvpModeType.BattleRoyale:
                    break;
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_AnnounceKill(byte killerCid, NetworkString<_32> killerNick,
                                     byte victimCid, NetworkString<_32> victimNick)
        {
            var kData = GameInstance.Singleton.GetCharacterDataById(killerCid);
            var vData = GameInstance.Singleton.GetCharacterDataById(victimCid);

            var kIcon = kData ? kData.icon : null;
            var vIcon = vData ? vData.icon : null;

            UIGameplay.Singleton?.PushKillFeed(kIcon, killerNick.ToString(), vIcon, victimNick.ToString());
        }
        public void AnnounceEliminationNow(CharacterEntity victim)
        {
            if (!HasStateAuthority || Mode != PvpModeType.BattleRoyale || victim == null || !victim.Object)
                return;

#if UNITY_6000_0_OR_NEWER
            var all = UnityEngine.Object.FindObjectsByType<CharacterEntity>(FindObjectsSortMode.None);
#else
            var all = UnityEngine.Object.FindObjectsOfType<CharacterEntity>();
#endif
            int alive = all.Count(c => c && !c.IsDead);
            int placement = alive + 1; 

            RPC_AnnounceBattleRoyalePlacement(victim.Object.InputAuthority, placement);
        }


        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_AnnounceWinnerWithScores(PvpModeType mode, int winnerTeam, int[] scores)
        {
            UIGameplay.Singleton?.ShowPvpEndScreen(mode, winnerTeam, scores, -1);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_AnnounceBattleRoyalePlacement(PlayerRef target, int myPlacement)
        {
            if (target != Runner.LocalPlayer) return;
            UIGameplay.Singleton?.ShowPvpEndScreen(PvpModeType.BattleRoyale, -1, null, myPlacement);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        public void RPC_AnnounceWinner(int winnerTeam)
        {
            UIGameplay.Singleton?.ShowPvpEndScreen(Mode, winnerTeam, null, -1);
        }

        /* -------------------------- Lifecycle -------------------------- */

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            if (Mode == PvpModeType.TeamDeathmatch && _tickTimer.Expired(Runner))
            {
                _tickTimer = TickTimer.CreateFromSeconds(Runner, 1f);
                if (TimeLeft > 0) TimeLeft--;
                if (TimeLeft <= 0) TryEndByTime();
            }
        }

        public void OnTeamEliminatedCheck(int aliveTeams)
        {
            if (!HasStateAuthority || Mode != PvpModeType.BattleRoyale) return;
            if (aliveTeams <= 1)
            {
                EndMatchWithWinner(-1); 
            }
        }

        private void TryEndByTime()
        {
            if (!HasStateAuthority || Mode != PvpModeType.TeamDeathmatch) return;
            if (TeamCount <= 0)
            {
                EndMatchWithWinner(-1);
                return;
            }

            int bestTeam = 0;
            int bestScore = GetTeamScore(0);

            for (int i = 1; i < TeamCount; i++)
            {
                int s = GetTeamScore((byte)i);
                if (s > bestScore)
                {
                    bestScore = s;
                    bestTeam = i;
                }
            }

            EndMatchWithWinner(bestTeam);
        }
     
        private static int GetTeamOf(NetworkRunner runner, PlayerRef pref)
        {
            if (runner == null || !runner.IsRunning)
                return 0;

            var list = runner.ActivePlayers.OrderBy(p => p.RawEncoded).ToList();
            int idx = list.IndexOf(pref);
            if (idx < 0) return 0;

            int teams = Mathf.Max(1, Instance ? Instance.TeamCount : 1);
            return idx % teams;
        }

        private void CheckAliveAndMaybeEnd()
        {
            if (!HasStateAuthority || Mode != PvpModeType.BattleRoyale) return;
#if UNITY_6000_0_OR_NEWER
            var all = FindObjectsByType<CharacterEntity>(FindObjectsSortMode.None);
#else
            var all = FindObjectsOfType<CharacterEntity>();
#endif
            var alive = all.Where(c => c && !c.IsDead && (!c.IsNetworked || (c.Object && c.Object.IsValid))).ToList();

            if (alive.Count <= 1)
            {
                int winnerTeam = -1;
                if (alive.Count == 1)
                {
                    var ce = alive[0];
                    if (ce.IsNetworked && ce.Object)
                        winnerTeam = GetTeamOf(Runner, ce.Object.InputAuthority);

                }
                EndMatchWithWinner(winnerTeam);
            }
        }

        /// <summary>
        /// Host-only: re-evaluates alive participants and ends the match if only one remains (BattleRoyale).
        /// Use this for deaths not attributed to a killer (e.g., safe zone).
        /// </summary>
        public void ForceCheckAlive()
        {
            if (!HasStateAuthority || Mode != PvpModeType.BattleRoyale) return;
            CheckAliveAndMaybeEnd(); 
        }

        private void EndMatchWithWinner(int teamIndex)
        {
            if (!HasStateAuthority) return;

            switch (Mode)
            {
                case PvpModeType.TeamDeathmatch:
                    {
                        var scores = new int[TeamCount];
                        for (int i = 0; i < TeamCount; i++)
                            scores[i] = GetTeamScore((byte)i);

                        RPC_AnnounceWinnerWithScores(Mode, teamIndex, scores);
                        break;
                    }

                case PvpModeType.Arena:
                    {
                        var scores = new int[TeamCount];
                        for (int i = 0; i < TeamCount; i++)
                            scores[i] = GetTeamScore((byte)i);

                        RPC_AnnounceWinnerWithScores(Mode, teamIndex, scores);
                        break;
                    }

                case PvpModeType.BattleRoyale:
                    {
                        var rank = Enumerable.Range(0, TeamCount)
                                             .OrderByDescending(t => GetTeamScore((byte)t))
                                             .ToList();

                        foreach (var p in Runner.ActivePlayers)
                        {
                            int myTeam = GetTeamOf(Runner, p);     
                            int placement = rank.IndexOf(myTeam) + 1;
                            RPC_AnnounceBattleRoyalePlacement(p, placement);
                        }
                        break;
                    }
            }

            GameplayManager.Singleton?.EndGame();
        }
#endif
    }
}

