using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Standalone extension for MuseumExhibitInteractions: does NOT replace the existing
// View/Grab manager or the four independent educational Explore scripts.
// Install on the same GameObject as MuseumExhibitInteractions.
[DisallowMultipleComponent]
[RequireComponent(typeof(MuseumExhibitInteractions))]
public sealed class MuseumInventoryUI : MonoBehaviour
{
    [Header("Controls")]
    [Tooltip("The inventory opens with I in the XR Device Simulator. A world-space Inventory button also works on Quest.")]
    public bool allowKeyboardShortcut = true;
    [Tooltip("Rotate the selected 3D inventory model automatically.")]
    public bool rotatePreview = true;
    [Range(0f, 60f)] public float previewRotationSpeed = 18f;

    [Header("Appearance")]
    [Range(0.0007f, 0.0015f)] public float uiWorldScale = .001f;

    readonly List<StoredArtifact> stored = new List<StoredArtifact>();
    MuseumExhibitInteractions manager;
    TMP_FontAsset font;

    Transform activeMenu;
    Transform activeTitle;
    MuseumExhibitInteractions.Exhibit displayedExhibit;
    Button storeButton;
    TMP_Text storeText;
    Button inventoryButton;
    readonly HashSet<int> styledButtonIds = new HashSet<int>();

    GameObject inventoryCanvas;
    RectTransform inventoryRect;
    GameObject previewRoot;
    Transform hiddenMenu;
    GameObject hiddenViewerPreview;
    bool menuWasVisible;
    bool inventoryOpen;
    int selectedIndex;

    Texture2D roundedTexture;
    Sprite roundedSprite;

    readonly Color backgroundColor = new Color(.055f, .083f, .135f, .98f);
    readonly Color panelColor = new Color(.082f, .13f, .195f, .98f);
    readonly Color cardColor = new Color(.11f, .18f, .255f, 1f);
    readonly Color primaryColor = new Color(.09f, .43f, .56f, 1f);
    readonly Color storeColor = new Color(.10f, .48f, .37f, 1f);
    readonly Color accentColor = new Color(.29f, .83f, .80f, 1f);
    readonly Color mutedColor = new Color(.72f, .81f, .87f, 1f);

    sealed class StoredArtifact
    {
        public MuseumExhibitInteractions.Exhibit exhibit;
        public string title;
        public string description;
    }

    void Awake()
    {
        manager = GetComponent<MuseumExhibitInteractions>();
        if (manager.exhibits != null)
        {
            foreach (var e in manager.exhibits)
            {
                if (e != null && e.existingDescription != null && e.existingDescription.font != null)
                {
                    font = e.existingDescription.font;
                    break;
                }
            }
        }
        if (font == null) font = TMP_Settings.defaultFontAsset;
        CreateRoundedSprite();
    }

    void Update()
    {
        // Unlike UnityEngine.Input.GetKeyDown, this works when Unity is configured
        // to use the new Input System only (as in the XR project).
        if (allowKeyboardShortcut && Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame)
            ToggleInventory();

        if (inventoryOpen && rotatePreview && previewRoot != null)
            previewRoot.transform.Rotate(Vector3.up, previewRotationSpeed * Time.deltaTime, Space.Self);
    }

