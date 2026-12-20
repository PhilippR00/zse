using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZSE.Launcher.Core;

namespace ZSE.Launcher
{
    public enum LauncherPreviewMode
    {
        None = 0,
        Setup = 1,
        Installed = 2,
        Updating = 3,
        Error = 4
    }

    public sealed class LauncherForm : Form
    {
        private readonly LauncherConfig _config;
        private readonly bool _autoLaunchArgAllowed;
        private readonly string _currentLauncherVersion;
        private readonly string[] _originalArgs;
        private readonly LauncherPreviewMode _previewMode;
        private readonly IGameProcessChecker _processChecker;
        private readonly DownloadSpeedEstimator _speedEstimator = new DownloadSpeedEstimator();
        private readonly Stopwatch _downloadWatch = new Stopwatch();

        private bool _isInstallMode;
        private bool _setupWizardVisible;
        private bool _isBusy;
        private bool _isSteamRunning;
        private bool _countdownActive;
        private int _countdownSeconds;
        private string _installRoot;
        private string _installedVersion = string.Empty;
        private string _availableVersion = string.Empty;
        private string _releaseNotes = string.Empty;
        private bool _usedDeltaInRun;
        private UpdateStepPhase _maxPhaseInRun = UpdateStepPhase.CheckVersion;
        private long _estimatedRequiredBytes = DiskSpaceHelper.DefaultEstimatedInstallBytes;
        private bool _hasEnoughDiskSpace = true;
        private ResolvedReleaseInfo? _cachedLatestRelease;
        private UpdateOutcome? _lastOutcome;
        private CancellationTokenSource? _cts;
        private LauncherLogger _logger;
        private string _lastErrorDetails = string.Empty;

        // Branding bitmaps/icon owned by form
        private readonly Bitmap? _keyArtBitmap;
        private readonly Bitmap? _logoBitmap;
        private readonly Icon? _appIcon;

        // Timers
        private readonly System.Windows.Forms.Timer _steamTimer;
        private readonly System.Windows.Forms.Timer _countdownTimer;

        // Shell Chrome
        private readonly Label _titleBarText;
        private readonly ZseHeroPanel _heroPanel;

        // Setup Wizard panel
        private readonly Panel _setupView;
        private readonly TextBox _installPathTextBox;
        private readonly Label _diskSpaceLabel;
        private readonly Panel _diskSpaceBarFill;
        private readonly ZseCheckBox _desktopShortcutCheck;
        private readonly ZseCheckBox _startMenuShortcutCheck;
        private readonly ZsePatchNotesPanel _setupPatchNotes;

        // Hub / Update Pipeline panel
        private readonly Panel _hubView;
        private readonly ZseStepperControl _stepper;
        private readonly Label _statusLabel;
        private readonly Label _percentLabel;
        private readonly ZseProgressBar _progressBar;
        private readonly Label _telemetryLeftLabel;
        private readonly Label _telemetryRightLabel;
        private readonly ZsePatchNotesPanel _hubPatchNotes;

        // Error Detail panel (inside Hub view)
        private readonly Panel _errorPanel;
        private readonly Label _errorTitleLabel;
        private readonly TextBox _errorDetailBox;
        private readonly ZseButton _copyErrorButton;
        private readonly ZseButton _openLogButton;
        private readonly ZseButton _errorRetryButton;

        // Footer controls
        private readonly Panel _footerPanel;
        private readonly ZseButton _actionsButton;
        private readonly ZseCheckBox _autoStartCheck;
        private readonly Label _setupFooterHint;
        private readonly ZseButton _secondaryButton;
        private readonly ZseButton _primaryButton;
        private readonly ContextMenuStrip _actionsMenu;

        private const string SamplePreviewNotes =
            "## Highlights in 0.5.3\n" +
            "- **Neuer ZSE Launcher & Installer:** Randloses Dark-Console-Design mit Key-Art, Live-MB/s, ETA und 6-Phasen-Stepper.\n" +
            "- **Delta-Updates (64 KB Chunks):** Nur geänderte Blöcke werden über HTTP Range geladen — bis zu `90 %` kleinere Updates.\n" +
            "- **Savegame-Schutz:** `ZSE_Profiles` und `ZSE_Settings` bleiben bei Installation, Update & Deinstallation unberührt.\n" +
            "\n" +
            "### Verbesserungen & Fixes\n" +
            "- **Running-Process-Schutz:** Erkennt eine noch laufende `zse.exe` vor dem atomaren Dateitausch.\n" +
            "- **Erstinstallations-Wizard:** Zielordner, Speicherplatzprüfung sowie Desktop- & Startmenü-Verknüpfungen frei wählbar.\n" +
            "- **Steam-Co-op-Status:** Zeigt im Hub direkt an, ob Steam bereits gestartet ist.\n";

        public LauncherForm(
            LauncherConfig config,
            bool isInstallMode,
            bool autoLaunchGame,
            string currentLauncherVersion = LauncherVersionHelper.FallbackVersion,
            string[]? originalArgs = null,
            LauncherPreviewMode previewMode = LauncherPreviewMode.None,
            IGameProcessChecker? processChecker = null)
        {
            _config = config;
            _isInstallMode = isInstallMode;
            _autoLaunchArgAllowed = autoLaunchGame;
            _installRoot = config.ResolveInstallDirectory();
            _currentLauncherVersion = LauncherVersionHelper.NormalizeOrFallback(currentLauncherVersion);
            _originalArgs = originalArgs ?? Array.Empty<string>();
            _previewMode = previewMode;
            _processChecker = processChecker ?? new SystemGameProcessChecker();
            _logger = new LauncherLogger(_installRoot);

            _keyArtBitmap = ZsePalette.LoadKeyArt();
            _logoBitmap = ZsePalette.LoadTitleLogo();
            _appIcon = ZsePalette.LoadAppIcon();

            Text = isInstallMode ? "ZSE — Installer & Auto-Updater" : "ZSE — Launcher";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(880, 636);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ZsePalette.Border; // 1px outer frame via Padding(1)
            ForeColor = ZsePalette.TextPrimary;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            Padding = new Padding(1);
            DoubleBuffered = true;

            if (_appIcon != null)
            {
                Icon = _appIcon;
            }
            else
            {
                TryApplyFallbackWindowIcon();
            }

            // Inner root container inside 1px Border
            var root = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Canvas
            };

            // 1. Top 3px Amber Accent Bar
            var topAccent = new Panel
            {
                Dock = DockStyle.Top,
                Height = 3,
                BackColor = ZsePalette.Amber
            };

            // 2. Custom Title Bar (36px)
            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                BackColor = ZsePalette.Surface
            };
            titleBar.MouseDown += OnDragMouseDown;

            if (_appIcon != null)
            {
                Bitmap titleIconBmp = _appIcon.ToBitmap();
                var iconBox = new PictureBox
                {
                    Image = titleIconBmp,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Size = new Size(18, 18),
                    Location = new Point(14, 9),
                    BackColor = ZsePalette.Surface
                };
                iconBox.Disposed += (_, _) => titleIconBmp.Dispose();
                iconBox.MouseDown += OnDragMouseDown;
                titleBar.Controls.Add(iconBox);
            }

            _titleBarText = new Label
            {
                Text = isInstallMode ? "ZSE  //  WINDOWS-INSTALLER & AUTO-UPDATER" : "ZSE  //  AUTO-UPDATER & LAUNCHER",
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(_appIcon != null ? 38 : 14, 10),
                BackColor = ZsePalette.Surface,
                UseMnemonic = false
            };
            _titleBarText.MouseDown += OnDragMouseDown;
            titleBar.Controls.Add(_titleBarText);

