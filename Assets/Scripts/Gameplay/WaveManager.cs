using System;
using System.Collections.Generic;
using CuriesCrucible.Alchemy;
using CuriesCrucible.Arena25D;
using CuriesCrucible.Audio;
using UnityEngine;

namespace CuriesCrucible.Gameplay
{
    /// <summary>Satu jenis zombie dalam sebuah wave.</summary>
    [Serializable]
    public class WaveSpawnEntry
    {
        public ZombieChemicalEntity prefab;

        [Min(1)] public int count = 5;

        [Tooltip("Tidak lagi dipakai untuk timing: jarak spawn diatur terpusat oleh WaveManager (merata sepanjang durasi lagu, 4-6 detik).")]
        [Min(0f)] public float interval = 5.0f;

        [Tooltip("Gantian jalur kiri/kanan tiap spawn.")]
        public bool alternatePaths = true;

        [Tooltip("Spawn pertama mulai dari kiri (kalau alternatePaths aktif).")]
        public bool startFromLeft = true;
    }

    /// <summary>Definisi satu wave.</summary>
    [Serializable]
    public class WaveDefinition
    {
        public string waveName = "Wave";

        [TextArea(1, 3)]
        public string subtitle = "";

        public WaveSpawnEntry[] entries = new WaveSpawnEntry[0];

        [Header("Hadiah")]
        [Min(0)] public int bonusPotions = 0;
        [Min(0)] public int bonusIngredients = 0;

        [Header("Drop bahan per zombie")]
        [Min(1)] public int dropMultiplier = 1;

        [Header("Mutasi (chance 0..1)")]
        [Range(0f, 1f)] public float mutationChance = 0f;
        public bool mutateEnlarge = false;
        public bool mutateSpeedUp = false;
        public bool mutateHarden = false;
        public bool mutateAoEBuff = false;

        [Header("Info")]
        public bool isBossWave = false;
    }

