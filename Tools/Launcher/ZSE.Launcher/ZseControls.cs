using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ZSE.Launcher.Core;

namespace ZSE.Launcher
{
    internal static class NativeWindowDrag
    {
        private const int WmNcLButtonDown = 0x00A1;
        private const int HtCaption = 0x0002;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string? pszSubIdList);

        public static void ApplyDarkScrollBars(Control control)
        {
            void Apply()
            {
                try
                {
                    if (control.IsHandleCreated)
                    {
                        SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
                    }
                }
                catch
                {
                }
            }

            if (control.IsHandleCreated)
            {
                Apply();
            }
            control.HandleCreated += (_, _) => Apply();
        }

        public static void DragForm(Form form)
        {
            ReleaseCapture();
            SendMessage(form.Handle, WmNcLButtonDown, HtCaption, 0);
        }

        public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0.1f || bounds.Width <= 1f || bounds.Height <= 1f)
            {
                path.AddRectangle(bounds);
                return path;
            }

            float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            var arc = new RectangleF(bounds.X, bounds.Y, d, d);

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - d;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - d;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal enum ZseButtonVariant
    {
        PrimaryAmber,
        Secondary,
        DangerRed,
        Ghost
    }

    internal sealed class ZseButton : Control
    {
        private ZseButtonVariant _variant = ZseButtonVariant.Secondary;
        private bool _hovered;
        private bool _pressed;
        private bool _hasDropdownArrow;

        public ZseButtonVariant Variant
        {
            get => _variant;
            set { _variant = value; Invalidate(); }
        }

        public bool HasDropdownArrow
        {
            get => _hasDropdownArrow;
            set { _hasDropdownArrow = value; Invalidate(); }
        }

        public ZseButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.UserPaint |
                ControlStyles.StandardClick,
                true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            Size = new Size(140, 36);
            TabStop = true;
            BackColor = Color.Transparent;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = DeviceDpi / 96f;
            float radius = 3f * s;
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

            Color fill;
            Color border;
            Color textColor;

            if (!Enabled)
            {
                fill = ZsePalette.SurfaceElevated;
                border = ZsePalette.Border;
                textColor = ZsePalette.TextMuted;
            }
            else
            {
                switch (_variant)
                {
                    case ZseButtonVariant.PrimaryAmber:
                        fill = _pressed ? ZsePalette.AmberPress : (_hovered ? ZsePalette.AmberHover : ZsePalette.Amber);
                        border = fill;
                        textColor = ZsePalette.TextOnAmber;
                        break;
                    case ZseButtonVariant.DangerRed:
                        fill = _pressed ? ZsePalette.RedPress : (_hovered ? ZsePalette.RedHover : ZsePalette.Red);
                        border = fill;
                        textColor = ZsePalette.TextPrimary;
                        break;
                    case ZseButtonVariant.Ghost:
                        fill = _pressed ? Color.FromArgb(42, 51, 61) : (_hovered ? ZsePalette.SurfaceElevated : ZsePalette.Surface);
                        border = _hovered ? ZsePalette.BorderStrong : ZsePalette.Border;
                        textColor = _hovered ? ZsePalette.TextPrimary : ZsePalette.TextSecondary;
                        break;
                    default:
                        fill = _pressed ? Color.FromArgb(38, 46, 56) : (_hovered ? Color.FromArgb(44, 54, 65) : ZsePalette.SurfaceElevated);
                        border = _hovered ? ZsePalette.Amber : ZsePalette.BorderStrong;
                        textColor = ZsePalette.TextPrimary;
                        break;
                }
            }

            using (GraphicsPath path = NativeWindowDrag.CreateRoundedRect(rect, radius))
            {
                using (var brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }

                if (Enabled && _variant == ZseButtonVariant.PrimaryAmber && !_pressed)
                {
                    // Subtle top chamfer highlight for crisp civil-defense button finish
                    using var highlightPen = new Pen(Color.FromArgb(65, 255, 255, 255), 1f);
                    g.DrawLine(highlightPen, rect.Left + radius, rect.Top + 1f, rect.Right - radius, rect.Top + 1f);
                }

                using (var pen = new Pen(border, Focused && Enabled ? 1.5f : 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            string drawText = _hasDropdownArrow ? Text + "  ▾" : Text;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, drawText, Font, ClientRectangle, textColor, flags);
        }
    }

    internal sealed class ZseProgressBar : Control
    {
        private int _value;
        private Color _fillColor = ZsePalette.Amber;
        private bool _indeterminate;
        private float _marqueePhase;
        private readonly Timer _animTimer;

        public int Value
        {
            get => _value;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        public Color FillColor
        {
            get => _fillColor;
            set { _fillColor = value; Invalidate(); }
        }

        public bool Indeterminate
        {
            get => _indeterminate;
            set
            {
                if (_indeterminate == value) return;
                _indeterminate = value;
                _animTimer.Enabled = value;
                Invalidate();
            }
        }

        public ZseProgressBar()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
            Size = new Size(400, 12);
            BackColor = ZsePalette.Surface;

            _animTimer = new Timer { Interval = 30 };
            _animTimer.Tick += (_, _) =>
            {
                _marqueePhase += 0.025f;
                if (_marqueePhase > 1.35f) _marqueePhase = -0.35f;
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float s = DeviceDpi / 96f;
            float radius = Math.Min(Height / 2f, 4f * s);
            var trackRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

            using (GraphicsPath trackPath = NativeWindowDrag.CreateRoundedRect(trackRect, radius))
            {
                using (var bgBrush = new SolidBrush(ZsePalette.Canvas))
                {
                    g.FillPath(bgBrush, trackPath);
                }

                g.SetClip(trackPath);

                if (_indeterminate)
                {
                    float barW = Math.Max(40f * s, trackRect.Width * 0.28f);
                    float x = trackRect.Left + (trackRect.Width * _marqueePhase);
                    var seg = new RectangleF(x, trackRect.Top, barW, trackRect.Height);
                    using var grad = new LinearGradientBrush(
                        seg,
                        Color.FromArgb(0, _fillColor),
                        Color.FromArgb(220, _fillColor),
                        LinearGradientMode.Horizontal);
                    var blend = new ColorBlend
                    {
                        Positions = new[] { 0f, 0.5f, 1f },
                        Colors = new[] { Color.FromArgb(15, _fillColor), _fillColor, Color.FromArgb(15, _fillColor) }
                    };
                    grad.InterpolationColors = blend;
                    g.FillRectangle(grad, seg);
                }
                else if (_value > 0)
                {
                    float fillW = Math.Max(radius * 1.2f, trackRect.Width * (_value / 100f));
                    var fillRect = new RectangleF(trackRect.Left, trackRect.Top, Math.Min(trackRect.Width, fillW), trackRect.Height);
                    Color topTint = ControlPaint.Light(_fillColor, 0.14f);
                    using (var grad = new LinearGradientBrush(fillRect, topTint, _fillColor, LinearGradientMode.Vertical))
                    using (GraphicsPath fillPath = NativeWindowDrag.CreateRoundedRect(fillRect, radius))
                    {
                        g.FillPath(grad, fillPath);
                    }

                    using var glossPen = new Pen(Color.FromArgb(55, 255, 255, 255), 1f);
                    g.DrawLine(glossPen, fillRect.Left + 2f, fillRect.Top + 1.5f, fillRect.Right - 2f, fillRect.Top + 1.5f);
                }

                g.ResetClip();

                using var borderPen = new Pen(ZsePalette.Border, 1f);
                g.DrawPath(borderPen, trackPath);
            }
        }
    }

    internal sealed class ZseStepperControl : Control
    {
        private UpdateStepState _state = UpdateStepper.BuildState(UpdateStepPhase.CheckVersion, isDelta: false, isCompleted: false, hasError: false);
        private float _pulsePhase;
        private readonly Timer _pulseTimer;

        public UpdateStepState State
        {
            get => _state;
            set
            {
                _state = value;
                bool shouldAnimate = !value.IsCompleted && !value.HasError && value.ActivePhase != UpdateStepPhase.Ready;
                _pulseTimer.Enabled = shouldAnimate;
                Invalidate();
            }
        }

        public ZseStepperControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
            BackColor = ZsePalette.Surface;
            Font = new Font("Segoe UI", 8f, FontStyle.Regular);
            Size = new Size(820, 62);

            _pulseTimer = new Timer { Interval = 45 };
            _pulseTimer.Tick += (_, _) =>
            {
                _pulsePhase += 0.14f;
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _pulseTimer.Stop();
                _pulseTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = DeviceDpi / 96f;
            var cardRect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath cardPath = NativeWindowDrag.CreateRoundedRect(cardRect, 4f * s))
            {
                using (var bg = new SolidBrush(ZsePalette.Surface))
                {
                    g.FillPath(bg, cardPath);
                }
                using (var pen = new Pen(ZsePalette.Border, 1f))
                {
                    g.DrawPath(pen, cardPath);
                }
            }

            IReadOnlyList<UpdateStepDefinition> steps = UpdateStepper.Steps;
            float leftPad = 48f * s;
            float rightPad = (_state.IsDelta ? 116f : 48f) * s;
            float usableWidth = Math.Max(120f, Width - leftPad - rightPad);
            float spacing = usableWidth / (steps.Count - 1);
            float nodeY = 23f * s;
            float nodeR = 10f * s;

            // Connector tracks
            for (int i = 0; i < steps.Count - 1; i++)
            {
                float x1 = leftPad + (i * spacing) + nodeR + (3f * s);
                float x2 = leftPad + ((i + 1) * spacing) - nodeR - (3f * s);
                if (x2 <= x1) continue;

                StepVisualStatus leftStatus = _state.StepStatuses[i];
                Color trackColor = leftStatus == StepVisualStatus.Completed
                    ? ZsePalette.Moss
                    : ZsePalette.Border;
                using var linePen = new Pen(trackColor, 2f * s);
                g.DrawLine(linePen, x1, nodeY, x2, nodeY);
            }

            // Nodes & labels
            using var numFont = new Font("Segoe UI", 8f, FontStyle.Bold);
            using var boldLabelFont = new Font(Font, FontStyle.Bold);

            for (int i = 0; i < steps.Count; i++)
            {
                UpdateStepDefinition def = steps[i];
                StepVisualStatus status = _state.StepStatuses[i];
                float cx = leftPad + (i * spacing);

                Color circleFill;
                Color circleBorder;
                Color glyphColor;
                Color labelColor;
                Font labelFont = Font;

                switch (status)
                {
                    case StepVisualStatus.Completed:
                        circleFill = ZsePalette.Moss;
                        circleBorder = ZsePalette.Moss;
                        glyphColor = ZsePalette.TextOnAmber;
                        labelColor = ZsePalette.TextSecondary;
                        break;
                    case StepVisualStatus.Active:
                        float pulseAlpha = 70f + (float)(Math.Sin(_pulsePhase) * 45.0);
                        float glowR = nodeR + (4.5f * s);
                        using (var glowBrush = new SolidBrush(Color.FromArgb(Math.Clamp((int)pulseAlpha, 20, 140), ZsePalette.Amber)))
                        {
                            g.FillEllipse(glowBrush, cx - glowR, nodeY - glowR, glowR * 2f, glowR * 2f);
                        }
                        circleFill = ZsePalette.Amber;
                        circleBorder = ZsePalette.AmberHover;
                        glyphColor = ZsePalette.TextOnAmber;
                        labelColor = ZsePalette.TextPrimary;
                        labelFont = boldLabelFont;
                        break;
                    case StepVisualStatus.Error:
                        circleFill = ZsePalette.Red;
                        circleBorder = ZsePalette.RedHover;
                        glyphColor = ZsePalette.TextPrimary;
                        labelColor = ZsePalette.RedHover;
                        labelFont = boldLabelFont;
                        break;
                    default:
                        circleFill = ZsePalette.Canvas;
                        circleBorder = ZsePalette.BorderStrong;
                        glyphColor = ZsePalette.TextMuted;
                        labelColor = ZsePalette.TextMuted;
                        break;
                }

                using (var fillBrush = new SolidBrush(circleFill))
                {
                    g.FillEllipse(fillBrush, cx - nodeR, nodeY - nodeR, nodeR * 2f, nodeR * 2f);
                }
                using (var borderPen = new Pen(circleBorder, 1.3f * s))
                {
                    g.DrawEllipse(borderPen, cx - nodeR, nodeY - nodeR, nodeR * 2f, nodeR * 2f);
                }

                string glyph = status switch
                {
                    StepVisualStatus.Completed => "✓",
                    StepVisualStatus.Error => "!",
                    _ => def.Number.ToString()
                };

                var nodeBox = new Rectangle((int)(cx - nodeR), (int)(nodeY - nodeR), (int)(nodeR * 2f), (int)(nodeR * 2f));
                TextRenderer.DrawText(
                    g,
                    glyph,
                    numFont,
                    nodeBox,
                    glyphColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

                var labelBox = new Rectangle((int)(cx - (54f * s)), (int)(nodeY + nodeR + (4f * s)), (int)(108f * s), (int)(18f * s));
                TextRenderer.DrawText(
                    g,
                    def.Label,
                    labelFont,
                    labelBox,
                    labelColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }

            if (_state.IsDelta)
            {
                using var pillFont = new Font("Segoe UI", 7.25f, FontStyle.Bold);
                string text = "DELTA-UPDATE";
                Size textSize = TextRenderer.MeasureText(text, pillFont);
                float pw = textSize.Width + (10f * s);
                float ph = 18f * s;
                var pillRect = new RectangleF(Width - pw - (14f * s), (Height - ph) / 2f, pw, ph);
                using GraphicsPath pillPath = NativeWindowDrag.CreateRoundedRect(pillRect, 3f * s);
                using (var pbg = new SolidBrush(ZsePalette.AmberWash))
                {
                    g.FillPath(pbg, pillPath);
                }
                using (var pp = new Pen(Color.FromArgb(140, ZsePalette.Amber), 1f))
                {
                    g.DrawPath(pp, pillPath);
                }
                TextRenderer.DrawText(
                    g,
                    text,
                    pillFont,
                    Rectangle.Round(pillRect),
                    ZsePalette.Amber,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    internal sealed class ZseHeroPanel : Panel
    {
        private readonly Bitmap? _keyArt;
        private readonly Bitmap? _logo;

        public string Eyebrow { get; set; } = "ZOMBIE SURVIVAL EXTRACTION";
        public string Headline { get; set; } = "Erstinstallation";
        public string Subline { get; set; } = string.Empty;
        public List<(string Text, Color DotColor, Color AccentColor, Color BgColor)> Badges { get; } =
            new List<(string, Color, Color, Color)>();

        public event Action? DragRequested;

        public ZseHeroPanel(Bitmap? keyArt, Bitmap? logo)
        {
            _keyArt = keyArt;
            _logo = logo;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
            BackColor = ZsePalette.Canvas;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                DragRequested?.Invoke();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = DeviceDpi / 96f;
            var fullRect = new RectangleF(0, 0, Width, Height);

            using (var fallbackBg = new SolidBrush(ZsePalette.Surface))
            {
                g.FillRectangle(fallbackBg, fullRect);
            }

            // Cover-crop key art with focus on right-side Apotheke & barricades
            if (_keyArt != null)
            {
                float imgRatio = (float)_keyArt.Width / _keyArt.Height;
                float boxRatio = (float)Width / Math.Max(1, Height);
                RectangleF src;
                if (boxRatio > imgRatio)
                {
                    float cropH = _keyArt.Width / boxRatio;
                    float yOff = (_keyArt.Height - cropH) * 0.48f;
                    src = new RectangleF(0, yOff, _keyArt.Width, cropH);
                }
                else
                {
                    float cropW = _keyArt.Height * boxRatio;
                    float xOff = (_keyArt.Width - cropW) * 0.62f;
                    src = new RectangleF(xOff, 0, cropW, _keyArt.Height);
                }

                g.DrawImage(_keyArt, fullRect, src, GraphicsUnit.Pixel);
            }

            // Left-to-right dark gradient scrim so logo + typography stay razor sharp
            using (var hScrim = new LinearGradientBrush(
                new PointF(0, 0),
                new PointF(Width, 0),
                Color.FromArgb(245, 14, 20, 26),
                Color.FromArgb(72, 14, 20, 26)))
            {
                var blend = new ColorBlend
                {
                    Positions = new[] { 0f, 0.44f, 0.72f, 1f },
                    Colors = new[]
                    {
                        Color.FromArgb(248, 14, 20, 26),
                        Color.FromArgb(236, 14, 20, 26),
                        Color.FromArgb(148, 14, 20, 26),
                        Color.FromArgb(86, 14, 20, 26)
                    }
                };
                hScrim.InterpolationColors = blend;
                g.FillRectangle(hScrim, fullRect);
            }

            // Bottom gradient fading cleanly into Canvas (#0E141A)
            using (var vScrim = new LinearGradientBrush(
                new PointF(0, Height * 0.32f),
                new PointF(0, Height),
                Color.FromArgb(0, 14, 20, 26),
                Color.FromArgb(255, 14, 20, 26)))
            {
                g.FillRectangle(vScrim, 0, Height * 0.32f, Width, Height * 0.68f + 1f);
            }

            // Logo on the left
            float padX = 26f * s;
            float contentLeft = padX;
            if (_logo != null)
            {
                float maxLogoH = Height - (42f * s);
                float maxLogoW = 148f * s;
                float logoScale = Math.Min(maxLogoW / _logo.Width, maxLogoH / _logo.Height);
                float lw = _logo.Width * logoScale;
                float lh = _logo.Height * logoScale;
                float ly = (Height - lh) / 2f - (4f * s);
                g.DrawImage(_logo, new RectangleF(padX, ly, lw, lh));
                contentLeft = padX + lw + (22f * s);
            }

            // Typography stack
            using var eyebrowFont = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            using var headFont = new Font("Segoe UI", 22f, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 9f, FontStyle.Regular);
            using var badgeFont = new Font("Segoe UI", 8f, FontStyle.Bold);

            float textY = 30f * s;
            TextRenderer.DrawText(
                g,
                Eyebrow.ToUpperInvariant(),
                eyebrowFont,
                new Point((int)contentLeft, (int)textY),
                ZsePalette.Amber,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            textY += 18f * s;
            TextRenderer.DrawText(
                g,
                Headline,
                headFont,
                new Point((int)contentLeft - (int)(1f * s), (int)textY),
                ZsePalette.TextPrimary,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            textY += 40f * s;
            if (!string.IsNullOrWhiteSpace(Subline))
            {
                TextRenderer.DrawText(
                    g,
                    Subline,
                    subFont,
                    new Rectangle((int)contentLeft, (int)textY, Math.Max(120, Width - (int)contentLeft - (int)(24f * s)), (int)(20f * s)),
                    ZsePalette.TextSecondary,
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                textY += 26f * s;
            }
            else
            {
                textY += 8f * s;
            }

            // Badge pills row
            float bx = contentLeft;
            float bh = 23f * s;
            foreach ((string text, Color dotColor, Color accentColor, Color bgColor) in Badges)
            {
                Size sz = TextRenderer.MeasureText(text, badgeFont);
                float bw = sz.Width + (22f * s);
                if (bx + bw > Width - (20f * s))
                {
                    break;
                }

                var pillRect = new RectangleF(bx, textY, bw, bh);
                using (GraphicsPath pp = NativeWindowDrag.CreateRoundedRect(pillRect, 3.5f * s))
                {
                    using (var pbg = new SolidBrush(Color.FromArgb(220, bgColor)))
                    {
                        g.FillPath(pbg, pp);
                    }
                    using (var pbd = new Pen(Color.FromArgb(145, accentColor), 1f))
                    {
                        g.DrawPath(pbd, pp);
                    }
                }

                float dotD = 6f * s;
                using (var dotBrush = new SolidBrush(dotColor))
                {
                    g.FillEllipse(dotBrush, bx + (8f * s), textY + ((bh - dotD) / 2f), dotD, dotD);
                }

                var textRect = new Rectangle((int)(bx + (17f * s)), (int)textY, (int)(bw - (20f * s)), (int)bh);
                TextRenderer.DrawText(
                    g,
                    text,
                    badgeFont,
                    textRect,
                    ZsePalette.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                bx += bw + (8f * s);
            }

            // Subtle hairline separating hero from content
            using var bottomRule = new Pen(ZsePalette.Border, 1f);
            g.DrawLine(bottomRule, 0, Height - 1, Width, Height - 1);
        }
    }

    internal sealed class ZseCheckBox : Control
    {
        private bool _checked = true;
        private bool _hovered;

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public event EventHandler? CheckedChanged;

        public ZseCheckBox()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint |
                ControlStyles.StandardClick,
                true);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            ForeColor = ZsePalette.TextPrimary;
            BackColor = ZsePalette.Surface;
            Size = new Size(260, 24);
            TabStop = true;
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
            {
                Checked = !Checked;
            }
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = DeviceDpi / 96f;
            float boxSize = 15f * s;
            float by = (Height - boxSize) / 2f;
            var boxRect = new RectangleF(1f, by, boxSize, boxSize);

            using (GraphicsPath bp = NativeWindowDrag.CreateRoundedRect(boxRect, 2.5f * s))
            {
                Color fill = _checked ? ZsePalette.Amber : ZsePalette.Canvas;
                Color border = _checked ? ZsePalette.AmberHover : (_hovered ? ZsePalette.Amber : ZsePalette.BorderStrong);
                using (var bg = new SolidBrush(Enabled ? fill : ZsePalette.SurfaceElevated))
                {
                    g.FillPath(bg, bp);
                }
                using (var bd = new Pen(Enabled ? border : ZsePalette.Border, 1.1f))
                {
                    g.DrawPath(bd, bp);
                }
            }

            if (_checked)
            {
                using var checkPen = new Pen(Enabled ? ZsePalette.TextOnAmber : ZsePalette.TextMuted, 2f * s)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(checkPen, new[]
                {
                    new PointF(boxRect.Left + (3.2f * s), boxRect.Top + (7.8f * s)),
                    new PointF(boxRect.Left + (6.4f * s), boxRect.Top + (11f * s)),
                    new PointF(boxRect.Left + (11.8f * s), boxRect.Top + (4.4f * s))
                });
            }

            var textRect = new Rectangle((int)(boxSize + (9f * s)), 0, Math.Max(10, Width - (int)(boxSize + (10f * s))), Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                Enabled ? ForeColor : ZsePalette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class ZseDarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public ZseDarkMenuRenderer() : base(new ZseDarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled
                ? (e.Item.Tag as string == "danger" ? ZsePalette.RedHover : ZsePalette.TextPrimary)
                : ZsePalette.TextMuted;
            base.OnRenderItemText(e);
        }
    }

    internal sealed class ZseDarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => ZsePalette.SurfaceElevated;
        public override Color MenuBorder => ZsePalette.BorderStrong;
        public override Color MenuItemBorder => ZsePalette.Amber;
        public override Color MenuItemSelected => Color.FromArgb(42, 52, 64);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(42, 52, 64);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(42, 52, 64);
        public override Color ImageMarginGradientBegin => ZsePalette.SurfaceElevated;
        public override Color ImageMarginGradientMiddle => ZsePalette.SurfaceElevated;
        public override Color ImageMarginGradientEnd => ZsePalette.SurfaceElevated;
        public override Color SeparatorDark => ZsePalette.Border;
        public override Color SeparatorLight => ZsePalette.Border;
    }

    internal sealed class ZsePatchNotesPanel : Panel
    {
        private readonly Label _headerLabel;
        private readonly RichTextBox _rtb;

        public ZsePatchNotesPanel()
        {
            BackColor = ZsePalette.Surface;
            Padding = new Padding(12, 10, 12, 10);

            _headerLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = "NEU IN DIESER VERSION",
                ForeColor = ZsePalette.Amber,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                BackColor = ZsePalette.Surface
            };

            _rtb = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                DetectUrls = false,
                TabStop = false,
                HideSelection = true,
                BackColor = ZsePalette.Surface,
                ForeColor = ZsePalette.TextSecondary,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                ScrollBars = RichTextBoxScrollBars.Vertical,
                WordWrap = true
            };
            NativeWindowDrag.ApplyDarkScrollBars(_rtb);

            Controls.Add(_rtb);
            Controls.Add(_headerLabel);
        }

        public void SetReleaseNotes(string? version, string? markdownNotes)
        {
            _headerLabel.Text = string.IsNullOrWhiteSpace(version)
                ? "PATCH-NOTES"
                : $"NEU IN VERSION {version.Trim().TrimStart('v', 'V')}";

            _rtb.Clear();

            IReadOnlyList<ReleaseNoteBlock> blocks = ReleaseNotesParser.Parse(markdownNotes);
            if (blocks.Count == 0)
            {
                AppendStyledText("Keine Release-Notes hinterlegt.", new Font("Segoe UI", 8.75f, FontStyle.Italic), ZsePalette.TextMuted);
                return;
            }

            using var h1Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            using var h2Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var h3Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            using var bodyFont = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            using var boldFont = new Font("Segoe UI", 8.75f, FontStyle.Bold);
            using var codeFont = new Font("Consolas", 8.25f, FontStyle.Regular);

            for (int b = 0; b < blocks.Count; b++)
            {
                ReleaseNoteBlock block = blocks[b];
                if (b > 0)
                {
                    _rtb.AppendText(Environment.NewLine);
                }

                switch (block.Kind)
                {
                    case ReleaseNoteBlockKind.Spacer:
                        continue;
                    case ReleaseNoteBlockKind.Heading1:
                        AppendSpans(block.Spans, h1Font, h1Font, codeFont, ZsePalette.TextPrimary);
                        break;
                    case ReleaseNoteBlockKind.Heading2:
                        AppendSpans(block.Spans, h2Font, h2Font, codeFont, ZsePalette.Amber);
                        break;
                    case ReleaseNoteBlockKind.Heading3:
                        AppendSpans(block.Spans, h3Font, h3Font, codeFont, ZsePalette.TextPrimary);
                        break;
                    case ReleaseNoteBlockKind.Bullet:
                        _rtb.SelectionIndent = 10;
                        _rtb.SelectionHangingIndent = 10;
                        AppendStyledText("•  ", bodyFont, ZsePalette.Amber);
                        AppendSpans(block.Spans, bodyFont, boldFont, codeFont, ZsePalette.TextSecondary);
                        _rtb.SelectionIndent = 0;
                        _rtb.SelectionHangingIndent = 0;
                        break;
                    default:
                        AppendSpans(block.Spans, bodyFont, boldFont, codeFont, ZsePalette.TextSecondary);
                        break;
                }
            }

            _rtb.SelectionStart = 0;
            _rtb.ScrollToCaret();
        }

        private void AppendSpans(IReadOnlyList<ReleaseNoteSpan> spans, Font normalFont, Font boldFont, Font codeFont, Color defaultColor)
        {
            foreach (ReleaseNoteSpan span in spans)
            {
                if (span.IsBold)
                {
                    AppendStyledText(span.Text, boldFont, ZsePalette.TextPrimary);
                }
                else if (span.IsCode)
                {
                    AppendStyledText(span.Text, codeFont, ZsePalette.AmberHover);
                }
                else
                {
                    AppendStyledText(span.Text, normalFont, defaultColor);
                }
            }
        }

        private void AppendStyledText(string text, Font font, Color color)
        {
            int start = _rtb.TextLength;
            _rtb.AppendText(text);
            _rtb.Select(start, text.Length);
            _rtb.SelectionFont = font;
            _rtb.SelectionColor = color;
            _rtb.Select(_rtb.TextLength, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(ZsePalette.Border, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
