using System;
using System.Collections.Generic;
using CuriesCrucible.Arena25D;
using CuriesCrucible.Audio;
using UnityEngine;

namespace CuriesCrucible.Alchemy
{
    /// <summary>
    /// Inti sistem alkimia: 2 slot kuali, meteran pH (0-14, netral 7),
    /// stok bahan dasar, tas ramuan (maks 6), dan integrasi langsung ke ArenaThrowTargeting.
    ///
    /// Kontrol default (bisa diganti lewat UI):
    ///   1..4  -> masukkan bahan ke kuali
    ///   R     -> brew (racik)
    ///   Q / E -> pilih ramuan sebelumnya / berikutnya
    ///   F     -> kosongkan kuali (bahan dikembalikan)
    ///   F1    -> toggle overlay status
    /// </summary>
    [DisallowMultipleComponent]
    public class AlchemyManager : MonoBehaviour
    {
        public static AlchemyManager Instance { get; private set; }

        [Header("Kuali")]
        public bool slot1Filled;
        public IngredientType slot1 = IngredientType.BahanBasa_Biru;

        public bool slot2Filled;
        public IngredientType slot2 = IngredientType.BahanPendingin_Cyan;

        [Header("Stok Bahan Dasar")]
        [Tooltip("0=Basa, 1=Pendingin, 2=Asam, 3=Katalis")]
        public int[] ingredientStock = { 1, 1, 1, 1 };

        [Tooltip("Dipakai oleh RefillStock() untuk mengisi ulang stok awal.")]
        public int startingStockPerIngredient = 1;

        [Tooltip("Batas maksimal stok per bahan dasar.")]
        public int maxStockPerIngredient = 6;

        [Header("Hotbar 6 Slot Dinamis (Max Stack = 8)")]
        public const int HotbarSlotCount = 6;
        public const int MaxStackPerSlot = 8;

        [Tooltip("6 slot ramuan dinamis bergaya Minecraft.")]
        public HotbarSlot[] hotbarSlots = new HotbarSlot[HotbarSlotCount];
        public int selectedSlotIndex = 0;

        public static readonly PotionType[] FixedSlotPotions = new PotionType[6]
        {
            PotionType.GelSabunBeku,        // Resep 0: Basa + Pendingin
            PotionType.KabutAsamDingin,      // Resep 1: Asam + Pendingin
            PotionType.LedakanEsInstan,      // Resep 2: Pendingin + Katalis
            PotionType.AsamPelarutKarat,     // Resep 3: Asam + Katalis
            PotionType.BomNetralisasi,       // Resep 4: Asam + Basa
            PotionType.BusaSabunMengembang   // Resep 5: Basa + Katalis
        };

        [Header("Tas Ramuan")]
        public List<MixedPotion> mixedPotions = new List<MixedPotion>();
        public int maxPotionSlots = 6;
        public int selectedIndex
        {
            get { return selectedSlotIndex; }
            set { selectedSlotIndex = Mathf.Clamp(value, 0, 5); }
        }

        [Header("Resep")]
        [Tooltip("Isi otomatis dari Assets/Data/Recipes saat menu Generate dijalankan. " +
                 "Kalau kosong, resep default dibuat saat runtime.")]
        public List<PotionRecipeSO> recipes = new List<PotionRecipeSO>();

        [Header("Integrasi")]
        [Tooltip("ArenaThrowTargeting yang akan menerima stok ramuan.")]
        public ArenaThrowTargeting targeting;