    /// <summary>
    /// Wave spawner: Tutorial -> Easy -> Normal -> Hard -> Boss.
    ///
    /// Pacing dirancang agar sinkron dengan BGM (satu lagu = satu wave):
    /// - Durasi wave = panjang clip BGM wave yang aktif (fallback 80 detik / 1:20 bila clip jauh lebih pendek/panjang).
    /// - Total zombie disebar MERATA sepanjang durasi wave (timeline ternormalisasi), satu zombie per waktu.
    /// - Jarak antar spawn selalu >= <see cref="minSpawnInterval"/> (4.0s) dan tidak pernah melebihi jeda napas maksimal.
    /// - Jarak bertahap mengecil dari wave awal ke wave akhir (Wave 1 ~6s, wave akhir ~3.5-4s).
    /// - Bila batas zombie hidup tercapai, jadwal spawn digeser (bukan di-burst) agar tidak pernah spawn bersamaan.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaveManager : MonoBehaviour
    {
        public static WaveManager Instance { get; private set; }

        /// <summary>Durasi patokan satu wave (detik): 40 detik.</summary>
        public const float ReferenceWaveDuration = 40f;

        /// <summary>Jarak waktu minimum absolut antar-spawn (detik).</summary>
        public const float MinSpawnIntervalFloor = 3.5f;

        [Header("Referensi")]
        public TowerHealthManager tower;
        public AlchemyManager alchemy;

        [Tooltip("Root waypoint kiri (Left_Path_Waypoints).")]
        public Transform leftPath;

        [Tooltip("Root waypoint kanan (Right_Path_Waypoints).")]
        public Transform rightPath;

        [Header("Daftar Wave")]
        public List<WaveDefinition> waves = new List<WaveDefinition>();

        /// <summary>Terpanggil setiap kali zombie baru berhasil di-spawn.</summary>
        public static event Action<ZombieChemicalEntity> OnZombieSpawned;

        /// <summary>Terpanggil sekali saat wave terakhir (termasuk Boss) selesai dan semua musuh habis.</summary>
        public event Action OnAllWavesCompleted;

        [Header("Jadwal")]
        public bool autoStart = true;
        [Tooltip("Waktu tunggu awal sebelum wave pertama dimulai (detik).")]
        public float initialDelay = 8f;
        [Tooltip("Jeda tenang antar-wave setelah semua zombie di wave sebelumnya dikalahkan (detik, default 4.5f, rentang disarankan 4-5 detik).")]
        public float betweenWaveDelay = 4.5f;

        [Header("Durasi Wave")]
        [Tooltip("Jika true, durasi wave mengikuti panjang clip BGM. Default false agar tiap wave konsisten 40 detik.")]
        public bool syncWaveDurationWithMusic = false;
        [Tooltip("Durasi tiap wave (detik, default 40f).")]
        [Min(20f)] public float fallbackWaveDuration = ReferenceWaveDuration;
        [Tooltip("Batas toleransi rasio minimum jika syncWaveDurationWithMusic diaktifkan.")]
        [Min(0.1f)] public float minClipDurationRatio = 0.55f;
        [Tooltip("Batas toleransi rasio maksimum jika syncWaveDurationWithMusic diaktifkan.")]
        [Min(1f)] public float maxClipDurationRatio = 1.35f;

        [Header("Pacing Spawn (Anti-Spam)")]
        [Tooltip("Jarak waktu minimum antar-spawn pada Wave 1 (detik, default 5.5f, seimbang untuk 40 detik).")]
        [Min(MinSpawnIntervalFloor)] public float wave1SpawnInterval = 5.5f;
        [Tooltip("Jarak waktu minimum antar-spawn pada wave terakhir (detik, default 4.0f; tidak boleh di bawah 3.5s).")]
        [Min(MinSpawnIntervalFloor)] public float finalWaveSpawnInterval = 4.0f;
        [Tooltip("Jarak antar-spawn tidak pernah melebihi nilai ini (detik, default 12f). Menjaga ritme tetap hidup bila jumlah zombie wave sedikit.")]
        [Min(1f)] public float maxSpawnInterval = 12f;
        [Tooltip("Jarak minimum antar-spawn yang tidak boleh dilanggar pada kondisi apa pun (detik, default 4.0f).")]
        [Min(MinSpawnIntervalFloor)] public float minSpawnInterval = 4.0f;

        [Tooltip("Batas maksimal zombie yang boleh hidup bersamaan di arena (default 5). Jika tercapai, jadwal spawn digeser, bukan di-burst.")]
        public int maxAliveEnemies = 5;

        [Tooltip("Jeda tenang di awal wave sebelum zombie pertama muncul (detik, default 2.5f).")]
        [Min(0.5f)] public float firstSpawnDelay = 2.5f;

        [Header("Debug")]
        [Tooltip("Tampilkan jadwal spawn (interval & waktu) ke Console saat wave dimulai.")]
        public bool logSpawnSchedule = true;

        [Header("Tutorial Hook")]
        [Tooltip("Jika true, WaveManager menahan jalannya wave sampai tutorial selesai.")]
        public bool isPausedByTutorial = false;

        /// <summary>Lepaskan penahanan tutorial dan mulai wave pertama setelah jeda pembuka singkat.</summary>
        public void ResumeAfterTutorial()
        {
            isPausedByTutorial = false;
            ResetSpawningState();
            _nextWaveTimer = 0.5f;
            _waitingForNextWave = true;
        }

        // ------------------------------------------------------------------
        // Runtime state
        // ------------------------------------------------------------------

        class SpawnItem
        {
            public ZombieChemicalEntity prefab;
            public bool leftSide;
        }

        readonly List<SpawnItem> _queue = new List<SpawnItem>();
        readonly List<ZombieChemicalEntity> _activeZombies = new List<ZombieChemicalEntity>();

        /// <summary>Timeline spawn ternormalisasi (0..1) untuk wave aktif.</summary>
        readonly List<float> _scheduleNorm = new List<float>();

        /// <summary>Durasi wave aktif (detik).</summary>
        float _waveDuration = ReferenceWaveDuration;

        /// <summary>Waktu berjalan dalam wave aktif (hanya maju saat gameplay tidak dijeda).</summary>
        float _waveClock;

        /// <summary>Waktu wave aktif saat zombie terakhir muncul.</summary>
        float _lastSpawnClock;

        /// <summary>Offset penundaan akibat batas zombie hidup (anti-burst).</summary>
        float _scheduleDelay;

        int _spawnedThisWave;
        float _spawnTimer;
        float _nextWaveTimer;
        bool _waitingForNextWave;

        /// <summary>Index wave saat ini (-1 = belum mulai).</summary>
        public int CurrentWaveIndex { get; private set; } = -1;

        /// <summary>Jumlah zombie yang masih hidup di arena.</summary>
        public int AliveZombies
        {
            get
            {
                _activeZombies.RemoveAll(z => z == null || z.IsDead || !z.gameObject.activeInHierarchy);
                return _activeZombies.Count;
            }
        }

        public bool IsWaveActive { get; private set; }
        public bool IsWaitingForNextWave { get { return _waitingForNextWave; } }
        public bool IsGameComplete { get; private set; }
        public int TotalWaves { get { return waves != null ? waves.Count : 0; } }

        /// <summary>Durasi wave aktif (detik). Sebelum wave dimulai = durasi yang akan dipakai wave berikutnya.</summary>
        public float CurrentWaveDuration { get { return _waveDuration; } }

        /// <summary>Jumlah zombie yang sudah muncul di wave aktif.</summary>
        public int SpawnedThisWave { get { return _spawnedThisWave; } }

        /// <summary>Jumlah zombie yang masih menunggu jadwal spawn di wave aktif.</summary>
        public int PendingSpawns { get { return _queue.Count; } }

        public WaveDefinition CurrentWave
        {
            get
            {
                if (waves == null || CurrentWaveIndex < 0 || CurrentWaveIndex >= waves.Count)
                    return null;
                return waves[CurrentWaveIndex];
            }
        }

        // ------------------------------------------------------------------
        // Unity lifecycle
        // ------------------------------------------------------------------

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            ResolveReferences();
            SanitizeTuning();
        }

