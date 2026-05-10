using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
#if FUSION2
using Fusion;
#endif

namespace BulletHellTemplate
{
#if FUSION2
    /// <summary>
    /// Simple state-authority bot brain (Fusion compatible).
    /// Decides movement + timing for auto-attacks/skills and blends "look-at" behavior:
    /// - While casting an AA/Skill that rotates the model, it holds the aim (aim-lock).
    /// - Outside that small window, it realigns the MODEL to the body/movement direction,
    ///   so the character always looks where it's moving (joystick feel like Brawl Stars).
    /// </summary>
    public sealed class BotBrainComponent : NetworkBehaviour
#else
    /// <summary>
    /// Simple offline bot brain.
    /// Decides movement + timing for auto-attacks/skills and blends "look-at" behavior:
    /// - While casting an AA/Skill that rotates the model, it holds the aim (aim-lock).
    /// - Outside that small window, it realigns the MODEL to the body/movement direction,
    ///   so the character always looks where it's moving (joystick feel like Brawl Stars).
    /// </summary>
    public sealed class BotBrainComponent : MonoBehaviour
#endif
    {
        [Header("Bot Flags")]
        [Tooltip("Enable/disable the AI loop for this bot instance.")]
        public bool enabledAI = false;

        [Header("Decision & Timers")]
        [Tooltip("Main decision tick (lower = more reactive, but a bit heavier).")]
        [Range(0.05f, 0.5f)] public float decisionInterval = 0.15f;
        [Tooltip("Min delay between any two skill casts.")]
        public float minSkillInterval = 2.0f;
        [Tooltip("Max delay between any two skill casts.")]
        public float maxSkillInterval = 5.0f;

        [Header("Ranges")]
        [Tooltip("Preferred fight distance to target.")]
        public float preferredRange = 5.0f;
        [Tooltip("If target is closer than preferredRange*kiteFactor, bot kites (moves away).")]
        [Range(0.4f, 0.95f)] public float kiteFactor = 0.7f;
        [Tooltip("If target is farther than this, bot stops (prevents chasing forever).")]
        public float leashDistance = 28f;

        [Header("Movement")]
        [Tooltip("Add lateral strafe when already inside [preferredRange, preferredRange*kiteFactor].")]
        public bool enableStrafe = true;
        [Tooltip("Strafe amplitude.")]
        public float strafeAmplitude = 0.6f;
        [Tooltip("How often strafe direction flips.")]
        public float strafeSwapSeconds = 1.6f;

        [Header("Pacing / Humanization")]
        [Tooltip("Minimum time the bot keeps its chosen move direction (reduces twitchiness).")]
        public float minMoveCommit = 0.7f;
        [Tooltip("Random gap between visible actions (AA/skills) to feel more human.")]
        public Vector2 actionGapRange = new Vector2(0.25f, 0.6f);

        [Header("Look/Aim blending")]
        [Tooltip("Extra time (seconds) after a cast before returning to face the move direction.")]
        public float afterCastLookBackDelay = 0.06f;
        [Tooltip("Movement direction smoothing (0 = instant, higher = smoother).")]
        [Range(0f, 0.3f)] public float moveDirSmoothTime = 0.08f;

        [Header("Rotation Tuning")]
        [Tooltip("Only re-rotate the model if angle difference exceeds this (degrees).")]
        public float rotateIfAngleAbove = 12f;
        [Tooltip("Duration for tiny model re-aligns (kept small to avoid popping).")]
        public float rotationDuration = 0.08f;

        [Header("Avoid walls / corners")]
        [Tooltip("Physics layer(s) considered as walls.")]
        public LayerMask wallMask = ~0;
        [Tooltip("Radius used in spherecasts for wall proximity check.")]
        public float wallCheckRadius = 0.5f;
        [Tooltip("Distance for wall proximity checks.")]
        public float wallCheckDistance = 1.2f;
        [Tooltip("How strongly wall avoidance influences the final direction.")]
        [Range(0f, 3f)] public float wallRepelStrength = 1.2f;
        [Tooltip("If movement measured per tick is below this, consider 'stuck'.")]
        public float stuckSpeedEpsilon = 0.05f;
        [Tooltip("If kept stuck for this long, force an escape direction.")]
        public float cornerEscapeTime = 1.2f;

        [Header("Tend to center/outside edge")]
        [Tooltip("Optional center transform to bias towards when leashed.")]
        public Transform arenaCenter;
        [Tooltip("How much we bias the direction towards center when leashed.")]
        [Range(0f, 1f)] public float centerBias = 0.18f;
        [Tooltip("Only apply center bias when beyond this fraction of leashDistance.")]
        [Range(0.1f, 1f)] public float centerBiasLeash = 0.8f;

        [Header("Debug")]
        public bool debugDraw = false;

        // --- Cached components ---
        private CharacterEntity _owner;
        private CharacterControllerComponent _move;
        private CharacterAttackComponent _attack;

        // --- Loop / state ---
        private CancellationTokenSource _loopCts;
        private Transform _cachedTarget;
        private float _nextSkillAt;
        private float _nextActionAt;
        private float _nextAutoAt;

        // Strafe
        private int _strafeDir = 1;

        // Commit small windows for movement
        private Vector3 _committedMoveDir = Vector3.zero;
        private float _moveCommitUntil = 0f;

        // Stuck detection
        private Vector3 _lastPos;
        private float _stuckTimer = 0f;

        // Aim lock window (while casting AA/skills that rotate the model)
        private float _aimLockUntil = 0f;

        // Smoothed movement direction
        private Vector3 _lastMoveDir = Vector3.zero;

        // Skill CD bookkeeping per index
        private readonly System.Collections.Generic.Dictionary<int, float> _skillReadyAt = new();

        // Authority polling (Fusion)
        private bool _authKnown;
        private bool _authLast;
        private float _authPoll;

        private bool _lastEnabledAI;

        private void Awake()
        {
            _owner = GetComponent<CharacterEntity>();
            _move = GetComponent<CharacterControllerComponent>();
            _attack = GetComponent<CharacterAttackComponent>();
        }

        private void OnEnable()
        {
            _lastEnabledAI = enabledAI;
            TryStartLoop(); // starts only if flags/authority allow
#if FUSION2
            PvpSync.RulesReadyChanged += OnRulesReadyFlip;
#endif
        }

        private void OnDisable()
        {
            StopLoop();
#if FUSION2
            PvpSync.RulesReadyChanged -= OnRulesReadyFlip;
#endif
        }
        private void OnDestroy() => StopLoop();

#if FUSION2
        public override void Spawned()
        {
            TryStartLoop();
        }

        private void OnRulesReadyFlip(bool ready)
        {
            // If AI was intended to be on, ensure the brain loop is running after rules unlock.
            if (ready && enabledAI && ShouldRunBrain())
                TryStartLoop();
        }
#endif

        private void Update()
        {
            _authPoll -= Time.deltaTime;
            if (_authPoll <= 0f)
            {
                _authPoll = 0.25f;
#if FUSION2
                bool now = Object != null && Object.HasStateAuthority;
#else
                bool now = true;
#endif
                if (!_authKnown || now != _authLast)
                {
                    _authKnown = true;
                    _authLast = now;
                    if (now) TryStartLoop();
                    else StopLoop();
                }
            }

            if (enabledAI != _lastEnabledAI)
            {
                _lastEnabledAI = enabledAI;
                if (enabledAI && ShouldRunBrain()) TryStartLoop();
                if (!enabledAI) StopLoop();
            }
        }

        /// <summary>Public toggle to ensure loop starts/stops immediately.</summary>
        public void SetAIEnabled(bool enabled)
        {
            enabledAI = enabled;
            if (enabled && ShouldRunBrain()) TryStartLoop();
            else if (!enabled) StopLoop();
        }

        private bool ShouldRunBrain()
        {
#if FUSION2
            return Object && Object.HasStateAuthority;
#else
            return true;
#endif
        }

        private void TryStartLoop()
        {
            StopLoop();
            if (!enabledAI || _owner == null || _move == null || _attack == null) return;
            if (!ShouldRunBrain()) return;

            _loopCts = new CancellationTokenSource();
            BrainLoopAsync(_loopCts.Token).Forget();
            StrafeFlipLoopAsync(_loopCts.Token).Forget();
        }

        private void StopLoop()
        {
            _loopCts?.Cancel();
            _loopCts?.Dispose();
            _loopCts = null;
            _owner?.Move(Vector3.zero);
        }

        /// <summary>
        /// Main AI loop: pick target, compute move, execute AA/skills, and blend look behavior.
        /// </summary>
        private async UniTaskVoid BrainLoopAsync(CancellationToken token)
        {
            _nextSkillAt = Time.time + UnityEngine.Random.Range(minSkillInterval, maxSkillInterval);

            while (!token.IsCancellationRequested)
            {
#if FUSION2
                // Hard guard: do nothing until rules are ready in PvP
                if (GameplayManager.Singleton && GameplayManager.Singleton.IsPvp &&
                    (!PvpSync.IsSpawnedReady || !PvpSync.Instance.RulesReady))
                {
                    _owner.Move(Vector3.zero);
                    await UniTask.Delay(TimeSpan.FromSeconds(decisionInterval), cancellationToken: token);
                    continue;
                }
#endif
                if (!enabledAI || _owner.IsDead)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(decisionInterval), cancellationToken: token);
                    continue;
                }

                if (GameplayManager.Singleton.IsPaused()) return;

                _cachedTarget = AcquireTarget();

                // Stuck detection
                float moved = (transform.position - _lastPos).magnitude;
                _lastPos = transform.position;
                _stuckTimer = (moved < stuckSpeedEpsilon) ? _stuckTimer + decisionInterval : 0f;

                if (_cachedTarget != null)
                {
                    // vector to target on XZ
                    Vector3 to = _cachedTarget.position - transform.position;
                    to.y = 0f;
                    float dist = to.magnitude;

                    float kiteRange = preferredRange * kiteFactor;

                    // decide a "desired" movement
                    Vector3 desired;
                    if (dist > preferredRange)
                        desired = to / Mathf.Max(dist, 0.0001f); // approach
                    else if (dist < kiteRange)
                        desired = -to / Mathf.Max(dist, 0.0001f); // kite away
                    else
                        desired = ComputeStrafe(to); // lateral

                    if (dist > leashDistance)
                        desired = Vector3.zero;

                    desired = ApplyWallAvoidance(desired);
                    desired = ApplyCenterBias(desired);

                    // commit windows to avoid twitching every tick
                    if (Time.time >= _moveCommitUntil || _committedMoveDir == Vector3.zero)
                    {
                        _committedMoveDir = desired.normalized;
                        _moveCommitUntil = Time.time + minMoveCommit + UnityEngine.Random.Range(-0.15f, 0.15f);
                    }

                    // corner escape if stuck
                    if (_stuckTimer >= cornerEscapeTime)
                    {
                        _committedMoveDir = GetEscapeDirection();
                        _moveCommitUntil = Time.time + minMoveCommit * 1.5f;
                        _stuckTimer = 0f;
                    }

                    Vector3 moveDir = _committedMoveDir;

                    // move with smoothing (joystick feel)
                    if (moveDir.sqrMagnitude > 1e-4f)
                    {
                        if (_lastMoveDir == Vector3.zero) _lastMoveDir = moveDir;

                        // framerate-independent smoothing: exponential decay towards target dir
                        float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, moveDirSmoothTime));
                        _lastMoveDir = Vector3.Slerp(_lastMoveDir, moveDir, k);

                        _owner.Move(_lastMoveDir);

                        // Outside cast window, force model to look where we're moving (body forward)
                        if (Time.time >= _aimLockUntil)
                            AlignModelToMove();
                    }
                    else
                    {
                        _owner.Move(Vector3.zero);
                    }

