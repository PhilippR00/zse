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
    public sealed class LauncherForm : Form
    {
        private readonly LauncherConfig _config;
        private readonly bool _isInstallMode;
        private readonly bool _autoLaunchGame;
        private readonly string _installRoot;
        private readonly string _currentLauncherVersion;
        private readonly string[] _originalArgs;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _statusLabel;
        private readonly Label _detailLabel;
        private readonly ProgressBar _progressBar;
        private readonly Button _primaryButton;
        private readonly Button _closeButton;

        private UpdateOutcome? _lastOutcome;

        public LauncherForm(
            LauncherConfig config,
            bool isInstallMode,
            bool autoLaunchGame,
            string currentLauncherVersion = "0.1.0",
            string[]? originalArgs = null)
        {
            _config = config;
            _isInstallMode = isInstallMode;
            _autoLaunchGame = autoLaunchGame;
            _installRoot = config.ResolveInstallDirectory();
            _currentLauncherVersion = string.IsNullOrWhiteSpace(currentLauncherVersion) ? "0.1.0" : currentLauncherVersion;
            _originalArgs = originalArgs ?? Array.Empty<string>();

            Text = isInstallMode ? "ZSE — Installer & Auto-Updater" : "ZSE — Launcher";
            ClientSize = new Size(560, 290);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(16, 22, 29);
            ForeColor = Color.FromArgb(236, 238, 235);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            TryApplyWindowIcon();

            var topAccent = new Panel
            {
                Dock = DockStyle.Top,
                Height = 4,
                BackColor = Color.FromArgb(217, 164, 38)
            };
            Controls.Add(topAccent);

            var eyebrowLabel = new Label
            {
                Text = isInstallMode ? "ZSE // WINDOWS-INSTALLER (OHNE ADMIN-RECHTE)" : "ZSE // AUTO-UPDATER & LAUNCHER",
                ForeColor = Color.FromArgb(217, 164, 38),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(24, 22),
                AutoSize = true
            };
            Controls.Add(eyebrowLabel);

            _titleLabel = new Label
            {
                Text = "ZOMBIE SURVIVAL EXTRACTION",
                ForeColor = Color.FromArgb(236, 238, 235),
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                Location = new Point(22, 42),
                AutoSize = true
            };
            Controls.Add(_titleLabel);

            _subtitleLabel = new Label
            {
                Text = $"Quelle: github.com/{config.GitHubOwner}/{config.GitHubRepo}  ·  Ziel: {_installRoot}",
                ForeColor = Color.FromArgb(148, 155, 150),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Location = new Point(24, 76),
                Size = new Size(512, 20),
                AutoEllipsis = true
            };
            Controls.Add(_subtitleLabel);

            _statusLabel = new Label
            {
                Text = "Initialisiere...",
                ForeColor = Color.FromArgb(236, 238, 235),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Location = new Point(24, 114),
                Size = new Size(512, 24)
            };
            Controls.Add(_statusLabel);

            _progressBar = new ProgressBar
            {
                Location = new Point(24, 144),
                Size = new Size(512, 22),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_progressBar);

            _detailLabel = new Label
            {
                Text = "Spielstände (ZSE_Profiles & ZSE_Settings) bleiben bei jedem Update unangetastet.",
                ForeColor = Color.FromArgb(180, 184, 177),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Location = new Point(24, 174),
                Size = new Size(512, 42)
            };
            Controls.Add(_detailLabel);

            _primaryButton = new Button
            {
                Text = "ZSE STARTEN",
                Location = new Point(24, 228),
                Size = new Size(372, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(217, 164, 38),
                ForeColor = Color.FromArgb(20, 27, 34),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Enabled = false
            };
            _primaryButton.FlatAppearance.BorderSize = 0;
            _primaryButton.Click += OnPrimaryButtonClick;
            Controls.Add(_primaryButton);

            _closeButton = new Button
            {
                Text = "SCHLIESSEN",
                Location = new Point(408, 228),
                Size = new Size(128, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(40, 48, 58),
                ForeColor = Color.FromArgb(236, 238, 235),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _closeButton.FlatAppearance.BorderColor = Color.FromArgb(110, 115, 112);
            _closeButton.Click += (_, _) => Close();
            Controls.Add(_closeButton);

            Shown += async (_, _) => await RunUpdatePipelineAsync();
            FormClosing += (_, _) => _cts.Cancel();
        }

        private void TryApplyWindowIcon()
        {
            try
            {
                string? exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                string iconPath = Path.Combine(exeDir ?? string.Empty, WindowsInstallerService.InstalledIconFileName);
                if (File.Exists(iconPath))
                {
                    Icon = new Icon(iconPath);
                }
                else
                {
                    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                }
            }
            catch
            {
            }
        }

        private async Task RunUpdatePipelineAsync()
        {
            var progress = new Progress<UpdateProgress>(p =>
            {
                if (IsDisposed) return;
                _statusLabel.Text = p.Stage;
                _progressBar.Value = Math.Clamp(p.Percent, 0, 100);
                if (p.TotalBytes > 0)
                {
                    double rxMb = p.BytesReceived / (1024.0 * 1024.0);
                    double totMb = p.TotalBytes / (1024.0 * 1024.0);
                    _detailLabel.Text = $"Download: {rxMb:F1} MB / {totMb:F1} MB ({p.Percent}%)";
                }
            });

            try
            {
                using var feed = new GitHubReleaseClient(_config);
                ResolvedReleaseInfo? prefetched = null;

                if (!_isInstallMode && !LauncherSelfUpdater.HasSkipSelfUpdateArg(_originalArgs))
                {
                    try
                    {
                        _statusLabel.Text = "Prüfe Launcher- & Spiel-Version...";
                        prefetched = await feed.GetLatestReleaseAsync(_cts.Token);
                        var selfUpdater = new LauncherSelfUpdater(feed);
                        SelfUpdateResult selfRes = await selfUpdater.TryApplySelfUpdateAsync(
                            prefetched,
                            Application.ExecutablePath,
                            _currentLauncherVersion,
                            _originalArgs,
                            progress,
                            _cts.Token);

                        if (selfRes.Status == SelfUpdateStatus.RestartRequired)
                        {
                            _statusLabel.Text = "Launcher aktualisiert — starte neu...";
                            _detailLabel.Text = selfRes.Message;
                            Close();
                            return;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        // Offline or transient error: let AtomicGameUpdater perform normal offline fallback
                        prefetched = null;
                    }
                }

                var updater = new AtomicGameUpdater(_installRoot, feed, _config.GameExeRelativePath);
                UpdateOutcome outcome = await updater.EnsureUpToDateAsync(prefetched, progress, _cts.Token);
                _lastOutcome = outcome;

                if (_isInstallMode && outcome.CanLaunchGame)
                {
                    _statusLabel.Text = "Erstelle Desktop- & Startmenü-Verknüpfungen...";
                    var installer = new WindowsInstallerService(
                        new WindowsShellShortcutCreator(),
                        new HkcuUninstallRegistryWriter());
                    string? exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                    string iconPath = Path.Combine(exeDir ?? string.Empty, WindowsInstallerService.InstalledIconFileName);
                    installer.InstallLauncherFilesAndShortcuts(
                        _installRoot,
                        Application.ExecutablePath,
                        File.Exists(iconPath) ? iconPath : null,
                        _config,
                        outcome.InstalledVersion);
                }

                _progressBar.Value = outcome.CanLaunchGame ? 100 : 0;
                _statusLabel.Text = outcome.Status switch
                {
                    UpdateOutcomeStatus.Installed => $"Installiert: ZSE {outcome.InstalledVersion}",
                    UpdateOutcomeStatus.Updated => $"Aktualisiert auf ZSE {outcome.InstalledVersion}",
                    UpdateOutcomeStatus.UpToDate => $"Aktuell: ZSE {outcome.InstalledVersion}",
                    UpdateOutcomeStatus.OfflineFallback => $"Offline-Modus · ZSE {outcome.InstalledVersion}",
                    _ => "Update fehlgeschlagen"
                };
                _detailLabel.Text = outcome.Message;

                if (outcome.CanLaunchGame)
                {
                    _primaryButton.Enabled = true;
                    _primaryButton.Text = outcome.Status == UpdateOutcomeStatus.OfflineFallback
                        ? "OFFLINE STARTEN"
                        : "ZSE STARTEN";

                    if (_autoLaunchGame && !_isInstallMode && outcome.Status == UpdateOutcomeStatus.UpToDate)
                    {
                        LaunchGameAndClose(outcome.GameExecutablePath);
                    }
                }
                else
                {
                    _primaryButton.Enabled = true;
                    _primaryButton.Text = "ERNEUT PRÜFEN";
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Fehler beim Update";
                _detailLabel.Text = ex.Message;
                _primaryButton.Enabled = true;
                _primaryButton.Text = "ERNEUT PRÜFEN";
            }
        }

        private async void OnPrimaryButtonClick(object? sender, EventArgs e)
        {
            if (_lastOutcome != null && _lastOutcome.CanLaunchGame)
            {
                LaunchGameAndClose(_lastOutcome.GameExecutablePath);
                return;
            }

            _primaryButton.Enabled = false;
            await RunUpdatePipelineAsync();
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
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"ZSE konnte nicht gestartet werden:\n{ex.Message}",
                    "ZSE Launcher",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