        void OnEnable()
        {
            ZombieChemicalEntity.OnZombieRemoved += HandleZombieRemoved;
            ResolveReferences();
            if (tower != null)
                tower.OnGameOver += HandleTowerGameOver;
        }

        void OnDisable()
        {
            ZombieChemicalEntity.OnZombieRemoved -= HandleZombieRemoved;
            if (tower != null)
                tower.OnGameOver -= HandleTowerGameOver;
            ResetSpawningState();
        }

        void HandleTowerGameOver()
        {
            ResetSpawningState();
            GameAudioManager.Instance?.LockAndFadeOutGameplayBGM(1.0f);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            ResetSpawningState();
        }

        public void ResetSpawningState()
        {
            _queue.Clear();
            _activeZombies.Clear();
            _scheduleNorm.Clear();
            _waveClock = 0f;
            _lastSpawnClock = 0f;
            _scheduleDelay = 0f;
            _spawnedThisWave = 0;
            _spawnTimer = 0f;
            _nextWaveTimer = 0f;
            _waitingForNextWave = false;
            IsWaveActive = false;
        }

        void Start()
        {
            ResolveReferences();
            SanitizeTuning();

            if (autoStart)
            {
                _nextWaveTimer = Mathf.Max(0.5f, initialDelay);
            }
        }

        void Update()
        {
            if (isPausedByTutorial)
                return;

            if (IsGameComplete)
                return;

            if (tower != null && tower.IsGameOver)
                return;

            if (Input.GetKeyDown(KeyCode.Space) && _waitingForNextWave)
            {
                _waitingForNextWave = false;
                _nextWaveTimer = 0f;
            }

            if (!IsWaveActive)
            {
                if (!autoStart && !_waitingForNextWave)
                    return;

                _nextWaveTimer -= Time.deltaTime;

                if (_nextWaveTimer <= 0f)
                    StartNextWave();

                return;
            }

            UpdateSpawning();

            if (_queue.Count == 0 && AliveZombies <= 0)
                CompleteWave();
        }

        void ResolveReferences()
        {
            if (tower == null)
                tower = TowerHealthManager.Instance;

            if (alchemy == null)
                alchemy = AlchemyManager.Instance;

            if (leftPath == null)
                leftPath = FindPathRoot("Left_Path_Waypoints");

            if (rightPath == null)
                rightPath = FindPathRoot("Right_Path_Waypoints");
        }

        Transform FindPathRoot(string name)
        {
            GameObject arena = GameObject.Find("Arena_25D");
            if (arena == null)
                return null;

            Transform found = arena.transform.Find(name);
            return found;
        }