                    // Timed actions (AA/Skills)
                    if (Time.time >= _nextActionAt)
                    {
                        TryAutoAttack(to);
                        TrySkill(to);
                        _nextActionAt = Time.time + UnityEngine.Random.Range(actionGapRange.x, actionGapRange.y);
                    }
                }
                else
                {
                    _owner.Move(Vector3.zero);
                    _committedMoveDir = Vector3.zero;
                    _moveCommitUntil = 0f;
                }

                await UniTask.Delay(TimeSpan.FromSeconds(decisionInterval), cancellationToken: token);
            }
        }

        /// <summary>Alternates strafe direction periodically.</summary>
        private async UniTaskVoid StrafeFlipLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                await UniTask.Delay(TimeSpan.FromSeconds(strafeSwapSeconds), cancellationToken: token);
                _strafeDir = -_strafeDir;
            }
        }

        /// <summary>Compute a lateral strafe vector given the forward towards target.</summary>
        private Vector3 ComputeStrafe(Vector3 toTarget)
        {
            if (!enableStrafe) return Vector3.zero;
            var fwd = toTarget.normalized;
            var right = new Vector3(fwd.z, 0f, -fwd.x);
            return right * _strafeDir * strafeAmplitude;
        }

        /// <summary>
        /// Realign the MODEL to the body's forward (which already follows the move direction).
        /// Small duration to avoid pops while remaining snappy.
        /// </summary>
        private void AlignModelToMove()
        {
            _owner.ApplyRotateCharacterModel(_owner.transform.forward, Mathf.Max(0.02f, rotationDuration * 0.25f), this.GetCancellationTokenOnDestroy());
        }

        /// <summary>Pick the nearest valid target (PvP: enemy player, PvE: monster/box).</summary>
        private Transform AcquireTarget()
        {
            var gm = GameplayManager.Singleton;
            if (gm == null) return null;
#if FUSION2
            if (gm.IsPvp && PvpSync.Instance != null && !PvpSync.Instance.RulesReady)
                return null;
#endif
            return gm.IsPvp ? FindNearestEnemyPlayer() : _attack.FindNearestMonster();
        }

        private Transform FindNearestEnemyPlayer()
        {
#if FUSION2
            if (GameplayManager.Singleton && GameplayManager.Singleton.IsPvp &&
                PvpSync.Instance != null && !PvpSync.Instance.RulesReady)
                return null;
#endif
#if UNITY_6000_0_OR_NEWER
            var all = FindObjectsByType<CharacterEntity>(FindObjectsSortMode.None);
#else
            var all = FindObjectsOfType<CharacterEntity>();
#endif
#if FUSION2
            byte myTeam = _owner ? _owner.TeamId : (byte)0;           
#endif
            float best = float.PositiveInfinity;
            Transform bestT = null;

            foreach (var ce in all)
            {
                if (!ce || ce == _owner || ce.IsDead) continue;
#if FUSION2
                if (ce.TeamId == myTeam) continue;
#endif
                float d = (ce.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; bestT = ce.transform; }
            }
            return bestT;
        }

        /// <summary>
        /// Tries to auto-attack towards target. If the auto-attack rotates the model,
        /// opens an aim-lock window, then the model is re-aligned back to movement afterwards.
        /// </summary>
        private void TryAutoAttack(Vector3 toTarget)
        {
#if FUSION2
            if (GameplayManager.Singleton && GameplayManager.Singleton.IsPvp &&
                PvpSync.Instance != null && !PvpSync.Instance.RulesReady)
                return;
#endif
            if (GameplayManager.Singleton.IsPaused()) return;
            if (Time.time < _nextAutoAt) return;

            var dir = toTarget; dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;

            // AA aim-lock if AA rotates the model
            var data = _owner.GetCharacterData();
            var aa = data != null ? data.autoAttack : null;
            if (aa != null && aa.isRotateToEnemy)
                _aimLockUntil = Time.time + aa.rotateDuration + afterCastLookBackDelay;

#if FUSION2
            bool amAuthority = Object && Object.HasStateAuthority;
#else
            bool amAuthority = true;
#endif
            _attack.AttackInternal(dir.normalized, isReplica: !amAuthority);
#if FUSION2
            GameplaySync.Instance?.SyncPlayerAttack(_owner, dir.normalized);
             _owner.PlayAttackAuthority();
#endif
            float aaCd = Mathf.Max(0.05f, _owner.GetCurrentAttackSpeed());
            _nextAutoAt = Time.time + aaCd;
        }

        /// <summary>
        /// Tries to use a random ready skill. If the skill rotates the model,
        /// opens an aim-lock window, then re-aligns back to movement after it ends.
        /// </summary>
        private void TrySkill(Vector3 toTarget)
        {
#if FUSION2
            if (GameplayManager.Singleton && GameplayManager.Singleton.IsPvp &&
                PvpSync.Instance != null && !PvpSync.Instance.RulesReady)
                return;
#endif
            if (GameplayManager.Singleton.IsPaused()) return;
            if (Time.time < _nextSkillAt) return;

            var data = _owner.GetCharacterData();
            if (data == null || data.skills == null || data.skills.Length == 0) { ScheduleNextSkill(); return; }

            var ready = new System.Collections.Generic.List<int>();
            for (int i = 0; i < data.skills.Length; i++)
            {
                var s = data.skills[i];
                if (!s) continue;

                float readyAt = _skillReadyAt.TryGetValue(i, out var t) ? t : 0f;
                if (Time.time < readyAt) continue;

                if (_owner.GetCurrentMP() < s.manaCost) continue;

                ready.Add(i);
            }

            if (ready.Count == 0) { ScheduleNextSkill(); return; }

            int idx = UnityEngine.Random.Range(0, ready.Count);
            var skill = data.skills[idx];

            Vector3 dir3 = toTarget.normalized;
            Vector2 inputDir = new Vector2(dir3.x, dir3.z);

#if FUSION2
            bool amAuthority = Object && Object.HasStateAuthority;
#else
            bool amAuthority = true;
#endif
            if (!_owner.ConsumeMP(skill.manaCost)) { ScheduleNextSkill(); return; }

            // Skill aim-lock if it rotates the model
            if (skill.isRotateToEnemy)
                _aimLockUntil = Time.time + skill.rotateDuration + afterCastLookBackDelay;

            _attack.UseSkillInternal(idx, skill, inputDir, isReplica: !amAuthority);
#if FUSION2
            GameplaySync.Instance?.SyncPlayerUseSkill(_owner, idx, inputDir);
            _owner.PlaySkillAuthority(idx);
#endif
            float cdr = Mathf.Clamp01(_owner.GetCurrentCooldownReduction() / 100f);
            float cd = Mathf.Max(0f, skill.cooldown * (1f - cdr));
            _skillReadyAt[idx] = Time.time + cd;

            ScheduleNextSkill();
        }

        private void ScheduleNextSkill()
        {
            _nextSkillAt = Time.time + UnityEngine.Random.Range(minSkillInterval, maxSkillInterval);
        }

        /// <summary>
        /// Adds a radial 'repel' from nearby walls and blends it with desired direction.
        /// Makes the bot naturally slide away from corners.
        /// </summary>
        private Vector3 ApplyWallAvoidance(Vector3 desired)
        {
            if (desired.sqrMagnitude < 1e-4f) return desired;

            Vector3 origin = transform.position + Vector3.up * 0.2f;
            Vector3 repel = Vector3.zero;

            const int rayCount = 8;
            for (int i = 0; i < rayCount; i++)
            {
                float a = (360f / rayCount) * i * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                if (Physics.SphereCast(origin, wallCheckRadius, dir, out var hit, wallCheckDistance, wallMask, QueryTriggerInteraction.Ignore))
                {
                    Vector3 away = (origin - hit.point); away.y = 0f;
                    float w = 1f - Mathf.Clamp01(hit.distance / wallCheckDistance);
                    repel += away.normalized * w;
                }
            }

            if (repel.sqrMagnitude > 1e-4f)
                return (desired.normalized + repel.normalized * wallRepelStrength).normalized;

            return desired;
        }

        /// <summary>
        /// When outside a center leash threshold, blend a bit towards center to keep fights in-bounds.
        /// </summary>
        private Vector3 ApplyCenterBias(Vector3 moveDir)
        {
            if (leashDistance <= 0f) return moveDir;

            Vector3 center = arenaCenter ? arenaCenter.position : Vector3.zero;
            float d = Vector3.Distance(transform.position, center);
            if (d <= leashDistance * centerBiasLeash) return moveDir;

            Vector3 toCenter = (center - transform.position); toCenter.y = 0f;
            if (toCenter.sqrMagnitude < 1e-4f) return moveDir;

            Vector3 biased = (moveDir.normalized * (1f - centerBias) + toCenter.normalized * centerBias).normalized;
            return biased;
        }

        /// <summary>
        /// Fallback direction used when the bot is corner-stuck for too long.
        /// </summary>
        private Vector3 GetEscapeDirection()
        {
            Vector3 origin = transform.position + Vector3.up * 0.2f;

            // Try backward first
            if (Physics.SphereCast(origin, wallCheckRadius, -transform.forward, out var hit, wallCheckDistance, wallMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 away = (origin - hit.point); away.y = 0f;
                if (away.sqrMagnitude > 1e-4f) return away.normalized;
            }

            // Then towards center if available
            Vector3 center = arenaCenter ? arenaCenter.position : Vector3.zero;
            Vector3 toCenter = (center - transform.position); toCenter.y = 0f;
            if (toCenter.sqrMagnitude > 1e-4f) return toCenter.normalized;

            // Random fallback
            Vector2 rnd = UnityEngine.Random.insideUnitCircle.normalized;
            return new Vector3(rnd.x, 0f, rnd.y);
        }

        private void OnDrawGizmosSelected()
        {
            if (!debugDraw) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, preferredRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, leashDistance);
        }
    }
}
