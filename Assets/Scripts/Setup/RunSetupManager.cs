using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.SceneManagement;
using System.Collections;


/// <summary>
/// Manages the RunSetupScene: collects parameters, validates them, shows a
/// preview and launches the run.
/// </summary>
public class RunSetupManager : MonoBehaviour
{
    // =============== Inspector
    [Header("UI Toolkit")]
    [SerializeField] private UIDocument uiDocument;

    [Header("Actual 3D Preview")]
    [SerializeField] private GameObject miniMapPreviewPrefab; // prefab (MiniMapCamera + MapManager, etc.)
    private GameObject miniMapPreviewInstance;                 // instance runtime
    [SerializeField] private RenderTexture miniMapRT;

    [Header("Config SO (persistent)")]
    [SerializeField] private RunMapConfigSO config;
    [Header("Preview Map")]
    [SerializeField] private MapManager mapManagerPrefab;
    private MapManager mapManagerInstance;

    // =============== Internal UI references
    private VisualElement root;
    private VisualElement previewVE;      // <VisualElement name="preview">
    private IntegerField widthField,
                         heightField,
                         poiField,
                         workersCountField,
                         enemyCountField;
    private TextField seedField, levelField;
    private Toggle randomSeedToggle;
    private Button validateButton, runButton;
    private Label statusLabel, cellsAvailableLabel, generationDebugLabel;
    private bool isLoadingLevelConfig;
    private int selectedLevel = FirstGeneratedLevel;
    private const int FirstGeneratedLevel = 4;
    /// <summary>Entry just before the first generated level: the laboratory in test mode.</summary>
    private const int SandboxLaboratoryLevel = FirstGeneratedLevel - 1;
    /// <summary>Values edited by hand: no level selected.</summary>
    private const int CustomLevel = -1;
    private const string SandboxLaboratoryLabel = "LABO";
    private bool hasLoadedLevelValues;
    private int loadedWidth, loadedHeight, loadedPoi, loadedWorkers, loadedEnemies;
    private string loadedSeed;

    // =====================================================================
    // LIFECYCLE
    // =====================================================================
    private void Awake()
    {
        root = uiDocument.rootVisualElement;
        previewVE = root.Q<VisualElement>("preview");
        BindUI();
    }

    // =====================================================================
    // UI BINDING
    // =====================================================================
    private void BindUI()
    {
        // Buttons for width
        var widthMinusButton = root.Q<Button>("width-minus-button");
        var widthPlusButton = root.Q<Button>("width-plus-button");
        // Same for other fields...
        var heightMinusButton = root.Q<Button>("height-minus-button");
        var heightPlusButton = root.Q<Button>("height-plus-button");

        var poiMinusButton = root.Q<Button>("poi-minus-button");
        var poiPlusButton = root.Q<Button>("poi-plus-button");

        var workerMinusButton = root.Q<Button>("worker-minus-button");
        var workerPlusButton = root.Q<Button>("worker-plus-button");

        var enemyMinusButton = root.Q<Button>("enemy-minus-button");
        var enemyPlusButton = root.Q<Button>("enemy-plus-button");
        var levelMinusButton = root.Q<Button>("level-minus-button");
        var levelPlusButton = root.Q<Button>("level-plus-button");

        // Grab all UI references
        widthField = root.Q<IntegerField>("width-field");
        heightField = root.Q<IntegerField>("height-field");
        poiField = root.Q<IntegerField>("poi-field");
        workersCountField = root.Q<IntegerField>("worker-count-field");
        enemyCountField = root.Q<IntegerField>("enemy-count-field");
        levelField = root.Q<TextField>("level-field");
        levelField.isDelayed = true;
        seedField = root.Q<TextField>("seed-field");
        randomSeedToggle = root.Q<Toggle>("random-seed-toggle");
        validateButton = root.Q<Button>("validate-button");
        runButton = root.Q<Button>("run-button");
        statusLabel = root.Q<Label>("status-label");
        cellsAvailableLabel = root.Q<Label>("cells-available-label");
        generationDebugLabel = root.Q<Label>("generation-debug-label");
        previewVE = root.Q<VisualElement>("preview");

        widthField.RegisterValueChangedCallback(evt => { UpdateCellsAndConstraints(); MarkCustom(); });
        heightField.RegisterValueChangedCallback(evt => { UpdateCellsAndConstraints(); MarkCustom(); });

        poiField.RegisterValueChangedCallback(evt => { ClampPoi(); MarkCustom(); });
        workersCountField.RegisterValueChangedCallback(evt => MarkCustom());
        enemyCountField.RegisterValueChangedCallback(evt => MarkCustom());
        seedField.RegisterValueChangedCallback(evt => MarkCustom());
        randomSeedToggle.RegisterValueChangedCallback(evt => MarkCustom());
        levelField.RegisterValueChangedCallback(evt =>
        {
            string text = evt.newValue != null ? evt.newValue.Trim() : string.Empty;
            if (text.StartsWith("LAB", System.StringComparison.OrdinalIgnoreCase))
            {
                LoadSelectedLevel(SandboxLaboratoryLevel);
            }
            else if (int.TryParse(text, out int levelNumber))
            {
                LoadSelectedLevel(levelNumber);
            }
        });

        // Callbacks
        widthMinusButton.clicked += () => ChangeFieldValue(widthField, -1, 2);
        widthPlusButton.clicked += () => ChangeFieldValue(widthField, +1);

        heightMinusButton.clicked += () => ChangeFieldValue(heightField, -1, 2);
        heightPlusButton.clicked += () => ChangeFieldValue(heightField, +1);

        poiMinusButton.clicked += () => ChangeFieldValue(poiField, -1, 1, ClampPoi);
        poiPlusButton.clicked += () => ChangeFieldValue(poiField, +1, 1, ClampPoi);

        workerMinusButton.clicked += () => ChangeFieldValue(workersCountField, -1, 0);
        workerPlusButton.clicked += () => ChangeFieldValue(workersCountField, +1);

        enemyMinusButton.clicked += () => ChangeFieldValue(enemyCountField, -1, 0);
        enemyPlusButton.clicked += () => ChangeFieldValue(enemyCountField, +1);
        levelMinusButton.clicked += () => StepSelectedLevel(-1);
        levelPlusButton.clicked += () => StepSelectedLevel(+1);
        validateButton.clicked += Validate;
        runButton.clicked += StartRun;
        randomSeedToggle.RegisterValueChangedCallback(e => seedField.SetEnabled(!e.newValue));

        runButton.SetEnabled(false);
        statusLabel.text = "Waiting for validation…";

        // Pre-fill if a configuration already exists
        if (config != null)
        {
            widthField.value = config.gridWidth;
            heightField.value = config.gridHeight;
            poiField.value = config.poiCount;
            workersCountField.value = config.workersCount;
            enemyCountField.value = config.enemiesCount;
            seedField.value = config.seed;

            // Initialize "Cells Available" with the correct value
            UpdateCellsAndConstraints();
        }

        LoadSelectedLevel(FirstGeneratedLevel);
    }