        /// <summary>Kembalikan nilai tuning ke batas aman (anti-burst + futur-proof jika diubah dari Inspector).</summary>
        void SanitizeTuning()
        {
            minSpawnInterval = Mathf.Min(Mathf.Max(MinSpawnIntervalFloor, minSpawnInterval), maxSpawnInterval);
            wave1SpawnInterval = Mathf.Max(minSpawnInterval, wave1SpawnInterval);
            finalWaveSpawnInterval = Mathf.Max(minSpawnInterval, finalWaveSpawnInterval);
            wave1SpawnInterval = Mathf.Max(wave1SpawnInterval, finalWaveSpawnInterval);
            firstSpawnDelay = Mathf.Max(0.5f, firstSpawnDelay);
            fallbackWaveDuration = Mathf.Max(20f, fallbackWaveDuration);
            minClipDurationRatio = Mathf.Clamp(minClipDurationRatio, 0.1f, 1f);
            maxClipDurationRatio = Mathf.Max(1f, maxClipDurationRatio);
            betweenWaveDelay = Mathf.Clamp(betweenWaveDelay, 4f, 5f);
            maxAliveEnemies = Mathf.Max(1, maxAliveEnemies);
        }

        // ------------------------------------------------------------------
        // Wave control
        // ------------------------------------------------------------------

        public void StartNextWave()
        {
            ResolveReferences();
            SanitizeTuning();

            if (IsGameComplete || (tower != null && tower.IsGameOver))
                return;

            if (waves == null || waves.Count == 0)
            {
                Debug.LogWarning("[Wave] Tidak ada wave yang dikonfigurasi.");
                return;
            }

            if (CurrentWaveIndex >= waves.Count - 1)
            {
                IsGameComplete = true;
                Debug.Log("[Wave] SEMUA WAVE SELESAI!");
                return;
            }

            // Bersihkan timer dan antrean lama untuk mencegah double-spawning
            _queue.Clear();
            _scheduleNorm.Clear();

            CurrentWaveIndex++;

            WaveDefinition wave = waves[CurrentWaveIndex];

            IsWaveActive = true;
            _waitingForNextWave = false;
            _waveClock = 0f;
            _lastSpawnClock = 0f;
            _scheduleDelay = 0f;
            _spawnedThisWave = 0;

            Debug.Log("[Wave] " + wave.waveName + " dimulai" +
                      (string.IsNullOrEmpty(wave.subtitle) ? "" : " - " + wave.subtitle));

            GiveWaveBonuses(wave);

            // Durasi wave mengikuti panjang lagu wave ini, lalu sebar spawn secara merata di sepanjang durasi tersebut.
            _waveDuration = ResolveWaveDuration(CurrentWaveIndex);

            BuildQueue(wave);
            BuildSpawnSchedule(_queue.Count);

            // Zombie pertama muncul setelah jeda pembuka (default 3.5s) agar pemain sempat membaca situasi
            // dan mulai meracik ramuan sebelum zombie menyentuh menara.
            _spawnTimer = GetEffectiveOpeningDelay();

            // Mainkan BGM pertempuran wave sesuai nomor urut (1-based). Loop dimatikan: 1 lagu = 1 wave.
            GameAudioManager.Instance?.PlayWaveBGM(CurrentWaveIndex + 1);

            if (logSpawnSchedule)
                LogSpawnSchedule();
        }

        void GiveWaveBonuses(WaveDefinition wave)
        {
            if (alchemy == null)
                return;

            if (wave.bonusPotions > 0)
                alchemy.AddRandomPotions(wave.bonusPotions);

            if (wave.bonusIngredients > 0)
                alchemy.AddRandomIngredient(wave.bonusIngredients);
        }

        /// <summary>
        /// Durasi wave = panjang clip BGM yang dipakai wave ini.
        /// Clip yang terlalu pendek/panjang (di luar toleransi) dikembalikan ke durasi patokan 80 detik.
        /// </summary>
        public float ResolveWaveDuration(int zeroBasedWaveIndex)
        {
            float fallback = Mathf.Max(20f, fallbackWaveDuration > 0f ? fallbackWaveDuration : ReferenceWaveDuration);

            if (!syncWaveDurationWithMusic)
                return fallback;

            AudioClip clip = GameAudioManager.Instance != null
                ? GameAudioManager.Instance.GetWaveMusicClip(zeroBasedWaveIndex + 1)
                : null;

            if (clip == null || clip.length <= 0.01f)
                return fallback;

            float minAllowed = fallback * minClipDurationRatio;
            float maxAllowed = fallback * maxClipDurationRatio;

            if (clip.length < minAllowed || clip.length > maxAllowed)
                return fallback;

            return clip.length;
        }

