using UnityEngine;
using CuriesCrucible.Audio;

public class Persistentmusic : MonoBehaviour
{
    public static Persistentmusic instance;

    void Awake()
    {
        // Nonaktifkan AudioSource lokal agar tidak tumpang tindih dengan GameAudioManager
        AudioSource src = GetComponent<AudioSource>();
        if (src != null)
        {
            src.Stop();
            src.playOnAwake = false;
            src.enabled = false;
        }

        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }
}