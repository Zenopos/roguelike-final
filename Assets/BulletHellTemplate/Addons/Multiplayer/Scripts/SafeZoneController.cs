using Cysharp.Threading.Tasks;
#if FUSION2
using Fusion;
#endif
using System;
using UnityEngine;
using BulletHellTemplate.PVP;

namespace BulletHellTemplate
{
#if FUSION2
    [RequireComponent(typeof(NetworkObject))]
#endif
    public class SafeZoneController :
#if FUSION2
        NetworkBehaviour
#else
        MonoBehaviour
#endif
    {
        public enum VisualPlane { XZ, XY }

#if FUSION2
        [Header("References")]
        [SerializeField] private SphereCollider sphere;     // must be isTrigger
        [SerializeField] private Transform visual;          // empty parent (Sprite/Quad under it)

        [Header("Visual Mapping")]
        [Tooltip("World radius that corresponds to visual localScale = 1 on width axes.")]
        [Min(0.01f)]
        [SerializeField] private float radiusAtVisualScale1 = 25f;
        [Tooltip("Choose which plane your visual expands on.")]
        [SerializeField] private VisualPlane visualPlane = VisualPlane.XZ;

        [Tooltip("Smooth follow speed (units per second) when visual chases the networked radius.")]
        [Min(0f)]
        [SerializeField] private float visualSmoothSpeed = 10f;

        [Tooltip("Clamp minimum visual factor to avoid disappearing visuals.")]
        [Min(0.0001f)]
        [SerializeField] private float minVisualFactor = 0.0001f;
        /* -------------------- Networked Properties -------------------- */
        [Networked] public Vector3 Center { get; private set; }
        [Networked] public float InitialRadius { get; private set; }
        [Networked] public float Radius { get; private set; }
        [Networked] private float StageStartTime { get; set; }
        [Networked] private float StageDuration { get; set; }
        [Networked] private float TargetRadius { get; set; }
        [Networked] private int StageIndex { get; set; }

        private BattleRoyaleModeData _data;
        private TickTimer _tick;
        private NetworkObject _netObj;

        private float _smoothRadius;
        private Vector3 _visualBaseScale;
        private bool _capturedBaseScale;

        /* -------------------- Initialization -------------------- */
        /// <summary>
        /// Initializes safe zone from mode data and sets the initial shrinking stage. Host-only.
        /// </summary>
        public void InitializeFrom(BattleRoyaleModeData data, Vector3 center)
        {
            if (!HasStateAuthority) return;

            _netObj = GetComponent<NetworkObject>();

            _data = data;
            Center = center;
            InitialRadius = data.initialRadius;
            Radius = data.initialRadius;
            StageIndex = 0;

            _smoothRadius = Radius; // start visual at current size
            CaptureVisualBaseScaleIfNeeded();

            SetNextStage();
        }

        private void OnEnable()
        {
            // Defensive defaults for editor-time preview or client join mid-stage
            if (!_capturedBaseScale) CaptureVisualBaseScaleIfNeeded();
            if (sphere && sphere.isTrigger == false) sphere.isTrigger = true;

            if (_smoothRadius <= 0f)
            {
                _smoothRadius = (Radius > 0f) ? Radius :
                                (sphere ? sphere.radius : radiusAtVisualScale1);
            }

            // Do an immediate visual sync (no popping)
            ApplyVisual(_smoothRadius);
            transform.position = Center;
        }

        private void CaptureVisualBaseScaleIfNeeded()
        {
            if (visual && !_capturedBaseScale)
            {
                _visualBaseScale = visual.localScale;
                _capturedBaseScale = true;
            }
        }

        /* -------------------- Called Every Fixed Tick -------------------- */
        public override void FixedUpdateNetwork()
        {
            UpdateLocalVisuals();

            if (!HasStateAuthority || _data == null)
                return;

            UpdateShrinkProgress();

            if (_tick.ExpiredOrNotRunning(Runner))
            {
                _tick = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.05f, _data.tickInterval));
                ApplyDamageOutside();
            }
        }

        /* -------------------- Visual Update (all clients) -------------------- */
        /// <summary>
        /// Smoothly follows networked Radius and updates both collider and visual scale.
        /// The mapping is: scaleFactor = currentRadius / radiusAtVisualScale1 (default 25 -> 1).
        /// Only width axes are scaled (XZ or XY), preserving prefab's base scale.
        /// </summary>
        private void UpdateLocalVisuals()
        {
            // Exponential smoothing towards the authoritative radius
            float target = Mathf.Max(0f, Radius);
            if (visualSmoothSpeed > 0f)
                _smoothRadius = Mathf.Lerp(_smoothRadius, target, Time.deltaTime * visualSmoothSpeed);
            else
                _smoothRadius = target;

            ApplyVisual(_smoothRadius);
            transform.position = Center;
        }

        private void ApplyVisual(float worldRadius)
        {
            // Update physics radius in local space (root scale should be 1)
            if (sphere) sphere.radius = worldRadius;

            if (!visual) return;
            if (!_capturedBaseScale) CaptureVisualBaseScaleIfNeeded();

            // Convert world radius to visual scale factor
            float factor = Mathf.Max(minVisualFactor, worldRadius / radiusAtVisualScale1);

            // Multiply only the width axes according to chosen plane
            Vector3 s = _visualBaseScale;
            if (visualPlane == VisualPlane.XZ)
            {
                s.x = _visualBaseScale.x * factor; // width
                s.z = _visualBaseScale.z * factor; // width
                // keep s.y (thickness/height) as base
            }
            else // XY
            {
                s.x = _visualBaseScale.x * factor; // width
                s.y = _visualBaseScale.y * factor; // width
                // keep s.z (thickness) as base
            }
            visual.localScale = s;
        }

        /* -------------------- Shrinking Logic (deterministic) -------------------- */
        private void UpdateShrinkProgress()
        {
            if (StageDuration <= 0) return;

            float elapsed = (float)(Runner.SimulationTime - StageStartTime);
            float t = Mathf.Clamp01(elapsed / StageDuration);
            Radius = Mathf.Lerp(InitialRadius, TargetRadius, t);

            if (t >= 1f)
            {
                StageIndex++;
                SetNextStage();
            }
        }

        private void SetNextStage()
        {
            int stages = Mathf.Max(1, _data.stageDurations?.Length ?? 1);
            if (StageIndex >= stages)
                return; // finished

            StageStartTime = (float)Runner.SimulationTime;
            StageDuration = (_data.stageDurations != null && StageIndex < _data.stageDurations.Length)
                ? _data.stageDurations[StageIndex]
                : 30f;

            TargetRadius = (_data.stageTargetRadius != null && StageIndex < _data.stageTargetRadius.Length)
                ? _data.stageTargetRadius[StageIndex]
                : Mathf.Lerp(_data.initialRadius, _data.finalRadius, (StageIndex + 1f) / stages);

            InitialRadius = Radius; // continue from current size
        }

        /* -------------------- Damage Outside the Zone -------------------- */
        private void ApplyDamageOutside()
        {
#if UNITY_6000_0_OR_NEWER
            var chars = FindObjectsByType<CharacterEntity>(FindObjectsSortMode.None);
#else
            var chars = FindObjectsOfType<CharacterEntity>();
#endif
            float chunk = Mathf.Max(0.01f, _data.damagePerSecondOutside) * Mathf.Max(0.05f, _data.tickInterval);

            foreach (var ce in chars)
            {
                if (!ce || ce.IsDead) continue;

                float dist = Vector3.Distance(ce.transform.position, Center);
                if (dist > Radius)
                {
                    int dmg = Mathf.CeilToInt(chunk);
                    ce.ReceiveDamage(dmg);
                }
            }
        }


#if UNITY_EDITOR
        private void OnValidate()
        {
            if (sphere && sphere.isTrigger == false) sphere.isTrigger = true;
            radiusAtVisualScale1 = Mathf.Max(0.01f, radiusAtVisualScale1);
            minVisualFactor = Mathf.Max(0.0001f, minVisualFactor);

            if (Application.isPlaying) return;

            // Preview in editor: use current sphere radius or mapping
            float previewRadius = (sphere && sphere.radius > 0f) ? sphere.radius : radiusAtVisualScale1;
            _smoothRadius = previewRadius;
            CaptureVisualBaseScaleIfNeeded();
            ApplyVisual(_smoothRadius);
        }

        private void OnDrawGizmosSelected()
        {
#if UNITY_EDITOR
            Gizmos.color = new Color(0f, 0.7f, 1f, 0.25f);
            Gizmos.DrawWireSphere(Center, (_smoothRadius > 0f ? _smoothRadius : Radius));
#endif
        }
#endif
#endif
    }
}