        /// <summary>
        /// Susun antrean zombie sesuai durasi lagu: jumlah ideal = sisaDurasi / jeda dasar,
        /// sehingga tepat satu zombie setiap ~6s (Wave 1) hingga ~4s (wave akhir) sepanjang lagu.
        /// Pola tipe & jalur diulang berurutan agar variasi zombie tetap terjaga.
        /// </summary>
        void BuildQueue(WaveDefinition wave)
        {
            if (wave == null || wave.entries == null)
                return;

            // Kumpulkan prefab yang valid beserta preferensi jalurnya.
            var prefabs = new List<ZombieChemicalEntity>();
            var alternate = new List<bool>();
            var startLeft = new List<bool>();

            for (int e = 0; e < wave.entries.Length; e++)
            {
                WaveSpawnEntry entry = wave.entries[e];
                if (entry == null || entry.prefab == null)
                    continue;

                int count = Mathf.Max(1, entry.count);
                for (int i = 0; i < count; i++)
                {
                    prefabs.Add(entry.prefab);
                    alternate.Add(entry.alternatePaths);
                    startLeft.Add(entry.startFromLeft);
                }
            }

            if (prefabs.Count == 0)
                return;

            // Jumlah target: satu zombie setiap `jeda dasar` selama durasi lagu.
            int idealCount = GetIdealSpawnCount(CurrentWaveIndex, _waveDuration);

            // Wave 1 (tutorial): batasi 4-8 zombie agar pemain sempat adaptasi & meracik,
            // tetapi lagu tetap terisi (jarak <= ~7s, tidak setengah lagu sepi).
            if (CurrentWaveIndex == 0)
                idealCount = Mathf.Clamp(idealCount, 4, 8);

            // Kapasitas keras: tidak lebih dari satu zombie per minSpawnInterval (anti-burst).
            int capacity = Mathf.Max(2, Mathf.FloorToInt(_waveDuration / minSpawnInterval));
            idealCount = Mathf.Min(idealCount, capacity);

            bool leftSide = true;
            for (int i = 0; i < idealCount; i++)
            {
                int source = i % prefabs.Count;
                bool useLeft = alternate[source] ? leftSide : startLeft[source];

                _queue.Add(new SpawnItem
                {
                    prefab = prefabs[source],
                    leftSide = useLeft
                });

                if (alternate[source])
                    leftSide = !leftSide;
            }
        }

        /// <summary>Jeda dasar antar-spawn sesuai progres wave (Wave 1 santai -> wave akhir lebih padat, tetap >= minSpawnInterval).</summary>
        public float GetBaseSpawnInterval()
        {
            return GetBaseSpawnIntervalFor(CurrentWaveIndex);
        }

        /// <summary>Jeda dasar antar-spawn untuk wave ke-<paramref name="zeroBasedWaveIndex"/> (dipakai juga oleh verifikasi/tooling).</summary>
        public float GetBaseSpawnIntervalFor(int zeroBasedWaveIndex)
        {
            float progress = 0f;
            if (TotalWaves > 1)
                progress = Mathf.Clamp01((float)zeroBasedWaveIndex / (TotalWaves - 1));

            float baseInterval = Mathf.Lerp(wave1SpawnInterval, finalWaveSpawnInterval, progress);
            return Mathf.Clamp(baseInterval, minSpawnInterval, maxSpawnInterval);
        }

        /// <summary>
        /// Jumlah zombie yang ideal untuk wave ini: satu zombie setiap `jeda dasar` (Wave 1 ~6s,
        /// wave akhir ~4s) selama durasi lagu.
        /// Menggunakan ceiling terhadap toleransi 1.15x agar lagu tetap terisi sampai akhir
        /// tanpa jarak antar-spawn melorot di bawah 4 detik.
        /// </summary>
        public int GetIdealSpawnCount(int zeroBasedWaveIndex, float waveDuration)
        {
            float usable = Mathf.Max(1f, waveDuration - GetEffectiveOpeningDelay(waveDuration));
            float step = GetBaseSpawnIntervalFor(zeroBasedWaveIndex);

            // Sedikit toleransi (jarak boleh ~1.15x jeda dasar) agar lagu ber-count kecil tetap terisi penuh.
            return Mathf.Max(2, Mathf.CeilToInt(usable / (step * 1.15f)));
        }