    void LateUpdate()
    {
        if (inventoryOpen || manager == null || !manager.isActiveAndEnabled) return;

        Transform menu = transform.Find("Exhibit Interaction Menu (Runtime)");
        if (menu == null || !menu.gameObject.activeInHierarchy) return;
        var title = FindActive(menu, "Title");
        var grab = FindActive(menu, "Grab");
        var desc = FindActive(menu, "Description");
        var returnButton = FindActive(menu, "Return to stand");
        if (title == null || grab == null || desc == null || returnButton == null)
        {
            EnhanceViewerOrGrabMenu(menu);
            return;
        }

        TMP_Text titleText = title.GetComponent<TMP_Text>();
        if (titleText == null) return;
        var exhibit = FindExhibit(titleText.text);
        if (exhibit == null) return;

        // The original manager destroys and rebuilds Title on each menu opening.
        if (activeTitle != title || activeMenu != menu || displayedExhibit != exhibit || storeButton == null)
        {
            activeTitle = title;
            activeMenu = menu;
            displayedExhibit = exhibit;
            storeButton = null;
            storeText = null;
            inventoryButton = null;
            styledButtonIds.Clear();
            StyleBackdrop(menu);
            AddInventoryActions(menu);
        }

        // Explore extensions create additional buttons in their own LateUpdate.
        // Rescan safely: never touch OnClick listeners installed by those scripts.
        foreach (Transform child in menu)
        {
            if (!child.gameObject.activeInHierarchy) continue;
            Button b = child.GetComponent<Button>();
            if (b == null) continue;
            StyleExistingButton(b);
            AlignButton(child);
        }
        RefreshStoreButton();
    }

    void EnhanceViewerOrGrabMenu(Transform menu)
    {
        // The View and Grab-ready panels are built by the original script.
        // Give them the same rounded, high-contrast style without moving their
        // functional buttons or altering their original event listeners.
        var viewerHelp = FindActive(menu, "Help");
        var grabInstructions = FindActive(menu, "Instructions");
        bool viewer = viewerHelp != null && FindActive(menu, "Left") != null;
        bool grabReady = grabInstructions != null && FindActive(menu, "Cancel") != null;
        if (!viewer && !grabReady) return;
        Transform identity = viewer ? FindActive(menu, "Title") : grabInstructions;
        if (identity != activeTitle || activeMenu != menu)
        {
            activeTitle = identity;
            activeMenu = menu;
            storeButton = null;
            inventoryButton = null;
            displayedExhibit = null;
            styledButtonIds.Clear();
            var background = FindActive(menu, "Background") as RectTransform;
            if (background != null)
            {
                var image = background.GetComponent<Image>();
                if (image != null)
                {
                    image.sprite = roundedSprite;
                    image.type = Image.Type.Sliced;
                    image.color = backgroundColor;
                    image.raycastTarget = false;
                }
                Panel("Viewer Accent", background, new Vector2(0, viewer ? 125 : 85),
                    new Vector2(730, 5), accentColor);
            }
        }
        foreach (Transform child in menu)
        {
            if (!child.gameObject.activeInHierarchy) continue;
            Button b = child.GetComponent<Button>();
            if (b == null) continue;
            StyleExistingButton(b);
            var rect = child as RectTransform;
            if (rect == null) continue;
            if (viewer)
            {
                if (child.name == "Left" || child.name == "Right" ||
                    child.name == "Up" || child.name == "Down" || child.name == "Reset")
                    rect.sizeDelta = new Vector2(150, 70);
                else
                    rect.sizeDelta = new Vector2(rect.sizeDelta.x, 70);
            }
            else if (child.name == "Cancel") rect.sizeDelta = new Vector2(265, 76);
            TMP_Text t = child.GetComponentInChildren<TMP_Text>(true);
            if (t != null) t.rectTransform.sizeDelta = rect.sizeDelta - new Vector2(12, 8);
        }
    }

    MuseumExhibitInteractions.Exhibit FindExhibit(string title)
    {
        if (manager.exhibits == null) return null;
        foreach (var e in manager.exhibits)
            if (e != null && e.interactable != null && e.title == title) return e;
        return null;
    }

    static Transform FindActive(Transform root, string name)
    {
        foreach (Transform child in root)
            if (child.gameObject.activeInHierarchy && child.name == name) return child;
        return null;
    }

