// Assets/Scripts/UI/CharacterPreviewManager.cs
using System.Collections;
using Assets.Scripts.Core;
using Assets.Scripts.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Превью 3D-модели персонажа в правой части панели инвентаря.
    /// Живёт внутри префаба InventoryView. Управляет камерой превью,
    /// создаёт копию модели игрока и вращает её по мыши.
    /// PlayerInputHandler получает через LocalPlayer (view создаётся после его появления).
    /// </summary>
    public class CharacterPreviewManager : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Камера превью. Должна быть внутри префаба InventoryView.")]
        [SerializeField] private GameObject previewCamera;

        [Tooltip("Префаб модели персонажа для превью (или объект-шаблон).")]
        [SerializeField] private GameObject playerModel;

        [Tooltip("RawImage, в области которого работает вращение модели. Внутри префаба InventoryView.")]
        [SerializeField] private RectTransform previewImageRect;

        [Tooltip("Preview Parent Rect Transform")]
        [SerializeField] private Transform previewParentRect;

        [Header("Rotation Settings")]
        [Tooltip("Чувствительность вращения по горизонтали.")]
        [SerializeField] private float horizontalSensitivity = 0.5f;

        [Tooltip("Чувствительность вращения по вертикали.")]
        [SerializeField] private float verticalSensitivity = 0.5f;

        
        private GameObject previewInstance;
        private Transform rotationTarget;
        private Transform previewParent;

        private bool isRotating = false;
        private Vector2 rotationAngles = new Vector2(0f, 180f); // X — вертикаль, Y — горизонталь

        private PlayerInputHandler _input;
        private bool _subscribed = false;

        /// <summary>
        /// Явная инициализация из InventoryView. Вызывается после создания префаба,
        /// когда LocalPlayer уже существует. Подписывается на ввод и запоминает RawImage.
        /// </summary>
        public void Initialize()
        {
            BindInput();
            Subscribe();
        }

        private void OnEnable()
        {
            // На случай, если Initialize ещё не вызывался, но LocalPlayer уже есть.
            BindInput();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void BindInput()
        {
            if (_input != null) return;
            if (PlayerController.LocalPlayer == null) return;

            _input = PlayerController.LocalPlayer.GetComponent<PlayerInputHandler>();
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            if (_input == null) return;

            _input.OnFireTriggered -= StartRotationCheck;
            _input.OnFireTriggered += StartRotationCheck;
            _input.OnFireEnded -= StopRotation;
            _input.OnFireEnded += StopRotation;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            if (_input != null)
            {
                _input.OnFireTriggered -= StartRotationCheck;
                _input.OnFireEnded -= StopRotation;
            }
            _subscribed = false;
        }

        // ========================
        // SUBSCRIPTION TO INPUT EVENTS
        // ========================

        private void StartRotationCheck()
        {
            if (IsMouseOverPreview())
                isRotating = true;
        }

        private void StopRotation()
        {
            isRotating = false;
        }

        // ========================
        // PREVIEW MANAGEMENT
        // ========================

        /// <summary>
        /// Открывает превью: включает камеру и создаёт копию модели.
        /// Если уже открыто — ничего не делает.
        /// </summary>
        public void OpenPreview()
        {
            if (!previewCamera) return;
            if (previewCamera.gameObject.activeSelf) return;

            previewCamera.SetActive(true);

            if (previewParent == null)
            {
                var parentObj = new GameObject("CharacterPreviewParent");
                parentObj.transform.SetParent(transform, false);
                parentObj.layer = LayerMask.NameToLayer("PreviewCharacter");
                previewParent = parentObj.transform;
            }

            if (previewInstance == null && playerModel != null)
            {
                previewInstance = new GameObject("PreviewPivot")
                {
                    layer = LayerMask.NameToLayer("PreviewCharacter")
                };

                GameObject modelInstance = Instantiate(playerModel, previewInstance.transform);
                modelInstance.layer = LayerMask.NameToLayer("PreviewCharacter");
                SetLayerRecursively(modelInstance, LayerMask.NameToLayer("PreviewCharacter"));

                modelInstance.transform.localPosition = Vector3.down * 0.5f;

                previewInstance.transform.SetParent(previewParent, false);
                previewInstance.transform.localPosition = Vector3.zero;

                var animator = modelInstance.GetComponent<Animator>();
                if (animator != null && animator.runtimeAnimatorController != null)
                {
                    animator.SetFloat(Animator.StringToHash("Speed"), 0);
                }

                rotationTarget = previewInstance.transform;
                ResetRotation();
            }
        }

        /// <summary>
        /// Пересоздаёт превью (например, при смене экипировки).
        /// </summary>
        public void RefreshPreview()
        {
            if (previewCamera != null && previewCamera.activeSelf)
            {
                ClosePreview();
                OpenPreview();
            }
        }

        /// <summary>
        /// Закрывает превью: выключает камеру и уничтожает копию модели.
        /// </summary>
        public void ClosePreview()
        {
            if (previewCamera) previewCamera.SetActive(false);
            if (previewInstance != null)
            {
                Destroy(previewInstance);
                previewInstance = null;
                rotationTarget = null;
            }
            isRotating = false;
        }

        // ========================
        // ROTATION LOGIC (UPDATE)
        // ========================

        private void LateUpdate()
        {
            if (rotationTarget == null || !isRotating) return;

            Vector2 mouseDelta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;

            if (mouseDelta != Vector2.zero)
            {
                rotationAngles.y += mouseDelta.x * horizontalSensitivity;
                rotationAngles.x -= mouseDelta.y * verticalSensitivity;
                rotationAngles.x = Mathf.Clamp(rotationAngles.x, -80f, 80f);
            }

            rotationTarget.localEulerAngles = new Vector3(rotationAngles.x, rotationAngles.y, 0f);
        }

        /// <summary>
        /// Сбрасывает вращение модели к начальному.
        /// </summary>
        public void ResetRotation()
        {
            rotationAngles = new Vector2(0f, 180f);
            if (rotationTarget != null)
                rotationTarget.localEulerAngles = new Vector3(rotationAngles.x, rotationAngles.y, 0f);
            isRotating = false;
        }

        // ========================
        // UTILITIES
        // ========================

        private bool IsMouseOverPreview()
        {
            if (previewImageRect == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(
                previewImageRect, Mouse.current.position.ReadValue());
        }

        private void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
                SetLayerRecursively(child.gameObject, layer);
        }
    }
}