            var closeWinBtn = CreateTitleBarButton("×", ZsePalette.Red, 12.5f);
            closeWinBtn.Click += (_, _) => Close();
            var minWinBtn = CreateTitleBarButton("—", ZsePalette.SurfaceElevated, 9.5f);
            minWinBtn.Click += (_, _) => WindowState = FormWindowState.Minimized;

            var launcherVerLabel = new Label
            {
                Text = $"LAUNCHER v{_currentLauncherVersion}",
                ForeColor = ZsePalette.TextMuted,
                Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Size = new Size(150, 36),
                Dock = DockStyle.Right,
                Padding = new Padding(0, 0, 10, 0),
                BackColor = ZsePalette.Surface
            };
            launcherVerLabel.MouseDown += OnDragMouseDown;

            titleBar.Controls.Add(launcherVerLabel);
            titleBar.Controls.Add(minWinBtn);
            titleBar.Controls.Add(closeWinBtn);

            // 3. Hero Banner (176px)
            _heroPanel = new ZseHeroPanel(_keyArtBitmap, _logoBitmap)
            {
                Dock = DockStyle.Top,
                Height = 176
            };
            _heroPanel.DragRequested += () => NativeWindowDrag.DragForm(this);

            // 4. Footer Action Dock (64px)
            _footerPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = ZsePalette.Surface
            };
            _footerPanel.Paint += (_, e) =>
            {
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawLine(pen, 0, 0, _footerPanel.Width, 0);
            };

            _actionsMenu = BuildActionsContextMenu();

            _actionsButton = new ZseButton
            {
                Text = "AKTIONEN",
                Variant = ZseButtonVariant.Ghost,
                HasDropdownArrow = true,
                Size = new Size(124, 36),
                Location = new Point(24, 14)
            };
            _actionsButton.Click += (_, _) =>
            {
                _actionsMenu.Show(_actionsButton, new Point(0, -_actionsMenu.PreferredSize.Height - 4));
            };
            _footerPanel.Controls.Add(_actionsButton);

            _autoStartCheck = new ZseCheckBox
            {
                Text = "Auto-Start (3 s)",
                Checked = _config.AutoLaunch,
                Size = new Size(148, 26),
                Location = new Point(160, 19),
                BackColor = ZsePalette.Surface,
                ForeColor = ZsePalette.TextSecondary
            };
            _autoStartCheck.CheckedChanged += OnAutoStartToggled;
            _footerPanel.Controls.Add(_autoStartCheck);

            _setupFooterHint = new Label
            {
                Text = "Ohne Admin-Rechte · Savegames (ZSE_Profiles & ZSE_Settings) bleiben geschützt",
                ForeColor = ZsePalette.TextMuted,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                AutoSize = true,
                Location = new Point(24, 24),
                BackColor = ZsePalette.Surface,
                UseMnemonic = false
            };
            _footerPanel.Controls.Add(_setupFooterHint);

            _primaryButton = new ZseButton
            {
                Text = "ZSE STARTEN",
                Variant = ZseButtonVariant.PrimaryAmber,
                Size = new Size(188, 36)
            };
            _primaryButton.Click += OnPrimaryButtonClick;
            _footerPanel.Controls.Add(_primaryButton);

            _secondaryButton = new ZseButton
            {
                Text = "SCHLIESSEN",
                Variant = ZseButtonVariant.Secondary,
                Size = new Size(166, 36)
            };
            _secondaryButton.Click += OnSecondaryButtonClick;
            _footerPanel.Controls.Add(_secondaryButton);

            _footerPanel.Layout += (_, _) =>
            {
                int fw = _footerPanel.ClientSize.Width;
                _primaryButton.Location = new Point(fw - 24 - _primaryButton.Width, 14);
                _secondaryButton.Location = new Point(_primaryButton.Left - 10 - _secondaryButton.Width, 14);
            };

            // 5. Content Host (fills middle between Hero and Footer)
            var contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Canvas,
                Padding = new Padding(24, 16, 24, 16)
            };

            // 5A. Setup Wizard View
            _setupView = BuildSetupView(
                out _installPathTextBox,
                out _diskSpaceLabel,
                out _diskSpaceBarFill,
                out _desktopShortcutCheck,
                out _startMenuShortcutCheck,
                out _setupPatchNotes);

            // 5B. Hub / Pipeline View
            _hubView = BuildHubView(
                out _stepper,
                out _statusLabel,
                out _percentLabel,
                out _progressBar,
                out _telemetryLeftLabel,
                out _telemetryRightLabel,
                out _hubPatchNotes,
                out _errorPanel,
                out _errorTitleLabel,
                out _errorDetailBox,
                out _copyErrorButton,
                out _openLogButton,
                out _errorRetryButton);

            contentHost.Controls.Add(_setupView);
            contentHost.Controls.Add(_hubView);

            // Dock Z-order: Fill first, Bottom/Top last (last added docks outermost)
            root.Controls.Add(contentHost);
            root.Controls.Add(_footerPanel);
            root.Controls.Add(_heroPanel);
            root.Controls.Add(titleBar);
            root.Controls.Add(topAccent);

            Controls.Add(root);

            _steamTimer = new System.Windows.Forms.Timer { Interval = 4000 };
            _steamTimer.Tick += (_, _) => RefreshSteamStatus();

            _countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _countdownTimer.Tick += OnCountdownTick;

            Shown += OnFormShown;
            FormClosing += OnFormClosing;

            // Initialize state immediately so first paint is complete
            _isSteamRunning = _previewMode == LauncherPreviewMode.None
                ? _processChecker.IsSteamRunning()
                : _previewMode != LauncherPreviewMode.Error;
            _installedVersion = ReadLocalInstalledVersion();
            UpdateHeroHeader();
        }

        private Button CreateTitleBarButton(string glyph, Color hoverColor, float fontSize)
        {
            var btn = new Button
            {
                Text = glyph,
                Dock = DockStyle.Right,
                Width = 44,
                FlatStyle = FlatStyle.Flat,
                BackColor = ZsePalette.Surface,
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", fontSize, FontStyle.Regular),
                TabStop = false,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = hoverColor;
            btn.FlatAppearance.MouseDownBackColor = hoverColor;
            btn.MouseEnter += (_, _) => btn.ForeColor = ZsePalette.TextPrimary;
            btn.MouseLeave += (_, _) => btn.ForeColor = ZsePalette.TextSecondary;
            return btn;
        }

        private Panel BuildSetupView(
            out TextBox pathTextBox,
            out Label diskSpaceLabel,
            out Panel diskSpaceFill,
            out ZseCheckBox desktopCheck,
            out ZseCheckBox startMenuCheck,
            out ZsePatchNotesPanel patchNotes)
        {
            var view = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Canvas,
                Visible = false
            };

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = ZsePalette.Canvas,
                Margin = Padding.Empty
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var leftCard = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Surface,
                Margin = Padding.Empty
            };
            leftCard.Paint += (_, e) =>
            {
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, leftCard.Width - 1, leftCard.Height - 1);
            };

            var pathHeader = new Label
            {
                Text = "INSTALLATIONSORDNER",
                ForeColor = ZsePalette.Amber,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(16, 14),
                AutoSize = true
            };
            leftCard.Controls.Add(pathHeader);

            var pathInputBorder = new Panel
            {
                Location = new Point(16, 36),
                Size = new Size(310, 32),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = ZsePalette.SurfaceInput,
                Padding = new Padding(8, 7, 8, 5)
            };
            pathInputBorder.Paint += (_, e) =>
            {
                using var pen = new Pen(ZsePalette.BorderStrong, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, pathInputBorder.Width - 1, pathInputBorder.Height - 1);
            };

            var tb = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = ZsePalette.SurfaceInput,
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Text = _installRoot
            };
            tb.TextChanged += (_, _) => OnInstallPathChanged();
            pathInputBorder.Controls.Add(tb);
            leftCard.Controls.Add(pathInputBorder);

            var browseBtn = new ZseButton
            {
                Text = "DURCHSUCHEN",
                Variant = ZseButtonVariant.Secondary,
                Size = new Size(110, 32),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold)
            };
            leftCard.Controls.Add(browseBtn);

            leftCard.Layout += (_, _) =>
            {
                int rightMargin = 16;
                int gap = 8;
                browseBtn.Location = new Point(Math.Max(160, leftCard.ClientSize.Width - rightMargin - browseBtn.Width), 36);
                pathInputBorder.Width = Math.Max(120, browseBtn.Left - gap - 16);
            };

            browseBtn.Click += (_, _) =>
            {
                using var dlg = new FolderBrowserDialog
                {
                    Description = "Installationsordner für ZSE wählen",
                    UseDescriptionForTitle = true,
                    SelectedPath = Directory.Exists(tb.Text) ? tb.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                };
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    string chosen = dlg.SelectedPath.Trim();
                    string leaf = Path.GetFileName(chosen.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!string.Equals(leaf, "ZSE", StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = Path.Combine(chosen, "ZSE");
                    }
                    tb.Text = chosen;
                }
            };

            var diskTrack = new Panel
            {
                Location = new Point(16, 76),
                Size = new Size(leftCard.Width - 32, 4),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = ZsePalette.Canvas
            };
            var dsFill = new Panel
            {
                Dock = DockStyle.Left,
                Width = 120,
                BackColor = ZsePalette.Moss
            };
            diskTrack.Controls.Add(dsFill);
            leftCard.Controls.Add(diskTrack);

            var dsLabel = new Label
            {
                Location = new Point(16, 84),
                Size = new Size(leftCard.Width - 32, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Text = "Speicherplatz wird geprüft..."
            };
            leftCard.Controls.Add(dsLabel);

            var optionsHeader = new Label
            {
                Text = "VERKNÜPFUNGEN",
                ForeColor = ZsePalette.Amber,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(16, 114),
                AutoSize = true
            };
            leftCard.Controls.Add(optionsHeader);

            var dtCheck = new ZseCheckBox
            {
                Text = "Desktop-Verknüpfung erstellen",
                Checked = true,
                Location = new Point(16, 136),
                Size = new Size(340, 24),
                BackColor = ZsePalette.Surface
            };
            leftCard.Controls.Add(dtCheck);

            var smCheck = new ZseCheckBox
            {
                Text = "Startmenü-Eintrag erstellen (inkl. Deinstallation)",
                Checked = true,
                Location = new Point(16, 162),
                Size = new Size(370, 24),
                BackColor = ZsePalette.Surface
            };
            leftCard.Controls.Add(smCheck);

            var saveShield = new Panel
            {
                Location = new Point(16, 198),
                Size = new Size(leftCard.Width - 32, 46),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = ZsePalette.MossWash,
                Padding = new Padding(12, 7, 10, 7)
            };
            saveShield.Paint += (_, e) =>
            {
                using var bar = new SolidBrush(ZsePalette.Moss);
                e.Graphics.FillRectangle(bar, 0, 0, 3, saveShield.Height);
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, saveShield.Width - 1, saveShield.Height - 1);
            };
            var saveShieldLbl = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = "Savegame-Schutz: ZSE_Profiles & ZSE_Settings liegen separat in AppData\\LocalLow und bleiben immer unangetastet."
            };
            saveShield.Controls.Add(saveShieldLbl);
            leftCard.Controls.Add(saveShield);

            leftCard.Layout += (_, _) =>
            {
                diskTrack.Width = Math.Max(80, leftCard.ClientSize.Width - 32);
                dsLabel.Width = Math.Max(80, leftCard.ClientSize.Width - 32);
                saveShield.Height = 56;
                saveShield.Location = new Point(16, Math.Max(202, leftCard.ClientSize.Height - saveShield.Height - 16));
                saveShield.Width = Math.Max(80, leftCard.ClientSize.Width - 32);
            };

            var rightNotes = new ZsePatchNotesPanel
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };

            grid.Controls.Add(leftCard, 0, 0);
            grid.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = ZsePalette.Canvas }, 1, 0);
            grid.Controls.Add(rightNotes, 2, 0);
            view.Controls.Add(grid);

            pathTextBox = tb;
            diskSpaceLabel = dsLabel;
            diskSpaceFill = dsFill;
            desktopCheck = dtCheck;
            startMenuCheck = smCheck;
            patchNotes = rightNotes;
            return view;
        }

        private Panel BuildHubView(
            out ZseStepperControl stepper,
            out Label statusLabel,
            out Label percentLabel,
            out ZseProgressBar progressBar,
            out Label telemetryLeft,
            out Label telemetryRight,
            out ZsePatchNotesPanel patchNotes,
            out Panel errorPanel,
            out Label errorTitle,
            out TextBox errorDetailBox,
            out ZseButton copyBtn,
            out ZseButton logBtn,
            out ZseButton retryBtn)
        {
            var view = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Canvas,
                Visible = false
            };

            var stp = new ZseStepperControl
            {
                Dock = DockStyle.Top,
                Height = 60
            };

            var spacer1 = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = ZsePalette.Canvas };

            var progressCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 76,
                BackColor = ZsePalette.Surface,
                Padding = new Padding(14, 10, 14, 10)
            };
            progressCard.Paint += (_, e) =>
            {
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, progressCard.Width - 1, progressCard.Height - 1);
            };

            var stLabel = new Label
            {
                Location = new Point(14, 10),
                Size = new Size(640, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Text = "Initialisiere...",
                AutoEllipsis = true,
                UseMnemonic = false
            };
            var pctLabel = new Label
            {
                Size = new Size(80, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                ForeColor = ZsePalette.Amber,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleRight,
                Text = "0 %"
            };
            var pBar = new ZseProgressBar
            {
                Location = new Point(14, 34),
                Size = new Size(760, 12),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var tLeft = new Label
            {
                Location = new Point(14, 51),
                Size = new Size(520, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Text = "Spielstände (ZSE_Profiles & ZSE_Settings) bleiben unangetastet.",
                AutoEllipsis = true,
                UseMnemonic = false
            };
            var tRight = new Label
            {
                Size = new Size(250, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                ForeColor = ZsePalette.TextMuted,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleRight,
                Text = string.Empty
            };

            progressCard.Controls.Add(stLabel);
            progressCard.Controls.Add(pctLabel);
            progressCard.Controls.Add(pBar);
            progressCard.Controls.Add(tLeft);
            progressCard.Controls.Add(tRight);
            progressCard.Layout += (_, _) =>
            {
                int cw = progressCard.ClientSize.Width;
                pctLabel.Location = new Point(cw - 14 - pctLabel.Width, 10);
                stLabel.Width = Math.Max(120, pctLabel.Left - 22);
                pBar.Width = Math.Max(120, cw - 28);
                tRight.Location = new Point(cw - 14 - tRight.Width, 51);
                tLeft.Width = Math.Max(120, tRight.Left - 22);
            };

            var spacer2 = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = ZsePalette.Canvas };

            var lowerHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.Canvas
            };

            var notes = new ZsePatchNotesPanel { Dock = DockStyle.Fill };

            var errPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ZsePalette.RedWash,
                Visible = false
            };
            errPanel.Paint += (_, e) =>
            {
                using var bar = new SolidBrush(ZsePalette.Red);
                e.Graphics.FillRectangle(bar, 0, 0, 3, errPanel.Height);
                using var pen = new Pen(ZsePalette.Red, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, errPanel.Width - 1, errPanel.Height - 1);
            };

            var errTitle = new Label
            {
                Location = new Point(16, 10),
                Size = new Size(760, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = ZsePalette.RedHover,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Text = "Update fehlgeschlagen",
                UseMnemonic = false
            };
            var errBox = new TextBox
            {
                Location = new Point(16, 34),
                Size = new Size(760, 44),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = ZsePalette.SurfaceInput,
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Consolas", 8.5f, FontStyle.Regular)
            };
            NativeWindowDrag.ApplyDarkScrollBars(errBox);
            var btnCopy = new ZseButton
            {
                Text = "DETAILS KOPIEREN",
                Variant = ZseButtonVariant.Secondary,
                Size = new Size(146, 28),
                Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
            };
            btnCopy.Click += (_, _) =>
            {
                try
                {
                    Clipboard.SetText(string.IsNullOrWhiteSpace(_lastErrorDetails) ? errBox.Text : _lastErrorDetails);
                    btnCopy.Text = "KOPIERT ✓";
                }
                catch
                {
                }
            };

            var btnLog = new ZseButton
            {
                Text = "LOG ÖFFNEN",
                Variant = ZseButtonVariant.Ghost,
                Size = new Size(116, 28),
                Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
            };
            btnLog.Click += (_, _) => OpenLogFile();

            var btnRetry = new ZseButton
            {
                Text = "ERNEUT VERSUCHEN",
                Variant = ZseButtonVariant.PrimaryAmber,
                Size = new Size(154, 28),
                Visible = false,
                Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            btnRetry.Click += async (_, _) => await StartUpdateOrInstallPipelineAsync(forceRepair: false);

            errPanel.Controls.Add(errTitle);
            errPanel.Controls.Add(errBox);
            errPanel.Controls.Add(btnCopy);
            errPanel.Controls.Add(btnLog);
            errPanel.Controls.Add(btnRetry);
            errPanel.Layout += (_, _) =>
            {
                int ew = errPanel.ClientSize.Width;
                int eh = errPanel.ClientSize.Height;
                errTitle.Width = Math.Max(100, ew - 32);
                errBox.Size = new Size(Math.Max(100, ew - 32), Math.Max(28, eh - 82));
                int by = eh - 38;
                btnCopy.Location = new Point(16, by);
                btnLog.Location = new Point(170, by);
                btnRetry.Location = new Point(ew - 16 - btnRetry.Width, by);
            };

            lowerHost.Controls.Add(notes);
            lowerHost.Controls.Add(errPanel);

            view.Controls.Add(lowerHost);
            view.Controls.Add(spacer2);
            view.Controls.Add(progressCard);
            view.Controls.Add(spacer1);
            view.Controls.Add(stp);

            stepper = stp;
            statusLabel = stLabel;
            percentLabel = pctLabel;
            progressBar = pBar;
            telemetryLeft = tLeft;
            telemetryRight = tRight;
            patchNotes = notes;
            errorPanel = errPanel;
            errorTitle = errTitle;
            errorDetailBox = errBox;
            copyBtn = btnCopy;
            logBtn = btnLog;
            retryBtn = btnRetry;
            return view;
        }

        private ContextMenuStrip BuildActionsContextMenu()
        {
            var menu = new ContextMenuStrip
            {
                Renderer = new ZseDarkMenuRenderer(),
                ShowImageMargin = false,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular)
            };

            var repairItem = new ToolStripMenuItem("Dateien reparieren / Neu installieren");
            repairItem.Click += async (_, _) =>
            {
                if (_previewMode != LauncherPreviewMode.None || _isBusy) return;
                CancelCountdown();
                await StartUpdateOrInstallPipelineAsync(forceRepair: true);
            };

            var openInstallItem = new ToolStripMenuItem("Installationsordner öffnen");
            openInstallItem.Click += (_, _) => OpenFolderSafe(_installRoot);

            var openSavesItem = new ToolStripMenuItem("Savegames öffnen (AppData\\LocalLow)");
            openSavesItem.Click += (_, _) => OpenFolderSafe(WindowsInstallerService.ResolveSavegamesDirectory());

            var openReleasesItem = new ToolStripMenuItem("GitHub Releases öffnen");
            openReleasesItem.Click += (_, _) => OpenUrlSafe($"https://github.com/{_config.GitHubOwner}/{_config.GitHubRepo}/releases");

            var openBugItem = new ToolStripMenuItem("Bug melden (GitHub Issues)");
            openBugItem.Click += (_, _) => OpenUrlSafe($"https://github.com/{_config.GitHubOwner}/{_config.GitHubRepo}/issues/new");

            var openLogItem = new ToolStripMenuItem("Logdatei öffnen (launcher.log)");
            openLogItem.Click += (_, _) => OpenLogFile();

            var uninstallItem = new ToolStripMenuItem("ZSE deinstallieren...") { Tag = "danger" };
            uninstallItem.Click += (_, _) =>
            {
                if (_previewMode != LauncherPreviewMode.None || _isBusy) return;
                CancelCountdown();
                RunInteractiveUninstallFromHub();
            };

            menu.Items.Add(repairItem);
            menu.Items.Add(openInstallItem);
            menu.Items.Add(openSavesItem);
            menu.Items.Add(openReleasesItem);
            menu.Items.Add(openBugItem);
            menu.Items.Add(openLogItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(uninstallItem);
            return menu;
        }

        private async void OnFormShown(object? sender, EventArgs e)
        {
            if (_previewMode != LauncherPreviewMode.None)
            {
                ApplyPreviewMode(_previewMode);
                return;
            }

            _steamTimer.Start();

            if (_isInstallMode)
            {
                ShowSetupWizard();
                await PrefetchSetupReleaseMetadataAsync();
            }
            else
            {
                ShowHubView();
                await StartUpdateOrInstallPipelineAsync(forceRepair: false);
            }
        }

        private void ApplyPreviewMode(LauncherPreviewMode mode)
        {
            _installedVersion = "0.5.2";
            _availableVersion = "0.5.3";
            _releaseNotes = SamplePreviewNotes;

            switch (mode)
            {
                case LauncherPreviewMode.Setup:
                    _isInstallMode = true;
                    _installedVersion = string.Empty;
                    _setupPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                    ShowSetupWizard();
                    EvaluateAndRenderDiskSpace();
                    break;

                case LauncherPreviewMode.Updating:
                    _isInstallMode = false;
                    ShowHubView();
                    _errorPanel.Visible = false;
                    _hubPatchNotes.Visible = true;
                    _hubPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                    _stepper.State = UpdateStepper.BuildState(UpdateStepPhase.Download, isDelta: true, isCompleted: false, hasError: false);
                    _progressBar.Indeterminate = false;
                    _progressBar.FillColor = ZsePalette.Amber;
                    _progressBar.Value = 62;
                    _percentLabel.Text = "62 %";
                    _percentLabel.ForeColor = ZsePalette.Amber;
                    _statusLabel.Text = "Lade Delta-Chunks herunter...";
                    _telemetryLeftLabel.Text = "Download: 18,4 MB / 29,6 MB  ·  142 Chunks wiederverwendet";
                    _telemetryRightLabel.Text = "12,8 MB/s  ·  ETA ~1 s";
                    _primaryButton.Enabled = false;
                    _primaryButton.Text = "WIRD AUSGEFÜHRT...";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = "ABBRECHEN";
                    _actionsButton.Enabled = false;
                    _autoStartCheck.Enabled = false;
                    UpdateHeroHeader("Update läuft...", $"Quelle: github.com/{_config.GitHubOwner}/{_config.GitHubRepo}  ·  Ziel: {_installRoot}");
                    break;

                case LauncherPreviewMode.Error:
                    _isInstallMode = false;
                    ShowHubView();
                    _stepper.State = UpdateStepper.BuildState(UpdateStepPhase.Install, isDelta: true, isCompleted: false, hasError: true);
                    _progressBar.Indeterminate = false;
                    _progressBar.FillColor = ZsePalette.Red;
                    _progressBar.Value = 94;
                    _percentLabel.Text = "FEHLER";
                    _percentLabel.ForeColor = ZsePalette.RedHover;
                    _statusLabel.Text = "Update pausiert — ZSE läuft noch";
                    _telemetryLeftLabel.Text = "Es wurden keine Spieldateien verändert (Rollback-Schutz aktiv).";
                    _telemetryRightLabel.Text = string.Empty;
                    ShowErrorPanel(
                        "Dateitausch blockiert: zse.exe ist noch aktiv",
                        AtomicGameUpdater.GameRunningErrorMessage + Environment.NewLine + Environment.NewLine +
                        $"Zielordner: {_installRoot}\\Game" + Environment.NewLine +
                        "Installierte Version: 0.5.2  |  Verfügbare Version: 0.5.3" + Environment.NewLine +
                        $"Logdatei: {_logger.LogFilePath}");
                    _primaryButton.Enabled = true;
                    _primaryButton.Text = "ERNEUT VERSUCHEN";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = "SCHLIESSEN";
                    UpdateHeroHeader("Fehler aufgetreten", $"Quelle: github.com/{_config.GitHubOwner}/{_config.GitHubRepo}");
                    break;

                default: // Installed Hub
                    _isInstallMode = false;
                    _installedVersion = "0.5.3";
                    _availableVersion = "0.5.3";
                    ShowHubView();
                    _errorPanel.Visible = false;
                    _hubPatchNotes.Visible = true;
                    _hubPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                    _stepper.State = UpdateStepper.BuildState(UpdateStepPhase.Ready, isDelta: true, isCompleted: true, hasError: false);
                    _progressBar.Indeterminate = false;
                    _progressBar.FillColor = ZsePalette.Moss;
                    _progressBar.Value = 100;
                    _percentLabel.Text = "100 %";
                    _percentLabel.ForeColor = ZsePalette.Moss;
                    _statusLabel.Text = "Aktuell: ZSE 0.5.3";
                    _telemetryLeftLabel.Text = "ZSE erfolgreich per Delta-Update aktualisiert (3,42 MB geladen).";
                    _telemetryRightLabel.Text = "Bereit zum Start";
                    _primaryButton.Enabled = true;
                    _primaryButton.Text = "ZSE STARTEN";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = "AUF UPDATES PRÜFEN";
                    UpdateHeroHeader("Einsatzbereit", $"Installiert in: {_installRoot}");
                    break;
            }
        }

        private void ShowSetupWizard()
        {
            _setupWizardVisible = true;
            _setupView.Visible = true;
            _hubView.Visible = false;

            _actionsButton.Visible = false;
            _autoStartCheck.Visible = false;
            _setupFooterHint.Visible = true;

            _secondaryButton.Text = "SCHLIESSEN";
            _secondaryButton.Enabled = true;
            _primaryButton.Text = "INSTALLIEREN";
            _primaryButton.Variant = ZseButtonVariant.PrimaryAmber;

            _setupPatchNotes.SetReleaseNotes(_availableVersion, string.IsNullOrWhiteSpace(_releaseNotes)
                ? "Verbinde mit GitHub Releases, um die neuesten Patch-Notes zu laden...\n\nDeine Spielstände (`ZSE_Profiles` & `ZSE_Settings`) bleiben immer unangetastet."
                : _releaseNotes);

            EvaluateAndRenderDiskSpace();
            UpdateHeroHeader("Erstinstallation", $"Quelle: github.com/{_config.GitHubOwner}/{_config.GitHubRepo}  ·  Ohne Admin-Rechte");
        }

        private void ShowHubView()
        {
            _setupWizardVisible = false;
            _setupView.Visible = false;
            _hubView.Visible = true;

            _actionsButton.Visible = true;
            _autoStartCheck.Visible = true;
            _setupFooterHint.Visible = false;

            _hubPatchNotes.SetReleaseNotes(
                !string.IsNullOrWhiteSpace(_availableVersion) ? _availableVersion : _installedVersion,
                _releaseNotes);

            UpdateHeroHeader();
        }

        private async Task PrefetchSetupReleaseMetadataAsync()
        {
            try
            {
                using var feed = new GitHubReleaseClient(_config);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                ResolvedReleaseInfo latest = await feed.GetLatestReleaseAsync(cts.Token);
                if (IsDisposed) return;

                _cachedLatestRelease = latest;
                _availableVersion = latest.Manifest.Version;
                _releaseNotes = latest.Manifest.ReleaseNotes;
                _estimatedRequiredBytes = DiskSpaceHelper.EstimateRequiredBytes(latest.Manifest);
                _setupPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                EvaluateAndRenderDiskSpace();
                UpdateHeroHeader("Erstinstallation", $"Quelle: github.com/{_config.GitHubOwner}/{_config.GitHubRepo}  ·  Ohne Admin-Rechte");
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _logger.Warn($"Setup-Prefetch fehlgeschlagen: {ex.Message}");
                _setupPatchNotes.SetReleaseNotes(string.Empty, "Release-Notes konnten noch nicht geladen werden (offline oder GitHub nicht erreichbar). Du kannst die Installation trotzdem starten.");
            }
        }

        private void OnInstallPathChanged()
        {
            _installRoot = _installPathTextBox.Text.Trim();
            EvaluateAndRenderDiskSpace();
        }

        private void EvaluateAndRenderDiskSpace()
        {
            DiskSpaceCheckResult check = DiskSpaceHelper.EvaluateDiskSpace(_installRoot, _estimatedRequiredBytes);
            _hasEnoughDiskSpace = check.HasEnoughSpace;
            _diskSpaceLabel.Text = check.SummaryText;
            _diskSpaceLabel.ForeColor = check.HasEnoughSpace ? ZsePalette.TextSecondary : ZsePalette.RedHover;
            _diskSpaceBarFill.BackColor = check.HasEnoughSpace ? ZsePalette.Moss : ZsePalette.Red;

            if (_diskSpaceBarFill.Parent != null)
            {
                int trackW = Math.Max(1, _diskSpaceBarFill.Parent.ClientSize.Width);
                if (check.IsAvailable && check.FreeBytes > 0)
                {
                    double ratio = Math.Clamp((double)check.RequiredBytes / check.FreeBytes, 0.04, 1.0);
                    _diskSpaceBarFill.Width = (int)Math.Round(trackW * ratio);
                }
                else
                {
                    _diskSpaceBarFill.Width = check.HasEnoughSpace ? trackW / 4 : trackW;
                }
            }

            if (_setupWizardVisible && !_isBusy)
            {
                _primaryButton.Enabled = check.HasEnoughSpace && !string.IsNullOrWhiteSpace(_installRoot);
            }
        }

        private async Task StartUpdateOrInstallPipelineAsync(bool forceRepair)
        {
            if (_isBusy)
            {
                return;
            }

            CancelCountdown();
            _isBusy = true;
            _usedDeltaInRun = false;
            _maxPhaseInRun = UpdateStepPhase.CheckVersion;
            _speedEstimator.Reset();
            _downloadWatch.Restart();

            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            _errorPanel.Visible = false;
            _hubPatchNotes.Visible = true;
            _actionsButton.Enabled = false;
            _autoStartCheck.Enabled = false;
            _primaryButton.Enabled = false;
            _primaryButton.Text = "WIRD AUSGEFÜHRT...";
            _primaryButton.Variant = ZseButtonVariant.PrimaryAmber;
            _secondaryButton.Enabled = true;
            _secondaryButton.Text = "ABBRECHEN";

            _stepper.State = UpdateStepper.BuildState(UpdateStepPhase.CheckVersion, isDelta: false, isCompleted: false, hasError: false);
            _progressBar.Indeterminate = true;
            _progressBar.FillColor = ZsePalette.Amber;
            _progressBar.Value = 0;
            _percentLabel.Text = "...";
            _percentLabel.ForeColor = ZsePalette.Amber;
            _statusLabel.Text = forceRepair ? "Prüfe Spieldateien auf Schäden..." : "Prüfe auf neue ZSE-Version...";
            _telemetryLeftLabel.Text = "Verbinde mit Update-Server...";
            _telemetryRightLabel.Text = string.Empty;

            var progress = new Progress<UpdateProgress>(p =>
            {
                if (IsDisposed || ct.IsCancellationRequested) return;

                UpdateStepState stepState = UpdateStepper.MapFromProgress(p, _usedDeltaInRun, _maxPhaseInRun);
                _usedDeltaInRun = stepState.IsDelta;
                _maxPhaseInRun = stepState.ActivePhase;
                _stepper.State = stepState;

                _statusLabel.Text = p.Stage;

                if (p.Percent > 0 && p.Percent < 100 && stepState.ActivePhase != UpdateStepPhase.CheckVersion)
                {
                    _progressBar.Indeterminate = false;
                    _progressBar.Value = p.Percent;
                    _percentLabel.Text = $"{p.Percent} %";
                }
                else if (p.Percent >= 100)
                {
                    _progressBar.Indeterminate = false;
                    _progressBar.Value = 100;
                    _percentLabel.Text = "100 %";
                }
                else
                {
                    _progressBar.Indeterminate = true;
                    _percentLabel.Text = $"{Math.Max(0, p.Percent)} %";
                }

                if (p.TotalBytes > 0)
                {
                    DownloadMetrics metrics = _speedEstimator.Update(p.BytesReceived, p.TotalBytes, _downloadWatch.Elapsed.TotalSeconds);
                    string rx = DiskSpaceHelper.FormatBytes(p.BytesReceived);
                    string tot = DiskSpaceHelper.FormatBytes(p.TotalBytes);
                    _telemetryLeftLabel.Text = $"Download: {rx} / {tot}";
                    _telemetryRightLabel.Text = $"{metrics.FormattedSpeed}  ·  ETA {metrics.FormattedEta}";
                }
                else if (stepState.IsDelta)
                {
                    _telemetryRightLabel.Text = "Delta-Modus aktiv";
                }
            });

            try
            {
                _logger = new LauncherLogger(_installRoot);
                _logger.Info($"Starte {(forceRepair ? "Reparatur" : (_isInstallMode ? "Erstinstallation" : "Update-Prüfung"))} in '{_installRoot}' (Launcher v{_currentLauncherVersion})");

                using var feed = new GitHubReleaseClient(_config);
                ResolvedReleaseInfo? prefetched = _cachedLatestRelease;
                _cachedLatestRelease = null;

                if (!_isInstallMode && !forceRepair && !LauncherSelfUpdater.HasSkipSelfUpdateArg(_originalArgs))
                {
                    try
                    {
                        prefetched ??= await feed.GetLatestReleaseAsync(ct);
                        _availableVersion = prefetched.Manifest.Version;
                        _releaseNotes = prefetched.Manifest.ReleaseNotes;
                        _hubPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                        UpdateHeroHeader();

                        var selfUpdater = new LauncherSelfUpdater(feed);
                        SelfUpdateResult selfRes = await selfUpdater.TryApplySelfUpdateAsync(
                            prefetched,
                            Application.ExecutablePath,
                            _currentLauncherVersion,
                            _originalArgs,
                            progress,
                            ct);

                        if (selfRes.Status == SelfUpdateStatus.RestartRequired)
                        {
                            _logger.Info(selfRes.Message);
                            _statusLabel.Text = "Launcher aktualisiert — starte neu...";
                            _telemetryLeftLabel.Text = selfRes.Message;
                            Close();
                            return;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn($"Launcher-Self-Update übersprungen: {ex.Message}");
                        prefetched = null;
                    }
                }

                var updater = new AtomicGameUpdater(
                    _installRoot,
                    feed,
                    _config.GameExeRelativePath,
                    processChecker: _processChecker);

                if (prefetched != null && string.IsNullOrWhiteSpace(_releaseNotes))
                {
                    _availableVersion = prefetched.Manifest.Version;
                    _releaseNotes = prefetched.Manifest.ReleaseNotes;
                    _hubPatchNotes.SetReleaseNotes(_availableVersion, _releaseNotes);
                }

                UpdateOutcome outcome = await updater.EnsureUpToDateAsync(prefetched, forceRepair, progress, ct);
                _lastOutcome = outcome;

                if (!string.IsNullOrWhiteSpace(outcome.InstalledVersion))
                {
                    _installedVersion = outcome.InstalledVersion;
                }

                if (!string.IsNullOrWhiteSpace(outcome.RemoteVersion))
                {
                    _availableVersion = outcome.RemoteVersion;
                }

                if (_isInstallMode && outcome.CanLaunchGame)
                {
                    _stepper.State = UpdateStepper.BuildState(UpdateStepPhase.Install, outcome.UsedDeltaUpdate, isCompleted: false, hasError: false);
                    _statusLabel.Text = "Erstelle Verknüpfungen & Windows-Eintrag...";
                    _progressBar.Indeterminate = false;
                    _progressBar.Value = 97;
                    _percentLabel.Text = "97 %";

                    var options = new InstallOptions
                    {
                        CreateDesktopShortcut = _desktopShortcutCheck.Checked,
                        CreateStartMenuShortcut = _startMenuShortcutCheck.Checked
                    };

                    _config.InstallDirectory = _installRoot;
                    string iconPath = ResolveIconForInstall();
                    var installer = new WindowsInstallerService(
                        new WindowsShellShortcutCreator(),
                        new HkcuUninstallRegistryWriter(),
                        processChecker: _processChecker);

                    installer.InstallLauncherFilesAndShortcuts(
                        _installRoot,
                        Application.ExecutablePath,
                        iconPath,
                        _config,
                        outcome.InstalledVersion,
                        options);

                    _isInstallMode = false;
                    _titleBarText.Text = "ZSE  //  AUTO-UPDATER & LAUNCHER";
                }

                _progressBar.Indeterminate = false;
                _downloadWatch.Stop();

                if (outcome.Status == UpdateOutcomeStatus.Failed)
                {
                    _logger.Error(outcome.Message);
                    _stepper.State = UpdateStepper.BuildState(
                        outcome.BlockedByRunningProcess ? UpdateStepPhase.Install : _maxPhaseInRun,
                        outcome.UsedDeltaUpdate || _usedDeltaInRun,
                        isCompleted: false,
                        hasError: true);
                    _progressBar.FillColor = ZsePalette.Red;
                    _progressBar.Value = outcome.BlockedByRunningProcess ? 94 : Math.Max(10, _progressBar.Value);
                    _percentLabel.Text = "FEHLER";
                    _percentLabel.ForeColor = ZsePalette.RedHover;
                    _statusLabel.Text = outcome.BlockedByRunningProcess
                        ? "Update pausiert — ZSE läuft noch"
                        : "Update fehlgeschlagen";
                    _telemetryLeftLabel.Text = outcome.CanLaunchGame
                        ? "Vorherige lokale Version bleibt spielbar."
                        : "Details siehe Fehlerbereich unten.";
                    _telemetryRightLabel.Text = string.Empty;

                    ShowErrorPanel(
                        outcome.BlockedByRunningProcess ? "Dateitausch blockiert: zse.exe ist noch aktiv" : "Fehler beim Update",
                        outcome.Message + Environment.NewLine + Environment.NewLine +
                        $"Zielordner: {_installRoot}" + Environment.NewLine +
                        $"Logdatei: {_logger.LogFilePath}");

                    _primaryButton.Enabled = true;
                    _primaryButton.Text = outcome.CanLaunchGame ? "ERNEUT VERSUCHEN" : "ERNEUT PRÜFEN";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = outcome.CanLaunchGame ? "ZSE STARTEN" : "SCHLIESSEN";
                    UpdateHeroHeader("Fehler aufgetreten", $"Installationsordner: {_installRoot}");
                }
                else
                {
                    _logger.Info($"{outcome.Status}: {outcome.Message}");
                    _stepper.State = UpdateStepper.BuildState(
                        UpdateStepPhase.Ready,
                        outcome.UsedDeltaUpdate || _usedDeltaInRun,
                        isCompleted: true,
                        hasError: false);
                    _progressBar.FillColor = outcome.Status == UpdateOutcomeStatus.OfflineFallback
                        ? ZsePalette.Amber
                        : ZsePalette.Moss;
                    _progressBar.Value = 100;
                    _percentLabel.Text = "100 %";
                    _percentLabel.ForeColor = outcome.Status == UpdateOutcomeStatus.OfflineFallback
                        ? ZsePalette.Amber
                        : ZsePalette.Moss;
                    _statusLabel.Text = outcome.Status switch
                    {
                        UpdateOutcomeStatus.Installed => $"Installiert: ZSE {outcome.InstalledVersion}",
                        UpdateOutcomeStatus.Updated => $"Aktualisiert auf ZSE {outcome.InstalledVersion}",
                        UpdateOutcomeStatus.UpToDate => $"Aktuell: ZSE {outcome.InstalledVersion}",
                        UpdateOutcomeStatus.OfflineFallback => $"Offline-Modus · ZSE {outcome.InstalledVersion}",
                        _ => "Bereit"
                    };
                    _telemetryLeftLabel.Text = outcome.Message;
                    _telemetryRightLabel.Text = outcome.UsedDeltaUpdate ? "Delta-Update abgeschlossen" : "Bereit zum Start";

                    _primaryButton.Enabled = outcome.CanLaunchGame;
                    _primaryButton.Text = outcome.Status == UpdateOutcomeStatus.OfflineFallback
                        ? "OFFLINE STARTEN"
                        : "ZSE STARTEN";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = "AUF UPDATES PRÜFEN";

                    UpdateHeroHeader(
                        outcome.Status == UpdateOutcomeStatus.OfflineFallback ? "Offline-Modus" : "Einsatzbereit",
                        $"Installiert in: {_installRoot}");

                    if (_autoLaunchArgAllowed &&
                        _config.AutoLaunch &&
                        !_isInstallMode &&
                        !forceRepair &&
                        outcome.Status == UpdateOutcomeStatus.UpToDate &&
                        outcome.CanLaunchGame &&
                        !_processChecker.IsGameRunning(outcome.GameExecutablePath))
                    {
                        StartAutoLaunchCountdown();
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _downloadWatch.Stop();
                _logger.Info("Vorgang durch Benutzer abgebrochen.");
                _progressBar.Indeterminate = false;
                _progressBar.FillColor = ZsePalette.Amber;
                _percentLabel.Text = "ABGEBROCHEN";
                _percentLabel.ForeColor = ZsePalette.Amber;
                _statusLabel.Text = "Vorgang abgebrochen";
                _telemetryLeftLabel.Text = "Keine Änderungen an deiner bestehenden Installation übernommen.";
                _telemetryRightLabel.Text = string.Empty;
                _stepper.State = UpdateStepper.BuildState(_maxPhaseInRun, _usedDeltaInRun, isCompleted: false, hasError: false);

                if (_isInstallMode)
                {
                    ShowSetupWizard();
                }
                else
                {
                    _primaryButton.Enabled = true;
                    _primaryButton.Text = (_lastOutcome != null && _lastOutcome.CanLaunchGame) ? "ZSE STARTEN" : "ERNEUT PRÜFEN";
                    _secondaryButton.Enabled = true;
                    _secondaryButton.Text = "AUF UPDATES PRÜFEN";
                    UpdateHeroHeader("Abgebrochen", $"Installationsordner: {_installRoot}");
                }
            }
            catch (Exception ex)
            {
                _downloadWatch.Stop();
                _logger.Error("Unerwarteter Launcher-Fehler", ex);
                _progressBar.Indeterminate = false;
                _progressBar.FillColor = ZsePalette.Red;
                _percentLabel.Text = "FEHLER";
                _percentLabel.ForeColor = ZsePalette.RedHover;
                _statusLabel.Text = "Unerwarteter Fehler";
                _telemetryLeftLabel.Text = ex.Message;
                _telemetryRightLabel.Text = string.Empty;
                _stepper.State = UpdateStepper.BuildState(_maxPhaseInRun, _usedDeltaInRun, isCompleted: false, hasError: true);

                ShowErrorPanel(
                    "Unerwarteter Fehler im Launcher",
                    $"{ex.Message}{Environment.NewLine}{Environment.NewLine}{ex.StackTrace}{Environment.NewLine}{Environment.NewLine}Logdatei: {_logger.LogFilePath}");

                _primaryButton.Enabled = true;
                _primaryButton.Text = "ERNEUT VERSUCHEN";
                _secondaryButton.Enabled = true;
                _secondaryButton.Text = "SCHLIESSEN";
                UpdateHeroHeader("Fehler aufgetreten", $"Installationsordner: {_installRoot}");
            }
            finally
            {
                _isBusy = false;
                if (!_setupWizardVisible)
                {
                    _actionsButton.Enabled = true;
                    _autoStartCheck.Enabled = true;
                }
            }
        }

        private string ResolveIconForInstall()
        {
            string? exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string sideBySide = Path.Combine(exeDir ?? string.Empty, WindowsInstallerService.InstalledIconFileName);
            if (File.Exists(sideBySide))
            {
                return sideBySide;
            }

            string targetIcon = Path.Combine(_installRoot, WindowsInstallerService.InstalledIconFileName);
            return ZsePalette.ExtractEmbeddedIconTo(targetIcon) ?? string.Empty;
        }

        private void ShowErrorPanel(string title, string fullDetails)
        {
            _lastErrorDetails = fullDetails;
            _errorTitleLabel.Text = title;
            _errorDetailBox.Text = fullDetails;
            _copyErrorButton.Text = "DETAILS KOPIEREN";
            _hubPatchNotes.Visible = false;
            _errorPanel.Visible = true;
        }

        private void StartAutoLaunchCountdown()
        {
            _countdownActive = true;
            _countdownSeconds = 3;
            _countdownTimer.Start();
            _primaryButton.Text = $"START IN {_countdownSeconds} s";
            _secondaryButton.Text = "ABBRECHEN";
            _telemetryRightLabel.Text = $"Auto-Start in {_countdownSeconds} s...";
        }

        private void CancelCountdown()
        {
            if (!_countdownActive) return;
            _countdownActive = false;
            _countdownTimer.Stop();
            if (!_isBusy && _lastOutcome != null && _lastOutcome.CanLaunchGame)
            {
                _primaryButton.Text = _lastOutcome.Status == UpdateOutcomeStatus.OfflineFallback ? "OFFLINE STARTEN" : "ZSE STARTEN";
                _secondaryButton.Text = "AUF UPDATES PRÜFEN";
                _telemetryRightLabel.Text = "Bereit zum Start";
            }
        }

        private void OnCountdownTick(object? sender, EventArgs e)
        {
            if (!_countdownActive || IsDisposed)
            {
                _countdownTimer.Stop();
                return;
            }

            _countdownSeconds--;
            if (_countdownSeconds <= 0)
            {
                _countdownTimer.Stop();
                _countdownActive = false;
                if (_lastOutcome != null && _lastOutcome.CanLaunchGame)
                {
                    LaunchGameAndClose(_lastOutcome.GameExecutablePath);
                }
                return;
            }

            _primaryButton.Text = $"START IN {_countdownSeconds} s";
            _telemetryRightLabel.Text = $"Auto-Start in {_countdownSeconds} s...";
        }

        private async void OnPrimaryButtonClick(object? sender, EventArgs e)
        {
            if (_previewMode != LauncherPreviewMode.None)
            {
                return;
            }

            if (_setupWizardVisible)
            {
                _installRoot = _installPathTextBox.Text.Trim();
                EvaluateAndRenderDiskSpace();
                if (!_hasEnoughDiskSpace || string.IsNullOrWhiteSpace(_installRoot))
                {
                    return;
                }

                _config.InstallDirectory = _installRoot;
                ShowHubView();
                await StartUpdateOrInstallPipelineAsync(forceRepair: false);
                return;
            }

            if (_countdownActive)
            {
                CancelCountdown();
                if (_lastOutcome != null && _lastOutcome.CanLaunchGame)
                {
                    LaunchGameAndClose(_lastOutcome.GameExecutablePath);
                }
                return;
            }

            if (_lastOutcome != null && _lastOutcome.Status != UpdateOutcomeStatus.Failed && _lastOutcome.CanLaunchGame)
            {
                LaunchGameAndClose(_lastOutcome.GameExecutablePath);
                return;
            }

            await StartUpdateOrInstallPipelineAsync(forceRepair: false);
        }

        private async void OnSecondaryButtonClick(object? sender, EventArgs e)
        {
            if (_previewMode != LauncherPreviewMode.None)
            {
                Close();
                return;
            }

            if (_isBusy)
            {
                _cts?.Cancel();
                _secondaryButton.Enabled = false;
                _statusLabel.Text = "Breche Vorgang ab...";
                return;
            }

            if (_countdownActive)
            {
                CancelCountdown();
                return;
            }

            if (_setupWizardVisible || _secondaryButton.Text == "SCHLIESSEN")
            {
                Close();
                return;
            }

            if (_secondaryButton.Text == "ZSE STARTEN" && _lastOutcome != null && _lastOutcome.CanLaunchGame)
            {
                LaunchGameAndClose(_lastOutcome.GameExecutablePath);
                return;
            }

            await StartUpdateOrInstallPipelineAsync(forceRepair: false);
        }

        private void OnAutoStartToggled(object? sender, EventArgs e)
        {
            CancelCountdown();
            _config.AutoLaunch = _autoStartCheck.Checked;
            if (_previewMode == LauncherPreviewMode.None && !_isInstallMode)
            {
                try
                {
                    string cfgPath = Path.Combine(_installRoot, LauncherConfig.DefaultConfigFileName);
                    if (Directory.Exists(_installRoot))
                    {
                        _config.Save(cfgPath);
                    }
                }
                catch
                {
                }
            }
        }

        private void LaunchGameAndClose(string gameExePath)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = gameExePath,
                    WorkingDirectory = Path.GetDirectoryName(gameExePath) ?? _installRoot,
                    UseShellExecute = true
                };
                Process.Start(psi);
                _logger.Info($"ZSE gestartet: {gameExePath}");
                Close();
            }
            catch (Exception ex)
            {
                _logger.Error("Spielstart fehlgeschlagen", ex);
                ShowErrorPanel("ZSE konnte nicht gestartet werden", $"{ex.Message}{Environment.NewLine}{Environment.NewLine}Pfad: {gameExePath}{Environment.NewLine}Logdatei: {_logger.LogFilePath}");
            }
        }

        private void RunInteractiveUninstallFromHub()
        {
            var installer = new WindowsInstallerService(
                new WindowsShellShortcutCreator(),
                new HkcuUninstallRegistryWriter(),
                processChecker: _processChecker);

            using var dlg = new UninstallDialogForm(
                _installRoot,
                _processChecker,
                () => installer.TryUninstall(_installRoot, out _));

            dlg.ShowDialog(this);
            if (dlg.UninstallConfirmedAndSucceeded)
            {
                WindowsInstallerService.ScheduleSelfDelete(Application.ExecutablePath, _installRoot);
                Close();
            }
        }

        private void RefreshSteamStatus()
        {
            if (IsDisposed || _previewMode != LauncherPreviewMode.None) return;
            bool running = _processChecker.IsSteamRunning();
            if (running != _isSteamRunning)
            {
                _isSteamRunning = running;
                UpdateHeroHeader();
            }
        }

        private string ReadLocalInstalledVersion()
        {
            try
            {
                var state = new InstalledStateStore(_installRoot).Load();
                return state?.Version ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private void UpdateHeroHeader(string? headlineOverride = null, string? sublineOverride = null)
        {
            _heroPanel.Eyebrow = "ZOMBIE SURVIVAL EXTRACTION";
            _heroPanel.Headline = headlineOverride ?? (_isInstallMode ? "Erstinstallation" : "Einsatzbereit");
            _heroPanel.Subline = sublineOverride ?? (_isInstallMode
                ? $"Quelle: github.com/{_config.GitHubOwner}/{_config.GitHubRepo}  ·  Ohne Admin-Rechte"
                : $"Installiert in: {_installRoot}");

            _heroPanel.Badges.Clear();

            if (!_isInstallMode && !string.IsNullOrWhiteSpace(_installedVersion))
            {
                _heroPanel.Badges.Add(($"Installiert: {_installedVersion}", ZsePalette.Moss, ZsePalette.Moss, ZsePalette.MossWash));
            }

            if (!string.IsNullOrWhiteSpace(_availableVersion))
            {
                bool isNewer = !string.IsNullOrWhiteSpace(_installedVersion) &&
                               SemanticVersion.TryParse(_installedVersion, out SemanticVersion loc) &&
                               SemanticVersion.TryParse(_availableVersion, out SemanticVersion rem) &&
                               rem > loc;
                string lbl = _isInstallMode ? $"Ziel-Version: {_availableVersion}" : $"Verfügbar: {_availableVersion}";
                Color col = isNewer || _isInstallMode ? ZsePalette.Amber : ZsePalette.TextSecondary;
                Color bg = isNewer || _isInstallMode ? ZsePalette.AmberWash : ZsePalette.SurfaceElevated;
                _heroPanel.Badges.Add((lbl, col, col, bg));
            }

            if (_isSteamRunning)
            {
                _heroPanel.Badges.Add(("Steam aktiv", ZsePalette.Moss, ZsePalette.Moss, ZsePalette.MossWash));
            }
            else
            {
                _heroPanel.Badges.Add(("Steam nicht gestartet — für Co-op empfohlen", ZsePalette.Amber, ZsePalette.BorderStrong, ZsePalette.Surface));
            }

            _heroPanel.Invalidate();
        }

        private void OpenFolderSafe(string path)
        {
            try
            {
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _logger.Warn($"Ordner konnte nicht geöffnet werden ({path}): {ex.Message}");
            }
        }

        private void OpenLogFile()
        {
            try
            {
                if (File.Exists(_logger.LogFilePath))
                {
                    Process.Start(new ProcessStartInfo { FileName = _logger.LogFilePath, UseShellExecute = true });
                }
                else
                {
                    OpenFolderSafe(_installRoot);
                }
            }
            catch
            {
            }
        }

        private static void OpenUrlSafe(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch
            {
            }
        }

        private void TryApplyFallbackWindowIcon()
        {
            try
            {
                string? exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                string iconPath = Path.Combine(exeDir ?? string.Empty, WindowsInstallerService.InstalledIconFileName);
                Icon = File.Exists(iconPath)
                    ? new Icon(iconPath)
                    : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }
        }

        private void OnDragMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                NativeWindowDrag.DragForm(this);
            }
        }

        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            _steamTimer.Stop();
            _countdownTimer.Stop();
            _cts?.Cancel();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _steamTimer.Dispose();
                _countdownTimer.Dispose();
                _cts?.Dispose();
                _actionsMenu.Dispose();
                _keyArtBitmap?.Dispose();
                _logoBitmap?.Dispose();
                _appIcon?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