    void CreateRoundedSprite()
    {
        const int n = 64;
        const float radius = 15f;
        roundedTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
        roundedTexture.name = "MuseumTwin Rounded UI";
        roundedTexture.wrapMode = TextureWrapMode.Clamp;
        roundedTexture.filterMode = FilterMode.Bilinear;
        Color32[] pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float cx = Mathf.Clamp(x + .5f, radius, n - radius);
            float cy = Mathf.Clamp(y + .5f, radius, n - radius);
            float distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
            float a = Mathf.Clamp01(radius + .5f - distance);
            pixels[y * n + x] = new Color(1f, 1f, 1f, a);
        }
        roundedTexture.SetPixels32(pixels);
        roundedTexture.Apply(false);
        roundedSprite = Sprite.Create(roundedTexture, new Rect(0, 0, n, n),
            new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect,
            new Vector4(16, 16, 16, 16));
        roundedSprite.name = "MuseumTwin Rounded 9-Slice";
    }

    static RectTransform Rect(string name, Transform parent, Vector2 center, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
        r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = center;
        r.sizeDelta = size;
        return r;
    }

    Image Panel(string name, Transform parent, Vector2 center, Vector2 size, Color tint)
    {
        var rect = Rect(name, parent, center, size);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = roundedSprite;
        image.type = Image.Type.Sliced;
        image.color = tint;
        image.raycastTarget = false;
        return image;
    }

    TMP_Text Text(string name, Transform parent, string value, Vector2 center, Vector2 size,
        float fontSize, Color tint, TextAlignmentOptions alignment = TextAlignmentOptions.Center,
        float minSize = 17f)
    {
        var rect = Rect(name, parent, center, size);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = value;
        label.fontSize = fontSize;
        label.fontSizeMin = minSize;
        label.fontSizeMax = fontSize;
        label.enableAutoSizing = true;
        label.color = tint;
        label.alignment = alignment;
        label.overflowMode = TextOverflowModes.Truncate;
        label.raycastTarget = false;
        return label;
    }

    Button NewButton(string name, string label, Transform parent, Vector2 center,
        Vector2 size, Color tint, UnityEngine.Events.UnityAction onClick, out TMP_Text text)
    {
        var rect = Rect(name, parent, center, size);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = roundedSprite;
        image.type = Image.Type.Sliced;
        image.color = tint;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        var colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(.78f, 1f, .96f);
        colors.pressedColor = new Color(.58f, .82f, .84f);
        colors.selectedColor = Color.white;
        button.colors = colors;
        var nav = button.navigation;
        nav.mode = Navigation.Mode.None;
        button.navigation = nav;
        button.onClick.AddListener(onClick);
        text = Text("Text", rect, label, Vector2.zero, size - new Vector2(12, 12),
            size.y >= 65 ? 29f : 24f, Color.white, TextAlignmentOptions.Center, 19f);
        return button;
    }

    void StyleBackdrop(Transform menu)
    {
        var root = (RectTransform)menu;
        root.sizeDelta = new Vector2(820, 690);
        var bg = FindActive(menu, "Background") as RectTransform;
        if (bg == null) return;
        bg.anchoredPosition = new Vector2(0, -55);
        bg.sizeDelta = new Vector2(820, 615);
        var image = bg.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = roundedSprite;
            image.type = Image.Type.Sliced;
            image.color = backgroundColor;
            image.raycastTarget = false;
        }
        // Put all ornaments UNDER UI text, since they are children of Background.
        Panel("Accent Strip", bg, new Vector2(0, 295), new Vector2(745, 5), accentColor);
        Text("Museum Header", bg, "MUSEUMTWIN   /   EXHIBIT COLLECTION",
            new Vector2(-125, 268), new Vector2(600, 33), 19,
            accentColor, TextAlignmentOptions.Left, 16f);
        Panel("Description Backing", bg, new Vector2(0, 64),
            new Vector2(756, 192), panelColor);
        Panel("Bottom Divider", bg, new Vector2(0, -218),
            new Vector2(730, 2), new Color(.23f, .39f, .46f, .62f));

        var title = FindActive(menu, "Title") as RectTransform;
        if (title != null)
        {
            title.anchoredPosition = new Vector2(0, 168);
            title.sizeDelta = new Vector2(745, 66);
            var t = title.GetComponent<TMP_Text>();
            if (t != null) { t.fontSize = 41; t.fontSizeMax = 41; t.color = Color.white; }
        }
        var description = FindActive(menu, "Description") as RectTransform;
        if (description != null)
        {
            description.anchoredPosition = new Vector2(0, 22);
            description.sizeDelta = new Vector2(710, 173);
            var t = description.GetComponent<TMP_Text>();
            if (t != null)
            {
                t.fontSize = 27;
                t.fontSizeMax = 27;
                t.fontSizeMin = 18;
                t.enableAutoSizing = true;
                t.color = mutedColor;
                t.alignment = TextAlignmentOptions.TopLeft;
            }
        }
    }

    void AddInventoryActions(Transform menu)
    {
        storeButton = NewButton("Inventory Store", "Store", menu,
            new Vector2(-145, -301), new Vector2(262, 66), storeColor,
            StoreCurrent, out storeText);
        inventoryButton = NewButton("Inventory Open", "Inventory [I]", menu,
            new Vector2(145, -301), new Vector2(262, 66), primaryColor,
            OpenInventory, out _);
    }

    void StyleExistingButton(Button button)
    {
        int id = button.GetInstanceID();
        if (!styledButtonIds.Add(id)) return;
        var image = button.GetComponent<Image>();
        if (image != null)
        {
            image.sprite = roundedSprite;
            image.type = Image.Type.Sliced;
            image.color = button == storeButton ? storeColor : primaryColor;
        }
        var text = button.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            text.color = Color.white;
            text.fontSize = 29;
            text.fontSizeMax = 29;
            text.fontSizeMin = 18;
            text.enableAutoSizing = true;
            text.raycastTarget = false;
        }
    }

    static bool IsSecondaryAction(string name)
    {
        return name == "Return to stand" || name == "Explore Mammoth" ||
            name == "Boat Previous" || name == "Boat Explore" || name == "Boat Next" ||
            name == "Sundial Earlier" || name == "Sundial Explore" || name == "Sundial Later" ||
            name == "Amphora Explore";
    }

    void AlignButton(Transform item)
    {
        var rect = item as RectTransform;
        if (rect == null) return;
        if (item.name == "View" || item.name == "Grab" || item.name == "Close")
        {
            rect.sizeDelta = new Vector2(210, 83);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -140);
        }
        else if (IsSecondaryAction(item.name))
        {
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 62);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -226);
        }
        else if (item.name == "Inventory Store" || item.name == "Inventory Open")
        {
            rect.anchoredPosition = new Vector2(item.name == "Inventory Store" ? -145 : 145, -301);
            rect.sizeDelta = new Vector2(262, 66);
        }
        var t = item.GetComponentInChildren<TMP_Text>(true);
        if (t != null && (item.name == "View" || item.name == "Grab" || item.name == "Close" ||
                          IsSecondaryAction(item.name)))
        {
            var textRect = t.rectTransform;
            textRect.sizeDelta = rect.sizeDelta - new Vector2(12, 8);
        }
    }

    bool HasStored(MuseumExhibitInteractions.Exhibit e)
    {
        foreach (var item in stored) if (item.exhibit == e) return true;
        return false;
    }

    void RefreshStoreButton()
    {
        if (storeButton == null || displayedExhibit == null) return;
        bool isStored = HasStored(displayedExhibit);
        storeButton.interactable = !isStored;
        if (storeText != null) storeText.text = isStored ? "Stored" : "Store";
    }

    void StoreCurrent()
    {
        var exhibit = displayedExhibit;
        if (exhibit == null || HasStored(exhibit)) return;
        string desc = exhibit.existingDescription != null
            ? exhibit.existingDescription.text : exhibit.title;
        stored.Add(new StoredArtifact
        {
            exhibit = exhibit,
            title = exhibit.title,
            description = desc
        });
        RefreshStoreButton();
        Debug.Log("MuseumTwin Inventory: stored " + exhibit.title);
    }

    void ToggleInventory()
    {
        if (inventoryOpen) CloseInventory();
        else OpenInventory();
    }

    void OpenInventory()
    {
        if (inventoryOpen) return;
        Camera camera = manager != null && manager.xrCamera != null
            ? manager.xrCamera : Camera.main;
        if (camera == null)
        {
            Debug.LogWarning("MuseumTwin Inventory: no active XR camera found.");
            return;
        }
        BuildInventoryCanvas(camera);
        Transform menu = transform.Find("Exhibit Interaction Menu (Runtime)");
        hiddenMenu = menu;
        menuWasVisible = menu != null && menu.gameObject.activeInHierarchy;
        if (menuWasVisible) menu.gameObject.SetActive(false);

        var viewer = GameObject.Find("Exhibit Preview (Runtime)");
        if (viewer != null && viewer.activeSelf)
        {
            hiddenViewerPreview = viewer;
            hiddenViewerPreview.SetActive(false);
        }

        MuseumPanelPlacement.FindAnchor(camera, out var p, out var rotation);
        inventoryRect.SetPositionAndRotation(p + rotation * new Vector3(0, .02f, .12f), rotation);
        inventoryRect.localScale = Vector3.one * uiWorldScale;
        inventoryCanvas.SetActive(true);
        inventoryOpen = true;
        selectedIndex = Mathf.Clamp(selectedIndex, 0, Mathf.Max(0, stored.Count - 1));
        RefreshInventory();
    }

    void BuildInventoryCanvas(Camera camera)
    {
        if (inventoryCanvas != null)
        {
            inventoryCanvas.GetComponent<Canvas>().worldCamera = camera;
            return;
        }
        inventoryCanvas = new GameObject("Museum Inventory (Runtime)",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(TrackedDeviceGraphicRaycaster));
        inventoryCanvas.transform.SetParent(transform, false);
        inventoryRect = inventoryCanvas.GetComponent<RectTransform>();
        inventoryRect.sizeDelta = new Vector2(1120, 720);
        inventoryRect.localScale = Vector3.one * uiWorldScale;
        var canvas = inventoryCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvas.sortingOrder = 90;
        inventoryCanvas.SetActive(false);
    }

    void RefreshInventory()
    {
        if (inventoryRect == null || !inventoryOpen) return;
        DestroyModelPreview();
        for (int i = inventoryRect.childCount - 1; i >= 0; i--)
        {
            var child = inventoryRect.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }

        Panel("Inventory Background", inventoryRect, Vector2.zero,
            new Vector2(1110, 710), backgroundColor);
        Panel("Top Accent", inventoryRect, new Vector2(0, 339),
            new Vector2(1030, 5), accentColor);
        Text("Inventory Title", inventoryRect, "MUSEUMTWIN  /  ARTIFACT INVENTORY",
            new Vector2(-180, 285), new Vector2(700, 60), 38,
            Color.white, TextAlignmentOptions.Left, 28);
        Text("Count", inventoryRect, stored.Count + " / 4 collected",
            new Vector2(360, 284), new Vector2(205, 48), 25, accentColor);
        NewButton("Inventory Close", "Close  [I]", inventoryRect,
            new Vector2(427, -301), new Vector2(207, 63), primaryColor,
            CloseInventory, out _);

        Panel("List Backing", inventoryRect, new Vector2(-319, -5),
            new Vector2(420, 525), panelColor);
        Text("Stored Heading", inventoryRect, "STORED ARTIFACTS",
            new Vector2(-321, 202), new Vector2(365, 40), 25,
            accentColor, TextAlignmentOptions.Left);
        Panel("Preview Backing", inventoryRect, new Vector2(188, -5),
            new Vector2(565, 525), panelColor);
        Text("Preview Heading", inventoryRect, "3D MODEL PREVIEW",
            new Vector2(179, 202), new Vector2(500, 35), 25,
            accentColor, TextAlignmentOptions.Left);

        if (stored.Count == 0)
        {
            Text("Empty Inventory", inventoryRect,
                "No artifacts stored yet.\n\nSelect an exhibit and press Store\nto add its 3D model and description.",
                new Vector2(-320, 3), new Vector2(350, 240), 26,
                mutedColor, TextAlignmentOptions.Center, 20);
            Text("Empty Preview", inventoryRect,
                "Your selected exhibit will appear here.",
                new Vector2(180, 20), new Vector2(445, 170), 27,
                mutedColor);
        }
        else
        {
            for (int i = 0; i < stored.Count; i++)
            {
                int index = i;
                NewButton("Artifact " + (i + 1), stored[i].title,
                    inventoryRect, new Vector2(-320, 121 - i * 95),
                    new Vector2(370, 75), i == selectedIndex ? storeColor : cardColor,
                    () => SelectArtifact(index), out _);
            }
            var selected = stored[Mathf.Clamp(selectedIndex, 0, stored.Count - 1)];
            Text("Selected Title", inventoryRect, selected.title,
                new Vector2(185, 148), new Vector2(494, 50), 30, Color.white);
            Text("Selected Description", inventoryRect, selected.description,
                new Vector2(180, -200), new Vector2(490, 135), 24,
                mutedColor, TextAlignmentOptions.TopLeft, 15);
            BuildModelPreview(selected.exhibit);
        }
        Text("Inventory Hint", inventoryRect,
            "Press I to open or close  |  Select a saved object to inspect it",
            new Vector2(-114, -301), new Vector2(680, 48), 22, mutedColor,
            TextAlignmentOptions.Left, 17);
    }

    void SelectArtifact(int index)
    {
        if (index < 0 || index >= stored.Count) return;
        selectedIndex = index;
        RefreshInventory();
    }

    void BuildModelPreview(MuseumExhibitInteractions.Exhibit exhibit)
    {
        if (exhibit == null || exhibit.visual == null) return;
        previewRoot = new GameObject("Inventory Artifact 3D Preview");
        var group = new GameObject("Centered Meshes");
        group.transform.SetParent(previewRoot.transform, false);
        bool found = false;
        Bounds bounds = default;
        Vector3 visualOrigin = exhibit.visual.position;

        // Reuse meshes/materials from the actual exhibit, without cloning XR
        // interactions, colliders, physics or custom scripts.
        foreach (MeshFilter source in exhibit.visual.GetComponentsInChildren<MeshFilter>(true))
        {
            MeshRenderer sourceRenderer = source.GetComponent<MeshRenderer>();
            if (source.sharedMesh == null || sourceRenderer == null || !sourceRenderer.enabled) continue;
            var copy = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer));
            copy.transform.SetParent(group.transform, false);
            copy.transform.localPosition = source.transform.position - visualOrigin;
            copy.transform.localRotation = source.transform.rotation;
            copy.transform.localScale = source.transform.lossyScale;
            copy.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = copy.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = sourceRenderer.sharedMaterials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (!found) { bounds = renderer.bounds; found = true; }
            else bounds.Encapsulate(renderer.bounds);
        }
        if (!found)
        {
            DestroyModelPreview();
            return;
        }
        group.transform.localPosition = -bounds.center;
        float extent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        previewRoot.transform.SetPositionAndRotation(
            inventoryRect.position + inventoryRect.rotation * new Vector3(.18f, -.01f, -.16f),
            inventoryRect.rotation);
        previewRoot.transform.localScale = Vector3.one * (.24f / Mathf.Max(extent, .001f));
    }

    void DestroyModelPreview()
    {
        if (previewRoot == null) return;
        previewRoot.SetActive(false);
        Destroy(previewRoot);
        previewRoot = null;
    }

    void CloseInventory()
    {
        if (!inventoryOpen) return;
        inventoryOpen = false;
        DestroyModelPreview();
        if (inventoryCanvas != null) inventoryCanvas.SetActive(false);
        if (hiddenMenu != null && menuWasVisible) hiddenMenu.gameObject.SetActive(true);
        if (hiddenViewerPreview != null)
        {
            hiddenViewerPreview.SetActive(true);
            hiddenViewerPreview = null;
        }
        hiddenMenu = null;
        menuWasVisible = false;
    }

    void OnDisable() { CloseInventory(); }

    void OnDestroy()
    {
        DestroyModelPreview();
        if (inventoryCanvas != null) Destroy(inventoryCanvas);
        if (roundedSprite != null) Destroy(roundedSprite);
        if (roundedTexture != null) Destroy(roundedTexture);
    }
}