        /// <summary>
        /// Bangun timeline spawn sepanjang durasi wave (satu lagu = satu wave).
        ///
        /// Jumlah zombie sudah dipilih agar cocok dengan durasi lagu (lihat <see cref="GetIdealSpawnCount"/>),
        /// jadi spawn cukup disebar merata: jarak = usable / jumlahZombie, berpusat di
        /// <see cref="GetBaseSpawnInterval"/> (Wave 1 ~6s -> wave akhir ~4s).
        /// Saat lagu lebih panjang dari kebutuhan, rangkaian spawn diketengahkan sehingga sisa durasi
        /// dibagi rata di depan &amp; belakang (bukan menumpuk di awal lalu menganggur panjang).
        /// Jarak akhir dijepit [minSpawnInterval, maxSpawnInterval]: tidak pernah di-burst dan
        /// tidak pernah terlalu lembek. Hasil disimpan sebagai nilai ternormalisasi (0..1).
        /// </summary>
        void BuildSpawnSchedule(int spawnCount)
        {
            _scheduleNorm.Clear();

            if (spawnCount <= 0)
                return;

            float opening = GetEffectiveOpeningDelay();
            float usable = Mathf.Max(0.5f, _waveDuration - opening);

            float step = Mathf.Clamp(GetBaseSpawnInterval(), minSpawnInterval, maxSpawnInterval);

            // Jarak merata: tidak lebih lebar dari batas napas maksimum, tidak pernah lebih rapat dari
            // minSpawnInterval (anti-burst mutlak). Jarak `step` menjadi batas bawah NORMAL, tetapi boleh
            // dilonggarkan hingga 1.15x bila wave ber-count kecil agar lagu tetap terisi sampai akhir.
            float lowerBound = Mathf.Min(Mathf.Max(step, minSpawnInterval), step * 1.15f);
            float gap = Mathf.Clamp(usable / spawnCount, lowerBound, maxSpawnInterval);

            // Rata tengah: sisa ruang dibagi sama rata di depan & belakang rangkaian spawn.
            float span = gap * (spawnCount - 1);
            float slack = Mathf.Max(0f, usable - span);
            float startDelay = slack * 0.5f;

            for (int i = 0; i < spawnCount; i++)
            {
                float timeInUsable = startDelay + gap * i;
                _scheduleNorm.Add(Mathf.Clamp01(timeInUsable / usable));
            }
        }

        /// <summary>Waktu absolut (detik sejak wave mulai) untuk spawn ke-<paramref name="index"/>.</summary>
        public float GetScheduledSpawnTime(int index)
        {
            if (index < 0)
                return 0f;
            if (index >= _scheduleNorm.Count)
                return _waveDuration;

            float openingDelay = GetEffectiveOpeningDelay();
            float usable = Mathf.Max(0.5f, _waveDuration - openingDelay);
            return openingDelay + _scheduleNorm[index] * usable;
        }

        float GetEffectiveOpeningDelay()
        {
            return GetEffectiveOpeningDelay(_waveDuration);
        }

        /// <summary>Jeda pembuka efektif (detik). Dibatasi 35% durasi wave agar tidak "menelan" sebagian besar lagu.</summary>
        public float GetEffectiveOpeningDelay(float waveDuration)
        {
            float reference = waveDuration > 0.01f ? waveDuration : Mathf.Max(20f, fallbackWaveDuration);
            return Mathf.Min(firstSpawnDelay, Mathf.Max(1f, reference * 0.35f));
        }

        void LogSpawnSchedule()
        {
            float opening = GetEffectiveOpeningDelay();
            var sb = new System.Text.StringBuilder();
            sb.Append("[Wave] ").Append(CurrentWave != null ? CurrentWave.waveName : "Wave");
            sb.Append(" | durasi=").Append(_waveDuration.ToString("F1")).Append("s");
            sb.Append(" | zombie=").Append(_queue.Count);
            sb.Append(" | jeda dasar=").Append(GetBaseSpawnInterval().ToString("F2")).Append("s");
            sb.Append(" | spawn pertama t=").Append(opening.ToString("F2")).Append("s\n");

            float prev = opening;
            for (int i = 0; i < _scheduleNorm.Count; i++)
            {
                float t = GetScheduledSpawnTime(i);
                float gap = i == 0 ? 0f : t - prev;
                sb.Append("  #").Append(i + 1).Append(" t=").Append(t.ToString("F2")).Append("s");
                if (i > 0)
                    sb.Append(" (+").Append(gap.ToString("F2")).Append("s)");
                sb.Append('\n');
                prev = t;
            }

            Debug.Log(sb.ToString());
        }

