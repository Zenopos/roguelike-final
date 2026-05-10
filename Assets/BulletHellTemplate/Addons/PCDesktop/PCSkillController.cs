using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections;
using System.Collections.Generic;

namespace BulletHellTemplate
{
    /// <summary>
    /// Handles skill activation for PC using keyboard and mouse inputs.
    /// If the skill AimMode is FowardDirection, it casts instantly on key/button press.
    /// Otherwise, it enables directional aiming while holding and casts on release.
    /// </summary>
    public class PCSkillController : MonoBehaviour
    {
        [Header("Input Mappings")]
        [Tooltip("Mappings for each skill's keyboard and mouse buttons.")]
        public List<SkillKeyMapping> skillKeyMappings;

        [Header("Anti-Spam")]
        [Tooltip("Delay before allowing another skill input to avoid spamming.")]
        public float delayToNextSkill = 0.3f;

        private bool[] isSkillActive;
        private bool[] isOnCooldown;
        private float[] cooldownTime;
        private float[] currentCooldown;

        private CharacterEntity characterEntity;
        private bool canUseSkill = true;

        private void Awake()
        {
            int skillCount = skillKeyMappings.Count;
            isSkillActive = new bool[skillCount];
            isOnCooldown = new bool[skillCount];
            cooldownTime = new float[skillCount];
            currentCooldown = new float[skillCount];
        }

        private void Start()
        {
            characterEntity = UIGameplay.Singleton.GetCharacterEntity();
            if (characterEntity == null)
            {
                Debug.LogError("CharacterEntity is not assigned or missing.");
            }

            for (int i = 0; i < skillKeyMappings.Count; i++)
            {
                int sIndex = skillKeyMappings[i].skillIndex;
                cooldownTime[i] = characterEntity.GetSkillCooldown(sIndex);
                currentCooldown[i] = 0f;
                isOnCooldown[i] = false;
            }
        }

        private void Update()
        {
            if (characterEntity == null) return;

            for (int i = 0; i < skillKeyMappings.Count; i++)
            {
                UpdateSkillCooldown(i);
                CheckInputForSkill(i);
            }
        }

        /// <summary>
        /// Allows external setup (e.g., when swapping character at runtime).
        /// </summary>
        public void Setup(CharacterEntity entity)
        {
            characterEntity = entity;
            for (int i = 0; i < skillKeyMappings.Count; i++)
            {
                int sIndex = skillKeyMappings[i].skillIndex;
                cooldownTime[i] = characterEntity.GetSkillCooldown(sIndex);
                currentCooldown[i] = 0f;
                isOnCooldown[i] = false;
            }
        }

        /// <summary>Reads input for press/hold/release and routes to proper handlers.</summary>
        private void CheckInputForSkill(int idx)
        {
            if (GameplayManager.Singleton != null && GameplayManager.Singleton.IsPaused())
                return;

            var mapping = skillKeyMappings[idx];

            // Keyboard
            foreach (Key key in mapping.keyboardKeys)
            {
                if (key == Key.None) continue;

                if (Keyboard.current[key].wasPressedThisFrame)
                    ActivateSkill(idx);
                else if (Keyboard.current[key].isPressed)
                    UpdateSkillAim(idx);
                else if (Keyboard.current[key].wasReleasedThisFrame)
                    ReleaseSkill(idx);
            }

            // Mouse
            foreach (MouseButton mouseButton in mapping.mouseButtons)
            {
                if (IsMouseButtonPressed(mouseButton))
                    ActivateSkill(idx);
                else if (IsMouseButtonHeld(mouseButton))
                    UpdateSkillAim(idx);
                else if (IsMouseButtonReleased(mouseButton))
                    ReleaseSkill(idx);
            }
        }

        /// <summary>
        /// On press: if AimMode is FowardDirection, cast instantly.
        /// Otherwise, enable directional aim and wait for release.
        /// </summary>
        private void ActivateSkill(int idx)
        {
            if (isSkillActive[idx] || isOnCooldown[idx] || !canUseSkill)
                return;

            int skillIndex = skillKeyMappings[idx].skillIndex;
            var skill = characterEntity.GetSkillData(skillIndex);

            if (skill.manaCost > characterEntity.GetCurrentMP())
            {
                characterEntity.DisplayMPInsufficientMessage("Not enough MP to use skill");
                UIGameplay.Singleton.DisplayMPInsufficientMessage("Not enough MP to use skill");
                return;
            }

            // Instant cast for forward-direction skills
            if (skill.AimMode == AimType.FowardDirection)
            {
                characterEntity.UseSkill(skillIndex, Vector2.zero);
                characterEntity.SetDirectionalAimActive(false, skillIndex, true);
                StartCooldown(idx);
                // Apply anti-spam delay
                canUseSkill = false;
                StartCoroutine(SkillDelay());
                return;
            }

            // Non-forward aim modes: enable aim, hold to adjust direction
            isSkillActive[idx] = true;
            characterEntity.SetDirectionalAimActive(true, skillIndex, true);
            canUseSkill = false;
            StartCoroutine(SkillDelay());
        }