    private void StepSelectedLevel(int delta)
    {
        if (selectedLevel == CustomLevel)
        {
            LoadSelectedLevel(FirstGeneratedLevel);
            return;
        }

        LoadSelectedLevel(selectedLevel + delta);
    }

    private void LoadSelectedLevel(int levelNumber)
    {
        levelNumber = Mathf.Max(SandboxLaboratoryLevel, levelNumber);
        if (levelNumber == SandboxLaboratoryLevel)
        {
            SelectSandboxLaboratory();
            return;
        }

        selectedLevel = levelNumber;
        levelField.SetValueWithoutNotify(levelNumber.ToString());

        RunProgressManager source = RunProgressManager.Instance != null
            ? RunProgressManager.Instance
            : runProgressManagerPrefab;
        RunMapConfigSO levelConfig = source != null
            ? source.GetConfigForPlayableLevel(levelNumber)
            : null;
        if (levelConfig == null)
        {
            statusLabel.text = $"Level {levelNumber} has no generated-map setup";
            return;
        }

        isLoadingLevelConfig = true;
        loadedWidth = levelConfig.gridWidth;
        loadedHeight = levelConfig.gridHeight;
        loadedPoi = levelConfig.poiCount;
        loadedWorkers = levelConfig.workersCount;
        loadedEnemies = levelConfig.enemiesCount;
        loadedSeed = levelConfig.seed;
        hasLoadedLevelValues = true;
        widthField.value = levelConfig.gridWidth;
        heightField.value = levelConfig.gridHeight;
        poiField.value = levelConfig.poiCount;
        workersCountField.value = levelConfig.workersCount;
        enemyCountField.value = levelConfig.enemiesCount;
        seedField.value = levelConfig.seed;
        randomSeedToggle.value = false;

        UpdateCellsAndConstraints();
        isLoadingLevelConfig = false;
        runButton.SetEnabled(false);
        statusLabel.text = $"Level {levelNumber} loaded - generate preview to validate";
    }

