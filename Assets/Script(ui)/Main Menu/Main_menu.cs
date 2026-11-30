using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CuriesCrucible.Audio;

public class Main_menu : MonoBehaviour
{
    public GameObject panelOpsi;
    public GameObject panelTutorial;
    public static Main_menu instance;

    void Awake()
    {
        instance = this;
    }

    private void Start()
    {
        panelTutorial = GameObject.FindWithTag("Tutorial");
        panelOpsi = GameObject.FindWithTag("Opsi");
        if (panelOpsi != null)
        {
            panelOpsi.SetActive(false);
        }
        if (panelTutorial != null)
        {
            panelTutorial.SetActive(false);
        }

        // Sambungkan efek suara klik ke seluruh tombol di scene Main Menu
        AttachClickSoundToAllButtons();

#if UNITY_WEBGL && !UNITY_EDITOR
        // Pada platform WebGL, sembunyikan tombol keluar jika ada agar pemain tidak bingung
        GameObject quitBtn = GameObject.Find("quit");
        if (quitBtn != null)
        {
            quitBtn.SetActive(false);
        }
#endif
    }

    void AttachClickSoundToAllButtons()
    {
        Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
        for (int i = 0; i < buttons.Length; i++)
        {
            Button btn = buttons[i];
            if (btn != null && btn.gameObject.scene == gameObject.scene)
            {
                btn.onClick.AddListener(PlayClickSound);
            }
        }
    }

    public void PlayClickSound()
    {
        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.PlayButtonClickSFX();
        }
    }

    public void Main()
    {
        PlayClickSound();
        Time.timeScale = 1f;

        if (GameAudioManager.Instance != null)
            GameAudioManager.Instance.StopBgmForSceneTransition();

        if (Persistentmusic.instance != null)
        {
            GameObject strayMenuMusic = Persistentmusic.instance.gameObject;
            Persistentmusic.instance = null;
            Destroy(strayMenuMusic);
        }

        SceneManager.LoadScene("SampleScene");
    }

    public void Opsi()
    {
        PlayClickSound();
        if (panelOpsi != null)
        {
            panelOpsi.SetActive(true);
        }    
    }

    public void tutupOpsi()
    {
        PlayClickSound();
        if (panelOpsi != null)
        {
            panelOpsi.SetActive(false);
        }    
    }

    public void Keluar()
    {
        PlayClickSound();
#if UNITY_WEBGL
        Debug.Log("[Main_menu] Quit/Keluar di WebGL - fitur quit browser tidak didukung.");
#elif UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void Kredit()
    {
        PlayClickSound();
        Time.timeScale = 1f;
        if (Application.CanStreamedLevelBeLoaded("Credits"))
            SceneManager.LoadScene("Credits");
    }
    
    public void Back()
    {
        PlayClickSound();
        Time.timeScale = 1f;
        SceneManager.LoadScene("Main_Menu");
    }

    public void Tutorial()
    {
        PlayClickSound();
        if (panelTutorial != null)
        {
            panelTutorial.SetActive(true);
        }  
    }

    public void tutupTutorial()
    {
        PlayClickSound();
        if (panelTutorial != null)
        {
            panelTutorial.SetActive(false);
        }  
    }

    public void ToggleFullscreen()
    {
        PlayClickSound();
        Screen.fullScreen = !Screen.fullScreen;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