        /// <summary>Anti-spam delay before another skill can be started.</summary>
        private IEnumerator SkillDelay()
        {
            yield return new WaitForSeconds(delayToNextSkill);
            canUseSkill = true;
        }

        /// <summary>While holding, update the directional aim from mouse position.</summary>
        private void UpdateSkillAim(int idx)
        {
            if (!isSkillActive[idx]) return;

            int skillIndex = skillKeyMappings[idx].skillIndex;
            var skill = characterEntity.GetSkillData(skillIndex);

            // Only meaningful for non-forward aim modes
            if (skill.AimMode != AimType.FowardDirection)
            {
                Vector2 dir = GetMouseDirection();
                characterEntity.UpdateDirectionalAim(dir, skillIndex);
            }
        }

        /// <summary>On release, cast the skill with the last aim and start cooldown.</summary>
        private void ReleaseSkill(int idx)
        {
            if (!isSkillActive[idx]) return;

            int skillIndex = skillKeyMappings[idx].skillIndex;
            var skill = characterEntity.GetSkillData(skillIndex);

            // If somehow forward mode reaches here, ignore (already cast on press)
            if (skill.AimMode == AimType.FowardDirection)
            {
                isSkillActive[idx] = false;
                characterEntity.SetDirectionalAimActive(false, skillIndex, true);
                return;
            }

            Vector2 dir = GetMouseDirection();
            characterEntity.UseSkill(skillIndex, dir);
            StartCooldown(idx);

            isSkillActive[idx] = false;
            characterEntity.SetDirectionalAimActive(false, skillIndex, true);
        }

        /// <summary>Starts cooldown for a given mapped skill index.</summary>
        private void StartCooldown(int idx)
        {
            isOnCooldown[idx] = true;
            float cdr = characterEntity.GetCurrentCooldownReduction() / 100f;
            currentCooldown[idx] = cooldownTime[idx] * (1 - cdr);
        }

        /// <summary>Ticks cooldowns down over time.</summary>
        private void UpdateSkillCooldown(int idx)
        {
            if (GameplayManager.Singleton != null && GameplayManager.Singleton.IsPaused())
                return;

            if (!isOnCooldown[idx]) return;

            currentCooldown[idx] -= Time.deltaTime;
            if (currentCooldown[idx] <= 0f)
            {
                currentCooldown[idx] = 0f;
                isOnCooldown[idx] = false;
            }
        }

        /// <summary>Computes aim direction on the XZ plane from the mouse position.</summary>
        private Vector2 GetMouseDirection()
        {
            Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
            Plane plane = new Plane(Vector3.up, characterEntity.transform.position);
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 point = ray.GetPoint(distance);
                Vector3 direction = point - characterEntity.transform.position;
                return new Vector2(direction.x, direction.z).normalized;
            }
            return Vector2.zero;
        }

        private bool IsMouseButtonPressed(MouseButton b) => b switch
        {
            MouseButton.Left => Mouse.current.leftButton.wasPressedThisFrame,
            MouseButton.Right => Mouse.current.rightButton.wasPressedThisFrame,
            MouseButton.Middle => Mouse.current.middleButton.wasPressedThisFrame,
            _ => false,
        };

        private bool IsMouseButtonHeld(MouseButton b) => b switch
        {
            MouseButton.Left => Mouse.current.leftButton.isPressed,
            MouseButton.Right => Mouse.current.rightButton.isPressed,
            MouseButton.Middle => Mouse.current.middleButton.isPressed,
            _ => false,
        };

        private bool IsMouseButtonReleased(MouseButton b) => b switch
        {
            MouseButton.Left => Mouse.current.leftButton.wasReleasedThisFrame,
            MouseButton.Right => Mouse.current.rightButton.wasReleasedThisFrame,
            MouseButton.Middle => Mouse.current.middleButton.wasReleasedThisFrame,
            _ => false,
        };

        /// <summary>
        /// Gets the current cooldown remaining for the given skill index.
        /// </summary>
        public float GetCurrentCooldown(int skillIndex)
        {
            int mappingIndex = skillKeyMappings.FindIndex(mapping => mapping.skillIndex == skillIndex);
            return mappingIndex >= 0 ? currentCooldown[mappingIndex] : 0f;
        }

        /// <summary>
        /// Gets the base cooldown time for the given skill index.
        /// </summary>
        public float GetCooldownTime(int skillIndex)
        {
            int mappingIndex = skillKeyMappings.FindIndex(mapping => mapping.skillIndex == skillIndex);
            return mappingIndex >= 0 ? cooldownTime[mappingIndex] : 0f;
        }

    }

    [System.Serializable]
    public class SkillKeyMapping
    {
        [Tooltip("Skill index to trigger with these inputs.")]
        public int skillIndex;

        [Tooltip("Keyboard keys that trigger this skill.")]
        public List<Key> keyboardKeys = new List<Key> { Key.None };

        [Tooltip("Mouse buttons that trigger this skill.")]
        public List<MouseButton> mouseButtons = new List<MouseButton>();
    }

    public enum MouseButton
    {
        Left,
        Right,
        Middle
    }
}
