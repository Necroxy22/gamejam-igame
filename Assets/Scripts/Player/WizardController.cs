using UnityEngine;

namespace CuriesCrucible.Player
{
    /// <summary>
    /// Penggerak karakter Wizard (penyihir di balkon menara).
    ///   - Bergerak ke kiri (A / LeftArrow) dan kanan (D / RightArrow) di sepanjang balkon.
    ///   - Mendukung Input.GetAxisRaw("Horizontal") dan Input.GetKey langsung (kompatibel WebGL / New Input System).
    ///   - Menggunakan Time.unscaledDeltaTime agar tetap mulus saat tutorial aktif.
    ///   - Membalik arah hadap sprite (flip localScale.x) serta mengatur animasi Run/Idle.
    /// </summary>
    [DisallowMultipleComponent]
    public class WizardController : MonoBehaviour
    {
        [Header("Balkon")]
        [Tooltip("Opsional: BoxCollider2D (Is Trigger) sebagai batas area gerak kiri-kanan di balkon. Jika diisi, minX/maxX diabaikan.")]
        public BoxCollider2D balconyBounds;

        [Tooltip("Batas kiri relatif terhadap posisi awal Wizard (fallback jika balconyBounds kosong).")]
        public float minX = -1.25f;

        [Tooltip("Batas kanan relatif terhadap posisi awal Wizard (fallback jika balconyBounds kosong).")]
        public float maxX = 1.25f;

        [Tooltip("Kecepatan gerak Wizard (world unit per detik).")]
        public float moveSpeed = 2.5f;

        [Tooltip("Jika false, input keyboard dinonaktifkan (dipakai saat cutscene awal tutorial).")]
        public bool enableInput = true;

        [Header("Referensi")]
        public Animator wizardAnimator;

        [Tooltip("Titik lempar ramuan (opsional, mengikuti posisi tangan Wizard).")]
        public Transform throwOrigin;
        public float handReach = 0.52f;
        public float handHeight = 1.48f;

        float _centerX;
        Vector3 _baseScale;
        bool _hasAnimatorParams;
        bool _facingRight = true;

        void Awake()
        {
            _centerX = transform.position.x;
            _baseScale = transform.localScale;
            if (Mathf.Abs(_baseScale.x) < 0.0001f) _baseScale.x = 1f;
            _facingRight = _baseScale.x >= 0f;

            if (balconyBounds != null)
                balconyBounds.isTrigger = true;

            if (wizardAnimator == null)
                wizardAnimator = GetComponent<Animator>();

            if (throwOrigin == null)
            {
                Transform originT = transform.Find("MarieCurie_ThrowOrigin");
                if (originT != null) throwOrigin = originT;
            }

            if (wizardAnimator != null)
            {
                // Cek parameter standar Animator Controller Wizard (Run / LookUp / Jump)
                bool hasRun = false;
                bool hasLookUp = false;
                bool hasJump = false;
                for (int i = 0; i < wizardAnimator.parameterCount; i++)
                {
                    string pName = wizardAnimator.GetParameter(i).name;
                    if (pName == "isRun") hasRun = true;
                    else if (pName == "isLookUp") hasLookUp = true;
                    else if (pName == "isJump") hasJump = true;
                }
                _hasAnimatorParams = hasRun || hasLookUp || hasJump;
                if (hasRun) wizardAnimator.SetBool("isRun", false);
                if (hasLookUp) wizardAnimator.SetBool("isLookUp", false);
                if (hasJump) wizardAnimator.SetBool("isJump", false);
            }
        }

        void Update()
        {
            if (!Application.isPlaying || Time.timeScale <= 0f)
                return;

            if (!enableInput)
            {
                SetRunningAnimation(false);
                return;
            }

            float input = ReadHorizontalInput();
            if (Mathf.Abs(input) > 0.01f)
            {
                float dt = Time.unscaledDeltaTime;
                Vector3 pos = transform.position;
                GetHorizontalBounds(out float leftLimit, out float rightLimit);
                pos.x = Mathf.Clamp(pos.x + input * moveSpeed * dt, leftLimit, rightLimit);
                transform.position = pos;

                _facingRight = input > 0f;
                ApplyFacing();
                SetRunningAnimation(true);
                UpdateThrowOrigin();
            }
            else
            {
                SetRunningAnimation(false);
            }
        }

        void GetHorizontalBounds(out float leftLimit, out float rightLimit)
        {
            if (balconyBounds != null)
            {
                Bounds b = balconyBounds.bounds;
                leftLimit = b.min.x;
                rightLimit = b.max.x;
                return;
            }

            leftLimit = _centerX + minX;
            rightLimit = _centerX + maxX;
        }

        float ReadHorizontalInput()
        {
            float axis = 0f;
            try
            {
                axis = Input.GetAxisRaw("Horizontal");
            }
            catch
            {
                axis = 0f;
            }

            bool leftKey = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool rightKey = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);

            if (leftKey && !rightKey) return -1f;
            if (rightKey && !leftKey) return 1f;
            if (!leftKey && !rightKey) return Mathf.Clamp(axis, -1f, 1f);
            return 0f;
        }

        void ApplyFacing()
        {
            float absScaleX = Mathf.Abs(transform.localScale.x);
            float targetX = _facingRight ? absScaleX : -absScaleX;
            Vector3 s = transform.localScale;
            if (Mathf.Abs(s.x - targetX) > 0.0001f)
            {
                s.x = targetX;
                transform.localScale = s;
            }
        }

        void SetRunningAnimation(bool isRunning)
        {
            if (wizardAnimator == null || !_hasAnimatorParams) return;

            for (int i = 0; i < wizardAnimator.parameterCount; i++)
            {
                string pName = wizardAnimator.GetParameter(i).name;
                if (pName == "isRun")
                    wizardAnimator.SetBool("isRun", isRunning);
                else if (isRunning && (pName == "isLookUp" || pName == "isJump"))
                    wizardAnimator.SetBool(pName, false);
            }
        }

        void UpdateThrowOrigin()
        {
            if (throwOrigin == null || throwOrigin.parent == transform)
                return;

            float direction = _facingRight ? 1f : -1f;
            throwOrigin.position = transform.position + new Vector3(handReach * direction, handHeight, 0f);
        }

        public void SetFacingRight(bool right)
        {
            _facingRight = right;
            ApplyFacing();
            UpdateThrowOrigin();
        }

        public void ResetToCenter()
        {
            Vector3 pos = transform.position;
            pos.x = _centerX;
            transform.position = pos;
            _facingRight = _baseScale.x >= 0f;
            ApplyFacing();
            SetRunningAnimation(false);
            UpdateThrowOrigin();
        }
    }
}