using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ZSE.Launcher.Core;

namespace ZSE.Launcher
{
    /// <summary>
    /// Borderless ZSE-styled uninstall dialog replacing raw WinForms MessageBox prompts.
    /// Protects savegames (ZSE_Profiles &amp; ZSE_Settings) and blocks removal while zse.exe is running.
    /// </summary>
    internal sealed class UninstallDialogForm : Form
    {
        private readonly string _installRoot;
        private readonly IGameProcessChecker _processChecker;
        private readonly Func<bool> _executeUninstall;

        private readonly Label _titleLabel;
        private readonly Label _bodyLabel;
        private readonly Panel _statusBanner;
        private readonly Label _statusBannerText;
        private readonly ZseButton _primaryButton;
        private readonly ZseButton _cancelButton;

        private bool _completed;

        public bool UninstallConfirmedAndSucceeded => _completed;

        public UninstallDialogForm(
            string installRoot,
            IGameProcessChecker processChecker,
            Func<bool> executeUninstall)
        {
            _installRoot = installRoot;
            _processChecker = processChecker;
            _executeUninstall = executeUninstall;

            Text = "ZSE Deinstallieren";
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(496, 300);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ZsePalette.Border;
            ForeColor = ZsePalette.TextPrimary;
            Font = new Font("Segoe UI", 9.25f, FontStyle.Regular);
            Padding = new Padding(1);
            DoubleBuffered = true;
            ShowInTaskbar = true;

            Icon? embeddedIcon = ZsePalette.LoadAppIcon();
            if (embeddedIcon != null)
            {
                Icon = embeddedIcon;
            }

            var accent = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = ZsePalette.Red };