        [Header("Teks Notifikasi (bisa diedit di Inspector)")]
        [Tooltip("Stok bahan habis. {0} = nama bahan.")]
        public string notifyStockEmpty = "Stok {0} habis";
        public string notifyCauldronFull = "Kuali penuh - brew atau kosongkan dulu (F)";
        [Tooltip("Menambah bahan ke kuali. {0} = nama bahan.")]
        public string notifyAddingToCauldron = "Menambahkan {0} ke kuali";
        public string notifyFillBothSlots = "Isi kedua slot kuali terlebih dahulu";
        [Tooltip("Tidak ada resep. {0} = nilai pH.")]
        public string notifyNoRecipe = "Tidak ada resep untuk kombinasi ini (pH {0})";
        [Tooltip("Tas ramuan penuh. {0} = jumlah slot.")]
        public string notifyPotionBagFull = "Tas ramuan penuh ({0} slot)";
        [Tooltip("Sukses meracik. {0} = nama ramuan.")]
        public string notifyBrewSuccess = "Berhasil meracik {0}!";
        [Tooltip("Bahan dipasang ke slot kuali. {0} = nama bahan, {1} = nomor slot.")]
        public string notifySetSlot = "Memasang {0} di Slot {1}";
        [Tooltip("Membuang bahan. {0} = nama bahan.")]
        public string notifyDiscard = "Membuang 1x {0}";
        [Tooltip("Bahan tidak cukup. {0} = ramuan, {1} = bahan A, {2} = bahan B.")]
        public string notifyNotEnoughIngredients = "Bahan tidak cukup untuk meracik {0}! Butuh {1} & {2}";
        [Tooltip("Sukses meracik + stok. {0} = nama ramuan, {1} = jumlah stok.")]
        public string notifyBrewSuccessWithStock = "Berhasil meracik {0}! (Stok: {1}x)";
        [Tooltip("Stok ramuan habis. {0} = nama ramuan.")]
        public string notifyOutOfPotion = "Stok {0} habis (0x)! Tekan R untuk meracik.";
        [Tooltip("Hadiah wave. {0} = jumlah ramuan.")]
        public string notifyWaveGift = "Menerima {0} ramuan hadiah wave";
        [Tooltip("Drop bahan. {0} = jumlah, {1} = nama bahan.")]
        public string notifyDrop = "Drop: +{0} {1}";
        [Tooltip("Stok bahan penuh. {0} = nama bahan, {1} = batas maks.")]
        public string notifyStockFull = "Stok {0} sudah penuh ({1})";
        [Tooltip("Panen bahan. {0} = jumlah, {1} = nama bahan.")]
        public string notifyHarvest = "Panen: +{0} {1}";
        [Tooltip("Pemberitahuan saat seluruh 6 slot hotbar penuh (masing-masing 8x).")]
        public string notifyHotbarFull = "Hotbar Penuh!";
        [Tooltip("Pemberitahuan saat mencoba menggunakan slot kosong.")]
        public string notifySlotEmpty = "Slot kosong! Racik ramuan di meja Crafting (C).";
        [Tooltip("Pemberitahuan saat membuang 1 ramuan dari slot hotbar.")]
        public string notifyDiscardPotion = "Membuang 1x {0}";

        [Tooltip("Jika false, GameplayUIBridge mengambil alih input keyboard (1-6 pilih ramuan, Q/E, R, F).")]
        public bool keyboardInputEnabled = true;

        /// <summary>Terpanggil setiap ada pesan untuk pemain (bisa dihubungkan ke UI).</summary>
        public event Action<string> OnMessage;

        /// <summary>Terpanggil saat daftar ramuan berubah.</summary>
        public event Action OnInventoryChanged;

        // ------------------------------------------------------------------
        // Properties
        // ------------------------------------------------------------------

        public float CurrentPH
        {
            get
            {
                float ph = AlchemyDatabase.NeutralPH;
                if (slot1Filled) ph += AlchemyDatabase.PHModifier(slot1);
                if (slot2Filled) ph += AlchemyDatabase.PHModifier(slot2);
                return Mathf.Clamp(ph, 0f, 14f);
            }
        }

        public int PotionCount
        {
            get
            {
                EnsureHotbarSlots();
                int total = 0;
                for (int i = 0; i < hotbarSlots.Length; i++)
                {
                    if (hotbarSlots[i] != null && !hotbarSlots[i].IsEmpty)
                        total += hotbarSlots[i].count;
                }
                return total;
            }
        }

        public bool HasPotion
        {
            get
            {
                EnsureHotbarSlots();
                selectedSlotIndex = Mathf.Clamp(selectedSlotIndex, 0, 5);
                HotbarSlot slot = hotbarSlots[selectedSlotIndex];
                return slot != null && !slot.IsEmpty;
            }
        }

        public MixedPotion SelectedPotion
        {
            get
            {
                EnsureHotbarSlots();
                selectedSlotIndex = Mathf.Clamp(selectedSlotIndex, 0, 5);
                HotbarSlot slot = hotbarSlots[selectedSlotIndex];
                if (slot == null || slot.IsEmpty)
                    return null;

                return CreatePotionInstance(slot.potionType);
            }
        }

        public float SelectedRadius
        {
            get
            {
                MixedPotion potion = SelectedPotion;
                return potion != null ? potion.radius : 1.7f;
            }
        }

        public float SelectedDamage
        {
            get
            {
                MixedPotion potion = SelectedPotion;
                return potion != null ? potion.damage : 0f;
            }
        }

        // ------------------------------------------------------------------
        // Unity lifecycle
        // ------------------------------------------------------------------

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureStock();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Start()
        {
            EnsureStock();
            EnsureRecipes();
        }

        void Update()
        {
            HandleInput();
        }

        // ------------------------------------------------------------------
        // Inisialisasi
        // ------------------------------------------------------------------

