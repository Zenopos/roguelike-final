#if FUSION2
using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Defers NavMeshAgent activation for pooled instances that are first created under a non-navmesh root (like [PoolRoot]).
    /// This avoids the Unity error:
    /// "Failed to create agent because it is not close enough to the NavMesh".
    /// Agents are re-enabled only after the object has its final position.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class DeferredNavMeshAgents : MonoBehaviour
    {
        [Header("NavMesh")]
        [Tooltip("Radius used to probe the NavMesh around the spawned agent.")]
        [SerializeField] private float sampleRadius = 2f;

        private readonly List<NavMeshAgent> _agents = new();
        private bool _armed;

        private void Awake()
        {
            // Collect all agents in this hierarchy and force them disabled right now,
            // because we are still under [PoolRoot], which is usually off the NavMesh.
            _agents.AddRange(GetComponentsInChildren<NavMeshAgent>(true));
            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (!ag) continue;
                if (ag.enabled)
                    ag.enabled = false;
            }

            // We will try to enable them on the next LateUpdate
            _armed = true;
        }

        private void LateUpdate()
        {
            if (!_armed)
            {
                enabled = false;
                return;
            }

            bool anyPending = false;

            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (!ag || ag.enabled)
                    continue;

                var t = ag.transform;
                // Try to find a valid navmesh under the CURRENT position (already moved by Fusion).
                if (NavMesh.SamplePosition(t.position, out var hit, sampleRadius, NavMesh.AllAreas))
                {
                    ag.Warp(hit.position);
                    ag.enabled = true;
                }
                else
                {
                    // Still off mesh -> keep trying next frame
                    anyPending = true;
                }
            }

            // All agents enabled successfully; we can stop updating.
            if (!anyPending)
            {
                _armed = false;
                enabled = false;
            }
        }
    }

    /// <summary>
    /// Network object provider with per-runner pooling.
    /// - Reuses released instances per NetworkPrefabId.
    /// - Skips destroyed instances safely.
    /// - Parents pooled instances under a local "[PoolRoot]" so they are cleaned up with the provider.
    /// - Adds DeferredNavMeshAgents to every instantiated prefab to prevent NavMesh errors on spawn.
    /// </summary>
    public class PoolObjectProvider : Fusion.Behaviour, INetworkObjectProvider
    {
        [InlineHelp]
        [Tooltip("If enabled, provider will return Retry while the SceneManager is busy.")]
        public bool DelayIfSceneManagerIsBusy = true;

        [Tooltip("If true, pooled instances are SetActive(false) on release; otherwise a visual debug tweak is applied.")]
        [SerializeField] private bool _disableObjectInPool = true;

        [Tooltip("Max objects kept per prefab id. <= 0 means unlimited.")]
        [SerializeField] private int _maxPoolCount = 25;

        // Per-prefab free-list. Queue is fine; we'll skip dead refs on dequeue.
        private readonly Dictionary<NetworkPrefabId, Queue<NetworkObject>> _free =
            new Dictionary<NetworkPrefabId, Queue<NetworkObject>>();

        // All pooled instances are parented here, so destroying the provider nukes everything cleanly.
        private Transform _poolRoot;

        private void Awake()
        {
            var root = new GameObject("[PoolRoot]");
            root.transform.SetParent(transform, false);
            _poolRoot = root.transform;
        }

        private void OnDestroy()
        {
            // Hard cleanup to avoid cross-match leaks / zombie references.
            foreach (var kv in _free)
            {
                var q = kv.Value;
                while (q.Count > 0)
                {
                    var inst = q.Dequeue();
                    if (inst) Destroy(inst.gameObject);
                }
            }
            _free.Clear();
        }

        /// <summary>
        /// Returns a pooled instance if available and still valid, otherwise instantiates a fresh one.
        /// NavMeshAgents are ALWAYS deferred here to avoid "not close enough" errors.
        /// </summary>
        private NetworkObject InstantiatePrefab(NetworkRunner runner, NetworkObject prefab, NetworkPrefabId contextPrefabId)
        {
            NetworkObject result = null;

            // Try pooled instances first, skipping destroyed refs.
            if (_free.TryGetValue(contextPrefabId, out var freeQ))
            {
                while (freeQ.Count > 0 && (result == null || result.Equals(null)))
                    result = freeQ.Dequeue();

                if (result != null && !result.Equals(null))
                {
                    result.transform.SetParent(_poolRoot, false);
                    result.gameObject.SetActive(true);

                    // Restore rigidbody settings if present.
                    if (result.gameObject.TryGetComponent<Rigidbody>(out var rb))
                    {
                        rb.isKinematic = false;
                        rb.detectCollisions = true;
                    }

                    // Ensure navmesh agents are deferred/enabled safely.
                    if (!result.gameObject.TryGetComponent<DeferredNavMeshAgents>(out _))
                        result.gameObject.AddComponent<DeferredNavMeshAgents>();

                    // --- NEW: clear stale locomotion/attack state when reusing from pool ---
                    // Hard reset locomotion to avoid leftover "stopped" or zero-speed states.
                    if (result.gameObject.TryGetComponent<CharacterControllerComponent>(out var locomotion))
                    {
                        locomotion.ResetLocomotionFromPool();
                    }

                    // Resume auto-attack if the object was pooled while disabled/dead/paused.
                    if (result.gameObject.TryGetComponent<CharacterAttackComponent>(out var atk))
                    {
                        atk.ResumeAutoAttack();
                    }
                    // ----------------------------------------------------------------------

                    return result;
                }
            }
            else
            {
                _free.Add(contextPrefabId, new Queue<NetworkObject>());
            }

            // Fresh instantiate parented to pool root (keeps hierarchy tidy).
            var go = Instantiate(prefab.gameObject, _poolRoot);

            // IMPORTANT: defer NavMeshAgent enabling until final position.
            if (!go.TryGetComponent<DeferredNavMeshAgents>(out _))
                go.AddComponent<DeferredNavMeshAgents>();

            var nob = go.GetComponent<NetworkObject>();
            return nob;
        }

        private void DestroyPrefabInstance(NetworkRunner runner, NetworkPrefabId prefabId, NetworkObject instance)
        {
            if (instance == null || instance.Equals(null))
                return;

            if (!_free.TryGetValue(prefabId, out var freeQ))
            {
                freeQ = new Queue<NetworkObject>(8);
                _free[prefabId] = freeQ;
            }

            // Cap?
            if (_maxPoolCount > 0 && freeQ.Count >= _maxPoolCount)
            {
                Destroy(instance.gameObject);
                return;
            }

            // Return to pool.
            if (_disableObjectInPool)
            {
                instance.gameObject.SetActive(false);
            }
            else
            {
                // Visual debug (optional): fade & kinematic
                if (instance.gameObject.TryGetComponent<Renderer>(out var renderer))
                {
                    var color = renderer.material.color;
                    color.a = .25f;
                    renderer.material.color = color;
                }
                if (instance.gameObject.TryGetComponent<Rigidbody>(out var rb))
                {
                    rb.isKinematic = true;
                    rb.detectCollisions = false;
                }
            }

            instance.transform.SetParent(_poolRoot, false);
            freeQ.Enqueue(instance);
        }

        public NetworkObjectAcquireResult AcquirePrefabInstance(NetworkRunner runner, in NetworkPrefabAcquireContext context,
            out NetworkObject instance)
        {
            instance = null;

            // If the runner is still loading the scene, tell Fusion to retry.
            if (DelayIfSceneManagerIsBusy && runner.SceneManager.IsBusy)
                return NetworkObjectAcquireResult.Retry;

            NetworkObject prefab;
            try
            {
                prefab = runner.Prefabs.Load(context.PrefabId, isSynchronous: context.IsSynchronous);
            }
            catch (Exception ex)
            {
                Log.Error($"[Provider] Failed to load prefab: {ex}");
                return NetworkObjectAcquireResult.Failed;
            }

            if (!prefab)
                return NetworkObjectAcquireResult.Retry;

            // Guard: only Project prefabs are allowed (scene instances will explode on scene changes).
            if (prefab.gameObject.scene.IsValid())
            {
                Log.Error("[Provider] Prefab must be a Project asset (not a scene instance). Fix the assigned prefab.");
                return NetworkObjectAcquireResult.Failed;
            }

            instance = InstantiatePrefab(runner, prefab, context.PrefabId);
            Assert.Check(instance);

            if (context.DontDestroyOnLoad)
                runner.MakeDontDestroyOnLoad(instance.gameObject);
            else
                runner.MoveToRunnerScene(instance.gameObject);

            runner.Prefabs.AddInstance(context.PrefabId);
            return NetworkObjectAcquireResult.Success;
        }

        public void ReleaseInstance(NetworkRunner runner, in NetworkObjectReleaseContext context)
        {
            var instance = context.Object;

            if (!context.IsBeingDestroyed)
            {
                if (context.TypeId.IsPrefab)
                    DestroyPrefabInstance(runner, context.TypeId.AsPrefabId, instance);
                else
                    Destroy(instance.gameObject);
            }

            if (context.TypeId.IsPrefab)
                runner.Prefabs.RemoveInstance(context.TypeId.AsPrefabId);
        }

        public NetworkPrefabId GetPrefabId(NetworkRunner runner, NetworkObjectGuid prefabGuid)
        {
            return runner.Prefabs.GetId(prefabGuid);
        }

        /// <summary>Toggle default release behavior (active vs debug-visual).</summary>
        public bool SwitchDefaultReleaseBehaviour()
        {
            _disableObjectInPool = !_disableObjectInPool;
            return _disableObjectInPool;
        }

        /// <summary>Change max pool count per prefab id (<=0 means unlimited).</summary>
        public void SetMaxPoolCount(int count) => _maxPoolCount = count;
    }
}
#endif