            var titleBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = ZsePalette.Surface };
            titleBar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) NativeWindowDrag.DragForm(this); };

            var tbText = new Label
            {
                Text = "ZSE // DEINSTALLATION",
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10),
                UseMnemonic = false
            };
            tbText.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) NativeWindowDrag.DragForm(this); };
            titleBar.Controls.Add(tbText);

            var closeX = new Button
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 42,
                FlatStyle = FlatStyle.Flat,
                ForeColor = ZsePalette.TextSecondary,
                BackColor = ZsePalette.Surface,
                Font = new Font("Segoe UI", 12f, FontStyle.Regular),
                TabStop = false
            };
            closeX.FlatAppearance.BorderSize = 0;
            closeX.FlatAppearance.MouseOverBackColor = ZsePalette.Red;
            closeX.Click += (_, _) => Close();
            titleBar.Controls.Add(closeX);

            var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 16), BackColor = ZsePalette.Canvas };

            _titleLabel = new Label
            {
                Text = "ZSE wirklich deinstallieren?",
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                Location = new Point(22, 16),
                Size = new Size(452, 30)
            };
            content.Controls.Add(_titleLabel);

            _bodyLabel = new Label
            {
                Text = $"Spieldateien, Launcher, Desktop-/Startmenü-Verknüpfungen und der Windows-Eintrag werden aus folgendem Ordner entfernt:\n{_installRoot}",
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Location = new Point(22, 50),
                Size = new Size(452, 56)
            };
            content.Controls.Add(_bodyLabel);

            _statusBanner = new Panel
            {
                Location = new Point(22, 118),
                Size = new Size(452, 58),
                BackColor = ZsePalette.MossWash,
                Padding = new Padding(12, 8, 12, 8)
            };
            _statusBanner.Paint += (_, e) =>
            {
                using var leftBar = new SolidBrush(GetBannerAccentColor());
                e.Graphics.FillRectangle(leftBar, 0, 0, 3, _statusBanner.Height);
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, _statusBanner.Width - 1, _statusBanner.Height - 1);
            };

            _statusBannerText = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = ZsePalette.TextPrimary,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Text = "Savegame-Schutz aktiv: Deine Spielstände (ZSE_Profiles) und Einstellungen (ZSE_Settings) bleiben zu 100 % unangetastet."
            };
            _statusBanner.Controls.Add(_statusBannerText);
            content.Controls.Add(_statusBanner);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = ZsePalette.Surface };
            footer.Paint += (_, e) =>
            {
                using var pen = new Pen(ZsePalette.Border, 1f);
                e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };

            _cancelButton = new ZseButton
            {
                Text = "ABBRECHEN",
                Variant = ZseButtonVariant.Ghost,
                Size = new Size(124, 36),
                Location = new Point(196, 14)
            };
            _cancelButton.Click += (_, _) => Close();
            footer.Controls.Add(_cancelButton);

            _primaryButton = new ZseButton
            {
                Text = "DEINSTALLIEREN",
                Variant = ZseButtonVariant.DangerRed,
                Size = new Size(150, 36)
            };
            _primaryButton.Click += OnPrimaryClick;
            footer.Controls.Add(_primaryButton);

            footer.Layout += (_, _) =>
            {
                int fw = footer.ClientSize.Width;
                _primaryButton.Location = new Point(fw - 22 - _primaryButton.Width, 14);
                _cancelButton.Location = new Point(_primaryButton.Left - 10 - _cancelButton.Width, 14);
            };

            var root = new Panel { Dock = DockStyle.Fill, BackColor = ZsePalette.Canvas };
            root.Controls.Add(content);
            root.Controls.Add(footer);
            root.Controls.Add(titleBar);
            root.Controls.Add(accent);
            Controls.Add(root);

            RefreshRunningCheck();
        }

        private Color GetBannerAccentColor()
        {
            if (_completed) return ZsePalette.Moss;
            return _statusBanner.BackColor == ZsePalette.RedWash ? ZsePalette.Red : ZsePalette.Moss;
        }

        private void RefreshRunningCheck()
        {
            string gameExe = Path.Combine(_installRoot, AtomicGameUpdater.GameSubFolderName, LauncherConfig.DefaultGameExeRelativePath);
            if (_processChecker.IsGameRunning(gameExe))
            {
                _statusBanner.BackColor = ZsePalette.RedWash;
                _statusBannerText.Text = "ZSE läuft noch! Bitte beende ZSE (zse.exe) vollständig und klicke auf „Erneut prüfen“, bevor die Deinstallation startet.";
                _primaryButton.Text = "ERNEUT PRÜFEN";
                _primaryButton.Variant = ZseButtonVariant.Secondary;
                _statusBanner.Invalidate();
            }
            else
            {
                _statusBanner.BackColor = ZsePalette.MossWash;
                _statusBannerText.Text = "Savegame-Schutz aktiv: Deine Spielstände (ZSE_Profiles) und Einstellungen (ZSE_Settings) bleiben zu 100 % unangetastet.";
                _primaryButton.Text = "DEINSTALLIEREN";
                _primaryButton.Variant = ZseButtonVariant.DangerRed;
                _statusBanner.Invalidate();
            }
        }

        private void OnPrimaryClick(object? sender, EventArgs e)
        {
            if (_completed)
            {
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            string gameExe = Path.Combine(_installRoot, AtomicGameUpdater.GameSubFolderName, LauncherConfig.DefaultGameExeRelativePath);
            if (_processChecker.IsGameRunning(gameExe))
            {
                RefreshRunningCheck();
                return;
            }

            _primaryButton.Enabled = false;
            _cancelButton.Enabled = false;

            if (_executeUninstall())
            {
                _completed = true;
                _titleLabel.Text = "ZSE wurde deinstalliert";
                _bodyLabel.Text = "Alle Spieldateien, Verknüpfungen und der Windows-Deinstallationseintrag wurden entfernt. Restdateien des Launchers werden automatisch nach dem Schließen bereinigt.";
                _statusBanner.BackColor = ZsePalette.MossWash;
                _statusBannerText.Text = "Deine Spielstände (ZSE_Profiles) und Einstellungen (ZSE_Settings) wurden nicht verändert.";
                _statusBanner.Invalidate();
                _cancelButton.Visible = false;
                _primaryButton.Enabled = true;
                _primaryButton.Text = "SCHLIESSEN";
                _primaryButton.Variant = ZseButtonVariant.PrimaryAmber;
            }
            else
            {
                RefreshRunningCheck();
                _primaryButton.Enabled = true;
                _cancelButton.Enabled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(ZsePalette.Border, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
