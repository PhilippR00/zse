using System;
using System.Collections;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent DontDestroyOnLoad UI Toolkit controller for the Alpha GitHub Bug Reporter.
    /// Shows a compact, non-intrusive corner pill ("BUG [F8]") across Main Menu, Bunker Hub, and In-Raid scenes.
    /// Captures the full-window screenshot (3D + UI) and structured live GameSnapshot + Unity Logs BEFORE opening
    /// the modal, then uploads via GitHub Contents API + Issues API (Cycling-Projekt AuditTicketService.cs pattern).
    /// Set <see cref="AlphaBugReporterEnabled"/> to false (or remove the Resources prefab) to disable cleanly post-Alpha.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    [RequireComponent(typeof(PanelRenderer))]
    [AutoStaticsCleanup]
    public sealed partial class AlphaBugReportController : MonoBehaviour
    {
        public static bool AlphaBugReporterEnabled => true;
        public const string ResourcesPrefabPath = "UI/AlphaBugReportOverlay";
        public const int OverlaySortingOrder = 100;

        public static AlphaBugReportController Instance { get; private set; }
        private static int _lastEscapeConsumedFrame = -1;

        public static bool IsAnyModalOpenOrCapturing =>
            Instance != null && (Instance.IsModalOpen || Instance.IsCapturingScreenshot);

        public static bool DidConsumeEscapeThisFrame =>
            _lastEscapeConsumedFrame == Time.frameCount;

        private PanelRenderer _panelRenderer;
        private BugReportLogCollector _logCollector;
        private BugReportConfigStore _configStore;
        private GitHubBugReportClient _githubClient;
        private BugReportConfig _config;
        private int _lastReloadVersion = -1;

        private Button _triggerPill;
        private VisualElement _backdrop;
        private Label _targetPill;
        private Button _setupToggleBtn;
        private Button _closeBtn;

        private VisualElement _setupDrawer;
        private Label _tokenStatusPill;
        private TextField _cfgOwnerInput;
        private TextField _cfgRepoInput;
        private TextField _cfgBranchInput;
        private TextField _cfgReporterInput;
        private TextField _cfgTokenInput;
        private Button _cfgSaveBtn;

        private TextField _titleInput;
        private TextField _descInput;
        private Button[] _categoryButtons;
        private Button[] _severityButtons;

        private Label _shotSizePill;
        private VisualElement _screenshotPreview;
        private Label _screenshotEmptyLabel;
        private Button _recaptureBtn;
        private Label _ticketIdLabel;
        private Label _snapshotSummaryLabel;
        private Toggle _toggleScreenshot;
        private Toggle _toggleSnapshot;
        private Toggle _toggleLogs;

        private Label _statusLabel;
        private Button _openIssueBtn;
        private Button _saveLocalBtn;
        private Button _submitBtn;

        private bool _isModalOpen;
        private bool _isCapturing;
        private bool _isSubmitting;
        private bool _isSetupDrawerOpen;
        private bool _cursorWasLockedBeforeOpen;
        private bool _wasInRaidBeforeOpen;

        private BugReportCategory _selectedCategory = BugReportCategory.Gameplay;
        private BugReportSeverity _selectedSeverity = BugReportSeverity.Medium;
        private GameSnapshotModel _capturedSnapshot;
        private byte[] _capturedJpegBytes;
        private Texture2D _previewTexture;
        private string _statusMessage = "Bereit · Screenshot & Game-Snapshot werden direkt mitgesendet.";
        private bool _statusIsError;
        private string _lastCreatedIssueUrl = string.Empty;
        private float _smoothedFps = 60f;
        private bool _triggerVisible = true;
        private bool _isInRaidPlacement;
        private bool _placementExplicitlySet;
        private bool _isHoveringTriggerPill;
        private bool _hasAppliedPlacement;
        private bool _lastAppliedInRaidPlacement;
        private bool _lastAppliedHoverState;

        public VisualElement Root { get; private set; }
        public bool IsModalOpen => _isModalOpen;
        public bool IsCapturingScreenshot => _isCapturing;
        public bool IsSubmitting => _isSubmitting;
        public bool IsSetupDrawerOpen => _isSetupDrawerOpen;
        public BugReportCategory SelectedCategory => _selectedCategory;
        public BugReportSeverity SelectedSeverity => _selectedSeverity;
        public GameSnapshotModel CapturedSnapshot => _capturedSnapshot;
        public byte[] CapturedJpegBytes => _capturedJpegBytes;
        public BugReportConfig CurrentConfig => _config;
        public BugReportLogCollector LogCollector => _logCollector;
        public string LastCreatedIssueUrl => _lastCreatedIssueUrl;
        public string StatusMessage => _statusMessage;

        public event Action<BugReportSubmissionResult> SubmissionCompleted;
        public event Action UiClickFeedbackRequested;

        public static AlphaBugReportController EnsurePersistentInstance()
        {
            if (!AlphaBugReporterEnabled)
            {
                return null;
            }

            if (Instance != null)
            {
                return Instance;
            }

            AlphaBugReportController existing = FindAnyObjectByType<AlphaBugReportController>();
            if (existing != null)
            {
                return existing;
            }

            GameObject prefab = Resources.Load<GameObject>(ResourcesPrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[ZSE BugReport] Resources prefab not found at '" + ResourcesPrefabPath + "'.");
                return null;
            }

            GameObject go = Instantiate(prefab);
            go.name = "AlphaBugReportOverlay";
            DontDestroyOnLoad(go);
            return go.GetComponent<AlphaBugReportController>();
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

            _logCollector = GetComponent<BugReportLogCollector>();
            if (_logCollector == null)
            {
                _logCollector = gameObject.AddComponent<BugReportLogCollector>();
            }

            EnsureServicesInitialized();
        }

        private void OnEnable()
        {
            EnsureServicesInitialized();
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
            }

            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            UnbindControls();
            Root = null;
            _lastReloadVersion = -1;
            _hasAppliedPlacement = false;
        }

        private void OnDestroy()
        {
            DisposePreviewTexture();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (Time.unscaledDeltaTime > 0.0001f && Time.unscaledDeltaTime < 0.5f)
            {
                float instant = 1f / Time.unscaledDeltaTime;
                _smoothedFps = Mathf.Lerp(_smoothedFps, instant, 0.1f);
            }

            if (!_placementExplicitlySet)
            {
                bool appInRaid = ZseGameApp.Instance != null &&
                                 ZseGameApp.Instance.Session != null &&
                                 ZseGameApp.Instance.Session.Phase == GameLoopPhase.InRaid;
                if (appInRaid != _isInRaidPlacement)
                {
                    _isInRaidPlacement = appInRaid;
                    ApplyTriggerPlacement();
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (_isModalOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame && !_isSubmitting)
                {
                    _lastEscapeConsumedFrame = Time.frameCount;
                    CloseModal();
                }

                return;
            }

            if (!_isCapturing && _triggerVisible && kb.f8Key.wasPressedThisFrame)
            {
                TriggerCaptureAndOpen();
            }
        }

        public void ConfigureServicesForTest(
            BugReportConfigStore customStore,
            IBugReportHttpTransport customTransport,
            BugReportConfig customConfig = null)
        {
            _configStore = customStore ?? new BugReportConfigStore();
            _githubClient = new GitHubBugReportClient(customTransport, _configStore);
            _config = customConfig != null ? customConfig.Clone() : _configStore.Load();
            Render();
        }

        public void SetTriggerVisible(bool visible)
        {
            _triggerVisible = visible;
            Render();
        }

        public void SetInRaidPlacement(bool inRaid)
        {
            _placementExplicitlySet = true;
            _isInRaidPlacement = inRaid;
            ApplyTriggerPlacement();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _placementExplicitlySet = false;
            _isHoveringTriggerPill = false;
            if (_isModalOpen && !_isSubmitting)
            {
                _isModalOpen = false;
                _wasInRaidBeforeOpen = false;
                _cursorWasLockedBeforeOpen = false;
                Render();
            }
            _isInRaidPlacement = ZseGameApp.Instance != null &&
                                 ZseGameApp.Instance.Session != null &&
                                 ZseGameApp.Instance.Session.Phase == GameLoopPhase.InRaid;
            ApplyTriggerPlacement(force: true);
        }

        private void HandleTriggerPointerEnter(PointerEnterEvent evt)
        {
            _isHoveringTriggerPill = true;
            ApplyTriggerPlacement();
        }

        private void HandleTriggerPointerLeave(PointerLeaveEvent evt)
        {
            _isHoveringTriggerPill = false;
            ApplyTriggerPlacement();
        }

        private void ApplyTriggerPlacement(bool force = false)
        {
            if (_triggerPill == null)
            {
                return;
            }

            if (!force &&
                _hasAppliedPlacement &&
                _lastAppliedInRaidPlacement == _isInRaidPlacement &&
                _lastAppliedHoverState == _isHoveringTriggerPill)
            {
                return;
            }

            _hasAppliedPlacement = true;
            _lastAppliedInRaidPlacement = _isInRaidPlacement;
            _lastAppliedHoverState = _isHoveringTriggerPill;

            if (_isInRaidPlacement)
            {
                _triggerPill.style.right = StyleKeyword.Auto;
                _triggerPill.style.left = Length.Percent(50f);
                _triggerPill.style.marginLeft = -46f;
                _triggerPill.style.bottom = 10f;
                _triggerPill.style.opacity = _isHoveringTriggerPill ? 1f : 0.65f;
            }
            else
            {
                _triggerPill.style.right = StyleKeyword.Null;
                _triggerPill.style.left = StyleKeyword.Null;
                _triggerPill.style.marginLeft = StyleKeyword.Null;
                _triggerPill.style.bottom = StyleKeyword.Null;
                _triggerPill.style.opacity = _isHoveringTriggerPill ? 1f : StyleKeyword.Null;
            }
        }

        public void TriggerCaptureAndOpen()
        {
            if (_isCapturing || _isSubmitting)
            {
                return;
            }

            UiClickFeedbackRequested?.Invoke();
            StartCoroutine(CaptureAndOpenRoutine());
        }

        public void OpenWithSyntheticCaptureForTest(
            GameSnapshotModel snapshot,
            Texture2D previewTexture,
            byte[] jpegBytes)
        {
            EnsureServicesInitialized();
            DisposePreviewTexture();
            _capturedSnapshot = snapshot ?? GameSnapshotCollector.CaptureLiveSnapshot(null, _logCollector, _smoothedFps);
            _previewTexture = previewTexture;
            _capturedJpegBytes = jpegBytes ?? Array.Empty<byte>();
            _isModalOpen = true;
            _isCapturing = false;
            _isSubmitting = false;
            _lastCreatedIssueUrl = string.Empty;
            _statusIsError = false;
            _statusMessage = "Bereit · Screenshot & Game-Snapshot werden direkt mitgesendet.";

            string token = _configStore.ResolveEffectiveToken(_config, out _);
            _isSetupDrawerOpen = string.IsNullOrWhiteSpace(token);
            Render();
        }

        public void ResetStateForTest()
        {
            DisposePreviewTexture();
            _capturedSnapshot = null;
            _capturedJpegBytes = null;
            _isModalOpen = false;
            _isCapturing = false;
            _isSubmitting = false;
            _isSetupDrawerOpen = false;
            _selectedCategory = BugReportCategory.Gameplay;
            _selectedSeverity = BugReportSeverity.Medium;
            _lastCreatedIssueUrl = string.Empty;
            _statusIsError = false;
            _statusMessage = "Bereit · Screenshot & Game-Snapshot werden direkt mitgesendet.";
            _triggerVisible = true;
            if (_titleInput != null) _titleInput.SetValueWithoutNotify(string.Empty);
            if (_descInput != null) _descInput.SetValueWithoutNotify(string.Empty);
            Render();
        }

        public void CloseModal()
        {
            if (!_isModalOpen)
            {
                return;
            }

            _isModalOpen = false;
            Render();
            RestoreCursorAndInputAfterClose();
        }

        public void SelectCategory(BugReportCategory category)
        {
            _selectedCategory = category;
            Render();
        }

        public void SelectSeverity(BugReportSeverity severity)
        {
            _selectedSeverity = severity;
            Render();
        }

        public void SetSetupDrawerOpen(bool open)
        {
            _isSetupDrawerOpen = open;
            Render();
        }

        public void SetDraftTextForTest(string title, string description)
        {
            if (_titleInput != null) _titleInput.SetValueWithoutNotify(title ?? string.Empty);
            if (_descInput != null) _descInput.SetValueWithoutNotify(description ?? string.Empty);
        }

        public void SetStatusForTest(string message, bool isError, string issueUrl = "")
        {
            _statusMessage = message ?? string.Empty;
            _statusIsError = isError;
            _lastCreatedIssueUrl = issueUrl ?? string.Empty;
            Render();
        }

        public void SaveConfigFromFields()
        {
            EnsureServicesInitialized();
            if (_cfgOwnerInput != null) _config.GitHubOwner = _cfgOwnerInput.value;
            if (_cfgRepoInput != null) _config.GitHubRepo = _cfgRepoInput.value;
            if (_cfgBranchInput != null) _config.ArtifactsBranch = _cfgBranchInput.value;
            if (_cfgReporterInput != null) _config.ReporterName = _cfgReporterInput.value;
            if (_cfgTokenInput != null) _config.PersonalAccessToken = _cfgTokenInput.value;
            _config.Normalize();

            try
            {
                _configStore.Save(_config);
                _statusIsError = false;
                _statusMessage = "GitHub-Konfiguration lokal gespeichert (außerhalb von Git).";
            }
            catch (Exception ex)
            {
                _statusIsError = true;
                _statusMessage = "Konfiguration konnte nicht gespeichert werden: " + ex.Message;
            }

            Render();
        }

        public void SaveLocalBundleNow()
        {
            EnsureServicesInitialized();
            if (_isSubmitting)
            {
                return;
            }

            BugReportDraft draft = BuildCurrentDraft();
            GameSnapshotModel snap = _capturedSnapshot ?? GameSnapshotCollector.CaptureLiveSnapshot(null, _logCollector, _smoothedFps);
            string token = _configStore.ResolveEffectiveToken(_config, out _);
            string snapJson = draft.IncludeSnapshot ? BugReportPayloadBuilder.SerializeSnapshotJson(snap, token) : string.Empty;
            string md = BugReportPayloadBuilder.BuildIssueMarkdownBody(draft, snap, null, token);

            try
            {
                string path = _configStore.SaveLocalArchiveBundle(
                    snap.TicketId,
                    draft.IncludeScreenshot ? _capturedJpegBytes : null,
                    snapJson,
                    md);
                _statusIsError = false;
                _statusMessage = "Lokal gesichert: " + path;
            }
            catch (Exception ex)
            {
                _statusIsError = true;
                _statusMessage = "Lokales Speichern fehlgeschlagen: " + ex.Message;
            }

            Render();
        }

        public void SubmitCurrentReport()
        {
            EnsureServicesInitialized();
            if (_isSubmitting)
            {
                return;
            }

            BugReportDraft draft = BuildCurrentDraft();
            if (string.IsNullOrWhiteSpace(draft.Title) && string.IsNullOrWhiteSpace(draft.Description))
            {
                _statusIsError = true;
                _statusMessage = "Bitte gib mindestens eine kurze Beschreibung oder einen Titel ein.";
                Render();
                return;
            }

            StartCoroutine(SubmitRoutine(draft));
        }

        private IEnumerator CaptureAndOpenRoutine()
        {
            EnsureServicesInitialized();
            bool wasAlreadyOpen = _isModalOpen;
            _isCapturing = true;
            if (!wasAlreadyOpen)
            {
                _cursorWasLockedBeforeOpen = UnityEngine.Cursor.lockState == CursorLockMode.Locked;
                RaidGameCoordinator activeRaid = FindAnyObjectByType<RaidGameCoordinator>();
                _wasInRaidBeforeOpen = activeRaid != null && activeRaid.CurrentPhase == GameLoopPhase.InRaid;
            }

            // Hide our own overlay completely so neither the trigger pill nor modal appears in the screenshot!
            _isModalOpen = false;
            Render();

            string ticketId = BugReportPayloadBuilder.GenerateTicketId(
                DateTime.UtcNow,
                Guid.NewGuid().ToString("N").Substring(0, 6));
            _capturedSnapshot = GameSnapshotCollector.CaptureLiveSnapshot(ticketId, _logCollector, _smoothedFps);

            yield return new WaitForEndOfFrame();

            CaptureFramebufferToJpeg();

            _isCapturing = false;
            _isModalOpen = true;
            _lastCreatedIssueUrl = string.Empty;
            _statusIsError = false;

            string token = _configStore.ResolveEffectiveToken(_config, out _);
            if (string.IsNullOrWhiteSpace(token))
            {
                _isSetupDrawerOpen = true;
                _statusMessage = "GitHub-Token fehlt — oben im Setup eintragen oder lokal sichern.";
            }
            else
            {
                _isSetupDrawerOpen = false;
                _statusMessage = "Bereit · Screenshot & Game-Snapshot erfasst (" + ticketId + ").";
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            Render();
            _descInput?.Focus();
        }

        private void CaptureFramebufferToJpeg()
        {
            DisposePreviewTexture();
            _capturedJpegBytes = null;

            if (Application.isBatchMode)
            {
                return;
            }

            Texture2D raw = null;
            try
            {
                raw = ScreenCapture.CaptureScreenshotAsTexture();
                if (raw == null || raw.width <= 0 || raw.height <= 0)
                {
                    return;
                }

                int maxWidth = _config != null ? _config.MaxScreenshotWidth : BugReportConfig.DefaultMaxScreenshotWidth;
                int quality = _config != null ? _config.JpegQuality : BugReportConfig.DefaultJpegQuality;
                Texture2D finalTex = raw;

                if (raw.width > maxWidth)
                {
                    int targetW = maxWidth;
                    int targetH = Mathf.Max(1, Mathf.RoundToInt(raw.height * (targetW / (float)raw.width)));
                    RenderTexture rt = RenderTexture.GetTemporary(targetW, targetH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    RenderTexture prev = RenderTexture.active;
                    Graphics.Blit(raw, rt);
                    RenderTexture.active = rt;
                    var resized = new Texture2D(targetW, targetH, TextureFormat.RGB24, mipChain: false);
                    resized.ReadPixels(new Rect(0, 0, targetW, targetH), 0, 0);
                    resized.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                    Destroy(raw);
                    raw = null;
                    finalTex = resized;
                }

                _capturedJpegBytes = finalTex.EncodeToJPG(quality);
                _previewTexture = finalTex;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE BugReport] Screenshot-Aufnahme fehlgeschlagen: " + ex.Message);
                if (raw != null && raw != _previewTexture)
                {
                    Destroy(raw);
                }
            }
        }

        private IEnumerator SubmitRoutine(BugReportDraft draft)
        {
            _isSubmitting = true;
            _statusIsError = false;
            _lastCreatedIssueUrl = string.Empty;
            _statusMessage = "Sende Bug-Report an GitHub...";
            Render();

            string token = _configStore.ResolveEffectiveToken(_config, out _);
            GameSnapshotModel snap = _capturedSnapshot ?? GameSnapshotCollector.CaptureLiveSnapshot(null, _logCollector, _smoothedFps);

            BugReportSubmissionResult result = null;
            yield return _githubClient.SubmitAsync(
                _config,
                token,
                draft,
                snap,
                draft.IncludeScreenshot ? _capturedJpegBytes : null,
                progress =>
                {
                    _statusMessage = progress;
                    Render();
                },
                res => result = res);

            _isSubmitting = false;
            if (result != null)
            {
                _statusIsError = !result.Succeeded;
                _statusMessage = result.StatusMessageDe;
                _lastCreatedIssueUrl = result.IssueHtmlUrl ?? string.Empty;
                if (result.Succeeded)
                {
                    if (_titleInput != null) _titleInput.SetValueWithoutNotify(string.Empty);
                    if (_descInput != null) _descInput.SetValueWithoutNotify(string.Empty);
                }

                SubmissionCompleted?.Invoke(result);
            }
            else
            {
                _statusIsError = true;
                _statusMessage = "Unbekannter Fehler beim Senden.";
            }

            Render();
        }

        private void RestoreCursorAndInputAfterClose()
        {
            if (!_wasInRaidBeforeOpen || !_cursorWasLockedBeforeOpen || Application.isBatchMode)
            {
                return;
            }

            RaidGameCoordinator raid = FindAnyObjectByType<RaidGameCoordinator>();
            if (raid == null || raid.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            bool otherModalOpen = (raid.InventoryOverlay != null && raid.InventoryOverlay.IsOpen) || raid.IsOptionsModalOpen;
            if (!otherModalOpen && raid.PlayerController != null)
            {
                raid.PlayerController.NotifyEscapeConsumedThisFrame();
                raid.PlayerController.SetInventoryOverlayOpen(false);
            }
        }

        private BugReportDraft BuildCurrentDraft()
        {
            EnsureServicesInitialized();
            string reporter = !string.IsNullOrWhiteSpace(_config.ReporterName)
                ? _config.ReporterName
                : (ZseGameApp.Instance != null && ZseGameApp.Instance.ActiveProfile != null
                    ? ZseGameApp.Instance.ActiveProfile.DisplayName
                    : Environment.UserName);

            return new BugReportDraft
            {
                Title = _titleInput != null ? _titleInput.value : string.Empty,
                Description = _descInput != null ? _descInput.value : string.Empty,
                Category = _selectedCategory,
                Severity = _selectedSeverity,
                ReporterName = reporter,
                IncludeScreenshot = _toggleScreenshot == null || _toggleScreenshot.value,
                IncludeSnapshot = _toggleSnapshot == null || _toggleSnapshot.value,
                IncludeLogs = _toggleLogs == null || _toggleLogs.value
            };
        }

        private void EnsureServicesInitialized()
        {
            if (_configStore == null)
            {
                _configStore = new BugReportConfigStore();
            }

            if (_config == null)
            {
                _config = _configStore.Load();
            }

            if (_githubClient == null)
            {
                _githubClient = new GitHubBugReportClient(store: _configStore);
            }
        }

        private void DisposePreviewTexture()
        {
            if (_previewTexture != null)
            {
                Destroy(_previewTexture);
                _previewTexture = null;
            }
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            UnbindControls();
            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            Root.pickingMode = PickingMode.Ignore;

            QueryElements();
            BindControls();
            Render();
        }

        private void QueryElements()
        {
            _triggerPill = Root.Q<Button>("bug-trigger-pill");
            _backdrop = Root.Q("bug-modal-backdrop");
            _targetPill = Root.Q<Label>("bug-target-pill");
            _setupToggleBtn = Root.Q<Button>("bug-setup-toggle-btn");
            _closeBtn = Root.Q<Button>("bug-close-btn");

            _setupDrawer = Root.Q("bug-setup-drawer");
            _tokenStatusPill = Root.Q<Label>("bug-token-status-pill");
            _cfgOwnerInput = Root.Q<TextField>("bug-cfg-owner");
            _cfgRepoInput = Root.Q<TextField>("bug-cfg-repo");
            _cfgBranchInput = Root.Q<TextField>("bug-cfg-branch");
            _cfgReporterInput = Root.Q<TextField>("bug-cfg-reporter");
            _cfgTokenInput = Root.Q<TextField>("bug-cfg-token");
            _cfgSaveBtn = Root.Q<Button>("bug-cfg-save-btn");

            _titleInput = Root.Q<TextField>("bug-title-input");
            _descInput = Root.Q<TextField>("bug-desc-input");

            _categoryButtons = new[]
            {
                Root.Q<Button>("bug-cat-gameplay"),
                Root.Q<Button>("bug-cat-ui"),
                Root.Q<Button>("bug-cat-graphics"),
                Root.Q<Button>("bug-cat-audio"),
                Root.Q<Button>("bug-cat-coop"),
                Root.Q<Button>("bug-cat-performance"),
                Root.Q<Button>("bug-cat-other")
            };

            _severityButtons = new[]
            {
                Root.Q<Button>("bug-sev-low"),
                Root.Q<Button>("bug-sev-medium"),
                Root.Q<Button>("bug-sev-high"),
                Root.Q<Button>("bug-sev-blocker")
            };

            _shotSizePill = Root.Q<Label>("bug-shot-size-pill");
            _screenshotPreview = Root.Q("bug-screenshot-preview");
            _screenshotEmptyLabel = Root.Q<Label>("bug-screenshot-empty-label");
            _recaptureBtn = Root.Q<Button>("bug-recapture-btn");
            _ticketIdLabel = Root.Q<Label>("bug-ticket-id-label");
            _snapshotSummaryLabel = Root.Q<Label>("bug-snapshot-summary");
            _toggleScreenshot = Root.Q<Toggle>("bug-toggle-screenshot");
            _toggleSnapshot = Root.Q<Toggle>("bug-toggle-snapshot");
            _toggleLogs = Root.Q<Toggle>("bug-toggle-logs");

            _statusLabel = Root.Q<Label>("bug-status-label");
            _openIssueBtn = Root.Q<Button>("bug-open-issue-btn");
            _saveLocalBtn = Root.Q<Button>("bug-save-local-btn");
            _submitBtn = Root.Q<Button>("bug-submit-btn");
        }

        private void BindControls()
        {
            if (_triggerPill != null)
            {
                _triggerPill.clicked += HandleTriggerClicked;
                _triggerPill.RegisterCallback<PointerEnterEvent>(HandleTriggerPointerEnter);
                _triggerPill.RegisterCallback<PointerLeaveEvent>(HandleTriggerPointerLeave);
            }
            if (_setupToggleBtn != null) _setupToggleBtn.clicked += HandleSetupToggleClicked;
            if (_closeBtn != null) _closeBtn.clicked += HandleCloseClicked;
            if (_cfgSaveBtn != null) _cfgSaveBtn.clicked += HandleSaveConfigClicked;
            if (_recaptureBtn != null) _recaptureBtn.clicked += HandleRecaptureClicked;
            if (_saveLocalBtn != null) _saveLocalBtn.clicked += HandleSaveLocalClicked;
            if (_submitBtn != null) _submitBtn.clicked += HandleSubmitClicked;
            if (_openIssueBtn != null) _openIssueBtn.clicked += HandleOpenIssueClicked;

            if (_categoryButtons != null)
            {
                if (_categoryButtons[0] != null) _categoryButtons[0].clicked += HandleCatGameplay;
                if (_categoryButtons[1] != null) _categoryButtons[1].clicked += HandleCatUi;
                if (_categoryButtons[2] != null) _categoryButtons[2].clicked += HandleCatGraphics;
                if (_categoryButtons[3] != null) _categoryButtons[3].clicked += HandleCatAudio;
                if (_categoryButtons[4] != null) _categoryButtons[4].clicked += HandleCatCoop;
                if (_categoryButtons[5] != null) _categoryButtons[5].clicked += HandleCatPerf;
                if (_categoryButtons[6] != null) _categoryButtons[6].clicked += HandleCatOther;
            }

            if (_severityButtons != null)
            {
                if (_severityButtons[0] != null) _severityButtons[0].clicked += HandleSevLow;
                if (_severityButtons[1] != null) _severityButtons[1].clicked += HandleSevMedium;
                if (_severityButtons[2] != null) _severityButtons[2].clicked += HandleSevHigh;
                if (_severityButtons[3] != null) _severityButtons[3].clicked += HandleSevBlocker;
            }
        }

        private void UnbindControls()
        {
            if (_triggerPill != null)
            {
                _triggerPill.clicked -= HandleTriggerClicked;
                _triggerPill.UnregisterCallback<PointerEnterEvent>(HandleTriggerPointerEnter);
                _triggerPill.UnregisterCallback<PointerLeaveEvent>(HandleTriggerPointerLeave);
            }
            if (_setupToggleBtn != null) _setupToggleBtn.clicked -= HandleSetupToggleClicked;
            if (_closeBtn != null) _closeBtn.clicked -= HandleCloseClicked;
            if (_cfgSaveBtn != null) _cfgSaveBtn.clicked -= HandleSaveConfigClicked;
            if (_recaptureBtn != null) _recaptureBtn.clicked -= HandleRecaptureClicked;
            if (_saveLocalBtn != null) _saveLocalBtn.clicked -= HandleSaveLocalClicked;
            if (_submitBtn != null) _submitBtn.clicked -= HandleSubmitClicked;
            if (_openIssueBtn != null) _openIssueBtn.clicked -= HandleOpenIssueClicked;

            if (_categoryButtons != null)
            {
                if (_categoryButtons[0] != null) _categoryButtons[0].clicked -= HandleCatGameplay;
                if (_categoryButtons[1] != null) _categoryButtons[1].clicked -= HandleCatUi;
                if (_categoryButtons[2] != null) _categoryButtons[2].clicked -= HandleCatGraphics;
                if (_categoryButtons[3] != null) _categoryButtons[3].clicked -= HandleCatAudio;
                if (_categoryButtons[4] != null) _categoryButtons[4].clicked -= HandleCatCoop;
                if (_categoryButtons[5] != null) _categoryButtons[5].clicked -= HandleCatPerf;
                if (_categoryButtons[6] != null) _categoryButtons[6].clicked -= HandleCatOther;
            }

            if (_severityButtons != null)
            {
                if (_severityButtons[0] != null) _severityButtons[0].clicked -= HandleSevLow;
                if (_severityButtons[1] != null) _severityButtons[1].clicked -= HandleSevMedium;
                if (_severityButtons[2] != null) _severityButtons[2].clicked -= HandleSevHigh;
                if (_severityButtons[3] != null) _severityButtons[3].clicked -= HandleSevBlocker;
            }
        }

        private void HandleTriggerClicked() => TriggerCaptureAndOpen();
        private void HandleSetupToggleClicked() { UiClickFeedbackRequested?.Invoke(); _isSetupDrawerOpen = !_isSetupDrawerOpen; Render(); }
        private void HandleCloseClicked() { UiClickFeedbackRequested?.Invoke(); if (!_isSubmitting) CloseModal(); }
        private void HandleSaveConfigClicked() { UiClickFeedbackRequested?.Invoke(); SaveConfigFromFields(); }
        private void HandleRecaptureClicked() => TriggerCaptureAndOpen();
        private void HandleSaveLocalClicked() { UiClickFeedbackRequested?.Invoke(); SaveLocalBundleNow(); }
        private void HandleSubmitClicked() { UiClickFeedbackRequested?.Invoke(); SubmitCurrentReport(); }
        private void HandleOpenIssueClicked()
        {
            if (!string.IsNullOrWhiteSpace(_lastCreatedIssueUrl))
            {
                Application.OpenURL(_lastCreatedIssueUrl);
            }
        }

        private void HandleCatGameplay() => SelectCategory(BugReportCategory.Gameplay);
        private void HandleCatUi() => SelectCategory(BugReportCategory.Ui);
        private void HandleCatGraphics() => SelectCategory(BugReportCategory.Graphics);
        private void HandleCatAudio() => SelectCategory(BugReportCategory.Audio);
        private void HandleCatCoop() => SelectCategory(BugReportCategory.Coop);
        private void HandleCatPerf() => SelectCategory(BugReportCategory.Performance);
        private void HandleCatOther() => SelectCategory(BugReportCategory.Other);

        private void HandleSevLow() => SelectSeverity(BugReportSeverity.Low);
        private void HandleSevMedium() => SelectSeverity(BugReportSeverity.Medium);
        private void HandleSevHigh() => SelectSeverity(BugReportSeverity.High);
        private void HandleSevBlocker() => SelectSeverity(BugReportSeverity.Blocker);

        private void Render()
        {
            if (Root == null)
            {
                return;
            }

            EnsureServicesInitialized();

            bool showTrigger = AlphaBugReporterEnabled && _triggerVisible && !_isModalOpen && !_isCapturing;
            SetVisible(_triggerPill, showTrigger);
            ApplyTriggerPlacement(force: true);
            SetVisible(_backdrop, _isModalOpen);
            if (_backdrop != null)
            {
                _backdrop.pickingMode = _isModalOpen ? PickingMode.Position : PickingMode.Ignore;
            }

            if (!_isModalOpen)
            {
                return;
            }

            if (_targetPill != null)
            {
                _targetPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}/{1} · {2}",
                    _config.GitHubOwner,
                    _config.GitHubRepo,
                    _config.EffectiveArtifactsBranch);
            }

            SetVisible(_setupDrawer, _isSetupDrawerOpen);
            if (_setupToggleBtn != null)
            {
                _setupToggleBtn.EnableInClassList("bug-ghost-btn-active", _isSetupDrawerOpen);
            }

            string token = _configStore.ResolveEffectiveToken(_config, out string tokenSource);
            bool hasToken = !string.IsNullOrWhiteSpace(token);
            if (_tokenStatusPill != null)
            {
                _tokenStatusPill.text = hasToken
                    ? "TOKEN BEREIT (" + BugReportConfigSerializer.MaskToken(token) + ")"
                    : "TOKEN: NICHT GESETZT";
                _tokenStatusPill.EnableInClassList("bug-pill-ok", hasToken);
                _tokenStatusPill.EnableInClassList("bug-pill-warn", !hasToken);
                _tokenStatusPill.tooltip = tokenSource;
            }

            if (_isSetupDrawerOpen)
            {
                if (_cfgOwnerInput != null && _cfgOwnerInput.focusController?.focusedElement != _cfgOwnerInput)
                    _cfgOwnerInput.SetValueWithoutNotify(_config.GitHubOwner);
                if (_cfgRepoInput != null && _cfgRepoInput.focusController?.focusedElement != _cfgRepoInput)
                    _cfgRepoInput.SetValueWithoutNotify(_config.GitHubRepo);
                if (_cfgBranchInput != null && _cfgBranchInput.focusController?.focusedElement != _cfgBranchInput)
                    _cfgBranchInput.SetValueWithoutNotify(_config.EffectiveArtifactsBranch);
                if (_cfgReporterInput != null && _cfgReporterInput.focusController?.focusedElement != _cfgReporterInput)
                    _cfgReporterInput.SetValueWithoutNotify(_config.ReporterName);
                if (_cfgTokenInput != null && _cfgTokenInput.focusController?.focusedElement != _cfgTokenInput)
                    _cfgTokenInput.SetValueWithoutNotify(_config.PersonalAccessToken);
            }

            if (_categoryButtons != null)
            {
                for (int i = 0; i < _categoryButtons.Length; i++)
                {
                    if (_categoryButtons[i] != null)
                    {
                        _categoryButtons[i].EnableInClassList("bug-chip-btn-active", i == (int)_selectedCategory);
                    }
                }
            }

            if (_severityButtons != null)
            {
                for (int i = 0; i < _severityButtons.Length; i++)
                {
                    if (_severityButtons[i] != null)
                    {
                        bool active = i == (int)_selectedSeverity;
                        bool isBlocker = i == (int)BugReportSeverity.Blocker;
                        _severityButtons[i].EnableInClassList("bug-chip-btn-active", active && !isBlocker);
                        _severityButtons[i].EnableInClassList("bug-chip-btn-danger-active", active && isBlocker);
                    }
                }
            }

            bool hasPreview = _previewTexture != null;
            if (_screenshotPreview != null)
            {
                _screenshotPreview.style.backgroundImage = hasPreview
                    ? new StyleBackground(_previewTexture)
                    : StyleKeyword.None;
            }

            SetVisible(_screenshotEmptyLabel, !hasPreview);

            if (_shotSizePill != null)
            {
                if (_capturedJpegBytes != null && _capturedJpegBytes.Length > 0)
                {
                    float kb = _capturedJpegBytes.Length / 1024f;
                    _shotSizePill.text = string.Format(CultureInfo.InvariantCulture, "JPEG · {0:0} KB", kb);
                }
                else
                {
                    _shotSizePill.text = "KEIN BILD";
                }
            }

            if (_ticketIdLabel != null)
            {
                _ticketIdLabel.text = _capturedSnapshot != null ? _capturedSnapshot.TicketId : "—";
            }

            if (_snapshotSummaryLabel != null)
            {
                _snapshotSummaryLabel.text = _capturedSnapshot != null
                    ? _capturedSnapshot.BuildCompactSummaryLine()
                    : "Kein Snapshot erfasst.";
            }

            if (_statusLabel != null)
            {
                _statusLabel.text = _statusMessage;
                _statusLabel.EnableInClassList("bug-footer-status-error", _statusIsError);
                _statusLabel.EnableInClassList("bug-footer-status-busy", _isSubmitting);
            }

            SetVisible(_openIssueBtn, !string.IsNullOrWhiteSpace(_lastCreatedIssueUrl));

            if (_submitBtn != null)
            {
                _submitBtn.SetEnabled(!_isSubmitting);
                _submitBtn.text = _isSubmitting ? "SENDE..." : "AN GITHUB SENDEN";
            }

            if (_saveLocalBtn != null) _saveLocalBtn.SetEnabled(!_isSubmitting);
            if (_recaptureBtn != null) _recaptureBtn.SetEnabled(!_isSubmitting);
            if (_closeBtn != null) _closeBtn.SetEnabled(!_isSubmitting);
        }

        private static void SetVisible(VisualElement el, bool visible)
        {
            if (el == null)
            {
                return;
            }

            el.EnableInClassList("hidden", !visible);
        }
    }
}
