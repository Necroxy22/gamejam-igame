using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CuriesCrucible.Alchemy;
using CuriesCrucible.Audio;
using CuriesCrucible.Gameplay;

namespace CuriesCrucible.UI
{
    /// <summary>
    /// Komponen Drag & Drop interaktif untuk slot Hotbar ramuan (inv1–inv6).
    /// Mendukung drag ramuan keluar slot untuk membuang tepat 1 botol (count -= 1).
    /// 100% bebas Coroutine (menggunakan Time.unscaledDeltaTime untuk animasi fade-out).
    /// Aman untuk WebGL.
    /// </summary>
    [DisallowMultipleComponent]
    public class HotbarSlotDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [Header("Konfigurasi Slot")]
        public int slotIndex = 0;
        public RectTransform slotRect;
        public Canvas rootCanvas;

        /// <summary>Static flag untuk memberi tahu ArenaThrowTargeting agar tidak menampilkan aim reticle / melempar saat sedang drag.</summary>
        public static bool IsDragging { get; private set; }

        GameObject _ghostObj;
        RectTransform _ghostRt;
        Image _ghostImage;
        CanvasGroup _ghostCg;
        bool _isDragging;

        // Animasi fade-out saat botol dibuang (tanpa coroutine)
        bool _isDiscardFading;
        float _discardFadeElapsed;
        const float DiscardFadeDuration = 0.20f;
        Vector3 _discardStartScale;

        public void Configure(int index, RectTransform rect, Canvas canvas)
        {
            slotIndex = index;
            slotRect = rect != null ? rect : GetComponent<RectTransform>();
            rootCanvas = canvas != null ? canvas : GetComponentInParent<Canvas>();
        }

        void Awake()
        {
            if (slotRect == null) slotRect = GetComponent<RectTransform>();
            if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>();
        }

        void OnDisable()
        {
            CancelActiveDrag();
        }

        void OnDestroy()
        {
            CancelActiveDrag();
        }

        void Update()
        {
            // Animasi fade-out & shrink saat item berhasil dibuang
            if (_isDiscardFading)
            {
                _discardFadeElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_discardFadeElapsed / DiscardFadeDuration);

                if (_ghostRt != null)
                {
                    _ghostRt.localScale = Vector3.Lerp(_discardStartScale, _discardStartScale * 0.35f, t);
                }

                if (_ghostCg != null)
                {
                    _ghostCg.alpha = Mathf.Lerp(0.88f, 0f, t);
                }

                if (t >= 1f)
                {
                    _isDiscardFading = false;
                    DestroyGhostIcon();
                }
            }
        }

        void LateUpdate()
        {
            // Pengaman di LateUpdate() agar EventSystem selalu memproses OnEndDrag lebih dahulu pada frame mouse-up.
            if (_isDragging && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
            {
                CancelActiveDrag();
            }
        }

        void CancelActiveDrag()
        {
            if (_isDragging)
            {
                _isDragging = false;
                IsDragging = false;
            }
            if (!_isDiscardFading)
            {
                DestroyGhostIcon();
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            AlchemyManager am = AlchemyManager.Instance;
            if (am == null) return;

            HotbarSlot slot = am.GetSlot(slotIndex);
            if (slot == null || slot.IsEmpty)
                return;

            _isDiscardFading = false;
            _isDragging = true;
            IsDragging = true;

            CreateGhostIcon(eventData, slot.potionType);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_isDragging || _ghostRt == null) return;

            Canvas c = rootCanvas != null ? rootCanvas : GetComponentInParent<Canvas>();
            RectTransform parentRt = _ghostRt.parent as RectTransform;
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? eventData.pressEventCamera : null;

            if (parentRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, eventData.position, cam, out Vector2 localPoint))
            {
                _ghostRt.anchoredPosition = localPoint;
            }
            else
            {
                _ghostRt.position = eventData.position;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_isDragging) return;
            _isDragging = false;
            IsDragging = false;

            Canvas c = rootCanvas != null ? rootCanvas : GetComponentInParent<Canvas>();
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? eventData.pressEventCamera : null;

            RectTransform rt = slotRect != null ? slotRect : GetComponent<RectTransform>();
            bool insideOriginSlot = false;
            if (rt != null)
            {
                insideOriginSlot = RectTransformUtility.RectangleContainsScreenPoint(rt, eventData.position, cam);
            }

            // Jika dilepas di luar slot asalnya -> buang tepat 1 botol
            if (!insideOriginSlot)
            {
                AlchemyManager am = AlchemyManager.Instance;
                if (am != null)
                {
                    bool discarded = am.DiscardOneFromSlot(slotIndex);
                    if (discarded)
                    {
                        GameAudioManager.Instance?.PlayTakeIngredientSFX();

                        if (GameplayUIBridge.Instance != null)
                        {
                            GameplayUIBridge.Instance.RefreshUI(true);
                        }

                        // Mulai efek visual fade-out dan shrink
                        _isDiscardFading = true;
                        _discardFadeElapsed = 0f;
                        _discardStartScale = _ghostRt != null ? _ghostRt.localScale : Vector3.one;
                        return;
                    }
                }
            }

            DestroyGhostIcon();
        }

        void CreateGhostIcon(PointerEventData eventData, PotionType potionType)
        {
            DestroyGhostIcon();

            _ghostObj = new GameObject("Hotbar_Drag_Ghost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
            _ghostObj.layer = 5; // Layer UI

            Transform parent = (rootCanvas != null) ? rootCanvas.transform : transform.root;
            _ghostObj.transform.SetParent(parent, false);
            _ghostObj.transform.SetAsLastSibling();

            _ghostRt = _ghostObj.GetComponent<RectTransform>();
            _ghostRt.sizeDelta = new Vector2(60f, 60f);
            _ghostRt.pivot = new Vector2(0.5f, 0.5f);
            _ghostRt.localScale = Vector3.one;

            _ghostImage = _ghostObj.GetComponent<Image>();
            Sprite spr = null;
            if (GameplayUIBridge.Instance != null)
            {
                spr = GameplayUIBridge.Instance.GetCompoundSprite(potionType);
            }

            if (spr != null)
            {
                _ghostImage.sprite = spr;
                _ghostImage.color = Color.white;
                _ghostImage.preserveAspect = true;
            }
            else
            {
                _ghostImage.color = AlchemyDatabase.PotionColor(potionType);
            }
            _ghostImage.raycastTarget = false;

            _ghostCg = _ghostObj.GetComponent<CanvasGroup>();
            _ghostCg.blocksRaycasts = false;
            _ghostCg.alpha = 0.88f;

            OnDrag(eventData);
        }

        void DestroyGhostIcon()
        {
            if (_ghostObj != null)
            {
                Destroy(_ghostObj);
                _ghostObj = null;
                _ghostRt = null;
                _ghostImage = null;
                _ghostCg = null;
            }
        }
    }
}