        void UpdateSpawning()
        {
            if (_queue.Count == 0)
                return;

            // Waktu wave hanya maju selama gameplay berjalan (spotlight intro mem-bekukan timeScale).
            if (Time.timeScale > 0f)
                _waveClock += Time.deltaTime;

            // Batas maksimal zombie hidup bersamaan di arena.
            // Jika tercapai, geser jadwal spawn ke depan — zombie berikutnya TIDAK di-burst bersamaan.
            if (AliveZombies >= maxAliveEnemies && _spawnTimer <= 0f)
            {
                _scheduleDelay += Time.deltaTime;
                return;
            }

            _spawnTimer -= Time.deltaTime;

            if (_spawnTimer > 0f)
                return;

            // Anti-burst mutlak: satu zombie per frame, antrean minimal.
            SpawnItem item = _queue[0];
            _queue.RemoveAt(0);

            SpawnZombie(item.prefab, item.leftSide);

            _spawnedThisWave++;
            _lastSpawnClock = _waveClock;
            _scheduleDelay = 0f;

            _spawnTimer = GetNextSpawnInterval();
        }

        /// <summary>
        /// Jarak waktu ke spawn berikutnya berdasarkan timeline.
        /// Selalu berada di rentang [minSpawnInterval, maxSpawnInterval] dan tidak pernah lebih rapat
        /// dari jarak terjadwal (selisih aktual antar dua zombie berbeda >= minSpawnInterval).
        /// </summary>
        public float GetNextSpawnInterval()
        {
            if (_queue.Count == 0)
                return maxSpawnInterval;

            int nextIndex = _spawnedThisWave;
            float nextTime = GetScheduledSpawnTime(nextIndex) + _scheduleDelay;

            // Jangan lebih rapat dari jarak terjadwal semula (anti-burst, walau spawn tertunda).
            float scheduledGap = GetScheduledSpawnTime(nextIndex) - GetScheduledSpawnTime(nextIndex - 1);
            float minTime = _lastSpawnClock + Mathf.Max(minSpawnInterval, scheduledGap);
            float maxTime = _lastSpawnClock + Mathf.Max(maxSpawnInterval, scheduledGap) + _scheduleDelay;

            nextTime = Mathf.Clamp(nextTime, minTime, Mathf.Max(minTime, maxTime));

            return Mathf.Clamp(nextTime - _waveClock, minSpawnInterval, Mathf.Max(minSpawnInterval, maxSpawnInterval));
        }

        void SpawnZombie(ZombieChemicalEntity prefab, bool leftSide)
        {
            if (prefab == null)
                return;

            Transform path = leftSide ? leftPath : rightPath;

            if (path == null)
            {
                Debug.LogWarning("[Wave] Path root tidak ditemukan (Left/Right_Path_Waypoints).");
                return;
            }

            WaveDefinition wave = CurrentWave;

            Vector3 spawnPosition = path.childCount > 0
                ? path.GetChild(0).position
                : transform.position;

            GameObject instance = Instantiate(prefab.gameObject, spawnPosition, Quaternion.identity);
            instance.name = prefab.gameObject.name;

            ZombieChemicalEntity entity = instance.GetComponent<ZombieChemicalEntity>();
            if (entity == null)
                entity = instance.AddComponent<ZombieChemicalEntity>();

            PathFollower25D follower = instance.GetComponent<PathFollower25D>();
            if (follower == null)
                follower = instance.AddComponent<PathFollower25D>();

            // Pasang waypoint sesuai sisi jalur.
            var points = new List<Transform>(path.childCount);
            for (int i = 0; i < path.childCount; i++)
                points.Add(path.GetChild(i));

            follower.waypoints = points.ToArray();
            follower.loopPath = false;
            follower.moveSpeed = entity.moveSpeed;
            follower.adjustSpeedByPerspective = true;

            entity.follower = follower;
            entity.alchemy = alchemy;

            // Collider agar kena OverlapCircleAll dari ramuan.
            if (instance.GetComponent<Collider2D>() == null)
            {
                var capsule = instance.AddComponent<CapsuleCollider2D>();
                capsule.isTrigger = true;
                capsule.size = new Vector2(0.55f, 1.0f);
                capsule.offset = new Vector2(0f, 0.5f);
            }

            ApplyWaveConfig(entity, wave);
            follower.Restart();

            _activeZombies.Add(entity);
            OnZombieSpawned?.Invoke(entity);
        }