        void EnsureStock()
        {
            if (ingredientStock == null || ingredientStock.Length < 4)
            {
                ingredientStock = new int[4];

                for (int i = 0; i < ingredientStock.Length; i++)
                    ingredientStock[i] = Mathf.Max(0, startingStockPerIngredient);
            }

            EnsureHotbarSlots();
        }

        public void EnsureHotbarSlots()
        {
            if (hotbarSlots == null || hotbarSlots.Length < HotbarSlotCount)
            {
                HotbarSlot[] old = hotbarSlots;
                hotbarSlots = new HotbarSlot[HotbarSlotCount];
                if (old != null)
                {
                    for (int i = 0; i < old.Length && i < HotbarSlotCount; i++)
                        hotbarSlots[i] = old[i];
                }
            }

            for (int i = 0; i < HotbarSlotCount; i++)
            {
                if (hotbarSlots[i] == null)
                    hotbarSlots[i] = new HotbarSlot();
                else if (hotbarSlots[i].count <= 0)
                    hotbarSlots[i].Clear();
            }
        }

        /// <summary>Backward-compatibility alias for EnsureHotbarSlots.</summary>
        public void EnsurePotionStock()
        {
            EnsureHotbarSlots();
        }

        public HotbarSlot GetSlot(int slotIndex)
        {
            EnsureHotbarSlots();
            if (slotIndex >= 0 && slotIndex < HotbarSlotCount)
                return hotbarSlots[slotIndex];
            return null;
        }

        /// <summary>Isi ulang stok bahan dasar & ramuan ke nilai awal (mis. untuk restart).</summary>
        public void RefillStock()
        {
            if (ingredientStock == null || ingredientStock.Length < 4)
                ingredientStock = new int[4];

            for (int i = 0; i < ingredientStock.Length; i++)
                ingredientStock[i] = Mathf.Max(0, startingStockPerIngredient);

            EnsureHotbarSlots();
            for (int i = 0; i < HotbarSlotCount; i++)
                hotbarSlots[i].Clear();

            SyncMixedPotionsList();
            FireInventoryChanged();
        }

        void EnsureRecipes()
        {
            if (recipes != null && recipes.Count > 0)
                return;

            recipes = RecipeLibrary.CreateDefaultRecipes();
        }

        // ------------------------------------------------------------------
        // Input
        // ------------------------------------------------------------------

        void HandleInput()
        {
            // Jika UI Bridge aktif, ia mengambil alih seluruh input keyboard.
            if (!keyboardInputEnabled)
                return;

            // Abaikan input jika waktu dibekukan atau spotlight zombie baru sedang aktif
            if (Time.timeScale <= 0f || CuriesCrucible.Gameplay.ZombieIntroSpotlight.IsSpotlightActive)
                return;

            // 1-6: Pilih slot ramuan aktif
            for (int i = 0; i < 6; i++)
            {
                KeyCode num = (KeyCode)((int)KeyCode.Alpha1 + i);
                KeyCode pad = (KeyCode)((int)KeyCode.Keypad1 + i);
                if (Input.GetKeyDown(num) || Input.GetKeyDown(pad))
                    SelectSlot(i);
            }

            // R: Racik 1x resep dari slot terpilih
            if (Input.GetKeyDown(KeyCode.R))
                BrewSelectedSlot();

            if (Input.GetKeyDown(KeyCode.Q))
                SelectPrevious();

            if (Input.GetKeyDown(KeyCode.E))
                SelectNext();

            if (Input.GetKeyDown(KeyCode.F))
                ClearCauldron(true);
        }

        // ------------------------------------------------------------------
        // Kuali
        // ------------------------------------------------------------------

        /// <summary>Masukkan bahan ke slot kosong berikutnya. Mengurangi stok bahan.</summary>
        public bool AddIngredient(IngredientType type)
        {
            EnsureStock();

            int index = (int)type;
            if (index < 0 || index >= ingredientStock.Length)
                return false;

            if (ingredientStock[index] <= 0)
            {
                Notify(string.Format(notifyStockEmpty, AlchemyDatabase.IngredientName(type)));
                return false;
            }

            if (!slot1Filled)
            {
                slot1 = type;
                slot1Filled = true;
            }
            else if (!slot2Filled)
            {
                slot2 = type;
                slot2Filled = true;
            }
            else
            {
                Notify(notifyCauldronFull);
                return false;
            }

            ingredientStock[index]--;
            Notify(string.Format(notifyAddingToCauldron, AlchemyDatabase.IngredientName(type)));
            GameAudioManager.Instance?.PlayPlaceIngredientSFX();
            return true;
        }