    /// <summary>
    /// Selects the laboratory in test mode: no grid to generate, START RUN launches it directly.
    /// </summary>
    private void SelectSandboxLaboratory()
    {
        selectedLevel = SandboxLaboratoryLevel;
        hasLoadedLevelValues = false;
        levelField.SetValueWithoutNotify(SandboxLaboratoryLabel);
        DestroyOldInstances();
        previewVE.style.backgroundImage = StyleKeyword.None;
        statusLabel.text = "Laboratory - test mode: 4 rooms open, 3 cartridges. Reset at each launch.";
        generationDebugLabel.text = $"Every room unlocked, {LaboratoryTestCubeSeeder.SandboxColoredCubesPerColor} cubes per color "
            + $"and {LaboratoryTestCubeSeeder.SandboxWhiteCubes} white cubes, Sample + Wheels + Boxing cartridges.";
        runButton.SetEnabled(true);
    }

    private void MarkCustom()
    {
        if (isLoadingLevelConfig || levelField == null)
            return;

        if (hasLoadedLevelValues
            && widthField.value == loadedWidth
            && heightField.value == loadedHeight
            && poiField.value == loadedPoi
            && workersCountField.value == loadedWorkers
            && enemyCountField.value == loadedEnemies
            && seedField.value == loadedSeed
            && !randomSeedToggle.value)
        {
            return;
        }

        hasLoadedLevelValues = false;
        selectedLevel = CustomLevel;
        levelField.SetValueWithoutNotify(string.Empty);
        runButton.SetEnabled(false);
    }

    private void ChangeFieldValue(IntegerField field, int delta, int min = int.MinValue, System.Action onChanged = null)
    {
        int newValue = Mathf.Max(min, field.value + delta);
        field.value = newValue;
        onChanged?.Invoke();
    }

    /// <summary>
    /// Recomputes "Cells Available" whenever width or height changes,
    /// then automatically clamps poiField.
    /// </summary>
    private void UpdateCellsAndConstraints()
    {
        int w = Mathf.Max(2, widthField.value);
        int h = Mathf.Max(2, heightField.value);
        int totalCells = w * h;

        int cellsAvailable = totalCells - 2;
        if (cellsAvailable < 0) cellsAvailable = 0;

        // 2) Update the label
        cellsAvailableLabel.text = $"Cells Available: {cellsAvailable}";

        int poi = Mathf.Max(1, poiField.value);
        if (poi > cellsAvailable) poi = cellsAvailable;

        // 4) Reassign in the UI (forces visual correction)
        poiField.value = poi;
    }

    /// <summary>
    /// Called when the user manually edits poiField.
    /// </summary>
    private void ClampPoi()
    {
        // Retrieve current cellsAvailable from the label (or recompute)
        int w = Mathf.Max(2, widthField.value);
        int h = Mathf.Max(2, heightField.value);
        int totalCells = w * h;
        int cellsAvailable = totalCells - 2;
        if (cellsAvailable < 0) cellsAvailable = 0;

        int poi = Mathf.Max(1, poiField.value);
        if (poi > cellsAvailable) poi = cellsAvailable;

        // Write back
        poiField.value = poi;
    }

    // =====================================================================
    // VALIDATION & PREVIEW
    // =====================================================================
    private void Validate()
    {
        if (selectedLevel == SandboxLaboratoryLevel)
        {
            statusLabel.text = "The laboratory has no grid - press START RUN";
            runButton.SetEnabled(true);
            return;
        }

        // 1) Read values with safety checks
        int w = Mathf.Max(2, widthField.value);
        int h = Mathf.Max(2, heightField.value);
        int totalCells = w * h;

        int cellsAvailable = totalCells - 2;
        if (cellsAvailable < 0) cellsAvailable = 0;

        // Update the label
        cellsAvailableLabel.text = $"Cells Available: {cellsAvailable}";

        int poi = Mathf.Max(1, poiField.value);
        if (poi > cellsAvailable) poi = cellsAvailable;

        // Reassign in the UI (fix possible overflow)
        poiField.value = poi;

        // Read and clamp the remaining fields
        int workers = Mathf.Max(0, workersCountField.value);
        int enemies = Mathf.Max(0, enemyCountField.value);

        bool isValid = poi <= cellsAvailable;
        int workCells = cellsAvailable - poi;

        // Highlight si erreur
        void Mark(VisualElement f, bool ok) => f.style.borderBottomColor = ok ? Color.clear : Color.red;
        Mark(poiField, poi <= cellsAvailable);
        Mark(workersCountField, workers <= workCells);

        if (!isValid)
        {
            statusLabel.text = "Invalid inputs";
            runButton.SetEnabled(false);
            return;
        }

        // 4) Si tout est OK → persiste la config
        config.gridWidth = w;
        config.gridHeight = h;
        config.poiCount = poi;
        config.workersCount = workers;
        config.enemiesCount = enemies;
        config.seed = randomSeedToggle.value
                                ? Random.Range(0, 999999).ToString()
                                : seedField.value;

        // Write back the seed (when using random)
        seedField.value = config.seed;

        // 5) Create the real preview
        ShowRealPreview();

        if (miniMapPreviewInstance == null)
        {
            statusLabel.text = "No minimap";
            runButton.SetEnabled(false);
        }
        else
        {
            statusLabel.text = "Validated";
            runButton.SetEnabled(true);
        }
    }

