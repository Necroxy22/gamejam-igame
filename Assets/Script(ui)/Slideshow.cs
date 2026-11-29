using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class Slideshow : MonoBehaviour
{
    [Header("Daftar Halaman Slide")]
    public GameObject[] slides;

    [Header("Tombol Navigasi")]
    public Button tombolPrev;
    public Button tombolNext;

    [Header("Indikator Halaman (Opsional)")]
    public TextMeshProUGUI teksHalaman;

    [Header("Pengaturan Transisi")]
    public float durasiTransisi = 0.25f; // Kecepatan animasi dalam detik
    public float jarakGeser = 60f;      // Isi 0 jika hanya ingin efek Fade tanpa geser

    private int indexSekarang = 0;
    private CanvasGroup[] canvasGroups;
    private RectTransform[] rectTransforms;
    private Vector2[] posisiAwal;
    private bool sudahInisialisasi = false;

    // State machine transisi berbasis Update() + Time.unscaledDeltaTime (Zero Coroutine)
    private bool _sedangTransisi = false;
    private int _transisiIndexLama = -1;
    private int _transisiIndexBaru = -1;
    private float _transisiWaktu = 0f;
    private Vector2 _posAwalLama;
    private Vector2 _posTargetLama;
    private Vector2 _posMulaiBaru;
    private Vector2 _posTargetBaru;

    void Awake()
    {
        Inisialisasi();
    }

    void OnEnable()
    {
        Inisialisasi();
        _sedangTransisi = false;

        indexSekarang = 0;
        ResetSemuaSlideKe(indexSekarang);
        UpdateTombolDanTeks();
    }

    void OnDisable()
    {
        _sedangTransisi = false;
    }

    void Update()
    {
        if (!_sedangTransisi) return;

        UpdateTransisi(Time.unscaledDeltaTime);
    }

    private void Inisialisasi()
    {
        if (sudahInisialisasi || slides == null) return;

        canvasGroups = new CanvasGroup[slides.Length];
        rectTransforms = new RectTransform[slides.Length];
        posisiAwal = new Vector2[slides.Length];

        for (int i = 0; i < slides.Length; i++)
        {
            if (slides[i] != null)
            {
                // Otomatis tambahkan CanvasGroup jika belum ada di objek Slide
                CanvasGroup cg = slides[i].GetComponent<CanvasGroup>();
                if (cg == null) cg = slides[i].AddComponent<CanvasGroup>();
                canvasGroups[i] = cg;

                RectTransform rt = slides[i].GetComponent<RectTransform>();
                rectTransforms[i] = rt;
                posisiAwal[i] = rt.anchoredPosition;
            }
        }

        sudahInisialisasi = true;
    }

    // Hubungkan ke On Click () tombol Next (>)
    public void NextSlide()
    {
        if (slides == null) return;
        if (indexSekarang < slides.Length - 1)
        {
            MulaiTransisi(indexSekarang + 1, 1);
        }
    }

    // Hubungkan ke On Click () tombol Prev (<)
    public void PrevSlide()
    {
        if (slides == null) return;
        if (indexSekarang > 0)
        {
            MulaiTransisi(indexSekarang - 1, -1);
        }
    }

    private void MulaiTransisi(int indexBaru, int arah)
    {
        Inisialisasi();
        _sedangTransisi = false;

        // Rapikan posisi slide lain jika pemain mengklik tombol dengan cepat
        ResetSemuaSlideKe(indexSekarang);

        int indexLama = indexSekarang;
        indexSekarang = indexBaru;
        UpdateTombolDanTeks();

        if (slides == null || indexLama < 0 || indexLama >= slides.Length || indexBaru < 0 || indexBaru >= slides.Length)
            return;

        GameObject slideLama = slides[indexLama];
        GameObject slideBaru = slides[indexBaru];
        if (slideLama == null || slideBaru == null)
        {
            ResetSemuaSlideKe(indexBaru);
            return;
        }

        _transisiIndexLama = indexLama;
        _transisiIndexBaru = indexBaru;
        _transisiWaktu = 0f;

        _posAwalLama = posisiAwal[indexLama];
        _posTargetLama = _posAwalLama - new Vector2(arah * jarakGeser, 0f);

        _posMulaiBaru = posisiAwal[indexBaru] + new Vector2(arah * jarakGeser, 0f);
        _posTargetBaru = posisiAwal[indexBaru];

        // Siapkan slide baru sebelum animasi dimulai
        slideBaru.SetActive(true);
        if (canvasGroups[indexBaru] != null) canvasGroups[indexBaru].alpha = 0f;
        if (rectTransforms[indexBaru] != null) rectTransforms[indexBaru].anchoredPosition = _posMulaiBaru;

        if (durasiTransisi <= 0.0001f)
        {
            SelesaikanTransisi();
            return;
        }

        _sedangTransisi = true;
    }

    private void UpdateTransisi(float dt)
    {
        if (slides == null || _transisiIndexLama < 0 || _transisiIndexBaru < 0)
        {
            _sedangTransisi = false;
            return;
        }

        _transisiWaktu += dt;
        float t = Mathf.Clamp01(_transisiWaktu / Mathf.Max(0.0001f, durasiTransisi));
        float smoothT = Mathf.SmoothStep(0f, 1f, t);

        CanvasGroup cgLama = canvasGroups[_transisiIndexLama];
        CanvasGroup cgBaru = canvasGroups[_transisiIndexBaru];
        RectTransform rtLama = rectTransforms[_transisiIndexLama];
        RectTransform rtBaru = rectTransforms[_transisiIndexBaru];

        // Slide lama memudar & bergeser keluar
        if (cgLama != null) cgLama.alpha = 1f - smoothT;
        if (rtLama != null) rtLama.anchoredPosition = Vector2.Lerp(_posAwalLama, _posTargetLama, smoothT);

        // Slide baru muncul & bergeser masuk ke tengah
        if (cgBaru != null) cgBaru.alpha = smoothT;
        if (rtBaru != null) rtBaru.anchoredPosition = Vector2.Lerp(_posMulaiBaru, _posTargetBaru, smoothT);

        if (t >= 1f)
        {
            SelesaikanTransisi();
        }
    }

    private void SelesaikanTransisi()
    {
        _sedangTransisi = false;

        if (slides == null) return;

        if (_transisiIndexLama >= 0 && _transisiIndexLama < slides.Length && slides[_transisiIndexLama] != null)
        {
            slides[_transisiIndexLama].SetActive(false);
            if (canvasGroups[_transisiIndexLama] != null) canvasGroups[_transisiIndexLama].alpha = 1f;
            if (rectTransforms[_transisiIndexLama] != null) rectTransforms[_transisiIndexLama].anchoredPosition = _posAwalLama;
        }

        if (_transisiIndexBaru >= 0 && _transisiIndexBaru < slides.Length && slides[_transisiIndexBaru] != null)
        {
            slides[_transisiIndexBaru].SetActive(true);
            if (canvasGroups[_transisiIndexBaru] != null) canvasGroups[_transisiIndexBaru].alpha = 1f;
            if (rectTransforms[_transisiIndexBaru] != null) rectTransforms[_transisiIndexBaru].anchoredPosition = _posTargetBaru;
        }
    }

    private void ResetSemuaSlideKe(int indexAktif)
    {
        if (slides == null) return;

        for (int i = 0; i < slides.Length; i++)
        {
            if (slides[i] == null) continue;

            bool aktif = (i == indexAktif);
            slides[i].SetActive(aktif);
            canvasGroups[i].alpha = 1f;
            rectTransforms[i].anchoredPosition = posisiAwal[i];
        }
    }

    private void UpdateTombolDanTeks()
    {
        if (tombolPrev != null) tombolPrev.gameObject.SetActive(indexSekarang > 0);
        if (tombolNext != null) tombolNext.gameObject.SetActive(indexSekarang < slides.Length - 1);

        if (teksHalaman != null)
        {
            teksHalaman.text = (indexSekarang + 1) + " / " + slides.Length;
        }
    }
}

/// <summary>
/// Alias kompatibilitas jika ada komponen yang merujuk TutorialSlideshow.
/// </summary>
public class TutorialSlideshow : Slideshow
{
}