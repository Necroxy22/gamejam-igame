using CuriesCrucible.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CuriesCrucible.EditorTools
{
    /// <summary>
    /// Editor tool untuk membangun atau memverifikasi struktur UI Prolog Tutorial di Scene
    /// secara permanen (Edit Mode), dan menghubungkan semua referensi Inspector
    /// ke PrologueTutorialManager tanpa auto-generate saat runtime.
    ///
    /// Menu: Tools → Curie's Crucible → Setup Prologue Tutorial UI.
    /// </summary>
    public static class PrologueTutorialUISetup
    {
        const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        const string CinzelFontPath = "Assets/Resources/Fonts/Cinzel SDF.asset";

        [MenuItem("Tools/Curie's Crucible/Setup Prologue Tutorial UI", false, 65)]
        public static void Setup()
        {
            PrologueTutorialManager manager = Object.FindObjectOfType<PrologueTutorialManager>();
            if (manager == null)
            {
                if (System.IO.File.Exists(SampleScenePath))
                {
                    EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
                    manager = Object.FindObjectOfType<PrologueTutorialManager>();
                }
            }

            if (manager == null)
            {
                EditorUtility.DisplayDialog(
                    "Setup Prologue Tutorial UI",
                    "PrologueTutorialManager tidak ditemukan di scene! Pastikan ada GameManager dengan script PrologueTutorialManager.",
                    "OK");
                return;
            }

            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CinzelFontPath);

            // 1. Dapatkan atau Buat Canvas Khusus Tutorial (Prologue_Tutorial_Canvas)
            Canvas canvas = manager.tutorialCanvas;
            if (canvas == null)
            {
                GameObject canvasGo = GameObject.Find("Prologue_Tutorial_Canvas");
                if (canvasGo != null)
                {
                    canvas = canvasGo.GetComponent<Canvas>();
                }
                else
                {
                    canvasGo = new GameObject("Prologue_Tutorial_Canvas");
                    canvas = canvasGo.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 500; // Selalu di atas gameplay & kartu

                    CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920, 1080);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    scaler.matchWidthOrHeight = 0.5f;

                    canvasGo.AddComponent<GraphicRaycaster>();
                    Undo.RegisterCreatedObjectUndo(canvasGo, "Create Prologue Tutorial Canvas");
                }
            }

            Transform cTrans = canvas.transform;
            Color dimmerColor = new Color(0.02f, 0.02f, 0.04f, 0.38f);
            Color goldColor = new Color(1f, 0.88f, 0.45f, 1f);
            Color darkBoxColor = new Color(0.08f, 0.10f, 0.14f, 0.94f);

            // 2. Dimmers
            RectTransform dimTop = EnsureChildRect(cTrans, "Dimmer_Top");
            SetImageColor(dimTop, dimmerColor);

            RectTransform dimBottom = EnsureChildRect(cTrans, "Dimmer_Bottom");
            SetImageColor(dimBottom, dimmerColor);

            RectTransform dimLeft = EnsureChildRect(cTrans, "Dimmer_Left");
            SetImageColor(dimLeft, dimmerColor);

            RectTransform dimRight = EnsureChildRect(cTrans, "Dimmer_Right");
            SetImageColor(dimRight, dimmerColor);

            RectTransform dimFull = EnsureChildRect(cTrans, "Dimmer_Full");
            SetImageColor(dimFull, dimmerColor);
            SetStretch(dimFull);
            dimFull.gameObject.SetActive(false);

            // 3. Spotlight Frame & 4 Borders
            RectTransform spotlight = EnsureChildRect(cTrans, "Spotlight_Frame");
            spotlight.sizeDelta = new Vector2(150, 150);
            RectTransform bTop = EnsureChildRect(spotlight, "Border_Top");
            RectTransform bBottom = EnsureChildRect(spotlight, "Border_Bottom");
            RectTransform bLeft = EnsureChildRect(spotlight, "Border_Left");
            RectTransform bRight = EnsureChildRect(spotlight, "Border_Right");

            SetImageColor(bTop, goldColor);
            SetImageColor(bBottom, goldColor);
            SetImageColor(bLeft, goldColor);
            SetImageColor(bRight, goldColor);

            // Posisi border spotlight default
            bTop.anchorMin = new Vector2(0, 1); bTop.anchorMax = new Vector2(1, 1);
            bTop.pivot = new Vector2(0.5f, 1); bTop.sizeDelta = new Vector2(0, 4); bTop.anchoredPosition = Vector2.zero;

            bBottom.anchorMin = new Vector2(0, 0); bBottom.anchorMax = new Vector2(1, 0);
            bBottom.pivot = new Vector2(0.5f, 0); bBottom.sizeDelta = new Vector2(0, 4); bBottom.anchoredPosition = Vector2.zero;

            bLeft.anchorMin = new Vector2(0, 0); bLeft.anchorMax = new Vector2(0, 1);
            bLeft.pivot = new Vector2(0, 0.5f); bLeft.sizeDelta = new Vector2(4, 0); bLeft.anchoredPosition = Vector2.zero;

            bRight.anchorMin = new Vector2(1, 0); bRight.anchorMax = new Vector2(1, 1);
            bRight.pivot = new Vector2(1, 0.5f); bRight.sizeDelta = new Vector2(4, 0); bRight.anchoredPosition = Vector2.zero;

            Image[] borders = new Image[]
            {
                bTop.GetComponent<Image>(),
                bBottom.GetComponent<Image>(),
                bLeft.GetComponent<Image>(),
                bRight.GetComponent<Image>()
            };
            spotlight.gameObject.SetActive(false);

            // 4. Screen Fade Overlay
            RectTransform fadeRt = EnsureChildRect(cTrans, "Screen_Fade_Overlay");
            Image fadeImg = SetImageColor(fadeRt, new Color(0, 0, 0, 0));
            fadeImg.raycastTarget = false;
            SetStretch(fadeRt);

            // 5. Speech Bubble Marie
            RectTransform sbRt = EnsureChildRect(cTrans, "Marie_SpeechBubble");
            sbRt.anchorMin = new Vector2(0.5f, 0.15f);
            sbRt.anchorMax = new Vector2(0.5f, 0.15f);
            sbRt.pivot = new Vector2(0.5f, 0.5f);
            sbRt.sizeDelta = new Vector2(760, 160);
            SetImageColor(sbRt, darkBoxColor);
            CanvasGroup sbCg = sbRt.GetComponent<CanvasGroup>();
            if (sbCg == null) sbCg = sbRt.gameObject.AddComponent<CanvasGroup>();

            RectTransform sbTitleRt = EnsureChildRect(sbRt, "Title");
            sbTitleRt.anchorMin = new Vector2(0, 1); sbTitleRt.anchorMax = new Vector2(1, 1);
            sbTitleRt.pivot = new Vector2(0.5f, 1);
            sbTitleRt.sizeDelta = new Vector2(-40, 35);
            sbTitleRt.anchoredPosition = new Vector2(0, -15);
            TextMeshProUGUI sbTitle = EnsureTMP(sbTitleRt, fontAsset, 18, goldColor, FontStyles.Bold);
            sbTitle.text = "MARIE CURIE  -  WIZARD ALKEMIS";

            RectTransform sbBodyRt = EnsureChildRect(sbRt, "Body");
            sbBodyRt.anchorMin = new Vector2(0, 0); sbBodyRt.anchorMax = new Vector2(1, 1);
            sbBodyRt.pivot = new Vector2(0.5f, 0.5f);
            sbBodyRt.offsetMin = new Vector2(25, 15);
            sbBodyRt.offsetMax = new Vector2(-25, -55);
            TextMeshProUGUI sbBody = EnsureTMP(sbBodyRt, fontAsset, 16, Color.white, FontStyles.Normal);
            sbBody.enableWordWrapping = true;
            sbBody.text = "Dialog tutorial...";
            sbRt.gameObject.SetActive(false);

            // 6. Instruction Box
            RectTransform ibRt = EnsureChildRect(cTrans, "Instruction_Box");
            ibRt.anchorMin = new Vector2(0.5f, 0.22f);
            ibRt.anchorMax = new Vector2(0.5f, 0.22f);
            ibRt.pivot = new Vector2(0.5f, 0.5f);
            ibRt.sizeDelta = new Vector2(720, 190);
            SetImageColor(ibRt, darkBoxColor);

            RectTransform ibBadgeRt = EnsureChildRect(ibRt, "Badge");
            ibBadgeRt.anchorMin = new Vector2(0, 1); ibBadgeRt.anchorMax = new Vector2(1, 1);
            ibBadgeRt.pivot = new Vector2(0.5f, 1);
            ibBadgeRt.sizeDelta = new Vector2(-40, 25);
            ibBadgeRt.anchoredPosition = new Vector2(0, -12);
            TextMeshProUGUI ibBadge = EnsureTMP(ibBadgeRt, fontAsset, 13, goldColor, FontStyles.Bold);
            ibBadge.text = "LANGKAH 1 DARI 8";

            RectTransform ibTitleRt = EnsureChildRect(ibRt, "Title");
            ibTitleRt.anchorMin = new Vector2(0, 1); ibTitleRt.anchorMax = new Vector2(1, 1);
            ibTitleRt.pivot = new Vector2(0.5f, 1);
            ibTitleRt.sizeDelta = new Vector2(-40, 35);
            ibTitleRt.anchoredPosition = new Vector2(0, -38);
            TextMeshProUGUI ibTitle = EnsureTMP(ibTitleRt, fontAsset, 19, goldColor, FontStyles.Bold);
            ibTitle.text = "JUDUL LANGKAH";

            RectTransform ibBodyRt = EnsureChildRect(ibRt, "Body");
            ibBodyRt.anchorMin = new Vector2(0, 0); ibBodyRt.anchorMax = new Vector2(1, 1);
            ibBodyRt.pivot = new Vector2(0.5f, 0.5f);
            ibBodyRt.offsetMin = new Vector2(25, 55);
            ibBodyRt.offsetMax = new Vector2(-25, -78);
            TextMeshProUGUI ibBody = EnsureTMP(ibBodyRt, fontAsset, 15, Color.white, FontStyles.Normal);
            ibBody.enableWordWrapping = true;
            ibBody.text = "Petunjuk instruksi...";

            RectTransform ibBtnRt = EnsureChildRect(ibRt, "Continue_Button");
            ibBtnRt.anchorMin = new Vector2(0.5f, 0);
            ibBtnRt.anchorMax = new Vector2(0.5f, 0);
            ibBtnRt.pivot = new Vector2(0.5f, 0);
            ibBtnRt.sizeDelta = new Vector2(200, 38);
            ibBtnRt.anchoredPosition = new Vector2(0, 12);
            SetImageColor(ibBtnRt, new Color(0.18f, 0.22f, 0.30f, 0.95f));
            Button ibBtn = ibBtnRt.GetComponent<Button>();
            if (ibBtn == null) ibBtn = ibBtnRt.gameObject.AddComponent<Button>();

            RectTransform ibBtnTextRt = EnsureChildRect(ibBtnRt, "Text");
            SetStretch(ibBtnTextRt);
            TextMeshProUGUI ibBtnLabel = EnsureTMP(ibBtnTextRt, fontAsset, 14, goldColor, FontStyles.Bold);
            ibBtnLabel.alignment = TextAlignmentOptions.Center;
            ibBtnLabel.text = "LANJUT  [SPACE]";
            ibRt.gameObject.SetActive(false);

            // 7. Skip Button
            RectTransform skipRt = EnsureChildRect(cTrans, "Skip_Button");
            skipRt.anchorMin = new Vector2(1, 1);
            skipRt.anchorMax = new Vector2(1, 1);
            skipRt.pivot = new Vector2(1, 1);
            skipRt.sizeDelta = new Vector2(220, 42);
            skipRt.anchoredPosition = new Vector2(-25, -25);
            SetImageColor(skipRt, new Color(0.12f, 0.14f, 0.18f, 0.85f));
            Button skipBtn = skipRt.GetComponent<Button>();
            if (skipBtn == null) skipBtn = skipRt.gameObject.AddComponent<Button>();

            RectTransform skipTextRt = EnsureChildRect(skipRt, "Text");
            SetStretch(skipTextRt);
            TextMeshProUGUI skipLabel = EnsureTMP(skipTextRt, fontAsset, 13, new Color(0.85f, 0.85f, 0.85f, 1f), FontStyles.Normal);
            skipLabel.alignment = TextAlignmentOptions.Center;
            skipLabel.text = "LEWATI TUTORIAL  [ESC]";
            skipRt.gameObject.SetActive(false);

            // 8. Assign Seluruh Referensi ke PrologueTutorialManager
            Undo.RecordObject(manager, "Wire Prologue Tutorial UI References");
            manager.tutorialCanvas = canvas;
            manager.dimmerTop = dimTop;
            manager.dimmerBottom = dimBottom;
            manager.dimmerLeft = dimLeft;
            manager.dimmerRight = dimRight;
            manager.dimmerFull = dimFull;
            manager.spotlightFrame = spotlight;
            manager.spotlightBorders = borders;
            manager.screenFadeOverlay = fadeImg;

            manager.speechBubbleRoot = sbRt.gameObject;
            manager.speechBubbleCanvasGroup = sbCg;
            manager.speechBubbleTitleText = sbTitle;
            manager.speechBubbleBodyText = sbBody;

            manager.instructionBoxRoot = ibRt.gameObject;
            manager.instructionStepBadge = ibBadge;
            manager.instructionTitleText = ibTitle;
            manager.instructionBodyText = ibBody;
            manager.instructionContinueButton = ibBtn;
            manager.instructionContinueLabel = ibBtnLabel;

            manager.skipButtonRoot = skipRt.gameObject;
            manager.skipButton = skipBtn;

            EditorUtility.SetDirty(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            EditorSceneManager.SaveScene(manager.gameObject.scene);
            AssetDatabase.SaveAssets();

            string report =
                "Setup UI Prolog Tutorial Selesai!\n\n" +
                "Canvas: " + canvas.gameObject.name + "\n" +
                "- Dimmers: Top, Bottom, Left, Right, Full\n" +
                "- Spotlight Frame (4 Borders)\n" +
                "- Screen Fade Overlay\n" +
                "- Marie Speech Bubble (Title, Body, CanvasGroup)\n" +
                "- Instruction Box (Badge, Title, Body, Continue Button)\n" +
                "- Skip Button\n\n" +
                "Semua referensi berhasil di-wire ke PrologueTutorialManager pada " + manager.gameObject.name + "!";

            Debug.Log("[PrologueTutorialSetup] " + report.Replace("\n", " | "));
            EditorUtility.DisplayDialog("Setup Prologue Tutorial UI", report, "OK");
        }

        static RectTransform EnsureChildRect(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child == null)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(parent, false);
                return go.AddComponent<RectTransform>();
            }
            RectTransform rt = child.GetComponent<RectTransform>();
            if (rt == null) rt = child.gameObject.AddComponent<RectTransform>();
            return rt;
        }

        static Image SetImageColor(RectTransform rt, Color color)
        {
            Image img = rt.GetComponent<Image>();
            if (img == null) img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        static void SetStretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static TextMeshProUGUI EnsureTMP(RectTransform rt, TMP_FontAsset font, float size, Color color, FontStyles style)
        {
            TextMeshProUGUI tmp = rt.GetComponent<TextMeshProUGUI>();
            if (tmp == null) tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            return tmp;
        }
    }
}
