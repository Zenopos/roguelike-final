using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Handles skill activation using a joystick for mobile platforms.
    /// If the skill AimMode is FowardDirection, it casts instantly on pointer down.
    /// Otherwise, it enables directional aiming while dragging and casts on pointer up.
    /// </summary>
    public class SkillJoystick : MonoBehaviour, IDragHandler, IPointerUpHandler, IPointerDownHandler
    {
        [Header("References")]
        [SerializeField] private RectTransform joystickTransform;
        [SerializeField] private RectTransform backgroundTransform;
        [SerializeField] private Image cooldownImage;
        [SerializeField] private TextMeshProUGUI cooldownText;
        [SerializeField] private Image skillIcon;

        [Header("UI Settings")]
        [Tooltip("Hide the cooldown image when the skill is ready.")]
        public bool hideCooldownImage;

        [Header("Config")]
        [Tooltip("Skill index handled by this joystick.")]
        public int skillIndex;

        protected Vector2 inputVector;
        protected float handleLimit = 1.0f;
        protected float cooldownTime;
        protected float currentCooldown;
        protected bool isOnCooldown = false;
        protected CharacterEntity characterEntity;

        public float Horizontal => inputVector.x;
        public float Vertical => inputVector.y;

        private void Start()
        {
            if (backgroundTransform == null)
                backgroundTransform = GetComponent<RectTransform>();

            if (joystickTransform != null)
                joystickTransform.gameObject.SetActive(true);

            if (skillIcon != null)
                skillIcon.gameObject.SetActive(true);

            if (cooldownImage != null)
                cooldownImage.fillAmount = 0;

            if (cooldownText != null)
                cooldownText.text = "";
        }

        /// <summary>
        /// Binds a CharacterEntity and initializes icon and cooldown for the selected skill index.
        /// </summary>
        public void Setup(CharacterEntity entity)
        {
            characterEntity = entity;
            cooldownTime = characterEntity.GetSkillCooldown(skillIndex);
            skillIcon.sprite = characterEntity.GetSkillIcon(skillIndex);
        }

        /// <summary>Gets current remaining cooldown time.</summary>
        public float GetCurrentCooldown() => currentCooldown;

        /// <summary>Gets base cooldown time for the configured skill.</summary>
        public float GetCooldownTime() => cooldownTime;

        /// <summary>
        /// Updates the joystick position and the directional aim while dragging.
        /// </summary>
        public virtual void OnDrag(PointerEventData eventData)
        {
            if (isOnCooldown) return;

            Vector2 direction = eventData.position - RectTransformUtility.WorldToScreenPoint(null, backgroundTransform.position);
            inputVector = (direction.magnitude > backgroundTransform.sizeDelta.x / 2.0f)
                ? direction.normalized
                : direction / (backgroundTransform.sizeDelta.x / 2.0f);

            joystickTransform.anchoredPosition = (inputVector * backgroundTransform.sizeDelta.x / 2.0f) * handleLimit;

            // Update directional aim while dragging (only relevant for non-forward aim modes)
            characterEntity.UpdateDirectionalAim(inputVector, skillIndex);
        }

        /// <summary>
        /// On pointer down: if AimMode is FowardDirection, cast instantly.
        /// Otherwise, enable directional aim and allow drag-to-aim until release.
        /// </summary>
        public virtual void OnPointerDown(PointerEventData eventData)
        {
            if (GameplayManager.Singleton != null && GameplayManager.Singleton.IsPaused())
                return;

            if (isOnCooldown) return;

            SkillData skill = characterEntity.GetSkillData(skillIndex);
            bool hasEnoughMP = characterEntity.GetCurrentMP() >= skill.manaCost;

            if (!hasEnoughMP)
            {
                characterEntity.DisplayMPInsufficientMessage("Not enough MP to use skill");
                UIGameplay.Singleton.DisplayMPInsufficientMessage("Not enough MP to use skill");
                return;
            }

            // Forward-direction skills: instant cast on pointer down
            if (skill.AimMode == AimType.FowardDirection)
            {
                characterEntity.UseSkill(skillIndex, Vector2.zero);
                characterEntity.SetDirectionalAimActive(false, skillIndex, true);
                StartCooldown();
                inputVector = Vector2.zero;
                if (joystickTransform != null)
                    joystickTransform.anchoredPosition = Vector2.zero;
                return;
            }

            // Non-forward aim modes: enable aim and start tracking drag
            if (joystickTransform != null)
                joystickTransform.gameObject.SetActive(true);

            characterEntity.SetDirectionalAimActive(true, skillIndex, false);
            OnDrag(eventData);
        }

        /// <summary>
        /// On pointer up: if AimMode is FowardDirection, do nothing (already cast on down).
        /// Otherwise, cast with the last input direction, stop aiming, and start cooldown.
        /// </summary>
        public virtual void OnPointerUp(PointerEventData eventData)
        {
            if (GameplayManager.Singleton != null && GameplayManager.Singleton.IsPaused())
                return;

            if (isOnCooldown) return;

            SkillData skill = characterEntity.GetSkillData(skillIndex);

            if (skill.AimMode == AimType.FowardDirection)
                return; // Already handled on pointer down

            if (skill.manaCost > characterEntity.GetCurrentMP())
            {
                characterEntity.DisplayMPInsufficientMessage("Not enough MP to use skill");
                UIGameplay.Singleton.DisplayMPInsufficientMessage("Not enough MP to use skill");
                inputVector = Vector2.zero;
                if (joystickTransform != null)
                    joystickTransform.anchoredPosition = Vector2.zero;
                return;
            }

            characterEntity.UseSkill(skillIndex, inputVector);
            inputVector = Vector2.zero;

            if (joystickTransform != null)
                joystickTransform.anchoredPosition = Vector2.zero;

            characterEntity.SetDirectionalAimActive(false, skillIndex, true);
            StartCooldown();
        }

        /// <summary>
        /// Starts cooldown applying cooldown reduction and updates the UI.
        /// </summary>
        public void StartCooldown()
        {
            isOnCooldown = true;
            float cdr = characterEntity.GetCurrentCooldownReduction() / 100f;
            currentCooldown = cooldownTime * (1 - cdr);

            cooldownImage.fillAmount = 1f;
            cooldownImage.gameObject.SetActive(true);
            skillIcon.gameObject.SetActive(true);

            StartCoroutine(CooldownRoutine());
        }

        /// <summary>
        /// Cooldown UI loop.
        /// </summary>
        private IEnumerator CooldownRoutine()
        {
            while (currentCooldown > 0f)
            {
                if (GameplayManager.Singleton == null || !GameplayManager.Singleton.IsPaused())
                {
                    currentCooldown -= Time.deltaTime;
                    float denom = cooldownTime * (1 - characterEntity.GetCurrentCooldownReduction() / 100f);
                    cooldownImage.fillAmount = denom > 0f ? currentCooldown / denom : 0f;
                    cooldownText.text = Mathf.Ceil(currentCooldown).ToString();
                }
                yield return null;
            }

            cooldownImage.fillAmount = 0f;
            cooldownText.text = "";
            isOnCooldown = false;
            if (hideCooldownImage)
                cooldownImage.gameObject.SetActive(false);
        }
    }
}