        void ApplyWaveConfig(ZombieChemicalEntity entity, WaveDefinition wave)
        {
            if (wave == null)
                return;

            entity.ingredientDropCount = Mathf.Max(1, wave.dropMultiplier);

            if (wave.mutationChance <= 0f || UnityEngine.Random.value > wave.mutationChance)
                return;

            if (wave.mutateEnlarge)
                entity.Mutate_Enlarge();

            if (wave.mutateSpeedUp)
                entity.Mutate_SpeedUp();

            if (wave.mutateHarden)
                entity.Mutate_Harden();

            if (wave.mutateAoEBuff)
                entity.Mutate_AoEBuff();
        }

        void CompleteWave()
        {
            IsWaveActive = false;
            _queue.Clear();
            _scheduleNorm.Clear();
            _spawnTimer = 0f;
            _scheduleDelay = 0f;

            WaveDefinition wave = CurrentWave;

            if (wave != null)
                Debug.Log("[Wave] " + wave.waveName + " selesai.");

            if (CurrentWaveIndex >= waves.Count - 1)
            {
                IsGameComplete = true;
                Debug.Log("[Wave] SEMUA WAVE SELESAI - menara bertahan!");
                OnAllWavesCompleted?.Invoke();

                PrologueTutorialManager cutscene = PrologueTutorialManager.Instance ?? FindObjectOfType<PrologueTutorialManager>();
                if (cutscene != null)
                {
                    cutscene.StartVictoryCutscene();
                }
                else
                {
                    GameAudioManager.Instance?.LockAndFadeOutGameplayBGM(1.0f);

                    CuriesCrucible.UI.GameEndPanel gameEndPanel =
                        CuriesCrucible.UI.GameEndPanel.Instance ??
                        FindObjectOfType<CuriesCrucible.UI.GameEndPanel>(true);
                    if (gameEndPanel != null)
                    {
                        gameEndPanel.BeginVictoryWithDelay(1.0f);
                        return;
                    }

                    CuriesCrucible.UI.EndingVictoryPopupController victoryPopup =
                        CuriesCrucible.UI.EndingVictoryPopupController.Instance ??
                        FindObjectOfType<CuriesCrucible.UI.EndingVictoryPopupController>();
                    if (victoryPopup == null)
                    {
                        Canvas targetCanvas = FindObjectOfType<Canvas>();
                        GameObject host = targetCanvas != null ? targetCanvas.gameObject : gameObject;
                        victoryPopup = host.AddComponent<CuriesCrucible.UI.EndingVictoryPopupController>();
                    }
                    victoryPopup.ShowVictory();
                }
                return;
            }

            _waitingForNextWave = true;
            _nextWaveTimer = Mathf.Clamp(betweenWaveDelay, 4f, 5f);

            // Fade-out satu kali saat wave selesai bila wave berikutnya memakai BGM berbeda.
            // Jika wave berikutnya memakai klip BGM yang sama (mis. Wave 3 -> 4), biarkan terus berputar mulus.
            if (GameAudioManager.Instance != null)
            {
                AudioClip currentClip = GameAudioManager.Instance.GetWaveMusicClip(CurrentWaveIndex + 1);
                AudioClip nextClip = GameAudioManager.Instance.GetWaveMusicClip(CurrentWaveIndex + 2);
                if (nextClip == null || nextClip != currentClip)
                {
                    GameAudioManager.Instance.StopBGM(GameAudioManager.Instance.crossfadeDuration);
                }
            }
        }

        void HandleZombieRemoved(ZombieChemicalEntity zombie)
        {
            if (zombie != null)
                _activeZombies.Remove(zombie);
        }
    }
}
