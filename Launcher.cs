using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HEIC -> JPEG Donusturucu")]
[assembly: AssemblyDescription("iPhone HEIC fotograflarini JPEG'e donusturur ve fotograf arsivini duzenler.")]
[assembly: AssemblyProduct("HEIC -> JPEG Donusturucu")]
[assembly: AssemblyVersion("1.6.1.0")]
[assembly: AssemblyFileVersion("1.6.1.0")]

namespace HeicDonustur
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = Environment.CurrentDirectory;
            }

            string initialDir = Settings.LoadFolder(exeDir) ?? exeDir;
            if (args != null && args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
            {
                string candidate = args[0].Trim();
                if (Directory.Exists(candidate))
                {
                    initialDir = candidate;
                }
                else if (File.Exists(candidate))
                {
                    initialDir = Path.GetDirectoryName(candidate);
                }
            }

            Application.Run(new MainForm(initialDir, exeDir));
        }
    }

    // Ekran olcegi: konum/boyutlari form otomatik olcekler, elle cizilen parcalar Ui.P kullanir.
    internal static class Ui
    {
        public static float Scale = ReadScale();
        public static float FontFactor = 1f; // yalnizca olcekleme denemeleri icin

        private static float ReadScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        public static int P(int px) { return (int)Math.Round(px * Scale); }

        public static Font F(string family, float size, FontStyle style)
        {
            return new Font(family, size * FontFactor, style);
        }

        public static Font F(string family, float size) { return F(family, size, FontStyle.Regular); }
    }

    internal static class DrawingHelpers
    {
        public static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
        {
            return CreatePath(rect, Ui.P(radius) * 2);
        }

        public static GraphicsPath CreatePill(Rectangle rect)
        {
            return CreatePath(rect, rect.Height);
        }

        private static GraphicsPath CreatePath(Rectangle rect, int d)
        {
            GraphicsPath path = new GraphicsPath();
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Son klasor ve kalite secimi: %APPDATA%\HEIC_Donustur\ayarlar.txt
    internal static class Settings
    {
        private static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "HEIC_Donustur", "ayarlar.txt");
            }
        }

        private static string[] Read()
        {
            try { return File.ReadAllLines(FilePath, Encoding.UTF8); }
            catch { return new string[0]; }
        }

        // Son klasor yalnizca EXE ayni yerdeyse kullanilir: EXE baska bir fotograf klasorune
        // kopyalandiysa kullanici o klasorle calismak istiyordur.
        public static string LoadFolder(string exeDir)
        {
            string[] lines = Read();
            if (lines.Length >= 2 && string.Equals(lines[0], exeDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(lines[1]))
            {
                return lines[1];
            }
            return null;
        }

        public static int LoadQualityIndex(int count)
        {
            string[] lines = Read();
            int i;
            if (lines.Length >= 3 && int.TryParse(lines[2], out i) && i >= 0 && i < count) return i;
            return 1;
        }

        public static bool LoadPreview()
        {
            string[] lines = Read();
            return lines.Length >= 4 && lines[3] == "1";
        }

        public static void Save(string exeDir, string folder, int qualityIndex, bool preview)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[] { exeDir, folder, qualityIndex.ToString(), preview ? "1" : "0" }, Encoding.UTF8);
            }
            catch { }
        }
    }

    internal sealed class ForestHeaderPanel : Panel
    {
        public ForestHeaderPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Rectangle rect = this.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using (LinearGradientBrush brush = new LinearGradientBrush(
                rect,
                Color.FromArgb(5, 46, 35),
                Color.FromArgb(11, 82, 62),
                LinearGradientMode.Horizontal))
            {
                e.Graphics.FillRectangle(brush, rect);
            }

            // Burnished gold bottom accent line matching logo.png stitching
            using (LinearGradientBrush goldBrush = new LinearGradientBrush(
                new Rectangle(0, rect.Height - 3, rect.Width, 3),
                Color.FromArgb(217, 119, 6),
                Color.FromArgb(250, 204, 21),
                LinearGradientMode.Horizontal))
            {
                e.Graphics.FillRectangle(goldBrush, 0, rect.Height - 3, rect.Width, 3);
            }
        }
    }

    internal sealed class RoundedCardPanel : Panel
    {
        private bool _dragHighlight;

        public Color CardBackColor { get; set; }
        public Color BorderColor { get; set; }
        public int CornerRadius { get; set; }

        public bool DragHighlight
        {
            get { return _dragHighlight; }
            set
            {
                if (_dragHighlight != value)
                {
                    _dragHighlight = value;
                    this.Invalidate();
                }
            }
        }

        public RoundedCardPanel()
        {
            this.CardBackColor = Color.White;
            this.BorderColor = Color.FromArgb(220, 229, 224);
            this.CornerRadius = 10;
            this.BackColor = Color.Transparent;
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle rect = new Rectangle(1, 1, this.Width - 3, this.Height - 3);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            // Subtle soft shadow
            Rectangle shadowRect = new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height);
            using (GraphicsPath shadowPath = DrawingHelpers.CreateRoundedRect(shadowRect, this.CornerRadius))
            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(14, 15, 35, 28)))
            {
                g.FillPath(shadowBrush, shadowPath);
            }

            using (GraphicsPath path = DrawingHelpers.CreateRoundedRect(rect, this.CornerRadius))
            {
                using (SolidBrush fill = new SolidBrush(_dragHighlight ? Color.FromArgb(236, 253, 245) : this.CardBackColor))
                {
                    g.FillPath(fill, path);
                }

                if (_dragHighlight)
                {
                    using (Pen dashPen = new Pen(Color.FromArgb(11, 107, 79), 2f))
                    {
                        dashPen.DashStyle = DashStyle.Dash;
                        g.DrawPath(dashPen, path);
                    }
                }
                else
                {
                    using (Pen pen = new Pen(this.BorderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }
    }

    internal sealed class ModernButton : Control
    {
        private bool _hovered;
        private bool _pressed;

        public Color NormalColor { get; set; }
        public Color HoverColor { get; set; }
        public Color PressedColor { get; set; }
        public Color DisabledColor { get; set; }
        public Color BorderColor { get; set; }
        public Color DisabledTextColor { get; set; }
        public int CornerRadius { get; set; }

        public ModernButton()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);

            this.SetStyle(ControlStyles.Selectable, true);
            this.TabStop = true;
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
            this.CornerRadius = 8;
            this.NormalColor = Color.FromArgb(11, 93, 69);
            this.HoverColor = Color.FromArgb(7, 72, 53);
            this.PressedColor = Color.FromArgb(5, 54, 40);
            this.DisabledColor = Color.FromArgb(203, 213, 209);
            this.BorderColor = Color.Transparent;
            this.ForeColor = Color.White;
            this.DisabledTextColor = Color.FromArgb(148, 163, 158);
            this.Font = Ui.F("Segoe UI", 9.2f, FontStyle.Bold);
            this.AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                this.OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            this.Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            this.Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && this.Enabled)
            {
                _pressed = true;
                this.Focus();
                this.Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_pressed)
            {
                _pressed = false;
                this.Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            this.Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle rect = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            Color bg = !this.Enabled ? this.DisabledColor
                     : _pressed ? this.PressedColor
                     : _hovered ? this.HoverColor
                     : this.NormalColor;

            using (GraphicsPath path = DrawingHelpers.CreateRoundedRect(rect, this.CornerRadius))
            {
                using (SolidBrush fill = new SolidBrush(bg))
                {
                    g.FillPath(fill, path);
                }
                if (this.BorderColor != Color.Transparent)
                {
                    using (Pen pen = new Pen(this.Enabled ? this.BorderColor : Color.FromArgb(220, 229, 224), 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (this.Focused && this.ShowFocusCues)
            {
                Rectangle inner = Rectangle.Inflate(rect, -Ui.P(3), -Ui.P(3));
                using (GraphicsPath focusPath = DrawingHelpers.CreateRoundedRect(inner, Math.Max(1, this.CornerRadius - 3)))
                using (Pen focusPen = new Pen(this.ForeColor, 1f))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    g.DrawPath(focusPen, focusPath);
                }
            }

            Color fg = this.Enabled ? this.ForeColor : this.DisabledTextColor;
            TextRenderer.DrawText(
                g,
                this.Text,
                this.Font,
                rect,
                fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class ModernProgressBar : Control
    {
        private int _value;
        private bool _marquee;
        private int _marqueeOffset;
        private System.Windows.Forms.Timer _timer;

        public int Value
        {
            get { return _value; }
            set
            {
                int v = value;
                if (v < 0) v = 0;
                if (v > 100) v = 100;
                if (_value != v)
                {
                    _value = v;
                    this.Invalidate();
                }
            }
        }

        public bool Marquee
        {
            get { return _marquee; }
            set
            {
                if (_marquee != value)
                {
                    _marquee = value;
                    if (_marquee)
                    {
                        _marqueeOffset = 0;
                        _timer.Start();
                    }
                    else
                    {
                        _timer.Stop();
                    }
                    this.Invalidate();
                }
            }
        }

        public ModernProgressBar()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);
            this.BackColor = Color.Transparent;
            this.Height = 10;

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 30;
            _timer.Tick += delegate
            {
                _marqueeOffset = (_marqueeOffset + 8) % (this.Width + 120);
                this.Invalidate();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
                _timer = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle track = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            if (track.Width <= 0 || track.Height <= 0) return;

            using (GraphicsPath trackPath = DrawingHelpers.CreatePill(track))
            {
                using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(222, 232, 227)))
                {
                    g.FillPath(trackBrush, trackPath);
                }

                Region oldClip = g.Clip;
                g.SetClip(trackPath);

                if (_marquee)
                {
                    int segW = Math.Max(70, this.Width / 3);
                    int segX = _marqueeOffset - segW;
                    Rectangle segRect = new Rectangle(segX, 0, segW, track.Height);
                    using (LinearGradientBrush fill = new LinearGradientBrush(
                        segRect,
                        Color.FromArgb(11, 107, 79),
                        Color.FromArgb(234, 179, 8),
                        LinearGradientMode.Horizontal))
                    using (GraphicsPath segPath = DrawingHelpers.CreatePill(segRect))
                    {
                        g.FillPath(fill, segPath);
                    }
                }
                else if (_value > 0)
                {
                    int fillW = (int)Math.Round((track.Width * _value) / 100.0);
                    if (fillW < track.Height) fillW = track.Height;
                    Rectangle fillRect = new Rectangle(0, 0, fillW, track.Height);
                    using (LinearGradientBrush fill = new LinearGradientBrush(
                        new Rectangle(0, 0, Math.Max(1, track.Width), track.Height),
                        Color.FromArgb(11, 107, 79),
                        Color.FromArgb(234, 179, 8),
                        LinearGradientMode.Horizontal))
                    using (GraphicsPath fillPath = DrawingHelpers.CreatePill(fillRect))
                    {
                        g.FillPath(fill, fillPath);
                    }
                }

                g.Clip = oldClip;
            }
        }
    }

    internal sealed class OptionToggleRow : Control
    {
        private bool _checked;
        private bool _hovered;

        public event EventHandler CheckedChanged;

        public string TitleText { get; set; }
        public string SubtitleText { get; set; }
        public string FolderHint { get; set; }
        public int IndentLeft { get; set; }
        public bool IsDestructive { get; set; }
        public bool IsPrimaryRow { get; set; }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    this.Invalidate();
                    if (CheckedChanged != null)
                    {
                        CheckedChanged(this, EventArgs.Empty);
                    }
                }
            }
        }

        public OptionToggleRow()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor,
                true);

            this.SetStyle(ControlStyles.Selectable, true);
            this.TabStop = true;
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
            this.Height = 32;
            this.Font = Ui.F("Segoe UI", 9.2f, FontStyle.Regular);
            this.AccessibleRole = AccessibleRole.CheckButton;
        }

        protected override void OnGotFocus(EventArgs e) { this.Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { this.Invalidate(); base.OnLostFocus(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                this.OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            this.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            this.Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            this.Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (this.Enabled)
            {
                this.Checked = !this.Checked;
            }
            base.OnClick(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            this.Cursor = this.Enabled ? Cursors.Hand : Cursors.Default;
            this.Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);

            if (_hovered && this.Enabled)
            {
                using (GraphicsPath hoverPath = DrawingHelpers.CreateRoundedRect(bounds, 6))
                using (SolidBrush hoverBrush = new SolidBrush(Color.FromArgb(242, 247, 244)))
                {
                    g.FillPath(hoverBrush, hoverPath);
                }
            }

            if (this.Focused && this.ShowFocusCues)
            {
                using (GraphicsPath focusPath = DrawingHelpers.CreateRoundedRect(bounds, 6))
                using (Pen focusPen = new Pen(Color.FromArgb(11, 107, 79), 1f))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    g.DrawPath(focusPen, focusPath);
                }
            }

            // Indented vertical guide line for sub-options
            if (this.IndentLeft > 0)
            {
                int lineX = Ui.P(this.IndentLeft - 12);
                Color guideColor = (_checked && this.Enabled)
                    ? (this.IsDestructive ? Color.FromArgb(217, 119, 6) : Color.FromArgb(11, 107, 79))
                    : Color.FromArgb(214, 224, 219);
                using (Pen guidePen = new Pen(guideColor, 2f))
                {
                    g.DrawLine(guidePen, lineX, 4, lineX, this.Height - 5);
                }
            }

            // Pill Toggle Switch
            int swW = Ui.P(34);
            int swH = Ui.P(18);
            int swX = Ui.P(8 + this.IndentLeft);
            int swY = (this.Height - swH) / 2;
            Rectangle swRect = new Rectangle(swX, swY, swW, swH);

            Color activeColor = this.IsDestructive
                ? Color.FromArgb(217, 119, 6)
                : Color.FromArgb(11, 107, 79);

            Color trackColor = !this.Enabled
                ? Color.FromArgb(226, 232, 229)
                : (_checked ? activeColor : Color.FromArgb(196, 208, 202));

            using (GraphicsPath swPath = DrawingHelpers.CreatePill(swRect))
            using (SolidBrush swBrush = new SolidBrush(trackColor))
            {
                g.FillPath(swBrush, swPath);
            }

            int knobSize = swH - 4;
            int knobX = _checked ? (swRect.Right - knobSize - 2) : (swRect.X + 2);
            int knobY = swRect.Y + 2;
            using (SolidBrush knobBrush = new SolidBrush(this.Enabled ? Color.White : Color.FromArgb(245, 247, 246)))
            {
                g.FillEllipse(knobBrush, knobX, knobY, knobSize, knobSize);
            }

            // Text layout
            int textLeft = swRect.Right + Ui.P(12);
            int rightReserve = 0;

            if (!string.IsNullOrEmpty(this.FolderHint))
            {
                using (Font hintFont = Ui.F("Segoe UI", 8.3f, FontStyle.Regular))
                {
                    Size hintSize = TextRenderer.MeasureText(this.FolderHint, hintFont);
                    rightReserve = hintSize.Width + 12;
                    Rectangle hintRect = new Rectangle(this.Width - rightReserve, 0, rightReserve - 6, this.Height);
                    Color hintColor = this.Enabled ? Color.FromArgb(100, 116, 110) : Color.FromArgb(170, 180, 176);
                    TextRenderer.DrawText(
                        g,
                        this.FolderHint,
                        hintFont,
                        hintRect,
                        hintColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }
            }

            int availW = Math.Max(40, this.Width - textLeft - rightReserve - 6);
            Color titleColor = !this.Enabled
                ? Color.FromArgb(156, 168, 163)
                : (this.IsDestructive && _checked ? Color.FromArgb(180, 83, 9) : Color.FromArgb(15, 28, 24));

            FontStyle titleStyle = (this.IsPrimaryRow || _checked) ? FontStyle.Bold : FontStyle.Regular;
            using (Font titleFont = Ui.F("Segoe UI", this.IndentLeft > 0 ? 8.8f : 9.2f, titleStyle))
            {
                Size titleSize = TextRenderer.MeasureText(this.TitleText ?? "", titleFont);
                Rectangle titleRect = new Rectangle(textLeft, 0, availW, this.Height);
                TextRenderer.DrawText(
                    g,
                    this.TitleText ?? "",
                    titleFont,
                    titleRect,
                    titleColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                if (!string.IsNullOrEmpty(this.SubtitleText))
                {
                    int subX = textLeft + titleSize.Width + 6;
                    int subW = this.Width - subX - rightReserve - 6;
                    if (subW > 40)
                    {
                        using (Font subFont = Ui.F("Segoe UI", 8.3f, FontStyle.Regular))
                        {
                            Color subColor = this.Enabled ? Color.FromArgb(100, 116, 110) : Color.FromArgb(170, 180, 176);
                            Rectangle subRect = new Rectangle(subX, 0, subW, this.Height);
                            TextRenderer.DrawText(
                                g,
                                this.SubtitleText,
                                subFont,
                                subRect,
                                subColor,
                                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                        }
                    }
                }
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly string[] EmbeddedScripts = new[]
        {
            "HEIC_Donustur.ps1",
            "PhotoDuplicateFinder.ps1"
        };

        private const string AppVersion = "1.6.1";

        private string _tempDir;
        private string _psExe;
        private string _lastLogFile;
        private Process _runningProcess;
        private bool _isRunning;
        private bool _userCancelled;
        private bool _heifMissing;
        private bool _hevcMissing;
        private int _scanGeneration;
        private string _cancelFile;
        private readonly string _exeDir;
        private readonly Dictionary<string, long> _counts = new Dictionary<string, long>();

        // UI Controls
        private Panel _codecBanner;
        private Label _lblCodecMsg;
        private ModernButton _btnInstallCodecs;
        private ModernButton _btnRecheckCodecs;

        private RoundedCardPanel _folderCard;
        private TextBox _txtFolder;
        private Label _lblFolderStats;
        private ModernButton _btnBrowse;
        private ModernButton _btnOpenFolder;

        private OptionToggleRow _optPreview;
        private PreviewPanel _preview;
        private OptionToggleRow _optConvert;
        private OptionToggleRow _optDeleteHeic;
        private OptionToggleRow _optDeleteMov;
        private OptionToggleRow _optDeleteAae;
        private OptionToggleRow _optExactDup;
        private OptionToggleRow _optLivePhoto;
        private OptionToggleRow _optOtherVideos;
        private OptionToggleRow _optResDup;
        private ComboBox _cmbQuality;
        private LinkLabel _lnkSelectAll;
        private LinkLabel _lnkSelectNone;

        private ModernButton _btnStart;
        private ModernButton _btnCancel;
        private ModernProgressBar _progressBar;
        private Label _lblStatus;
        private Label _lblPercent;

        private RichTextBox _rtbLog;
        private ModernButton _btnClearLog;
        private ModernButton _btnOpenLog;

        public MainForm(string initialDir, string exeDir)
        {
            _exeDir = exeDir;
            this.SuspendLayout();
            this.AutoScaleDimensions = new SizeF(96f, 96f);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            _psExe = FindPowerShellExe();

            this.Text = "HEIC → JPEG Dönüştürücü";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Size = new Size(820, 790);
            this.MinimumSize = new Size(700, 660);
            this.BackColor = Color.FromArgb(243, 247, 245);
            this.Font = Ui.F("Segoe UI", 9.3f, FontStyle.Regular);
            this.AllowDrop = true;
            this.DoubleBuffered = true;

            try
            {
                this.Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch { }

            BuildLayout(initialDir);
            _cmbQuality.SelectedIndex = Settings.LoadQualityIndex(_cmbQuality.Items.Count);
            this.ResumeLayout(false);
            this.PerformAutoScale();
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            this.MinimumSize = new Size(Math.Min(this.MinimumSize.Width, wa.Width), Math.Min(this.MinimumSize.Height, wa.Height));
            this.Size = new Size(Math.Min(this.Width, wa.Width), Math.Min(this.Height, wa.Height));
            this.PerformLayout();
            WireEvents();

            try
            {
                ExtractEmbeddedScripts();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Gömülü scriptler çıkarılamadı:\n" + ex.Message,
                    "Başlatma Hatası",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static string FindPowerShellExe()
        {
            string psExe = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe"
            );
            return File.Exists(psExe) ? psExe : "powershell.exe";
        }

        private static Image LoadEmbeddedHeaderLogo()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("logo_header.png"))
                {
                    if (s != null)
                    {
                        using (Image tmp = Image.FromStream(s))
                        {
                            return new Bitmap(tmp);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private void ExtractEmbeddedScripts()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "HEIC_Donustur_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string name in EmbeddedScripts)
            {
                using (Stream stream = asm.GetManifestResourceStream(name))
                {
                    if (stream == null)
                    {
                        throw new InvalidOperationException("Gömülü kaynak bulunamadı: " + name);
                    }
                    string destPath = Path.Combine(_tempDir, name);
                    using (FileStream fs = File.Create(destPath))
                    {
                        stream.CopyTo(fs);
                    }
                }
            }
        }

        private void BuildLayout(string initialDir)
        {
            // 1. Forest & Gold Header
            ForestHeaderPanel header = new ForestHeaderPanel();
            header.Dock = DockStyle.Top;
            header.Height = 80;

            PictureBox picLogo = new PictureBox();
            picLogo.Size = new Size(54, 54);
            picLogo.Location = new Point(20, 12);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.BackColor = Color.Transparent;

            Image headerImg = LoadEmbeddedHeaderLogo();
            if (headerImg != null)
            {
                picLogo.Image = headerImg;
            }
            else if (this.Icon != null)
            {
                picLogo.Image = this.Icon.ToBitmap();
            }

            Label lblTitle = new Label();
            lblTitle.Text = "HEIC → JPEG Dönüştürücü";
            lblTitle.ForeColor = Color.White;
            lblTitle.BackColor = Color.Transparent;
            lblTitle.Font = Ui.F("Segoe UI", 15f, FontStyle.Bold);
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(86, 13);

            Label lblSubtitle = new Label();
            lblSubtitle.Text = "iPhone fotoğraflarını dönüştürün, kopyaları ve Live Photo arşivini düzenleyin";
            lblSubtitle.ForeColor = Color.FromArgb(199, 232, 220);
            lblSubtitle.BackColor = Color.Transparent;
            lblSubtitle.Font = Ui.F("Segoe UI", 9f, FontStyle.Regular);
            lblSubtitle.AutoSize = true;
            lblSubtitle.Location = new Point(88, 43);

            Label lblVersion = new Label();
            lblVersion.Text = "v" + AppVersion;
            lblVersion.ForeColor = Color.FromArgb(250, 204, 21);
            lblVersion.BackColor = Color.Transparent;
            lblVersion.Font = Ui.F("Segoe UI", 9f, FontStyle.Bold);
            lblVersion.AutoSize = true;
            lblVersion.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblVersion.Location = new Point(header.Width - 54, 28);

            header.Controls.Add(picLogo);
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSubtitle);
            LinkLabel lnkLicense = new LinkLabel();
            lnkLicense.Text = "Lisanslar";
            lnkLicense.Font = Ui.F("Segoe UI", 8f);
            lnkLicense.LinkColor = Color.FromArgb(199, 232, 220);
            lnkLicense.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkLicense.BackColor = Color.Transparent;
            lnkLicense.AutoSize = true;
            lnkLicense.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lnkLicense.Location = new Point(header.Width - 72, 48);
            lnkLicense.Click += delegate
            {
                try { Process.Start("notepad.exe", QuoteArg(Path.Combine(Decoder.Folder, "Notice.txt"))); } catch { }
            };
            header.Controls.Add(lnkLicense);
            header.Controls.Add(lblVersion);

            // 2. Codec Warning Banner (hidden by default)
            _codecBanner = new Panel();
            _codecBanner.Dock = DockStyle.Top;
            _codecBanner.Height = 46;
            _codecBanner.BackColor = Color.FromArgb(254, 243, 199);
            _codecBanner.Padding = new Padding(18, 8, 18, 8);
            _codecBanner.Visible = false;

            _lblCodecMsg = new Label();
            _lblCodecMsg.Text = "Uyarı: HEIC dosyalarını açmak için Windows HEIF/HEVC eklentileri eksik.";
            _lblCodecMsg.ForeColor = Color.FromArgb(146, 64, 14);
            _lblCodecMsg.Font = Ui.F("Segoe UI", 9f, FontStyle.Bold);
            _lblCodecMsg.AutoSize = true;
            _lblCodecMsg.Location = new Point(18, 14);

            _btnRecheckCodecs = CreateSecondaryButton("Tekrar Kontrol Et", 124, 28);
            _btnRecheckCodecs.Dock = DockStyle.Right;

            Panel bannerSpacer = new Panel();
            bannerSpacer.Dock = DockStyle.Right;
            bannerSpacer.Width = 8;

            _btnInstallCodecs = CreatePrimaryButton("Store'dan Kur", 112, 28, Color.FromArgb(217, 119, 6), Color.FromArgb(180, 83, 9));
            _btnInstallCodecs.Dock = DockStyle.Right;

            _codecBanner.Controls.Add(_lblCodecMsg);
            _codecBanner.Controls.Add(_btnInstallCodecs);
            _codecBanner.Controls.Add(bannerSpacer);
            _codecBanner.Controls.Add(_btnRecheckCodecs);

            // 3. Main TableLayout
            TableLayoutPanel mainTable = new TableLayoutPanel();
            mainTable.Dock = DockStyle.Fill;
            mainTable.Padding = new Padding(18, 14, 18, 16);
            mainTable.ColumnCount = 1;
            // Ekran kucuk/olcek buyukse gunluk kirpilmasin, kaydirma cubugu ciksin
            mainTable.AutoScroll = true;
            mainTable.AutoScrollMinSize = new Size(0, Ui.P(610));
            mainTable.RowCount = 4;
            mainTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            mainTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Folder card
            mainTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Operations card
            mainTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // Action & Progress
            mainTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Live Log

            // --- Card 1: Folder Selection ---
            _folderCard = new RoundedCardPanel();
            _folderCard.Dock = DockStyle.Fill;
            _folderCard.Height = 104;
            _folderCard.Width = 760;
            _folderCard.Margin = new Padding(0, 0, 0, 12);

            Label lblFolderTitle = new Label();
            lblFolderTitle.Text = "Hedef Klasör";
            lblFolderTitle.Font = Ui.F("Segoe UI", 9.6f, FontStyle.Bold);
            lblFolderTitle.ForeColor = Color.FromArgb(15, 28, 24);
            lblFolderTitle.BackColor = Color.White;
            lblFolderTitle.AutoSize = true;
            lblFolderTitle.Location = new Point(16, 12);

            Label lblFolderHint = new Label();
            lblFolderHint.Text = "Alt klasörler de taranır · Klasörü pencereye sürükleyip bırakabilirsiniz";
            lblFolderHint.Font = Ui.F("Segoe UI", 8.4f, FontStyle.Regular);
            lblFolderHint.ForeColor = Color.FromArgb(100, 116, 110);
            lblFolderHint.BackColor = Color.White;
            lblFolderHint.AutoSize = true;
            lblFolderHint.Location = new Point(112, 14);

            TableLayoutPanel folderRow = new TableLayoutPanel();
            folderRow.Location = new Point(16, 39);
            folderRow.Size = new Size(_folderCard.Width - 32, 34);
            folderRow.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            folderRow.BackColor = Color.White;
            folderRow.ColumnCount = 3;
            folderRow.RowCount = 1;
            folderRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 114f));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));

            Panel txtWrapper = new Panel();
            txtWrapper.Dock = DockStyle.Fill;
            txtWrapper.BackColor = Color.FromArgb(248, 250, 249);
            txtWrapper.Padding = new Padding(8, 6, 8, 4);
            txtWrapper.Margin = new Padding(0, 0, 8, 0);
            txtWrapper.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Color.FromArgb(203, 216, 210), 1))
                {
                    pe.Graphics.DrawRectangle(p, 0, 0, txtWrapper.Width - 1, txtWrapper.Height - 1);
                }
            };

            _txtFolder = new TextBox();
            _txtFolder.Text = initialDir;
            _txtFolder.Dock = DockStyle.Fill;
            _txtFolder.BorderStyle = BorderStyle.None;
            _txtFolder.BackColor = Color.FromArgb(248, 250, 249);
            _txtFolder.ForeColor = Color.FromArgb(15, 28, 24);
            _txtFolder.Font = Ui.F("Segoe UI", 9.5f);
            txtWrapper.Controls.Add(_txtFolder);

            _btnBrowse = CreateSecondaryButton("Klasör Seç...", 106, 32);
            _btnBrowse.Dock = DockStyle.Fill;
            _btnBrowse.Margin = new Padding(0, 0, 8, 0);

            _btnOpenFolder = CreateSecondaryButton("Klasörü Aç", 98, 32);
            _btnOpenFolder.Dock = DockStyle.Fill;
            _btnOpenFolder.Margin = new Padding(0);

            folderRow.Controls.Add(txtWrapper, 0, 0);
            folderRow.Controls.Add(_btnBrowse, 1, 0);
            folderRow.Controls.Add(_btnOpenFolder, 2, 0);

            _lblFolderStats = new Label();
            _lblFolderStats.Text = "Klasör taranıyor...";
            _lblFolderStats.Font = Ui.F("Segoe UI", 8.4f, FontStyle.Regular);
            _lblFolderStats.ForeColor = Color.FromArgb(11, 107, 79);
            _lblFolderStats.BackColor = Color.White;
            _lblFolderStats.AutoSize = true;
            _lblFolderStats.Location = new Point(16, 78);

            _optPreview = CreateOptionRow("HEIC önizleme", "", "", 0, false, false, false);
            _optPreview.Size = new Size(168, 28);
            _optPreview.Location = new Point(_folderCard.Width - 168 - 12, 7);
            _optPreview.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _folderCard.Controls.Add(_optPreview);
            _folderCard.Controls.Add(lblFolderTitle);
            _folderCard.Controls.Add(lblFolderHint);
            _folderCard.Controls.Add(folderRow);
            _folderCard.Controls.Add(_lblFolderStats);

            // --- Card 2: Operations with Toggle Switches ---
            RoundedCardPanel optionsCard = new RoundedCardPanel();
            optionsCard.Dock = DockStyle.Fill;
            optionsCard.Height = 296;
            optionsCard.Width = 760; // sagdan konumlanan ogeler icin baslangic genisligi
            optionsCard.Margin = new Padding(0, 0, 0, 12);

            Label lblOpsTitle = new Label();
            lblOpsTitle.Text = "Yapılacak İşlemler";
            lblOpsTitle.Font = Ui.F("Segoe UI", 9.6f, FontStyle.Bold);
            lblOpsTitle.ForeColor = Color.FromArgb(15, 28, 24);
            lblOpsTitle.BackColor = Color.White;
            lblOpsTitle.AutoSize = true;
            lblOpsTitle.Location = new Point(16, 12);

            _lnkSelectAll = new LinkLabel();
            _lnkSelectAll.Text = "Tümünü Seç";
            _lnkSelectAll.AutoSize = true;
            _lnkSelectAll.Font = Ui.F("Segoe UI", 8.5f, FontStyle.Bold);
            _lnkSelectAll.LinkColor = Color.FromArgb(11, 107, 79);
            _lnkSelectAll.ActiveLinkColor = Color.FromArgb(6, 78, 59);
            _lnkSelectAll.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkSelectAll.BackColor = Color.White;
            _lnkSelectAll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkSelectAll.Location = new Point(optionsCard.Width - 154, 13);

            _lnkSelectNone = new LinkLabel();
            _lnkSelectNone.Text = "Temizle";
            _lnkSelectNone.AutoSize = true;
            _lnkSelectNone.Font = Ui.F("Segoe UI", 8.5f);
            _lnkSelectNone.LinkColor = Color.FromArgb(100, 116, 110);
            _lnkSelectNone.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkSelectNone.BackColor = Color.White;
            _lnkSelectNone.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkSelectNone.Location = new Point(optionsCard.Width - 68, 13);

            int y = 40;
            int rowH = 31;
            int subH = 27;

            _optConvert = CreateOptionRow("HEIC → JPEG dönüştür", "Tarih, konum ve renkler korunur", "", 0, true, false, true);
            _optConvert.Location = new Point(10, y);
            _optConvert.Size = new Size(optionsCard.Width - 20 - 214, rowH);
            y += rowH;

            _optDeleteHeic = CreateOptionRow("Dönüştürülen HEIC dosyalarını sil", "", "→ Geri Dönüşüm Kutusu", 26, false, true, false);
            _optDeleteHeic.Location = new Point(10, y);
            _optDeleteHeic.Size = new Size(optionsCard.Width - 20, subH);
            y += subH;

            _optDeleteMov = CreateOptionRow("Silinen HEIC'lere ait Live Photo (.MOV) videolarını da sil", "", "→ Geri Dönüşüm Kutusu", 48, false, true, false);
            _optDeleteMov.Location = new Point(10, y);
            _optDeleteMov.Size = new Size(optionsCard.Width - 20, subH);
            _optDeleteMov.Enabled = false;
            y += subH + 4;

            _optDeleteAae = CreateOptionRow("AAE dosyalarını sil", "iOS düzenleme ve efekt meta verileri", "→ Geri Dönüşüm Kutusu", 0, false, true, false);
            _optDeleteAae.Location = new Point(10, y);
            _optDeleteAae.Size = new Size(optionsCard.Width - 20, rowH);
            y += rowH;

            _optExactDup = CreateOptionRow("Çiftlenen (birebir aynı) resimleri taşı", "SHA-256 içerik karşılaştırması", "→ Ciftlenen_Resimler", 0, false, false, false);
            _optExactDup.Location = new Point(10, y);
            _optExactDup.Size = new Size(optionsCard.Width - 20, rowH);
            y += rowH;

            _optLivePhoto = CreateOptionRow("Live Photo videolarını (.MOV) taşı", "Fotoğrafla eşleşen kısa videolar", "→ LivePhoto_Videolari", 0, false, false, false);
            _optLivePhoto.Location = new Point(10, y);
            _optLivePhoto.Size = new Size(optionsCard.Width - 20, rowH);
            y += rowH;

            _optOtherVideos = CreateOptionRow("Diğer video dosyalarını taşı", ".mp4, .mov, .avi, .mkv, .m4v, .3gp", "→ Videolar", 0, false, false, false);
            _optOtherVideos.Location = new Point(10, y);
            _optOtherVideos.Size = new Size(optionsCard.Width - 20, rowH);
            y += rowH;

            _optResDup = CreateOptionRow("Farklı çözünürlükte aynı fotoğrafları bul", "Yüksek çözünürlüklü olan kalır", "→ Dusuk_Cozunurluklu_Kopyalar", 0, false, false, false);
            _optResDup.Location = new Point(10, y);
            _optResDup.Size = new Size(optionsCard.Width - 20, rowH);

            _cmbQuality = new ComboBox();
            _cmbQuality.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbQuality.Font = Ui.F("Segoe UI", 8.6f);
            _cmbQuality.Items.AddRange(new object[] { "Kalite: Yüksek (%95)", "Kalite: Standart (%90)", "Kalite: Küçük dosya (%80)" });
            _cmbQuality.Size = new Size(176, 24);
            _cmbQuality.Location = new Point(optionsCard.Width - 176 - 18, 43);
            _cmbQuality.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _cmbQuality.AccessibleName = "JPEG kalitesi";

            // Ilk satir kalite kutusunun altina girmesin
            optionsCard.Layout += delegate
            {
                _optConvert.Width = Math.Max(0, _cmbQuality.Left - Ui.P(8) - _optConvert.Left);
            };
            optionsCard.Controls.Add(_cmbQuality);
            optionsCard.Controls.Add(lblOpsTitle);
            optionsCard.Controls.Add(_lnkSelectAll);
            optionsCard.Controls.Add(_lnkSelectNone);
            optionsCard.Controls.Add(_optConvert);
            optionsCard.Controls.Add(_optDeleteHeic);
            optionsCard.Controls.Add(_optDeleteMov);
            optionsCard.Controls.Add(_optDeleteAae);
            optionsCard.Controls.Add(_optExactDup);
            optionsCard.Controls.Add(_optLivePhoto);
            optionsCard.Controls.Add(_optOtherVideos);
            optionsCard.Controls.Add(_optResDup);

            // --- Row 3: Action Buttons & Modern Progress Bar ---
            Panel actionPanel = new Panel();
            actionPanel.Dock = DockStyle.Fill;
            actionPanel.Height = 52;
            actionPanel.Margin = new Padding(0, 0, 0, 12);

            _btnStart = CreatePrimaryButton("İşlemleri Başlat", 164, 42, Color.FromArgb(11, 93, 69), Color.FromArgb(7, 72, 53));
            _btnStart.Font = Ui.F("Segoe UI", 10f, FontStyle.Bold);
            _btnStart.Location = new Point(0, 5);

            _btnCancel = CreatePrimaryButton("Durdur", 96, 42, Color.FromArgb(220, 38, 38), Color.FromArgb(185, 28, 28));
            _btnCancel.Location = new Point(174, 5);
            _btnCancel.Enabled = false;

            _lblStatus = new Label();
            _lblStatus.Text = "Başlatmaya hazır";
            _lblStatus.Font = Ui.F("Segoe UI", 9f, FontStyle.Regular);
            _lblStatus.ForeColor = Color.FromArgb(51, 65, 60);
            _lblStatus.Location = new Point(286, 8);
            _lblStatus.Size = new Size(420, 19);
            _lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.AutoEllipsis = true;

            _lblPercent = new Label();
            _lblPercent.Text = "";
            _lblPercent.Font = Ui.F("Segoe UI", 8.8f, FontStyle.Bold);
            _lblPercent.ForeColor = Color.FromArgb(11, 107, 79);
            _lblPercent.TextAlign = ContentAlignment.MiddleRight;
            _lblPercent.Location = new Point(actionPanel.Width - 52, 8);
            _lblPercent.Size = new Size(50, 19);
            _lblPercent.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _progressBar = new ModernProgressBar();
            _progressBar.Location = new Point(286, 31);
            _progressBar.Size = new Size(actionPanel.Width - 288, 12);
            _progressBar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            actionPanel.Controls.Add(_btnStart);
            actionPanel.Controls.Add(_btnCancel);
            actionPanel.Controls.Add(_lblStatus);
            actionPanel.Controls.Add(_lblPercent);
            actionPanel.Controls.Add(_progressBar);

            // --- Card 4: Live Activity Log ---
            RoundedCardPanel logCard = new RoundedCardPanel();
            logCard.Dock = DockStyle.Fill;
            logCard.Margin = new Padding(0);
            logCard.Padding = new Padding(14, 10, 14, 14);

            Panel logHeader = new Panel();
            logHeader.Dock = DockStyle.Top;
            logHeader.Height = 34;
            logHeader.BackColor = Color.White;

            Label lblLogTitle = new Label();
            lblLogTitle.Text = "İşlem Günlüğü";
            lblLogTitle.Font = Ui.F("Segoe UI", 9.6f, FontStyle.Bold);
            lblLogTitle.ForeColor = Color.FromArgb(15, 28, 24);
            lblLogTitle.AutoSize = true;
            lblLogTitle.Location = new Point(0, 5);

            _btnOpenLog = CreateSecondaryButton("Log Dosyasını Aç", 124, 26);
            _btnOpenLog.Dock = DockStyle.Right;
            _btnOpenLog.Enabled = false;

            Panel logBtnSpacer = new Panel();
            logBtnSpacer.Dock = DockStyle.Right;
            logBtnSpacer.Width = 8;

            _btnClearLog = CreateSecondaryButton("Temizle", 78, 26);
            _btnClearLog.Dock = DockStyle.Right;

            logHeader.Controls.Add(lblLogTitle);
            logHeader.Controls.Add(_btnClearLog);
            logHeader.Controls.Add(logBtnSpacer);
            logHeader.Controls.Add(_btnOpenLog);

            _rtbLog = new RichTextBox();
            _rtbLog.Dock = DockStyle.Fill;
            _rtbLog.ReadOnly = true;
            _rtbLog.BorderStyle = BorderStyle.None;
            _rtbLog.BackColor = Color.FromArgb(11, 25, 21);
            _rtbLog.ForeColor = Color.FromArgb(209, 221, 216);
            _rtbLog.Font = Ui.F("Consolas", 9.2f, FontStyle.Regular);
            _rtbLog.WordWrap = false;
            _rtbLog.ScrollBars = RichTextBoxScrollBars.Both;

            Panel logFrame = new Panel();
            logFrame.Dock = DockStyle.Fill;
            logFrame.Padding = new Padding(8);
            logFrame.BackColor = Color.FromArgb(11, 25, 21);
            logFrame.Controls.Add(_rtbLog);

            logCard.Controls.Add(logFrame);
            logCard.Controls.Add(logHeader);

            mainTable.Controls.Add(_folderCard, 0, 0);
            mainTable.Controls.Add(optionsCard, 0, 1);
            mainTable.Controls.Add(actionPanel, 0, 2);
            mainTable.Controls.Add(logCard, 0, 3);

            this.Controls.Add(mainTable);
            _preview = new PreviewPanel();
            _preview.Dock = DockStyle.Right;
            _preview.Visible = false;
            this.Controls.Add(_preview);
            this.Controls.Add(_codecBanner);
            this.Controls.Add(header);
        }

        private static OptionToggleRow CreateOptionRow(
            string title, string subtitle, string folderHint,
            int indentLeft, bool isPrimary, bool isDestructive, bool initialChecked)
        {
            OptionToggleRow row = new OptionToggleRow();
            row.TitleText = title;
            row.AccessibleName = title;
            row.SubtitleText = subtitle;
            row.FolderHint = folderHint;
            row.IndentLeft = indentLeft;
            row.IsPrimaryRow = isPrimary;
            row.IsDestructive = isDestructive;
            row.Checked = initialChecked;
            row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            return row;
        }

        private static ModernButton CreatePrimaryButton(string text, int w, int h, Color bg, Color hover)
        {
            ModernButton btn = new ModernButton();
            btn.Text = text;
            btn.Size = new Size(w, h);
            btn.NormalColor = bg;
            btn.HoverColor = hover;
            btn.PressedColor = ControlPaint.Dark(hover, 0.1f);
            btn.ForeColor = Color.White;
            return btn;
        }

        private static ModernButton CreateSecondaryButton(string text, int w, int h)
        {
            ModernButton btn = new ModernButton();
            btn.Text = text;
            btn.Size = new Size(w, h);
            btn.NormalColor = Color.FromArgb(248, 250, 249);
            btn.HoverColor = Color.FromArgb(234, 242, 238);
            btn.PressedColor = Color.FromArgb(220, 233, 227);
            btn.DisabledColor = Color.FromArgb(244, 247, 245);
            btn.BorderColor = Color.FromArgb(203, 216, 210);
            btn.ForeColor = Color.FromArgb(24, 42, 36);
            btn.DisabledTextColor = Color.FromArgb(160, 174, 169);
            btn.Font = Ui.F("Segoe UI", 8.8f, FontStyle.Regular);
            return btn;
        }

        private void WireEvents()
        {
            _optPreview.CheckedChanged += delegate
            {
                ApplyPreview(_optPreview.Checked);
                SaveSettings();
            };
            this.Shown += delegate
            {
                if (Settings.LoadPreview()) _optPreview.Checked = true;
                _txtFolder.SelectionStart = _txtFolder.TextLength;
                _txtFolder.SelectionLength = 0;
                _btnStart.Focus();
                CheckCodecsAsync();
                ScanFolderStatsAsync(_txtFolder.Text);
            };
            this.FormClosing += OnFormClosing;
            this.FormClosed += OnFormClosed;
            this.DragEnter += OnDragEnter;
            this.DragLeave += delegate { _folderCard.DragHighlight = false; };
            this.DragDrop += OnDragDrop;

            _txtFolder.TextChanged += delegate { ScanFolderStatsAsync(_txtFolder.Text); };
            _btnBrowse.Click += delegate { BrowseFolder(); };
            _btnOpenFolder.Click += delegate { OpenCurrentFolder(); };
            _btnInstallCodecs.Click += delegate { OpenCodecStorePages(); };
            _btnRecheckCodecs.Click += delegate { CheckCodecsAsync(); };

            _optConvert.CheckedChanged += delegate { UpdateSubOptionStates(); };
            _optDeleteHeic.CheckedChanged += delegate { UpdateSubOptionStates(); };

            _lnkSelectAll.Click += delegate
            {
                if (_isRunning) return;
                _optConvert.Checked = true;
                _optDeleteAae.Checked = true;
                _optExactDup.Checked = true;
                _optLivePhoto.Checked = true;
                _optOtherVideos.Checked = true;
                _optResDup.Checked = true;
            };

            _lnkSelectNone.Click += delegate
            {
                if (_isRunning) return;
                _optConvert.Checked = false;
                _optDeleteHeic.Checked = false;
                _optDeleteMov.Checked = false;
                _optDeleteAae.Checked = false;
                _optExactDup.Checked = false;
                _optLivePhoto.Checked = false;
                _optOtherVideos.Checked = false;
                _optResDup.Checked = false;
            };

            _btnStart.Click += delegate { StartOperations(); };
            _btnCancel.Click += delegate { CancelOperations(); };
            _btnClearLog.Click += delegate { _rtbLog.Clear(); };
            _btnOpenLog.Click += delegate
            {
                if (!string.IsNullOrEmpty(_lastLogFile) && File.Exists(_lastLogFile))
                {
                    try { Process.Start(_lastLogFile); } catch { }
                }
            };
        }

        private void SaveSettings()
        {
            Settings.Save(_exeDir, _txtFolder.Text.Trim(), _cmbQuality.SelectedIndex, _optPreview.Checked);
        }

        // Onizleme acilinca pencere saga dogru genisler, ekrana sigmiyorsa sola kayar.
        private void ApplyPreview(bool on)
        {
            if (on == _preview.Visible) return;
            _preview.Visible = on;
            if (this.WindowState != FormWindowState.Normal) return;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            this.Width = on
                ? Math.Min(wa.Width, this.Width + _preview.Width)
                : Math.Max(this.MinimumSize.Width, this.Width - _preview.Width);
            if (this.Right > wa.Right) this.Left = Math.Max(wa.Left, wa.Right - this.Width);
        }

        private void ScanFolderStatsAsync(string folderPath)
        {
            int gen = Interlocked.Increment(ref _scanGeneration);
            string dir = (folderPath ?? "").Trim();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                _lblFolderStats.ForeColor = Color.FromArgb(180, 83, 9);
                _lblFolderStats.Text = "Geçerli bir klasör yolu girin veya klasör seçin.";
                _preview.SetFiles(new List<string>());
                return;
            }

            _lblFolderStats.ForeColor = Color.FromArgb(100, 116, 110);
            _lblFolderStats.Text = "Klasör içeriği taranıyor...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                int heicCount = 0;
                List<string> heicFiles = new List<string>();
                int photoCount = 0;
                int videoCount = 0;
                int aaeCount = 0;

                try
                {
                    Stack<string> stack = new Stack<string>();
                    stack.Push(dir);
                    string[] skipFolders = new[]
                    {
                        "Ciftlenen_Resimler",
                        "LivePhoto_Videolari",
                        "Videolar",
                        "Dusuk_Cozunurluklu_Kopyalar",
                        "Silinecek_Dosyalar",
                        ".git"
                    };

                    while (stack.Count > 0)
                    {
                        if (gen != _scanGeneration) return;
                        string current = stack.Pop();

                        try
                        {
                            foreach (string file in Directory.EnumerateFiles(current))
                            {
                                if (gen != _scanGeneration) return;
                                string ext = Path.GetExtension(file).ToLowerInvariant();
                                if (ext == ".heic") { heicCount++; heicFiles.Add(file); }
                                else if (ext == ".jpg" || ext == ".jpeg" || ext == ".png") photoCount++;
                                else if (ext == ".aae") aaeCount++;
                                else if (ext == ".mov" || ext == ".mp4" || ext == ".avi" || ext == ".mkv" || ext == ".wmv" || ext == ".m4v" || ext == ".3gp") videoCount++;
                            }

                            foreach (string sub in Directory.EnumerateDirectories(current))
                            {
                                string name = Path.GetFileName(sub);
                                bool skip = false;
                                for (int i = 0; i < skipFolders.Length; i++)
                                {
                                    if (string.Equals(name, skipFolders[i], StringComparison.OrdinalIgnoreCase))
                                    {
                                        skip = true;
                                        break;
                                    }
                                }
                                if (!skip) stack.Push(sub);
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                if (gen != _scanGeneration) return;
                SafeInvoke(delegate
                {
                    if (gen != _scanGeneration) return;
                    _lblFolderStats.ForeColor = heicCount > 0
                        ? Color.FromArgb(11, 107, 79)
                        : Color.FromArgb(100, 116, 110);
                    _preview.SetFiles(heicFiles);
                    _lblFolderStats.Text = string.Format(
                        "Klasörde: {0} HEIC  ·  {1} fotoğraf  ·  {2} video  ·  {3} AAE",
                        heicCount, photoCount, videoCount, aaeCount);
                });
            });
        }

        private void UpdateSubOptionStates()
        {
            bool canDelHeic = !_isRunning && _optConvert.Checked;
            _optDeleteHeic.Enabled = canDelHeic;
            if (!_optConvert.Checked)
            {
                _optDeleteHeic.Checked = false;
            }

            bool canDelMov = canDelHeic && _optDeleteHeic.Checked;
            _optDeleteMov.Enabled = canDelMov;
            if (!_optDeleteHeic.Checked)
            {
                _optDeleteMov.Checked = false;
            }
        }

        private void BrowseFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Fotoğrafların bulunduğu klasörü seçin (alt klasörler de taranır):";
                if (Directory.Exists(_txtFolder.Text))
                {
                    dlg.SelectedPath = _txtFolder.Text;
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtFolder.Text = dlg.SelectedPath;
                }
            }
        }

        private void OpenCurrentFolder()
        {
            string dir = _txtFolder.Text.Trim();
            if (Directory.Exists(dir))
            {
                try { Process.Start("explorer.exe", QuoteArg(dir)); } catch { }
            }
            else
            {
                MessageBox.Show("Belirtilen klasör bulunamadı.", "Uyarı", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (!_isRunning && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                _folderCard.DragHighlight = true;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            _folderCard.DragHighlight = false;
            if (_isRunning) return;
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length > 0)
            {
                string p = paths[0];
                if (Directory.Exists(p))
                {
                    _txtFolder.Text = p;
                }
                else if (File.Exists(p))
                {
                    _txtFolder.Text = Path.GetDirectoryName(p);
                }
            }
        }

        private void CheckCodecsAsync()
        {
            if (string.IsNullOrEmpty(_tempDir)) return;
            string mainScript = Path.Combine(_tempDir, "HEIC_Donustur.ps1");
            if (!File.Exists(mainScript)) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool heifOk = true;
                bool hevcOk = true;
                if (Decoder.Dir != null) return; // gomulu cozucu calisiyor, eklenti gerekmez
                SafeInvoke(delegate
                {
                    _optPreview.Checked = false;
                    _optPreview.Enabled = false;
                });
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = _psExe,
                        Arguments = "-NoProfile -ExecutionPolicy Bypass -File " + QuoteArg(mainScript) + " -CheckCodecsOnly",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        StandardOutputEncoding = Encoding.UTF8
                    };
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null)
                        {
                            string output = p.StandardOutput.ReadToEnd();
                            p.WaitForExit(15000);
                            string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                            foreach (string line in lines)
                            {
                                if (line.StartsWith("CODECS|", StringComparison.Ordinal))
                                {
                                    string[] parts = line.Split('|');
                                    if (parts.Length >= 3)
                                    {
                                        heifOk = parts[1] == "1";
                                        hevcOk = parts[2] == "1";
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                SafeInvoke(delegate
                {
                    _heifMissing = !heifOk;
                    _hevcMissing = !hevcOk;
                    _codecBanner.Visible = (_heifMissing || _hevcMissing);
                    if (_heifMissing && _hevcMissing)
                    {
                        _lblCodecMsg.Text = "Eksik eklentiler: HEIF Image Extensions ve HEVC Video Extensions.";
                    }
                    else if (_heifMissing)
                    {
                        _lblCodecMsg.Text = "Eksik eklenti: HEIF Image Extensions (Microsoft Store'dan kurun).";
                    }
                    else if (_hevcMissing)
                    {
                        _lblCodecMsg.Text = "Eksik eklenti: HEVC Video Extensions (Microsoft Store'dan kurun).";
                    }
                });
            });
        }

        private void OpenCodecStorePages()
        {
            try
            {
                if (_heifMissing) Process.Start("ms-windows-store://pdp/?ProductId=9PMMSR1CGPWG");
                if (_hevcMissing) Process.Start("ms-windows-store://pdp/?ProductId=9N4WGH0Z6VHQ");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Microsoft Store açılamadı:\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StartOperations()
        {
            string workDir = _txtFolder.Text.Trim();
            if (string.IsNullOrEmpty(workDir) || !Directory.Exists(workDir))
            {
                MessageBox.Show("Lütfen geçerli bir hedef klasör seçin.", "Geçersiz Klasör", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Goreli yol: script bu klasorun icinde baslatildigi icin yol ikinci kez eklenirdi
            if (!Path.IsPathRooted(workDir)) workDir = Path.GetFullPath(workDir);

            bool anySelected = _optConvert.Checked || _optDeleteAae.Checked || _optExactDup.Checked ||
                               _optLivePhoto.Checked || _optOtherVideos.Checked || _optResDup.Checked;
            if (!anySelected)
            {
                MessageBox.Show("Lütfen en az bir işlem seçin.", "İşlem Seçilmedi", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string mainScript = Path.Combine(_tempDir, "HEIC_Donustur.ps1");
            StringBuilder args = new StringBuilder();
            args.Append("-NoProfile -ExecutionPolicy Bypass -File ");
            args.Append(QuoteArg(mainScript));
            args.Append(" -GuiMode -WorkDir ");
            args.Append(QuoteArg(workDir));
            args.Append(" -JpegQuality ").Append(new[] { 95, 90, 80 }[_cmbQuality.SelectedIndex]);
            _cancelFile = Path.Combine(_tempDir, "durdur_" + Guid.NewGuid().ToString("N"));
            args.Append(" -CancelFile ").Append(QuoteArg(_cancelFile));

            if (_optConvert.Checked) args.Append(" -DoConvert");
            if (_optConvert.Checked && _optDeleteHeic.Checked) args.Append(" -DeleteHeic");
            if (_optConvert.Checked && _optDeleteHeic.Checked && _optDeleteMov.Checked) args.Append(" -DeletePairedMov");
            if (_optDeleteAae.Checked) args.Append(" -DeleteAae");
            if (_optExactDup.Checked) args.Append(" -MoveExactDuplicates");
            if (_optLivePhoto.Checked) args.Append(" -MoveLivePhotoMov");
            if (_optOtherVideos.Checked) args.Append(" -MoveOtherVideos");
            if (_optResDup.Checked) args.Append(" -MoveResolutionDuplicates");

            SaveSettings();
            SetRunningState(true);
            _userCancelled = false;
            _lastLogFile = null;
            _btnOpenLog.Enabled = false;
            Launch(args.ToString(), workDir, true);
        }

        // preview: hicbir dosyaya dokunmadan sayim yapar, ardindan onay isteyip asil islemi baslatir.
        private void Launch(string argString, string workDir, bool preview)
        {
            _counts.Clear();
            _progressBar.Value = 0;
            _progressBar.Marquee = true;
            _lblPercent.Text = "";
            _lblStatus.Text = preview ? "Klasör inceleniyor, henüz hiçbir dosyaya dokunulmuyor..." : "Başlatılıyor...";
            if (!preview) AppendLog("", Color.FromArgb(209, 221, 216));
            string full = preview ? argString + " -PreviewOnly" : argString;
            ThreadPool.QueueUserWorkItem(delegate { RunPowerShellWorker(argString, full, workDir, preview); });
        }

        private long Count(string key)
        {
            long v;
            return _counts.TryGetValue(key, out v) ? v : 0;
        }

        private static void AddLine(List<string> lines, long n, string text)
        {
            if (n > 0) lines.Add("•  " + n.ToString("N0") + " " + text);
        }

        private bool ConfirmPreview()
        {
            List<string> lines = new List<string>();
            string bin = Count("recyclebin") == 1
                ? "Geri Dönüşüm Kutusu'na gönderilecek"
                : "\"Silinecek_Dosyalar\" klasörüne taşınacak (bu sürücüde Geri Dönüşüm Kutusu yok)";
            AddLine(lines, Count("convert"), "HEIC, JPEG'e dönüştürülecek");
            AddLine(lines, Count("existing"), "HEIC'in JPG'si zaten var, atlanacak");
            AddLine(lines, Count("delheic"), "HEIC'e kadar (yalnızca JPG'si doğrulananlar) " + bin);
            AddLine(lines, Count("delmov"), "Live Photo videosuna kadar " + bin);
            AddLine(lines, Count("delaae"), "AAE dosyası " + bin);
            AddLine(lines, Count("dupes"), "çiftlenen resim taşınacak");
            AddLine(lines, Count("live"), "Live Photo videosu taşınacak");
            AddLine(lines, Count("videos"), "diğer video taşınacak");
            AddLine(lines, Count("rescandidates"), "fotoğraf, farklı çözünürlükteki kopyalar için karşılaştırılacak");

            bool work = Count("convert") + Count("delheic") + Count("delmov") + Count("delaae") + Count("dupes") +
                        Count("live") + Count("videos") + Count("rescandidates") > 0;
            if (!work)
            {
                lines.Insert(0, "Bu klasörde seçtiğiniz işlemler için yapılacak bir şey yok.\n");
                MessageBox.Show(this, string.Join("\n", lines.ToArray()), "Yapılacak İş Yok", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            string msg = _txtFolder.Text.Trim() + "\n\n" + string.Join("\n", lines.ToArray()) + "\n\nBaşlansın mı?";
            return MessageBox.Show(this, msg, "Yapılacaklar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        private void ShowSummary(bool stopped)
        {
            List<string> lines = new List<string>();
            AddLine(lines, Count("convert"), "HEIC dönüştürüldü");
            AddLine(lines, Count("failed"), "HEIC dönüştürülemedi (ayrıntı günlükte)");
            AddLine(lines, Count("kept"), "HEIC korundu, çünkü JPG'si doğrulanamadı (ayrıntı günlükte)");
            AddLine(lines, Count("delheic") + Count("delmov") + Count("delaae"), "dosya silindi");
            AddLine(lines, Count("delfailed"), "dosya silinemedi");
            AddLine(lines, Count("dupes"), "çiftlenen resim taşındı");
            AddLine(lines, Count("live"), "Live Photo videosu taşındı");
            AddLine(lines, Count("videos"), "diğer video taşındı");
            AddLine(lines, Count("resdup"), "düşük çözünürlüklü kopya taşındı");
            if (lines.Count == 0) lines.Add("Hiçbir dosya değişmedi.");
            if (Count("binbytes") > 0)
            {
                string size = (Count("binbytes") / 1048576.0).ToString("N1") + " MB";
                lines.Add(Count("recyclebin") == 1
                    ? "\nGeri Dönüşüm Kutusu'nu boşaltınca " + size + " yer açılır."
                    : "\n\"Silinecek_Dosyalar\" klasörünü silince " + size + " yer açılır.");
            }
            bool problem = stopped || Count("failed") + Count("delfailed") > 0;
            MessageBox.Show(this, string.Join("\n", lines.ToArray()), stopped ? "Durduruldu" : "Tamamlandı",
                MessageBoxButtons.OK, problem ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private void RunPowerShellWorker(string baseArgs, string arguments, string workDir, bool preview)
        {
            int exitCode = -1;
            string decoderDir = Decoder.Dir;
            if (decoderDir != null) arguments += " -DecoderDir " + QuoteArg(decoderDir);
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = _psExe,
                    Arguments = arguments,
                    WorkingDirectory = workDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (Process proc = new Process())
                {
                    proc.StartInfo = psi;
                    proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) HandleWorkerLine(e.Data, preview);
                    };
                    proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data))
                        {
                            SafeInvoke(delegate { AppendLog("HATA: " + e.Data, Color.FromArgb(248, 113, 113)); });
                        }
                    };

                    _runningProcess = proc;
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    proc.WaitForExit();
                    exitCode = proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                if (!_userCancelled)
                {
                    SafeInvoke(delegate { AppendLog("HATA: " + ex.Message, Color.FromArgb(248, 113, 113)); });
                }
            }
            finally
            {
                _runningProcess = null;
                SafeInvoke(delegate
                {
                    _progressBar.Marquee = false;
                    if (preview && !_userCancelled && exitCode == 0)
                    {
                        _lblStatus.Text = "Onayınız bekleniyor...";
                        if (ConfirmPreview())
                        {
                            Launch(baseArgs, workDir, false);
                            return;
                        }
                        _progressBar.Value = 0;
                        _lblPercent.Text = "";
                        _lblStatus.Text = "Başlatmaya hazır";
                        SetRunningState(false);
                        return;
                    }
                    if (_userCancelled)
                    {
                        _progressBar.Value = 0;
                        _lblPercent.Text = "";
                        _lblStatus.Text = "İşlem durduruldu.";
                        if (exitCode != 3) AppendLog("İşlem durduruldu.", Color.FromArgb(250, 204, 21));
                    }
                    else if (exitCode == 0)
                    {
                        _progressBar.Value = 100;
                        _lblPercent.Text = "100%";
                        _lblStatus.Text = "Tüm işlemler tamamlandı.";
                    }
                    else
                    {
                        _lblStatus.Text = "Hata ile sonlandı (kod: " + exitCode + ").";
                    }

                    if (!string.IsNullOrEmpty(_lastLogFile) && File.Exists(_lastLogFile))
                    {
                        _btnOpenLog.Enabled = true;
                    }
                    SetRunningState(false);
                    ScanFolderStatsAsync(_txtFolder.Text);
                    if (!preview && _counts.Count > 0) ShowSummary(_userCancelled);
                });
            }
        }

        private void HandleWorkerLine(string line, bool preview)
        {
            if (line.StartsWith("COUNT|", StringComparison.Ordinal))
            {
                string[] kv = line.Split('|');
                long value;
                if (kv.Length == 3 && long.TryParse(kv[2], out value))
                {
                    SafeInvoke(delegate { _counts[kv[1]] = value; });
                }
                return;
            }
            // Onizlemenin gunlugu gosterilmez ("tasindi" gibi satirlar yaniltici olur); hatalar haric.
            if (preview && line.StartsWith("LOG|", StringComparison.Ordinal) && !line.StartsWith("LOG|Red|", StringComparison.Ordinal))
            {
                return;
            }
            if (line.StartsWith("LOG|", StringComparison.Ordinal))
            {
                int secondPipe = line.IndexOf('|', 4);
                if (secondPipe > 4)
                {
                    string colorName = line.Substring(4, secondPipe - 4);
                    string msg = line.Substring(secondPipe + 1);
                    Color c = MapConsoleColor(colorName);
                    SafeInvoke(delegate { AppendLog(msg, c); });
                    return;
                }
            }
            else if (line.StartsWith("PROGRESS|", StringComparison.Ordinal))
            {
                string[] parts = line.Split(new[] { '|' }, 4);
                if (parts.Length >= 4)
                {
                    int cur, total;
                    if (int.TryParse(parts[1], out cur) && int.TryParse(parts[2], out total))
                    {
                        string status = parts[3];
                        SafeInvoke(delegate
                        {
                            if (total > 0)
                            {
                                _progressBar.Marquee = false;
                                int pct = (int)Math.Round((cur * 100.0) / total);
                                if (pct < 0) pct = 0;
                                if (pct > 100) pct = 100;
                                _progressBar.Value = pct;
                                _lblPercent.Text = pct + "%";
                            }
                            _lblStatus.Text = status;
                        });
                        return;
                    }
                }
            }
            else if (line.StartsWith("LOGFILE|", StringComparison.Ordinal))
            {
                string path = line.Substring(8).Trim();
                SafeInvoke(delegate
                {
                    _lastLogFile = path;
                    _btnOpenLog.Enabled = File.Exists(path);
                    AppendLog("İşlem özeti kaydedildi: " + path, Color.FromArgb(56, 189, 248));
                });
                return;
            }

            SafeInvoke(delegate { AppendLog(line, Color.FromArgb(209, 221, 216)); });
        }

        private static Color MapConsoleColor(string name)
        {
            if (string.Equals(name, "Green", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(74, 222, 128);
            if (string.Equals(name, "Red", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(248, 113, 113);
            if (string.Equals(name, "Yellow", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(250, 204, 21);
            if (string.Equals(name, "DarkYellow", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(251, 146, 60);
            if (string.Equals(name, "Cyan", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(94, 234, 212);
            if (string.Equals(name, "DarkGray", StringComparison.OrdinalIgnoreCase)) return Color.FromArgb(148, 163, 158);
            return Color.FromArgb(209, 221, 216);
        }

        private void AppendLog(string text, Color color)
        {
            if (_rtbLog.IsDisposed) return;
            _rtbLog.SelectionStart = _rtbLog.TextLength;
            _rtbLog.SelectionLength = 0;
            _rtbLog.SelectionColor = color;
            _rtbLog.AppendText(text + Environment.NewLine);
            _rtbLog.SelectionColor = _rtbLog.ForeColor;
            _rtbLog.ScrollToCaret();
        }

        private void CancelOperations()
        {
            if (!_isRunning) return;
            _userCancelled = true;
            _btnCancel.Enabled = false;
            _lblStatus.Text = "Eldeki dosya bitirilip durduruluyor...";
            try { File.WriteAllText(_cancelFile, ""); }
            catch { KillWorker(); return; }

            // Duzgun durmazsa (or. takilan bir dosya) zorla kapat. Donusturme gecici ada yazdigi
            // icin bu durumda da bozuk JPG kalmaz.
            Process p = _runningProcess;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(30000);
                if (p != null && p == _runningProcess) KillWorker();
            });
        }

        private void KillWorker()
        {
            try
            {
                Process p = _runningProcess;
                if (p != null && !p.HasExited)
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            catch { }
        }

        private void SetRunningState(bool running)
        {
            _isRunning = running;
            _preview.Paused = running;
            _btnStart.Enabled = !running;
            _btnCancel.Enabled = running;
            _txtFolder.Enabled = !running;
            _btnBrowse.Enabled = !running;
            _optConvert.Enabled = !running;
            _cmbQuality.Enabled = !running;
            _optDeleteAae.Enabled = !running;
            _optExactDup.Enabled = !running;
            _optLivePhoto.Enabled = !running;
            _optOtherVideos.Enabled = !running;
            _optResDup.Enabled = !running;
            _lnkSelectAll.Enabled = !running;
            _lnkSelectNone.Enabled = !running;
            UpdateSubOptionStates();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isRunning)
            {
                DialogResult dr = MessageBox.Show(
                    "İşlem şu anda devam ediyor. İptal edip çıkmak istiyor musunuz?",
                    "İşlem Devam Ediyor",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _userCancelled = true;
                KillWorker();
            }
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            try
            {
                if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, true);
                }
            }
            catch { }
        }

        private void SafeInvoke(MethodInvoker action)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                if (this.InvokeRequired) this.BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private static string QuoteArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            int backslashes = 0;
            for (int i = arg.Length - 1; i >= 0 && arg[i] == '\\'; i--)
            {
                backslashes++;
            }
            return "\"" + arg.Replace("\"", "\\\"") + new string('\\', backslashes) + "\"";
        }
    }
}
