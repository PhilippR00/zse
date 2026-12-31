using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Immutable display context passed to <see cref="SceneLoadingOverlayController"/> for Solo and Co-op transitions.
    /// </summary>
    public readonly struct SceneLoadingContext
    {
        public string Eyebrow { get; }
        public string SectorCode { get; }
        public string SectorName { get; }
        public string TimeOfDayLabel { get; }
        public bool IsNight { get; }
        public bool IsReturnToHub { get; }
        public string StatusText { get; }
        public bool IsIndeterminate { get; }
        public string KeyArtResourcePath { get; }

        public SceneLoadingContext(
            string eyebrow,
            string sectorCode,
            string sectorName,
            string timeOfDayLabel,
            bool isNight,
            bool isReturnToHub,
            string statusText,
            bool isIndeterminate,
            string keyArtResourcePath = null)
        {
            Eyebrow = eyebrow ?? string.Empty;
            SectorCode = sectorCode ?? string.Empty;
            SectorName = sectorName ?? string.Empty;
            TimeOfDayLabel = timeOfDayLabel ?? string.Empty;
            IsNight = isNight;
            IsReturnToHub = isReturnToHub;
            StatusText = statusText ?? string.Empty;
            IsIndeterminate = isIndeterminate;
            KeyArtResourcePath = string.IsNullOrWhiteSpace(keyArtResourcePath)
                ? SceneLoadingOverlayController.KeyArtResourcePath
                : keyArtResourcePath.Trim();
        }

        public static SceneLoadingContext CreateForSectorDeploy(
            SectorDefinition sector,
            RaidTimeOfDayPreset timeOfDay,
            bool isCoop)
        {
            bool isNight = timeOfDay == RaidTimeOfDayPreset.QuarantineNight;
            string code = sector != null && !string.IsNullOrWhiteSpace(sector.Code)
                ? sector.Code.ToUpperInvariant()
                : "EINSATZ";
            string name = sector != null && !string.IsNullOrWhiteSpace(sector.DisplayName)
                ? sector.DisplayName
                : "Einsatzgebiet";
            string todLabel = isNight ? "NACHTEINSATZ" : "SPÄTHERBST-TAG";
            string status = isCoop ? "TRUPP WIRD SYNCHRONISIERT..." : "SZENE WIRD GELADEN...";

            return new SceneLoadingContext(
                eyebrow: isCoop
                    ? "ZIVILSCHUTZ-BUNKER 04 // TRUPP-EINSATZ"
                    : "ZIVILSCHUTZ-BUNKER 04 // EINSATZÜBERGANG",
                sectorCode: code,
                sectorName: name,
                timeOfDayLabel: todLabel,
                isNight: isNight,
                isReturnToHub: false,
                statusText: status,
                isIndeterminate: isCoop,
                keyArtResourcePath: sector != null && !string.IsNullOrWhiteSpace(sector.LoadingKeyArtResource)
                    ? sector.LoadingKeyArtResource
                    : SceneLoadingOverlayController.KeyArtResourcePath);
        }

        public static SceneLoadingContext CreateForReturnToHub(bool isCoop)
        {
            return new SceneLoadingContext(
                eyebrow: "ZIVILSCHUTZ-BUNKER 04 // RÜCKKEHR",
                sectorCode: "BUNKER 04",
                sectorName: "Zivilschutz-Bunker 04",
                timeOfDayLabel: "RÜCKKEHR",
                isNight: false,
                isReturnToHub: true,
                statusText: isCoop ? "TRUPP KEHRT ZURÜCK..." : "BUNKER WIRD GELADEN...",
                isIndeterminate: isCoop,
                keyArtResourcePath: SceneLoadingOverlayController.KeyArtResourcePath);
        }
    }

    /// <summary>
    /// Persistent DontDestroyOnLoad UI Toolkit scene-loading overlay (0 OnGUI, NGO-safe).
    /// Uses real LoadSceneAsync progress for Solo transitions and indeterminate progress driven by
    /// NetworkSceneManager.OnLoadEventCompleted + safety timeouts for Co-op transitions.
    /// Zero static mutable/readonly reference caches (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [DefaultExecutionOrder(-80)]
    [RequireComponent(typeof(PanelRenderer))]
    [AutoStaticsCleanup]
    public sealed partial class SceneLoadingOverlayController : MonoBehaviour
    {
        public const string UxmlResourcePath = "UI/LoadingOverlay";
        public const string KeyArtResourcePath = "UI/T_UI_LoadingKeyArt";
        public const string EmblemResourcePath = "UI/T_UI_LoadingEmblem";
        public const string FallbackPanelSettingsPrefabPath = "UI/AlphaBugReportOverlay";
        public const int OverlaySortingOrder = 220;

        private const float SoloSafetyTimeoutSeconds = 25f;
        private const float CoopSafetyTimeoutSeconds = 20f;
        private const float CoopPostSceneLoadedFallbackSeconds = 3.0f;
        private const float SettleDelaySeconds = 0.14f;

        public static SceneLoadingOverlayController Instance { get; private set; }

        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _rootElement;
        private VisualElement _backdropArt;
        private VisualElement _emblem;
        private Label _eyebrowLabel;
        private Label _sectorCodePill;
        private Label _todPill;
        private Label _sectorNameLabel;
        private Label _statusLabel;
        private Label _progressPctLabel;
        private VisualElement _barFill;
        private Label _tipLabel;

        private readonly Dictionary<string, Texture2D> _keyArtTextures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private Texture2D _emblemTexture;
        private bool _emblemLoaded;
        private string[] _tips;
        private int _tipCursor;

        private bool _isVisible;
        private bool _isTransitionRunning;
        private float _progress01;
        private int _lastDisplayedPct = -1;
        private float _indeterminatePhase;
        private SceneLoadingContext _currentContext;
        private string _activeTip = string.Empty;

        private NetworkManager _subscribedNetworkManager;
        private bool _sceneLoadedSubscribed;
        private Coroutine _activeRoutine;

        public bool IsVisible => _isVisible;
        public bool IsTransitionRunning => _isTransitionRunning;
        public string ActiveKeyArtResourcePath { get; private set; } = string.Empty;
        public Texture2D ActiveKeyArtTexture { get; private set; }

        public static SceneLoadingOverlayController EnsureInstance()
        {
            if (Instance != null)
            {
                return Instance;
            }

            SceneLoadingOverlayController existing = FindAnyObjectByType<SceneLoadingOverlayController>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            PanelSettings panelSettings = ResolvePanelSettings();
            VisualTreeAsset uxml = Resources.Load<VisualTreeAsset>(UxmlResourcePath);
            if (panelSettings == null || uxml == null)
            {
                return null;
            }

            var go = new GameObject("SceneLoadingOverlay");
            go.SetActive(false);

            PanelRenderer pr = go.AddComponent<PanelRenderer>();
            pr.panelSettings = panelSettings;
            pr.visualTreeAsset = uxml;
            pr.sortingOrder = OverlaySortingOrder;

            SceneLoadingOverlayController ctrl = go.AddComponent<SceneLoadingOverlayController>();
            DontDestroyOnLoad(go);
            go.SetActive(true);

            Instance = ctrl;
            return ctrl;
        }

        public static void LoadSoloScene(string sceneName, SceneLoadingContext context)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return;
            }

            if (Application.isBatchMode)
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
                return;
            }

            SceneLoadingOverlayController overlay = EnsureInstance();
            if (overlay == null)
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
                return;
            }

            if (overlay.IsTransitionRunning)
            {
                return;
            }

            overlay.StartSoloTransition(sceneName, context);
        }

        public static void BeginCoopSceneTransition(
            NetworkManager networkManager,
            string sceneName,
            SceneLoadingContext context)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return;
            }

            if (!Application.isBatchMode)
            {
                SceneLoadingOverlayController overlay = EnsureInstance();
                if (overlay != null)
                {
                    if (overlay.IsTransitionRunning)
                    {
                        return;
                    }
                    overlay.StartCoopTransitionTracking(networkManager, context);
                }
            }

            if (networkManager != null && networkManager.IsListening && networkManager.IsServer && networkManager.SceneManager != null)
            {
                networkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
            else
            {
                SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
        }

        private static PanelSettings ResolvePanelSettings()
        {
            if (AlphaBugReportController.Instance != null)
            {
                PanelRenderer bugPr = AlphaBugReportController.Instance.GetComponent<PanelRenderer>();
                if (bugPr != null && bugPr.panelSettings != null)
                {
                    return bugPr.panelSettings;
                }
            }

            GameObject bugPrefab = Resources.Load<GameObject>(FallbackPanelSettingsPrefabPath);
            if (bugPrefab != null)
            {
                PanelRenderer prefabPr = bugPrefab.GetComponent<PanelRenderer>();
                if (prefabPr != null && prefabPr.panelSettings != null)
                {
                    return prefabPr.panelSettings;
                }
            }

            PanelRenderer anyPr = FindAnyObjectByType<PanelRenderer>();
            if (anyPr != null && anyPr.panelSettings != null)
            {
                return anyPr.panelSettings;
            }

            return null;
        }

        public static void DestroySingletonForTests()
        {
            if (Instance != null)
            {
                GameObject go = Instance.gameObject;
                Instance.Hide();
                Instance = null;
                if (Application.isPlaying)
                {
                    Destroy(go);
                }
                else
                {
                    DestroyImmediate(go);
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent == null)
            {
                DontDestroyOnLoad(gameObject);
            }

            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null)
            {
                _panelRenderer.sortingOrder = OverlaySortingOrder;
            }

            EnsureTipsInitialized();
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
            }
        }

        private void OnDisable()
        {
            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            CleanupTransitionListeners();
            _rootElement = null;
            _lastReloadVersion = -1;
        }

        private void OnDestroy()
        {
            CleanupTransitionListeners();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (!_isVisible || !_currentContext.IsIndeterminate || _barFill == null)
            {
                return;
            }

            // Smooth indeterminate sweep while waiting for NGO synchronized scene load.
            _indeterminatePhase = Mathf.Repeat(_indeterminatePhase + (Time.unscaledDeltaTime * 0.72f), 1f);
            float barLeftPct = (_indeterminatePhase * 130f) - 30f;
            _barFill.style.left = Length.Percent(barLeftPct);
            _barFill.style.width = Length.Percent(30f);
        }

        public void Show(SceneLoadingContext context)
        {
            EnsureTipsInitialized();
            _activeTip = PickNextTip();
            _currentContext = context;
            _isVisible = true;
            _progress01 = 0f;
            _lastDisplayedPct = -1;
            _indeterminatePhase = 0f;
            ApplyFullView();
        }

        public void Hide()
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }

            CleanupTransitionListeners();
            _isTransitionRunning = false;
            _isVisible = false;
            ApplyVisibility();
        }

        private void StartSoloTransition(string sceneName, SceneLoadingContext context)
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }

            CleanupTransitionListeners();
            _isTransitionRunning = true;
            Show(context);
            _activeRoutine = StartCoroutine(SoloLoadRoutine(sceneName));
        }

        private void StartCoopTransitionTracking(NetworkManager networkManager, SceneLoadingContext context)
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }

            CleanupTransitionListeners();
            _isTransitionRunning = true;
            Show(context);

            _subscribedNetworkManager = networkManager;
            if (_subscribedNetworkManager != null && _subscribedNetworkManager.SceneManager != null)
            {
                _subscribedNetworkManager.SceneManager.OnLoadEventCompleted += HandleCoopLoadEventCompleted;
            }

            SceneManager.sceneLoaded += HandleCoopSceneLoadedFallback;
            _sceneLoadedSubscribed = true;

            _activeRoutine = StartCoroutine(CoopSafetyTimeoutRoutine());
        }

        private IEnumerator SoloLoadRoutine(string sceneName)
        {
            // Render at least one crisp frame of the loading overlay before starting scene teardown.
            yield return null;

            AsyncOperation op = null;
            try
            {
                op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE Loading] LoadSceneAsync failed: " + ex.Message);
            }

            if (op == null)
            {
                Hide();
                yield break;
            }

            op.allowSceneActivation = true;
            float deadline = Time.realtimeSinceStartup + SoloSafetyTimeoutSeconds;

            while (!op.isDone && Time.realtimeSinceStartup < deadline)
            {
                float normalized = Mathf.Clamp01(op.progress / 0.9f);
                SetProgress(normalized);
                yield return null;
            }

            SetProgress(1f);
            if (_statusLabel != null)
            {
                _statusLabel.text = "BEREIT";
            }

            float settleEnd = Time.realtimeSinceStartup + SettleDelaySeconds;
            while (Time.realtimeSinceStartup < settleEnd)
            {
                yield return null;
            }

            _activeRoutine = null;
            _isTransitionRunning = false;
            _isVisible = false;
            ApplyVisibility();
        }

        private void HandleCoopLoadEventCompleted(
            string sceneName,
            LoadSceneMode loadSceneMode,
            List<ulong> clientsCompleted,
            List<ulong> clientsTimedOut)
        {
            if (!_isVisible)
            {
                return;
            }

            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }

            CleanupTransitionListeners();
            _activeRoutine = StartCoroutine(FinishCoopTransitionRoutine());
        }

        private void HandleCoopSceneLoadedFallback(Scene scene, LoadSceneMode mode)
        {
            if (!_isVisible)
            {
                return;
            }

            if (_statusLabel != null)
            {
                _statusLabel.text = "WARTE AUF TRUPP...";
            }

            // Guarantee Host/Client never stays trapped if OnLoadEventCompleted never arrives.
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
            }

            _activeRoutine = StartCoroutine(CoopPostSceneFallbackRoutine());
        }

        private IEnumerator CoopPostSceneFallbackRoutine()
        {
            float deadline = Time.realtimeSinceStartup + CoopPostSceneLoadedFallbackSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            _activeRoutine = null;
            Hide();
        }

        private IEnumerator CoopSafetyTimeoutRoutine()
        {
            float deadline = Time.realtimeSinceStartup + CoopSafetyTimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            _activeRoutine = null;
            Hide();
        }

        private IEnumerator FinishCoopTransitionRoutine()
        {
            if (_statusLabel != null)
            {
                _statusLabel.text = "BEREIT";
            }

            if (_barFill != null)
            {
                _barFill.style.left = Length.Percent(0f);
                _barFill.style.width = Length.Percent(100f);
            }

            if (_progressPctLabel != null)
            {
                _progressPctLabel.text = "100 %";
            }

            float settleEnd = Time.realtimeSinceStartup + SettleDelaySeconds;
            while (Time.realtimeSinceStartup < settleEnd)
            {
                yield return null;
            }

            _activeRoutine = null;
            _isTransitionRunning = false;
            _isVisible = false;
            ApplyVisibility();
        }

        private void CleanupTransitionListeners()
        {
            if (_subscribedNetworkManager != null && _subscribedNetworkManager.SceneManager != null)
            {
                _subscribedNetworkManager.SceneManager.OnLoadEventCompleted -= HandleCoopLoadEventCompleted;
            }

            _subscribedNetworkManager = null;

            if (_sceneLoadedSubscribed)
            {
                SceneManager.sceneLoaded -= HandleCoopSceneLoadedFallback;
                _sceneLoadedSubscribed = false;
            }
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            _lastReloadVersion = version;
            if (rootElement == null)
            {
                return;
            }

            rootElement.pickingMode = PickingMode.Ignore;
            _rootElement = rootElement.Q("loading-overlay-root") ?? rootElement;
            _backdropArt = rootElement.Q("loading-backdrop-art");
            _emblem = rootElement.Q("loading-emblem");
            _eyebrowLabel = rootElement.Q<Label>("loading-eyebrow");
            _sectorCodePill = rootElement.Q<Label>("loading-sector-code");
            _todPill = rootElement.Q<Label>("loading-tod-pill");
            _sectorNameLabel = rootElement.Q<Label>("loading-sector-name");
            _statusLabel = rootElement.Q<Label>("loading-status-label");
            _progressPctLabel = rootElement.Q<Label>("loading-progress-pct");
            _barFill = rootElement.Q("loading-bar-fill");
            _tipLabel = rootElement.Q<Label>("loading-tip-label");

            LoadEmblemIfNeeded();
            ApplyFullView();
        }

        private void LoadEmblemIfNeeded()
        {
            if (_emblemLoaded)
            {
                return;
            }

            _emblemLoaded = true;
            _emblemTexture = Resources.Load<Texture2D>(EmblemResourcePath);
        }

        private Texture2D ResolveKeyArtTexture(string requestedResourcePath, out string resolvedResourcePath)
        {
            string candidate = string.IsNullOrWhiteSpace(requestedResourcePath)
                ? KeyArtResourcePath
                : requestedResourcePath.Trim();

            Texture2D tex = LoadCachedKeyArtTexture(candidate);
            if (tex != null)
            {
                resolvedResourcePath = candidate;
                return tex;
            }

            if (!string.Equals(candidate, KeyArtResourcePath, StringComparison.Ordinal))
            {
                Texture2D fallback = LoadCachedKeyArtTexture(KeyArtResourcePath);
                if (fallback != null)
                {
                    resolvedResourcePath = KeyArtResourcePath;
                    return fallback;
                }
            }

            resolvedResourcePath = string.Empty;
            return null;
        }

        private Texture2D LoadCachedKeyArtTexture(string resourcePath)
        {
            if (_keyArtTextures.TryGetValue(resourcePath, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            Texture2D loaded = Resources.Load<Texture2D>(resourcePath);
            if (loaded != null)
            {
                _keyArtTextures[resourcePath] = loaded;
            }

            return loaded;
        }

        private void ApplyFullView()
        {
            string resolvedKeyArtPath;
            Texture2D resolvedKeyArt = ResolveKeyArtTexture(_currentContext.KeyArtResourcePath, out resolvedKeyArtPath);
            ActiveKeyArtResourcePath = resolvedKeyArtPath;
            ActiveKeyArtTexture = resolvedKeyArt;

            ApplyVisibility();
            if (_rootElement == null)
            {
                return;
            }

            LoadEmblemIfNeeded();
            if (_backdropArt != null && resolvedKeyArt != null)
            {
                _backdropArt.style.backgroundImage = new StyleBackground(resolvedKeyArt);
            }

            if (_emblem != null && _emblemTexture != null)
            {
                _emblem.style.backgroundImage = new StyleBackground(_emblemTexture);
            }

            if (_eyebrowLabel != null)
            {
                _eyebrowLabel.text = _currentContext.Eyebrow;
            }

            if (_sectorCodePill != null)
            {
                _sectorCodePill.text = _currentContext.SectorCode;
                _sectorCodePill.EnableInClassList("loading-pill-amber", !_currentContext.IsReturnToHub);
                _sectorCodePill.EnableInClassList("loading-pill-moss", _currentContext.IsReturnToHub);
            }

            if (_todPill != null)
            {
                _todPill.text = _currentContext.TimeOfDayLabel;
                _todPill.EnableInClassList("loading-pill-night", _currentContext.IsNight);
                _todPill.EnableInClassList("loading-pill-moss", _currentContext.IsReturnToHub);
                _todPill.EnableInClassList("loading-pill-neutral", !_currentContext.IsNight && !_currentContext.IsReturnToHub);
            }

            if (_sectorNameLabel != null)
            {
                _sectorNameLabel.text = _currentContext.SectorName;
            }

            if (_statusLabel != null)
            {
                _statusLabel.text = _currentContext.StatusText;
            }

            if (_tipLabel != null)
            {
                _tipLabel.text = _activeTip;
            }

            if (_currentContext.IsIndeterminate)
            {
                if (_progressPctLabel != null)
                {
                    _progressPctLabel.text = "SYNCHRONISATION";
                }

                if (_barFill != null)
                {
                    _barFill.style.left = Length.Percent(0f);
                    _barFill.style.width = Length.Percent(30f);
                }
            }
            else
            {
                SetProgress(_progress01, force: true);
            }
        }

        private void ApplyVisibility()
        {
            if (_rootElement == null)
            {
                return;
            }

            _rootElement.EnableInClassList("hidden", !_isVisible);
            _rootElement.pickingMode = _isVisible ? PickingMode.Position : PickingMode.Ignore;
        }

        private void SetProgress(float normalized, bool force = false)
        {
            _progress01 = Mathf.Clamp01(normalized);
            if (_currentContext.IsIndeterminate)
            {
                return;
            }

            int pct = Mathf.RoundToInt(_progress01 * 100f);
            if (!force && pct == _lastDisplayedPct)
            {
                return;
            }

            _lastDisplayedPct = pct;
            if (_barFill != null)
            {
                _barFill.style.left = Length.Percent(0f);
                _barFill.style.width = Length.Percent(pct);
            }

            if (_progressPctLabel != null)
            {
                _progressPctLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} %", pct);
            }
        }

        private void EnsureTipsInitialized()
        {
            if (_tips != null && _tips.Length > 0)
            {
                return;
            }

            _tips = new[]
            {
                "Ruhige Rand-Extraktionen dauern etwas länger, lösen aber keinen Alarm in der Umgebung aus.",
                "Schüsse und laute Ausgänge ziehen Infizierte und Plünderer über große Distanzen an.",
                "Im Secure Container gesicherte Vorräte bleiben selbst bei einem Fehlschlag erhalten.",
                "Ein Biss kann eine Infektion auslösen — halte immer ein Gegenmittel griffbereit ([H]).",
                "Blutungen stoppst du sofort mit einem Verband ([B]). Medizinische Hilfe im Bunker spart Vorräte.",
                "Schalte deine Taschenlampe ([F]) bei Tageslicht aus, um die Batterie für dunkle Innenräume zu schonen.",
                "Crew-Spezialisten gewähren ihre Boni nur, solange Konserven und Wasser im Lager ausreichen.",
                "Mit [F1] blendest du die kompakte Tasten-Referenz jederzeit direkt im Einsatz ein oder aus."
            };
        }

        private string PickNextTip()
        {
            if (_tips == null || _tips.Length == 0)
            {
                return string.Empty;
            }

            string tip = _tips[_tipCursor % _tips.Length];
            _tipCursor = (_tipCursor + 1) % _tips.Length;
            return tip;
        }
    }
}
