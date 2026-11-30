using System;
using System.Collections.Generic;
using CuriesCrucible.Alchemy;
using CuriesCrucible.Audio;
using CuriesCrucible.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CuriesCrucible.Arena25D
{
    /// <summary>
    /// Kontrak target ramuan. Implementasikan di script enemy (lihat ZombieChemicalEntity),
    /// lalu assign layer enemy ke ArenaThrowTargeting.enemyMask.
    /// </summary>
    public interface IArenaPotionTarget
    {
        void ApplyPotionHit(Vector2 worldPoint, MixedPotion potion, GameObject source);
    }

    /// <summary>
    /// Input & targeting lemparan ramuan Marie Curie.
    ///
    ///   - Mendeteksi kursor di atas "WalkableRoad" memakai Physics2D.Raycast (fallback OverlapPoint).
    ///   - Reticle elips merah (scale.y = scale.x * 0.55) menempel di permukaan jalan, ukurannya
    ///     mengikuti skala perspektif Y layar.
    ///   - Klik kiri = lempar proyektil parabola dari MarieCurie_ThrowOrigin ke titik kursor.
    ///     Bayangan bergerak lurus di tanah, botol melengkung di udara.
    ///
    /// Aman WebGL: memakai legacy Input Manager (activeInputHandler = 0), tanpa coroutine.
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaThrowTargeting : MonoBehaviour
    {
        [Header("Scene References")]
        [Tooltip("Kosongkan untuk otomatis pakai Camera.main.")]
        public Camera arenaCamera;

        [Tooltip("Transform MarieCurie_ThrowOrigin (titik awal lemparan di balkon tengah).")]
        public Transform throwOrigin;

        [Tooltip("Container untuk instance proyektil. Dibuat otomatis kalau kosong.")]
        public Transform projectileRoot;

        [Header("Integrasi Gameplay")]
        [Tooltip("AlchemyManager pemilik stok ramuan. Kalau kosong, lemparan memakai damage/radius default.")]
        public AlchemyManager alchemy;

        [Tooltip("Marie Curie di balkon (untuk memicu animasi lempar).")]
        public MarieCurieController marie;

        [Tooltip("Karakter Wizard di balkon (animasi Attack & hadap arah lemparan).")]
        public GameObject wizard;

        [Header("Aim Reticle")]
        [Tooltip("SpriteRenderer indikator AoE (biasanya child 'Aim_Reticle').")]
        public SpriteRenderer reticle;

        [Tooltip("Radius AoE reticle dalam world unit.")]
        public float reticleRadius = 1.6f;

        [Tooltip("Squash perspektif: scale.y = scale.x * nilai ini (0.55 = elips 2.5D).")]
        [Range(0.2f, 1f)]
        public float reticlePerspectiveSquash = Arena25DMath.DefaultPerspectiveSquash;

        [Tooltip("Denyut halus biar reticle terasa hidup (0 = mati).")]
        public float reticlePulseAmplitude = 0.04f;
        public float reticlePulseSpeed = 3.5f;

        public Color reticleValidColor = new Color(1f, 0.25f, 0.22f, 0.9f);

        [Tooltip("Bias sorting reticle (-2 = selalu di bawah zombie pada Y yang sama).")]
        public int reticleSortingBias = -2;

        [Header("Perspective (harus sama dengan PathFollower25D)")]
        public float perspectiveBottomY = Arena25DMath.DefaultNearY;
        public float perspectiveTopY = Arena25DMath.DefaultFarY;
        public float nearScale = Arena25DMath.DefaultNearScale;
        public float farScale = Arena25DMath.DefaultFarScale;

        [Header("Projectile")]
        public Sprite potionSprite;
        [Tooltip("Override opsional sprite per jenis ramuan (0=GelSabunBeku, 1=KabutAsamDingin, " +
                 "2=LedakanEsInstan, 3=AsamPelarutKarat, 4=BomNetralisasi, 5=BusaSabunMengembang). " +
                 "Elemen null otomatis mengambil dari GameplayUIBridge.compoundPotionSprites, lalu fallback ke potionSprite.")]
        public Sprite[] potionSprites = new Sprite[6];
        public Sprite shadowSprite;

        [Tooltip("Radius botol di dunia.")]
        public float potionRadius = 0.22f;

        [Tooltip("Radius bayangan di dunia.")]
        public float shadowRadius = 0.30f;

        [Tooltip("Durasi terbang (detik).")]
        public float flightTime = 0.55f;

        [Tooltip("Tinggi lengkung minimum / maksimum (world unit).")]
        public float minArcHeight = 1.2f;
        public float maxArcHeight = 3.4f;

        [Tooltip("Jarak lempar yang dianggap 'jauh' untuk memilih tinggi lengkung.")]
        public float maxArcDistance = 10f;

        [Tooltip("Jeda antar lemparan (detik).")]
        public float throwCooldown = 0.3f;

        [Tooltip("Sorting order botol saat terbang (harus di atas foreground balkon = 500).")]
        public int potionSortingOrder = 600;

        [Header("Shadow Sorting")]
        public int shadowSortingBias = -1;
        [Tooltip("Bayangan tidak pernah masuk di belakang background arena.")]
        public int minShadowSortingOrder = -90;

        [Header("Impact")]
        [Tooltip("Urutan frame sprite animasi splash saat botol pecah (diputar sepanjang splashDuration).")]
        [SerializeField] Sprite[] splashFrames;
        [Tooltip("Sprite splash statis fallback jika splashFrames kosong.")]
        public Sprite splashSprite;
        public float impactRadius = 1.7f;
        public float impactDamage = 34f;

        [Tooltip("Layer musuh. 0 = tidak menerapkan damage (hanya efek visual).")]
        public LayerMask enemyMask;

        public float splashDuration = 0.35f;
        public int splashSortingOffset = 40;

        [Header("Road Detection")]
        [Tooltip("PolygonCollider2D area jalan arena. Otomatis dicari jika kosong.")]
        public Collider2D roadCollider;

        [Tooltip("Layer collider jalan (WalkableRoad).")]
        public LayerMask walkableRoadMask;

        [Tooltip("Abaikan klik saat kursor di atas UI (EventSystem).")]
        public bool blockThrowOverUI = true;

        [Tooltip("Pastikan Physics2D tetap mendeteksi trigger (collider jalan dibuat sebagai trigger).")]
        public bool forceQueriesHitTriggers = true;

        // ------------------------------------------------------------------
        // Runtime
        // ------------------------------------------------------------------

        class Projectile
        {
            public GameObject Potion;
            public GameObject Shadow;
            public SpriteRenderer PotionRenderer;
            public SpriteRenderer ShadowRenderer;
            public Vector2 Start;
            public Vector2 End;
            public float Age;
            public float Duration;
            public float ArcHeight;
            public float PotionBaseScale;
            public float ShadowBaseScale;

            // Data ramuan yang sedang terbang (disalin saat lempar).
            public MixedPotion PotionData;
        }

        class Splash
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public Sprite[] Frames;
            public float Age;
            public float Duration;
            public float StartScale;
            public float EndScale;
            public Color Color;
        }

        readonly List<Projectile> _projectiles = new List<Projectile>(8);
        readonly List<Splash> _splashes = new List<Splash>(8);

        Camera _camera;
        Arena25DCameraRig _cameraRig;
        Transform _projectileContainer;
        CuriesCrucible.Gameplay.GameplayUIBridge _uiBridge;
        float _nextThrowTime;
        float _pulsePhase;
        Vector2 _aimPoint;
        bool _aimValid;
        bool _inputBlocked;
        int _lastViewportWidth = -1;
        int _lastViewportHeight = -1;

        public void SetInputBlocked(bool blocked)
        {
            _inputBlocked = blocked;
            if (blocked)
            {
                _aimValid = false;
                if (reticle != null)
                    reticle.enabled = false;
            }
        }

        /// <summary>Titik AoE terakhir yang valid (world XY).</summary>
        public Vector2 CurrentAimPoint { get { return _aimPoint; } }

        /// <summary>Apakah kursor sekarang berada di atas jalan yang walkable.</summary>
        public bool IsAimValid { get { return _aimValid; } }

        /// <summary>Terpanggil setiap kali botol pecah di tanah.</summary>
        public event Action<Vector2> OnImpact;

        // ------------------------------------------------------------------
        // Unity lifecycle
        // ------------------------------------------------------------------

        void Awake()
        {
            _camera = arenaCamera != null ? arenaCamera : Camera.main;

            if (wizard == null)
                wizard = GameObject.Find("Wizard");

            if (roadCollider == null)
            {
                GameObject roadGo = GameObject.Find("Road_Clickable_Area");
                if (roadGo != null)
                    roadCollider = roadGo.GetComponent<Collider2D>();
            }

            if (forceQueriesHitTriggers)
                Physics2D.queriesHitTriggers = true;

            HideMariePlaceholder();
        }

        void Start()
        {
            HideMariePlaceholder();
        }

        public void HideMariePlaceholder()
        {
            if (marie != null)
            {
                if (marie.spriteRenderer != null)
                {
                    marie.spriteRenderer.enabled = false;
                    Color c = marie.spriteRenderer.color;
                    c.a = 0f;
                    marie.spriteRenderer.color = c;
                }

                SpriteRenderer[] childRenderers = marie.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < childRenderers.Length; i++)
                {
                    if (childRenderers[i] != null)
                    {
                        childRenderers[i].enabled = false;
                        Color c = childRenderers[i].color;
                        c.a = 0f;
                        childRenderers[i].color = c;
                    }
                }

                marie.gameObject.SetActive(false);
            }

            string[] candidateNames = new string[]
            {
                "marieRenderer",
                "mariePlaceholder",
                "MarieCurie_Placeholder",
                "Marie_Placeholder",
                "MariePlaceholder",
                "MarieCurie",
                "Marie_Curie",
                "Placeholder_Marie",
                "Marie"
            };

            for (int i = 0; i < candidateNames.Length; i++)
            {
                GameObject obj = GameObject.Find(candidateNames[i]);
                if (obj != null && (wizard == null || (obj != wizard && !obj.transform.IsChildOf(wizard.transform))))
                {
                    var r = obj.GetComponent<Renderer>();
                    if (r != null) r.enabled = false;
                    obj.SetActive(false);
                }
            }

            GameObject arena = GameObject.Find("Arena_25D");
            if (arena != null)
            {
                Transform[] transforms = arena.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    Transform t = transforms[i];
                    if (t == null) continue;
                    if (wizard != null && (t.gameObject == wizard || t.IsChildOf(wizard.transform)))
                        continue;

                    string lower = t.name.ToLowerInvariant();
                    if (lower.Contains("marie") || lower.Contains("placeholder"))
                    {
                        var r = t.GetComponent<Renderer>();
                        if (r != null) r.enabled = false;
                        t.gameObject.SetActive(false);
                    }
                }
            }
        }

        void Update()
        {
            if (_camera == null)
                _camera = arenaCamera != null ? arenaCamera : Camera.main;

            _pulsePhase += reticlePulseSpeed * Time.deltaTime;

            UpdateAim();
            UpdateProjectiles();
            UpdateSplashes();
        }

        // ------------------------------------------------------------------
        // Aiming
        // ------------------------------------------------------------------

        bool CheckPointerOverInteractiveUI()
        {
            // 1. Panel gameplay interaktif yang aktif (Craft_panel, Hotbar, Bottom_panel, Top_panel, Pause, Options)
            if (CuriesCrucible.Gameplay.GameplayUIBridge.IsPointerOverInteractiveUI())
                return true;

            // 1b. Sedang drag & drop ramuan dari Hotbar
            if (CuriesCrucible.UI.HotbarSlotDraggable.IsDragging)
                return true;

            // 2. Spotlight zombie kartu aktif
            if (CuriesCrucible.Gameplay.ZombieIntroSpotlight.IsSpotlightActive)
                return true;

            // 3. Blokir jika pointer (mouse atau touch) berada di atas elemen UI EventSystem
            if (EventSystem.current != null)
            {
                if (EventSystem.current.IsPointerOverGameObject())
                    return true;

                for (int i = 0; i < Input.touchCount; i++)
                {
                    if (EventSystem.current.IsPointerOverGameObject(Input.GetTouch(i).fingerId))
                        return true;
                }

                PointerEventData ped = new PointerEventData(EventSystem.current)
                {
                    position = Input.mousePosition
                };
                List<RaycastResult> hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, hits);
                for (int i = 0; i < hits.Count; i++)
                {
                    GameObject go = hits[i].gameObject;
                    if (go == null) continue;

                    string n = go.name;
                    if (n.Contains("Dimmer") || n.Contains("Background") || n.Contains("Canvas") || n.Contains("Overlay") || n.Contains("Cutout"))
                        continue;

                    // Jika objek atau parent-nya adalah komponen Selectable (Button, Slider, Toggle, etc.)
                    if (go.GetComponentInParent<Selectable>() != null)
                        return true;
                }
            }

            return false;
        }

        void UpdateAim()
        {
            bool towerDead = CuriesCrucible.Gameplay.TowerHealthManager.Instance != null
                && CuriesCrucible.Gameplay.TowerHealthManager.Instance.IsGameOver;

            if (_inputBlocked || towerDead || Time.timeScale <= 0f || CuriesCrucible.Gameplay.ZombieIntroSpotlight.IsSpotlightActive)
            {
                _aimValid = false;
                if (reticle != null)
                    reticle.enabled = false;
                return;
            }

            if (_camera == null)
                _camera = arenaCamera != null ? arenaCamera : Camera.main;

            if (_camera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                _aimValid = false;
                if (reticle != null)
                    reticle.enabled = false;
                return;
            }

            // Sinkronisasi framing kamera seketika pada frame transisi Fullscreen / resize browser
            // sebelum konversi ScreenToWorldPoint agar koordinat lemparan tidak meleset 1 frame pun.
            if (Screen.width != _lastViewportWidth || Screen.height != _lastViewportHeight)
            {
                _lastViewportWidth = Screen.width;
                _lastViewportHeight = Screen.height;
                if (_cameraRig == null)
                    _cameraRig = _camera.GetComponent<Arena25DCameraRig>();
                if (_cameraRig != null)
                    _cameraRig.ForceRefreshFraming();
            }

            // Pastikan roadCollider terisi
            if (roadCollider == null)
            {
                GameObject roadGo = GameObject.Find("Road_Clickable_Area");
                if (roadGo != null)
                    roadCollider = roadGo.GetComponent<Collider2D>();
            }

            // Konversi posisi mouse ke koordinat dunia dengan validasi batas viewport (aman saat transisi fullscreen)
            Vector3 screenPos = Input.mousePosition;
            if (float.IsNaN(screenPos.x) || float.IsNaN(screenPos.y) ||
                float.IsInfinity(screenPos.x) || float.IsInfinity(screenPos.y) ||
                screenPos.x < 0f || screenPos.x > Screen.width ||
                screenPos.y < 0f || screenPos.y > Screen.height)
            {
                _aimValid = false;
                if (reticle != null)
                    reticle.enabled = false;
                return;
            }

            screenPos.z = Mathf.Abs(_camera.transform.position.z);
            Vector2 worldPoint = _camera.ScreenToWorldPoint(screenPos);
            Vector2 hitPoint = worldPoint;

            // Cek apakah pointer berada di atas UI interaktif
            bool overUi = blockThrowOverUI && CheckPointerOverInteractiveUI();

            // Proteksi lemparan: abaikan aiming jika kursor sedang mengarah ke gelembung panen pipa menara
            bool overBubble = CuriesCrucible.Gameplay.TowerPipeHarvester.IsPointerOverBubble();

            bool onRoad = false;

            // Deteksi jalanan: utamakan OverlapPoint langsung pada PolygonCollider2D jalan
            if (roadCollider != null && roadCollider.enabled && roadCollider.gameObject.activeInHierarchy)
            {
                if (roadCollider.OverlapPoint(worldPoint))
                {
                    onRoad = true;
                    hitPoint = worldPoint;
                }
                else
                {
                    // Fallback toleransi radius kecil 0.15f agar lekukan sempit di tengah jalur (L6–R6) tidak pernah bolong
                    int mask = walkableRoadMask.value != 0 ? (int)walkableRoadMask : (1 << roadCollider.gameObject.layer);
                    Collider2D hit = Physics2D.OverlapCircle(worldPoint, 0.15f, mask);
                    if (hit != null && hit == roadCollider)
                    {
                        onRoad = true;
                        hitPoint = roadCollider.ClosestPoint(worldPoint);
                    }
                }
            }

            // Fallback sekunder jika roadCollider belum terpasang tapi LayerMask tersedia
            if (!onRoad && walkableRoadMask.value != 0)
            {
                Collider2D col = Physics2D.OverlapPoint(worldPoint, walkableRoadMask);
                if (col != null)
                {
                    onRoad = true;
                    hitPoint = worldPoint;
                }
                else
                {
                    col = Physics2D.OverlapCircle(worldPoint, 0.15f, walkableRoadMask);
                    if (col != null)
                    {
                        onRoad = true;
                        hitPoint = col.ClosestPoint(worldPoint);
                    }
                }
            }

            _aimValid = onRoad && !overUi && !overBubble;
            _aimPoint = onRoad ? hitPoint : worldPoint;

            if (reticle != null)
            {
                reticle.enabled = _aimValid;

                if (_aimValid)
                    UpdateReticle(_aimPoint);
            }

            if (_aimValid && Input.GetMouseButtonDown(0) && Time.time >= _nextThrowTime)
                ThrowPotion(_aimPoint);
        }

        void UpdateReticle(Vector2 point)
        {
            float perspective = Arena25DMath.PerspectiveScale(
                point.y, perspectiveBottomY, perspectiveTopY, nearScale, farScale);

            float pulse = 1f + Mathf.Sin(_pulsePhase) * reticlePulseAmplitude;

            // Radius reticle mengikuti AoE ramuan yang sedang dipilih (kalau ada alchemy).
            float radius = reticleRadius;
            MixedPotion selected = alchemy != null ? alchemy.SelectedPotion : null;

            if (selected != null && selected.radius > 0f)
                radius = selected.radius;

            reticle.transform.position = new Vector3(point.x, point.y, 0f);
            reticle.transform.localScale = Arena25DMath.ScaleForSpriteRadius(
                reticle.sprite, radius, perspective * pulse, reticlePerspectiveSquash);

            reticle.color = reticleValidColor;
            reticle.sortingOrder = Arena25DMath.GroundSortingOrder(point.y, reticleSortingBias, -90);
        }

        // ------------------------------------------------------------------
        // Throwing
        // ------------------------------------------------------------------

        void ThrowPotion(Vector2 target)
        {
            MixedPotion potion = null;

            if (alchemy != null)
            {
                // Kurangi stok ramuan. Kalau tas kosong, lemparan dibatalkan.
                if (!alchemy.TryConsumeSelected(out potion))
                    return;
            }
            else
            {
                potion = CreateFallbackPotion();
            }

            _nextThrowTime = Time.time + Mathf.Max(0f, throwCooldown);

            Vector3 originWorld = throwOrigin != null ? throwOrigin.position : (wizard != null ? wizard.transform.position + Vector3.up * 0.5f : new Vector3(0f, 1.5f, 0f));
            Vector2 start = new Vector2(originWorld.x, originWorld.y);

            float distance = Vector2.Distance(start, target);
            float arc = Mathf.Lerp(minArcHeight, maxArcHeight,
                Mathf.Clamp01(distance / Mathf.Max(0.001f, maxArcDistance)));

            Transform container = GetProjectileRoot();

            var projectile = new Projectile
            {
                Start = start,
                End = target,
                Duration = Mathf.Max(0.05f, flightTime),
                ArcHeight = arc,
                PotionData = potion
            };

            // --- Botol (melengkung di udara) ---
            var potionGo = new GameObject("Potion_Projectile");
            potionGo.transform.SetParent(container, false);
            potionGo.transform.position = new Vector3(start.x, start.y, 0f);

            Sprite activePotionSprite = ResolvePotionSprite(potion);

            var potionRenderer = potionGo.AddComponent<SpriteRenderer>();
            potionRenderer.sprite = activePotionSprite;
            potionRenderer.sortingOrder = potionSortingOrder;
            potionRenderer.color = Color.white;

            projectile.Potion = potionGo;
            projectile.PotionRenderer = potionRenderer;

            float potionSpriteSize = activePotionSprite != null ? Mathf.Max(0.0001f, activePotionSprite.bounds.size.x) : 1f;
            projectile.PotionBaseScale = (potionRadius * 2f) / potionSpriteSize;

            // --- Bayangan (lurus di tanah) ---
            var shadowGo = new GameObject("Potion_Shadow");
            shadowGo.transform.SetParent(container, false);
            shadowGo.transform.position = new Vector3(start.x, start.y, 0f);

            var shadowRenderer = shadowGo.AddComponent<SpriteRenderer>();
            shadowRenderer.sprite = shadowSprite;
            shadowRenderer.color = Color.white;

            projectile.Shadow = shadowGo;
            projectile.ShadowRenderer = shadowRenderer;

            float shadowSpriteSize = shadowSprite != null ? Mathf.Max(0.0001f, shadowSprite.bounds.size.x) : 1f;
            projectile.ShadowBaseScale = (shadowRadius * 2f) / shadowSpriteSize;

            _projectiles.Add(projectile);

            PoseProjectile(projectile, 0f);

            // Arahkan Wizard dan putar animasi lempar Attack
            if (wizard == null)
                wizard = GameObject.Find("Wizard");

            if (wizard != null)
            {
                Vector3 ws = wizard.transform.localScale;
                ws.x = (target.x < wizard.transform.position.x) ? -Mathf.Abs(ws.x) : Mathf.Abs(ws.x);
                wizard.transform.localScale = ws;

                Animator wizardAnim = wizard.GetComponent<Animator>() ?? wizard.GetComponentInChildren<Animator>();
                if (wizardAnim != null)
                {
                    wizardAnim.Play("Attack", 0, 0f);
                }
            }

            // Mainkan SFX lempar ramuan
            GameAudioManager.Instance?.PlayThrowSFX();
        }

        Sprite ResolvePotionSprite(MixedPotion potion)
        {
            if (potion != null)
            {
                int index = (int)potion.type;

                if (potionSprites != null && index >= 0 && index < potionSprites.Length && potionSprites[index] != null)
                    return potionSprites[index];

                if (_uiBridge == null)
                    _uiBridge = CuriesCrucible.Gameplay.GameplayUIBridge.Instance ?? FindObjectOfType<CuriesCrucible.Gameplay.GameplayUIBridge>();

                if (_uiBridge != null)
                {
                    Sprite uiSprite = _uiBridge.SafeCompoundSprite(index);
                    if (uiSprite != null)
                        return uiSprite;
                }
            }

            return potionSprite;
        }

        MixedPotion CreateFallbackPotion()
        {
            return new MixedPotion
            {
                type = PotionType.GelSabunBeku,
                displayName = AlchemyDatabase.PotionName(PotionType.GelSabunBeku),
                color = new Color(0.6f, 0.9f, 1f),
                damage = impactDamage,
                radius = impactRadius
            };
        }

        void UpdateProjectiles()
        {
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                Projectile projectile = _projectiles[i];

                if (projectile.Potion == null || projectile.Shadow == null)
                {
                    _projectiles.RemoveAt(i);
                    continue;
                }

                projectile.Age += Time.deltaTime;
                float t = Mathf.Clamp01(projectile.Age / projectile.Duration);

                PoseProjectile(projectile, t);

                if (t >= 1f)
                {
                    Impact(projectile);
                    Destroy(projectile.Potion);
                    Destroy(projectile.Shadow);
                    _projectiles.RemoveAt(i);
                }
            }
        }

        void PoseProjectile(Projectile projectile, float t)
        {
            // Posisi tanah bergerak lurus dari throw origin ke target.
            Vector2 ground = Vector2.Lerp(projectile.Start, projectile.End, t);

            // Lifting parabola: 4h*t*(1-t) -> 0 di ujung, h di tengah.
            float arc = 4f * projectile.ArcHeight * t * (1f - t);

            float perspective = Arena25DMath.PerspectiveScale(
                ground.y, perspectiveBottomY, perspectiveTopY, nearScale, farScale);

            // --- Botol ---
            projectile.Potion.transform.position = new Vector3(ground.x, ground.y + arc, 0f);
            projectile.Potion.transform.localScale = Vector3.one * (projectile.PotionBaseScale * perspective);
            projectile.Potion.transform.localRotation = Quaternion.Euler(0f, 0f, t * 360f);
            projectile.PotionRenderer.sortingOrder = potionSortingOrder;

            // --- Bayangan ---
            float heightRatio = projectile.ArcHeight > 0.001f ? Mathf.Clamp01(arc / projectile.ArcHeight) : 0f;
            float shadowScale = projectile.ShadowBaseScale * perspective * Mathf.Lerp(1f, 0.55f, heightRatio);

            projectile.Shadow.transform.position = new Vector3(ground.x, ground.y, 0f);
            projectile.Shadow.transform.localScale = new Vector3(shadowScale, shadowScale * Arena25DMath.DefaultPerspectiveSquash, 1f);

            Color shadowColor = projectile.ShadowRenderer.color;
            shadowColor.a = Mathf.Lerp(0.55f, 0.22f, heightRatio);
            projectile.ShadowRenderer.color = shadowColor;

            projectile.ShadowRenderer.sortingOrder = Arena25DMath.GroundSortingOrder(
                ground.y, shadowSortingBias, minShadowSortingOrder);
        }

        // ------------------------------------------------------------------
        // Impact
        // ------------------------------------------------------------------

        void Impact(Projectile projectile)
        {
            Vector2 point = projectile.End;
            MixedPotion potion = projectile.PotionData;

            float radius = potion != null ? potion.radius : impactRadius;
            float damage = potion != null ? potion.damage : impactDamage;

            if (damage > 0f)
            {
                int mask = enemyMask.value != 0
                    ? enemyMask.value
                    : Physics2D.DefaultRaycastLayers;

                Collider2D[] hits = Physics2D.OverlapCircleAll(point, radius, mask);

                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i] == null)
                        continue;

                    IArenaPotionTarget target = hits[i].GetComponentInParent<IArenaPotionTarget>();
                    if (target != null)
                        target.ApplyPotionHit(point, potion, gameObject);
                }
            }

            Color splashColor = potion != null
                ? potion.color
                : new Color(1f, 0.85f, 0.85f, 0.9f);

            SpawnSplash(point, radius, splashColor);

            // Mainkan SFX pecahan botol ramuan saat mengenai tanah/target
            GameAudioManager.Instance?.PlayGlassBreakSFX();

            if (OnImpact != null)
                OnImpact(point);
        }

        void SpawnSplash(Vector2 point, float radius, Color color)
        {
            Sprite[] activeFrames = ResolveValidSplashFrames(out Sprite firstFrame);
            Sprite sprite = firstFrame != null
                ? firstFrame
                : (splashSprite != null ? splashSprite : (reticle != null ? reticle.sprite : null));

            if (sprite == null)
                return;

            var splashGo = new GameObject("Potion_Splash");
            splashGo.transform.SetParent(GetProjectileRoot(), false);
            splashGo.transform.position = new Vector3(point.x, point.y, 0f);

            var renderer = splashGo.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = Arena25DMath.GroundSortingOrder(point.y, splashSortingOffset, -90);

            float perspective = Arena25DMath.PerspectiveScale(
                point.y, perspectiveBottomY, perspectiveTopY, nearScale, farScale);

            float spriteSize = Mathf.Max(0.0001f, sprite.bounds.size.x);
            float fullScale = (radius * 2f / spriteSize) * perspective;

            _splashes.Add(new Splash
            {
                Root = splashGo,
                Renderer = renderer,
                Frames = activeFrames,
                Duration = Mathf.Max(0.05f, splashDuration),
                StartScale = fullScale * 0.35f,
                EndScale = fullScale * 1.1f,
                Color = color
            });
        }

        Sprite[] ResolveValidSplashFrames(out Sprite firstFrame)
        {
            firstFrame = null;
            if (splashFrames == null || splashFrames.Length == 0)
                return null;

            for (int i = 0; i < splashFrames.Length; i++)
            {
                if (splashFrames[i] != null)
                {
                    firstFrame = splashFrames[i];
                    return splashFrames;
                }
            }

            return null;
        }

        void UpdateSplashes()
        {
            for (int i = _splashes.Count - 1; i >= 0; i--)
            {
                Splash splash = _splashes[i];

                if (splash.Root == null)
                {
                    _splashes.RemoveAt(i);
                    continue;
                }

                splash.Age += Time.deltaTime;
                float t = Mathf.Clamp01(splash.Age / splash.Duration);

                if (splash.Frames != null && splash.Frames.Length > 0)
                {
                    int frameIndex = Mathf.Clamp(
                        Mathf.FloorToInt(t * splash.Frames.Length),
                        0,
                        splash.Frames.Length - 1);

                    Sprite targetFrame = splash.Frames[frameIndex];
                    if (targetFrame != null && splash.Renderer.sprite != targetFrame)
                        splash.Renderer.sprite = targetFrame;
                }

                float scale = Mathf.Lerp(splash.StartScale, splash.EndScale, t);
                splash.Root.transform.localScale = new Vector3(scale, scale * Arena25DMath.DefaultPerspectiveSquash, 1f);

                Color color = splash.Color;
                color.a = Mathf.Lerp(splash.Color.a, 0f, t);
                splash.Renderer.color = color;

                if (t >= 1f)
                {
                    Destroy(splash.Root);
                    _splashes.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        Transform GetProjectileRoot()
        {
            if (_projectileContainer != null)
                return _projectileContainer;

            _projectileContainer = projectileRoot;

            if (_projectileContainer == null)
            {
                GameObject existing = GameObject.Find("Projectiles");
                _projectileContainer = existing != null
                    ? existing.transform
                    : new GameObject("Projectiles").transform;
            }

            return _projectileContainer;
        }

        void OnDrawGizmosSelected()
        {
            if (throwOrigin == null)
                return;

            Gizmos.color = new Color(1f, 0.1f, 0.9f, 1f);
            Gizmos.DrawWireSphere(throwOrigin.position, 0.18f);
            Gizmos.DrawLine(throwOrigin.position, new Vector3(_aimPoint.x, _aimPoint.y, 0f));
        }
    }
}