        /// <summary>Racik isi kuali menjadi ramuan.</summary>
        public bool Brew()
        {
            EnsureRecipes();

            if (!slot1Filled || !slot2Filled)
            {
                Notify(notifyFillBothSlots);
                return false;
            }

            float ph = CurrentPH;
            PotionRecipeSO recipe = FindRecipe(slot1, slot2, ph);

            if (recipe == null)
            {
                Notify(string.Format(notifyNoRecipe, ph.ToString("0.0")));
                return false;
            }

            if (!CanAddPotion(recipe.potionType))
            {
                Notify(notifyHotbarFull);
                return false;
            }

            MixedPotion potion = recipe.CreatePotion();

            // Masukkan ke slot hotbar dinamis (Max Stack = 8)
            AddPotion(recipe.potionType, 1, true);

            ClearCauldron(false);
            Notify(string.Format(notifyBrewSuccess, potion.displayName));
            FireInventoryChanged();
            return true;
        }

        public PotionRecipeSO FindRecipe(IngredientType a, IngredientType b, float ph)
        {
            if (recipes == null)
                return null;

            for (int i = 0; i < recipes.Count; i++)
            {
                PotionRecipeSO recipe = recipes[i];
                if (recipe == null)
                    continue;

                if (recipe.Matches(a, b, ph))
                    return recipe;
            }

            return null;
        }

        /// <summary>Kosongkan kuali. Refund = true berarti bahan dikembalikan ke stok.</summary>
        public void ClearCauldron(bool refund)
        {
            EnsureStock();

            bool hadItems = slot1Filled || slot2Filled;

            if (refund)
            {
                if (slot1Filled)
                    RefundIngredient(slot1);
                if (slot2Filled)
                    RefundIngredient(slot2);
            }

            slot1Filled = false;
            slot2Filled = false;

            // SFX mengeluarkan bahan hanya untuk Clear manual (refund).
            // (Brew memanggil ClearCauldron(false) — suara hasil ditangani DoBrewFromCauldron.)
            if (refund && hadItems)
                GameAudioManager.Instance?.PlayTakeIngredientSFX();
        }

        /// <summary>Kembalikan 1 bahan ke stok tanpa melewati maxStockPerIngredient.</summary>
        void RefundIngredient(IngredientType type)
        {
            int index = (int)type;
            if (index < 0 || index >= ingredientStock.Length)
                return;

            ingredientStock[index] = Mathf.Min(maxStockPerIngredient, ingredientStock[index] + 1);
        }

        /// <summary>Keluarkan bahan dari slot kuali (0 = slot1, 1 = slot2) dan kembalikan ke stok.</summary>
        public bool RemoveIngredientFromSlot(int slot)
        {
            EnsureStock();
            if (slot == 0 && slot1Filled)
            {
                RefundIngredient(slot1);
                slot1Filled = false;
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayTakeIngredientSFX();
                return true;
            }
            if (slot == 1 && slot2Filled)
            {
                RefundIngredient(slot2);
                slot2Filled = false;
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayTakeIngredientSFX();
                return true;
            }
            return false;
        }

        /// <summary>Memasang bahan ke slot kuali tertentu (0 = slot1, 1 = slot2). Jika slot sudah terisi, bahan lama di-refund.</summary>
        public bool SetCauldronSlot(int slot, IngredientType type)
        {
            EnsureStock();
            int idx = (int)type;
            if (idx < 0 || idx >= ingredientStock.Length || ingredientStock[idx] <= 0)
            {
                Notify(string.Format(notifyStockEmpty, AlchemyDatabase.IngredientName(type)));
                return false;
            }

            if (slot == 0)
            {
                if (slot1Filled)
                    RefundIngredient(slot1);
                slot1 = type;
                slot1Filled = true;
                ingredientStock[idx]--;
                Notify(string.Format(notifySetSlot, AlchemyDatabase.IngredientName(type), 1));
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayPlaceIngredientSFX();
                return true;
            }
            else if (slot == 1)
            {
                if (slot2Filled)
                    RefundIngredient(slot2);
                slot2 = type;
                slot2Filled = true;
                ingredientStock[idx]--;
                Notify(string.Format(notifySetSlot, AlchemyDatabase.IngredientName(type), 2));
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayPlaceIngredientSFX();
                return true;
            }
            return false;
        }

        /// <summary>Membuang 1x bahan langsung dari stok pemain.</summary>
        public bool DiscardFromStock(IngredientType type)
        {
            EnsureStock();
            int idx = (int)type;
            if (idx >= 0 && idx < ingredientStock.Length && ingredientStock[idx] > 0)
            {
                ingredientStock[idx]--;
                Notify(string.Format(notifyDiscard, AlchemyDatabase.IngredientName(type)));
                FireInventoryChanged();
                return true;
            }
            return false;
        }