    /// <summary>
    /// Updates the "Cells Available" label based on the current width,
    /// height and POI values.
    /// </summary>
    private void UpdateCellsAvailableLabel()
    {
        int w = Mathf.Max(2, widthField.value);
        int h = Mathf.Max(2, heightField.value);
        int totalCells = w * h;
        int cellsAvailable = totalCells - 2;
        if (cellsAvailable < 0) cellsAvailable = 0;
        cellsAvailableLabel.text = $"Cells Available: {cellsAvailable}";
    }

    /// <summary>
    /// Instantiates the preview prefab (MapManager + MiniMapCamera) and feeds the render texture.
    /// </summary>
    private void ShowRealPreview()
    {
        DestroyOldInstances();
        mapManagerInstance = Instantiate(mapManagerPrefab);
        var gridBuilder = mapManagerInstance.gameObject.AddComponent<GridBuilder>();
        var roomRenderer = mapManagerInstance.gameObject.AddComponent<RoomRenderer>();
        var roomProcessor = mapManagerInstance.gameObject.AddComponent<RoomProcessor>();
        mapManagerInstance.Construct(gridBuilder, roomRenderer, roomProcessor);
        miniMapPreviewInstance = Instantiate(miniMapPreviewPrefab);

        // 1) Build the grid
        if (mapManagerInstance != null)
        {
            mapManagerInstance.BuildFromConfig(config);
            mapManagerInstance.InitializeGrid();
            generationDebugLabel.text =
                $"Effective morality: {mapManagerInstance.EffectiveMorality:0.##}\n" +
                $"Random POI weights: {POIRoomTypeSelector.DescribeWeights(mapManagerInstance.EffectiveMorality)}";
        }
        Bounds bounds = mapManagerInstance.GetGridWorldBounds();

        // 2) Frame the camera
        var cam = miniMapPreviewInstance.GetComponentInChildren<Camera>();
        if (cam != null)
        {
            cam.orthographic = true;
            float aspect = (float)miniMapRT.width / miniMapRT.height;
            float halfH = bounds.size.y * 0.5f;
            float halfWAsH = (bounds.size.x * 0.5f) / aspect;
            float padding = 0.05f;
            cam.orthographicSize = Mathf.Max(halfH, halfWAsH) * (1f + padding);

            Vector3 pos = bounds.center;
            pos.z = -10f;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.identity;

            // cam.targetTexture = miniMapRT;
        }

        // 3) Capture to Texture2D via coroutine
        StartCoroutine(CaptureRTToUI());
    }

    private void DestroyOldInstances()
    {
        if (mapManagerInstance != null)
        {
            mapManagerInstance.gameObject.SetActive(false);
            Destroy(mapManagerInstance.gameObject);
            mapManagerInstance = null;
        }
        if (miniMapPreviewInstance != null)
        {
            miniMapPreviewInstance.SetActive(false);
            Destroy(miniMapPreviewInstance);
            miniMapPreviewInstance = null;
        }
    }

    private IEnumerator CaptureRTToUI()
    {
        yield return new WaitForEndOfFrame();
        var tex = new Texture2D(miniMapRT.width, miniMapRT.height, TextureFormat.RGBA32, false)
        { filterMode = FilterMode.Point };

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = miniMapRT;
        tex.ReadPixels(new Rect(0, 0, miniMapRT.width, miniMapRT.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;

        previewVE.style.backgroundImage = new StyleBackground(tex);
        previewVE.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover);
        BackgroundPosition center = new BackgroundPosition(BackgroundPositionKeyword.Center);
        previewVE.style.backgroundPositionX = center;
        previewVE.style.backgroundPositionY = center;
        float spacing = 5f;
        previewVE.style.paddingRight = new StyleLength(spacing);
        previewVE.style.paddingLeft = new StyleLength(spacing);
        previewVE.style.marginRight = new StyleLength(spacing);
        previewVE.style.marginLeft = new StyleLength(spacing);
    }

    // =====================================================================
    // LAUNCH RUN
    // =====================================================================

    [SerializeField] private RunProgressManager runProgressManagerPrefab;
    private void StartRun()
    {
        if (RunProgressManager.Instance == null && runProgressManagerPrefab != null)
        {
            Instantiate(runProgressManagerPrefab);
        }

        if (selectedLevel == SandboxLaboratoryLevel)
        {
            RunProgressManager.Instance.LoadSandboxLaboratory();
            return;
        }

        RunProgressManager.Instance.LoadStressTestLevel();
    }
}