        /// <summary>Membuang bahan dari slot kuali tanpa refund ke stok.</summary>
        public bool DiscardFromCauldron(int slot)
        {
            EnsureStock();
            if (slot == 0 && slot1Filled)
            {
                IngredientType t = slot1;
                slot1Filled = false;
                Notify(string.Format(notifyDiscard, AlchemyDatabase.IngredientName(t)));
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayTakeIngredientSFX();
                return true;
            }
            else if (slot == 1 && slot2Filled)
            {
                IngredientType t = slot2;
                slot2Filled = false;
                Notify(string.Format(notifyDiscard, AlchemyDatabase.IngredientName(t)));
                FireInventoryChanged();
                GameAudioManager.Instance?.PlayTakeIngredientSFX();
                return true;
            }
            return false;
        }

        /// <summary>Pindah atau tukar isi slot kuali antar slot1 dan slot2.</summary>
        public void SwapCauldronSlots()
        {
            if (!slot1Filled && !slot2Filled) return;
            IngredientType tempType = slot1;
            bool tempFilled = slot1Filled;
            slot1 = slot2;
            slot1Filled = slot2Filled;
            slot2 = tempType;
            slot2Filled = tempFilled;
            FireInventoryChanged();
        }

        // ------------------------------------------------------------------
        // Hotbar 6 Slot Dinamis (Max Stack = 8) & Racik Langsung
        // ------------------------------------------------------------------

        public static void GetSlotIngredients(int slot, out IngredientType a, out IngredientType b)
        {
            switch (slot)
            {
                case 0: a = IngredientType.BahanBasa_Biru; b = IngredientType.BahanPendingin_Cyan; break;     // Gel Sabun Beku
                case 1: a = IngredientType.BahanAsam_Merah; b = IngredientType.BahanPendingin_Cyan; break;    // Kabut Asam Dingin
                case 2: a = IngredientType.BahanPendingin_Cyan; b = IngredientType.BahanKatalis_Kuning; break; // Ledakan Es Instan
                case 3: a = IngredientType.BahanAsam_Merah; b = IngredientType.BahanKatalis_Kuning; break;    // Asam Pelarut Karat
                case 4: a = IngredientType.BahanAsam_Merah; b = IngredientType.BahanBasa_Biru; break;         // Bom Netralisasi
                case 5: a = IngredientType.BahanBasa_Biru; b = IngredientType.BahanKatalis_Kuning; break;     // Busa Sabun Mengembang
                default: a = IngredientType.BahanBasa_Biru; b = IngredientType.BahanPendingin_Cyan; break;
            }
        }

        public static void GetRecipeIngredients(PotionType type, out IngredientType a, out IngredientType b)
        {
            int idx = (int)type;
            if (idx >= 0 && idx < 6)
            {
                GetSlotIngredients(idx, out a, out b);
            }
            else
            {
                a = IngredientType.BahanBasa_Biru;
                b = IngredientType.BahanPendingin_Cyan;
            }
        }

        /// <summary>Cek apakah ramuan tertentu masih bisa masuk ke salah satu dari 6 slot hotbar.</summary>
        public bool CanAddPotion(PotionType type)
        {
            EnsureHotbarSlots();
            for (int i = 0; i < HotbarSlotCount; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot == null || slot.IsEmpty)
                    return true;
                if (slot.potionType == type && slot.count < MaxStackPerSlot)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Menambahkan ramuan ke Hotbar dengan aturan Minecraft (Max Stack = 8):
        ///   1. Isi dulu slot bertipe sama yang belum penuh (count < 8).
        ///   2. Jika belum muat/belum ada, isi slot kosong pertama.
        ///   3. Jika seluruh slot penuh (8x semua), tolak & notifikasi "Hotbar Penuh!".
        /// </summary>
        public int AddPotion(PotionType type, int amount = 1, bool selectTargetSlot = true)
        {
            if (amount <= 0) return -1;
            EnsureHotbarSlots();

            int remaining = amount;
            int lastTargetSlot = -1;

            // Tahap 1: Cek slot dengan tipe yang sama & belum penuh
            for (int i = 0; i < HotbarSlotCount && remaining > 0; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot != null && !slot.IsEmpty && slot.potionType == type && slot.count < MaxStackPerSlot)
                {
                    int space = MaxStackPerSlot - slot.count;
                    int toAdd = Mathf.Min(space, remaining);
                    slot.count += toAdd;
                    remaining -= toAdd;
                    lastTargetSlot = i;
                }
            }

            // Tahap 2: Jika masih ada sisa, masukkan ke slot kosong pertama
            for (int i = 0; i < HotbarSlotCount && remaining > 0; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot != null && slot.IsEmpty)
                {
                    int toAdd = Mathf.Min(MaxStackPerSlot, remaining);
                    slot.Set(type, toAdd);
                    remaining -= toAdd;
                    lastTargetSlot = i;
                }
            }

            if (lastTargetSlot >= 0)
            {
                if (selectTargetSlot)
                    selectedSlotIndex = lastTargetSlot;

                SyncMixedPotionsList();
                FireInventoryChanged();
            }

            if (remaining > 0 && lastTargetSlot < 0)
            {
                Notify(notifyHotbarFull);
                return -1;
            }

            return lastTargetSlot;
        }

        public bool AddPotion(MixedPotion potion)
        {
            if (potion == null)
                return false;

            return AddPotion(potion.type, 1, true) >= 0;
        }

        /// <summary>Racik 1x resep ramuan pada slot yang sedang dipilih.</summary>
        public bool BrewSelectedSlot()
        {
            EnsureHotbarSlots();
            selectedSlotIndex = Mathf.Clamp(selectedSlotIndex, 0, 5);
            HotbarSlot slot = hotbarSlots[selectedSlotIndex];

            // Jika slot terpilih ada ramuannya, racik tipe yang sama
            if (slot != null && !slot.IsEmpty)
            {
                return BrewPotion(slot.potionType);
            }

            // Jika slot kosong, arahkan pemain membuka Craft_panel
            Notify(notifySlotEmpty);
            return false;
        }

        /// <summary>Racik 1x resep tertentu (0-5) dari tabel FixedSlotPotions.</summary>
        public bool BrewSlot(int recipeIndex)
        {
            if (recipeIndex < 0 || recipeIndex >= 6) return false;
            return BrewPotion(FixedSlotPotions[recipeIndex]);
        }

        /// <summary>Racik 1x ramuan jenis tertentu jika bahan dasar di stok mencukupi.</summary>
        public bool BrewPotion(PotionType type)
        {
            EnsureStock();
            EnsureHotbarSlots();

            if (!CanAddPotion(type))
            {
                Notify(notifyHotbarFull);
                return false;
            }

            IngredientType a, b;
            GetRecipeIngredients(type, out a, out b);

            int idxA = (int)a;
            int idxB = (int)b;

            if (ingredientStock[idxA] < 1 || ingredientStock[idxB] < 1)
            {
                string pName = AlchemyDatabase.PotionName(type);
                Notify(string.Format(notifyNotEnoughIngredients, pName,
                    AlchemyDatabase.IngredientName(a), AlchemyDatabase.IngredientName(b)));
                return false;
            }

            ingredientStock[idxA]--;
            ingredientStock[idxB]--;

            int targetSlot = AddPotion(type, 1, true);

            string brewedName = AlchemyDatabase.PotionName(type);
            int newCount = (targetSlot >= 0) ? hotbarSlots[targetSlot].count : 1;
            Notify(string.Format(notifyBrewSuccessWithStock, brewedName, newCount));
            return true;
        }

        /// <summary>Ambil & konsumsi 1x ramuan dari slot terpilih (dipakai ArenaThrowTargeting saat melempar).</summary>
        public bool TryConsumeSelected(out MixedPotion potion)
        {
            potion = null;
            EnsureHotbarSlots();

            selectedSlotIndex = Mathf.Clamp(selectedSlotIndex, 0, 5);
            HotbarSlot slot = hotbarSlots[selectedSlotIndex];

            if (slot == null || slot.IsEmpty)
            {
                Notify(notifySlotEmpty);
                return false;
            }

            PotionType consumedType = slot.potionType;
            slot.count--;

            if (slot.count <= 0)
            {
                slot.Clear();
            }

            potion = CreatePotionInstance(consumedType);
            SyncMixedPotionsList();
            FireInventoryChanged();
            return true;
        }

        /// <summary>Membuang tepat 1 botol ramuan dari slot tertentu (dipakai drag & drop ke luar slot).</summary>
        public bool DiscardOneFromSlot(int slotIndex)
        {
            EnsureHotbarSlots();
            if (slotIndex < 0 || slotIndex >= HotbarSlotCount)
                return false;

            HotbarSlot slot = hotbarSlots[slotIndex];
            if (slot == null || slot.IsEmpty)
                return false;

            string potionName = AlchemyDatabase.PotionName(slot.potionType);
            slot.count--;

            if (slot.count <= 0)
            {
                slot.Clear();
            }

            SyncMixedPotionsList();
            FireInventoryChanged();
            Notify(string.Format(notifyDiscardPotion, potionName));
            return true;
        }

        /// <summary>Hitung total botol ramuan dari tipe tertentu di seluruh 6 slot.</summary>
        public int GetTotalCount(PotionType type)
        {
            EnsureHotbarSlots();
            int total = 0;
            for (int i = 0; i < HotbarSlotCount; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot != null && !slot.IsEmpty && slot.potionType == type)
                    total += slot.count;
            }
            return total;
        }

        /// <summary>Cari slot pertama yang berisi tipe ramuan tertentu.</summary>
        public int FindFirstSlotWith(PotionType type)
        {
            EnsureHotbarSlots();
            for (int i = 0; i < HotbarSlotCount; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot != null && !slot.IsEmpty && slot.potionType == type)
                    return i;
            }
            return -1;
        }

        /// <summary>Kosongkan seluruh 6 slot hotbar (misalnya saat persiapan langkah tutorial).</summary>
        public void ClearAllPotions()
        {
            EnsureHotbarSlots();
            for (int i = 0; i < HotbarSlotCount; i++)
            {
                if (hotbarSlots[i] != null)
                    hotbarSlots[i].Clear();
            }
            SyncMixedPotionsList();
            FireInventoryChanged();
        }

        public MixedPotion CreatePotionInstance(PotionType type)
        {
            EnsureRecipes();
            if (recipes != null)
            {
                for (int i = 0; i < recipes.Count; i++)
                {
                    if (recipes[i] != null && recipes[i].potionType == type)
                        return recipes[i].CreatePotion();
                }
            }

            return new MixedPotion
            {
                type = type,
                displayName = AlchemyDatabase.PotionName(type),
                color = AlchemyDatabase.PotionColor(type),
                damage = 25f,
                radius = 1.8f
            };
        }

        public void SyncMixedPotionsList()
        {
            if (mixedPotions == null)
                mixedPotions = new List<MixedPotion>();
            else
                mixedPotions.Clear();

            EnsureHotbarSlots();
            for (int i = 0; i < HotbarSlotCount; i++)
            {
                HotbarSlot slot = hotbarSlots[i];
                if (slot != null && !slot.IsEmpty)
                {
                    for (int count = 0; count < slot.count; count++)
                    {
                        mixedPotions.Add(CreatePotionInstance(slot.potionType));
                    }
                }
            }
        }

        /// <summary>Hadiah wave: tambah N ramuan acak ke Hotbar bergaya Minecraft.</summary>
        public int AddRandomPotions(int amount)
        {
            EnsureHotbarSlots();
            int added = 0;

            for (int i = 0; i < amount; i++)
            {
                int r = UnityEngine.Random.Range(0, 6);
                PotionType randomType = FixedSlotPotions[r];
                if (AddPotion(randomType, 1, false) >= 0)
                {
                    added++;
                }
                else
                {
                    break; // Hotbar penuh
                }
            }

            if (added > 0)
            {
                Notify(string.Format(notifyWaveGift, added));
            }
            return added;
        }

        public void SelectSlot(int index)
        {
            selectedSlotIndex = Mathf.Clamp(index, 0, 5);
            FireInventoryChanged();
        }

        public void SelectNext()
        {
            selectedSlotIndex = (selectedSlotIndex + 1) % 6;
            FireInventoryChanged();
        }

        public void SelectPrevious()
        {
            selectedSlotIndex = (selectedSlotIndex - 1 + 6) % 6;
            FireInventoryChanged();
        }

        // ------------------------------------------------------------------
        // Stok bahan (drop zombie)
        // ------------------------------------------------------------------

        /// <summary>Tambah bahan dasar acak (hasil drop zombie), dibatasi maxStockPerIngredient.</summary>
        public IngredientType AddRandomIngredient(int amount)
        {
            EnsureStock();

            IngredientType last = IngredientType.BahanBasa_Biru;

            for (int i = 0; i < amount; i++)
            {
                int index = UnityEngine.Random.Range(0, ingredientStock.Length);
                ingredientStock[index] = Mathf.Min(maxStockPerIngredient, ingredientStock[index] + 1);
                last = (IngredientType)index;
            }

            if (amount > 0)
                Notify(string.Format(notifyDrop, amount, AlchemyDatabase.IngredientName(last)));

            return last;
        }

        /// <summary>Cek apakah stok bahan dasar tertentu belum mencapai batas maksimal.</summary>
        public bool CanAddIngredient(IngredientType type)
        {
            EnsureStock();
            int index = (int)type;
            if (index < 0 || index >= ingredientStock.Length) return false;
            return ingredientStock[index] < maxStockPerIngredient;
        }

        /// <summary>Tambah bahan langsung dari hasil panen pipa menara.</summary>
        public bool HarvestIngredient(IngredientType type, int amount = 1)
        {
            EnsureStock();
            int index = (int)type;
            if (index < 0 || index >= ingredientStock.Length) return false;

            if (ingredientStock[index] >= maxStockPerIngredient)
            {
                Notify(string.Format(notifyStockFull, AlchemyDatabase.IngredientName(type), maxStockPerIngredient));
                return false;
            }

            ingredientStock[index] = Mathf.Min(maxStockPerIngredient, ingredientStock[index] + amount);
            Notify(string.Format(notifyHarvest, amount, AlchemyDatabase.IngredientName(type)));
            FireInventoryChanged();
            return true;
        }

        public void AddIngredientDirect(IngredientType type)
        {
            EnsureStock();
            int index = (int)type;
            if (index < 0 || index >= ingredientStock.Length) return;
            ingredientStock[index] = Mathf.Min(maxStockPerIngredient, ingredientStock[index] + 1);
            FireInventoryChanged();
        }

        // ------------------------------------------------------------------
        // Helper
        // ------------------------------------------------------------------

        public void FireInventoryChanged()
        {
            if (OnInventoryChanged != null)
                OnInventoryChanged();
        }

        void Notify(string message)
        {
            if (OnMessage != null)
                OnMessage(message);

            Debug.Log("[Alchemy] " + message);
        }
    }

    /// <summary>Resep default (dipakai kalau tidak ada PotionRecipeSO yang di-assign).</summary>
    public static class RecipeLibrary
    {
        public static List<PotionRecipeSO> CreateDefaultRecipes()
        {
            var list = new List<PotionRecipeSO>
            {
                CreateRecipe(
                    PotionType.GelSabunBeku,
                    IngredientType.BahanBasa_Biru,
                    IngredientType.BahanPendingin_Cyan,
                    11.0f, 12.0f,
                    12f, 1.8f,
                    3f, 0.55f, 3f, 0f,
                    1.0f,
                    "Melapisi zombie dengan gel beku: root 3 detik + lambat."),

                CreateRecipe(
                    PotionType.KabutAsamDingin,
                    IngredientType.BahanAsam_Merah,
                    IngredientType.BahanPendingin_Cyan,
                    2.0f, 3.0f,
                    18f, 2.2f,
                    0f, 0.60f, 3f, 0f,
                    0.5f,
                    "Kabut asam dingin: damage area + lambat, bagus vs zombie basa."),

                CreateRecipe(
                    PotionType.LedakanEsInstan,
                    IngredientType.BahanPendingin_Cyan,
                    IngredientType.BahanKatalis_Kuning,
                    6.5f, 7.5f,
                    30f, 2.0f,
                    2f, 0.8f, 1.5f, 0f,
                    0.5f,
                    "Ledakan kristal es: damage besar + root singkat."),

                CreateRecipe(
                    PotionType.AsamPelarutKarat,
                    IngredientType.BahanAsam_Merah,
                    IngredientType.BahanKatalis_Kuning,
                    2.0f, 3.0f,
                    24f, 1.7f,
                    0f, 1f, 0f, 0f,
                    0.5f,
                    "Asam pekat pelarut karat: sangat efektif vs ZombieBesi."),

                CreateRecipe(
                    PotionType.BomNetralisasi,
                    IngredientType.BahanAsam_Merah,
                    IngredientType.BahanBasa_Biru,
                    6.5f, 7.5f,
                    26f, 2.4f,
                    0f, 1f, 0f, 0.6f,
                    4.0f,
                    "Netralisasi asam-basa: damage besar, kunci tahap kedua Boss."),

                CreateRecipe(
                    PotionType.BusaSabunMengembang,
                    IngredientType.BahanBasa_Biru,
                    IngredientType.BahanKatalis_Kuning,
                    11.0f, 12.0f,
                    10f, 2.2f,
                    0f, 0.7f, 2.5f, 1.2f,
                    1.0f,
                    "Busa sabun mengembang: knockback + lambat, bagus vs ZombieAsam.")
            };

            return list;
        }

        static PotionRecipeSO CreateRecipe(
            PotionType type,
            IngredientType a,
            IngredientType b,
            float minPH,
            float maxPH,
            float damage,
            float radius,
            float rootDuration,
            float slowFactor,
            float slowDuration,
            float knockback,
            float bossMultiplier,
            string description)
        {
            var recipe = ScriptableObject.CreateInstance<PotionRecipeSO>();
            recipe.potionType = type;
            recipe.ingredientA = a;
            recipe.ingredientB = b;
            recipe.minPH = minPH;
            recipe.maxPH = maxPH;
            recipe.damage = damage;
            recipe.radius = radius;
            recipe.rootDuration = rootDuration;
            recipe.slowFactor = slowFactor;
            recipe.slowDuration = slowDuration;
            recipe.knockback = knockback;
            recipe.bossMultiplier = bossMultiplier;
            recipe.color = AlchemyDatabase.PotionColor(type);
            recipe.description = description;
            return recipe;
        }
    }
}


