using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HeicDonustur
{
    // Gomulu HEIC cozucu (Magick.NET / ImageMagick). DLL'ler EXE'nin icinden ilk calistirmada
    // %LOCALAPPDATA%\HEIC_Donustur altina cikarilir, sonraki calistirmalarda oradan kullanilir.
    // Calismadigi yerde (32 bit Windows gibi) Dir null kalir ve program Windows eklentilerine doner.
    internal static class Decoder
    {
        private static readonly object Gate = new object();
        private static bool _tried;
        private static string _dir;

        private static string Root
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "HEIC_Donustur", "cozucu");
            }
        }

        // Klasor adi icerige baglidir: Windows eski surumun DLL'ini kullaniyorken bile (kilitli dosya)
        // yeni surum sorunsuz cikarilabilir.
        public static readonly string Folder = Path.Combine(Root, ManifestId());

        private static string ReadManifest()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("cozucu.txt"))
            using (StreamReader r = new StreamReader(s, Encoding.UTF8))
            {
                return r.ReadToEnd();
            }
        }

        private static string ManifestId()
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(ReadManifest()));
                return BitConverter.ToString(h, 0, 6).Replace("-", "").ToLowerInvariant();
            }
        }

        private static void RemoveOldVersions()
        {
            foreach (string d in Directory.GetDirectories(Root))
            {
                if (string.Equals(d, Folder, StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(d, true); } catch { } // kullanimdaysa sonraki acilista silinir
            }
        }

        // Ilk cagri dosyalari cikarip dogrular (yavas olabilir); arayuz is parcaciginda cagirmayin.
        public static string Dir
        {
            get
            {
                lock (Gate)
                {
                    if (!_tried)
                    {
                        _tried = true;
                        try
                        {
                            if (Environment.Is64BitProcess)
                            {
                                Extract();
                                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                                SelfTest();
                                _dir = Folder;
                                try { ExplorerThumbnails.Refresh(); RemoveOldVersions(); } catch { }
                            }
                        }
                        catch { _dir = null; }
                    }
                    return _dir;
                }
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name;
            if (name != "Magick.NET.Core" && name != "Magick.NET-Q8-x64") return null;
            return Assembly.LoadFrom(Path.Combine(Folder, name + ".dll"));
        }

        // cozucu.txt: her satirda "dosya|sha256". Uymayan veya eksik dosya yeniden cikarilir.
        private static void Extract()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string manifest = ReadManifest();
            Directory.CreateDirectory(Folder);
            foreach (string line in manifest.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = line.Split('|');
                string dest = Path.Combine(Folder, kv[0]);
                if (File.Exists(dest) && HashOf(dest) == kv[1]) continue;

                string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (Stream s = asm.GetManifestResourceStream(kv[0] + ".gz"))
                using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
                using (FileStream fs = File.Create(tmp))
                {
                    gz.CopyTo(fs);
                }
                if (HashOf(tmp) != kv[1])
                {
                    File.Delete(tmp);
                    throw new InvalidDataException(kv[0]);
                }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
            }
        }

        private static string HashOf(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
            }
        }

        // Magick turleri yalnizca Resolve kaydedildikten sonra yuklenebilsin diye ayri metotlarda.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SelfTest()
        {
            // 1x1 siyah PGM: yerel DLL'in gercekten yuklendigini gosterir
            byte[] pgm = { (byte)'P', (byte)'5', 10, (byte)'1', 32, (byte)'1', 10, (byte)'2', (byte)'5', (byte)'5', 10, 0 };
            using (ImageMagick.MagickImage img = new ImageMagick.MagickImage(pgm))
            {
                if (img.Width != 1) throw new InvalidOperationException();
            }
        }

        public static HeicPicture Load(string path, int maxWidth, int maxHeight)
        {
            if (Dir == null) return null;
            return LoadCore(path, maxWidth, maxHeight);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static HeicPicture LoadCore(string path, int maxWidth, int maxHeight)
        {
            // Dosya adi yerine icerik verilir: ImageMagick addaki [ ] ve % karakterlerini yorumlar.
            // Paylasim acik tutulur ki onizleme, ayni anda silme/tasima yapilmasini engellemesin.
            byte[] data;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (MemoryStream ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                data = ms.ToArray();
            }

            return HeicReader.Read(data, maxWidth, maxHeight);
        }
    }

    // Dosya Gezgini'nde HEIC kucuk resimleri: KucukResim.dll yalnizca bu kullanici icin (HKCU)
    // kaydedilir, yonetici izni gerekmez. Kapatilinca kayitlar kaldirilir.
    internal static class ExplorerThumbnails
    {
        private const string Clsid = "{7B0E6A52-3C1D-4F0B-9E57-5C2A6D1F8E34}"; // KucukResim.cs ile ayni
        private const string ClsidKey = @"Software\Classes\CLSID\" + Clsid;
        private const string HandlerKey = @"Software\Classes\{0}\ShellEx\{{e357fccd-a995-4576-b01f-234630154e96}}";
        private const string PreviousName = "Onceki";

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);

        private static string CodeBase
        {
            get { return new Uri(Path.Combine(Decoder.Folder, "KucukResim.dll")).AbsoluteUri; }
        }

        public static bool Enabled
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(string.Format(HandlerKey, ".heic")))
                {
                    return k != null && string.Equals(k.GetValue(null) as string, Clsid, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        // Yeni surumde DLL'in yeri degistiyse kaydi tazeler.
        public static void Refresh()
        {
            if (!Enabled) return;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClsidKey + @"\InprocServer32"))
            {
                if (k != null && (k.GetValue("CodeBase") as string) == CodeBase) return;
            }
            Enable(".heic");
        }

        public static void Enable(string ext)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ClsidKey))
            {
                k.SetValue(null, "HEIC Donusturucu kucuk resim");
                using (RegistryKey s = k.CreateSubKey("InprocServer32"))
                {
                    s.SetValue(null, "mscoree.dll");
                    s.SetValue("ThreadingModel", "Both");
                    s.SetValue("Class", "HeicDonustur.KucukResim");
                    s.SetValue("Assembly", "KucukResim, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null");
                    s.SetValue("RuntimeVersion", "v4.0.30319");
                    s.SetValue("CodeBase", CodeBase);
                }
                using (RegistryKey h = Registry.CurrentUser.CreateSubKey(string.Format(HandlerKey, ext)))
                {
                    // Baska bir programin kaydi varsa kapatirken geri koymak icin sakla
                    string old = h.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(old) && !string.Equals(old, Clsid, StringComparison.OrdinalIgnoreCase)) k.SetValue(PreviousName, old);
                    h.SetValue(null, Clsid);
                }
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
        }

        public static void Disable(string ext)
        {
            string previous = null;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClsidKey))
            {
                if (k != null) previous = k.GetValue(PreviousName) as string;
            }
            string handler = string.Format(HandlerKey, ext);
            bool ours = false;
            using (RegistryKey h = Registry.CurrentUser.OpenSubKey(handler, true))
            {
                if (h != null && string.Equals(h.GetValue(null) as string, Clsid, StringComparison.OrdinalIgnoreCase))
                {
                    ours = true;
                    if (!string.IsNullOrEmpty(previous)) h.SetValue(null, previous);
                }
            }
            if (ours && string.IsNullOrEmpty(previous)) Registry.CurrentUser.DeleteSubKeyTree(handler, false);
            Registry.CurrentUser.DeleteSubKeyTree(ClsidKey, false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }

    // Sag taraftaki kucuk resim listesi. Yalnizca ekranda gorunen fotograflar cozulur.
    internal sealed class PreviewPanel : Panel
    {
        private const int CacheLimit = 300;
        private const int QueueLimit = 40;

        private sealed class ThumbList : ListView
        {
            [DllImport("user32.dll")]
            private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

            public ThumbList() { this.DoubleBuffered = true; }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                int cx = Ui.P(144), cy = Ui.P(156);
                SendMessage(this.Handle, 0x1035, IntPtr.Zero, (IntPtr)((cy << 16) | cx)); // LVM_SETICONSPACING
            }
        }

        private readonly ThumbList _list = new ThumbList();
        private readonly Label _title = new Label();
        private readonly Label _empty = new Label();
        private readonly Font _nameFont = Ui.F("Segoe UI", 8.2f);
        private readonly object _gate = new object();
        private readonly LinkedList<string> _queue = new LinkedList<string>();
        private readonly HashSet<string> _pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Bitmap> _cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _cacheOrder = new LinkedList<string>();
        private List<string> _files = new List<string>();
        private bool _started;
        private bool _stopped;
        private bool _paused;

        public PreviewPanel()
        {
            this.BackColor = Color.White;
            this.Width = 340;
            this.Padding = new Padding(12, 14, 6, 10);

            _title.Dock = DockStyle.Top;
            _title.Height = 40;
            _title.Font = Ui.F("Segoe UI", 9.6f, FontStyle.Bold);
            _title.ForeColor = Color.FromArgb(15, 28, 24);

            ImageList il = new ImageList();
            il.ImageSize = new Size(Math.Min(256, Ui.P(128)), Math.Min(256, Ui.P(128)));
            _list.Dock = DockStyle.Fill;
            _list.BorderStyle = BorderStyle.None;
            _list.View = View.LargeIcon;
            _list.LargeImageList = il;
            _list.VirtualMode = true;
            _list.OwnerDraw = true;
            _list.MultiSelect = false;
            _list.HotTracking = false;
            _list.AccessibleName = "HEIC önizleme listesi";
            _list.RetrieveVirtualItem += delegate(object s, RetrieveVirtualItemEventArgs e)
            {
                e.Item = new ListViewItem(e.ItemIndex < _files.Count ? Path.GetFileName(_files[e.ItemIndex]) : "");
            };
            _list.DrawItem += DrawThumb;
            _list.MouseClick += delegate(object s, MouseEventArgs e)
            {
                ListViewItem it = _list.GetItemAt(e.X, e.Y);
                if (e.Button == MouseButtons.Left && it != null) OpenViewer(it.Index);
            };
            _list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && _list.SelectedIndices.Count > 0) OpenViewer(_list.SelectedIndices[0]);
            };

            _empty.Dock = DockStyle.Fill;
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.ForeColor = Color.FromArgb(100, 116, 110);
            _empty.Text = "Bu klasörde HEIC fotoğraf yok.";

            OptionToggleRow explorer = new OptionToggleRow();
            explorer.TitleText = "Windows klasörlerinde de göster";
            explorer.AccessibleName = explorer.TitleText;
            explorer.Dock = DockStyle.Bottom;
            explorer.Height = 34;
            try { explorer.Checked = ExplorerThumbnails.Enabled; } catch { }
            bool reverting = false;
            explorer.CheckedChanged += delegate
            {
                if (reverting) return;
                try
                {
                    if (explorer.Checked) ExplorerThumbnails.Enable(".heic");
                    else ExplorerThumbnails.Disable(".heic");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this.FindForm(), "Ayar değiştirilemedi:\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    reverting = true;
                    explorer.Checked = !explorer.Checked;
                    reverting = false;
                }
            };

            this.Controls.Add(_list);
            this.Controls.Add(_empty);
            this.Controls.Add(explorer);
            this.Controls.Add(_title);
            SetFiles(new List<string>());
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Color.FromArgb(220, 229, 224))) e.Graphics.DrawLine(p, 0, 0, 0, this.Height);
        }

        public void SetFiles(List<string> files)
        {
            files.Sort(StringComparer.OrdinalIgnoreCase);
            _files = files;
            lock (_gate) { _queue.Clear(); _pending.Clear(); }
            _title.Text = files.Count == 0
                ? "HEIC Önizleme"
                : "HEIC Önizleme (" + files.Count.ToString("N0") + ")\nBüyütmek için tıklayın";
            _list.VirtualListSize = files.Count;
            _list.Visible = files.Count > 0;
            _empty.Visible = files.Count == 0;
            _list.Invalidate();
        }

        // Donusturme calisirken islemciyi mesgul etmemek icin durdurulur.
        public bool Paused
        {
            set
            {
                lock (_gate) { _paused = value; Monitor.PulseAll(_gate); }
                if (!value) _list.Invalidate();
            }
        }

        private void OpenViewer(int index)
        {
            using (ViewerForm v = new ViewerForm(new List<string>(_files), index)) v.ShowDialog(this.FindForm());
        }

        private void DrawThumb(object sender, DrawListViewItemEventArgs e)
        {
            if (e.ItemIndex < 0 || e.ItemIndex >= _files.Count) return;
            string path = _files[e.ItemIndex];
            Graphics g = e.Graphics;
            Rectangle b = e.Bounds;
            int nameH = Ui.P(20);
            Rectangle box = new Rectangle(b.X + Ui.P(3), b.Y + Ui.P(2), b.Width - Ui.P(6), b.Height - nameH - Ui.P(4));

            using (SolidBrush bg = new SolidBrush(e.Item.Selected ? Color.FromArgb(209, 236, 225) : Color.FromArgb(243, 247, 245)))
            {
                g.FillRectangle(bg, box);
            }

            Bitmap bmp = null;
            bool known;
            lock (_gate) { known = _cache.TryGetValue(path, out bmp); }
            if (bmp != null)
            {
                double r = Math.Min(1.0, Math.Min((box.Width - 4) / (double)bmp.Width, (box.Height - 4) / (double)bmp.Height));
                int w = (int)(bmp.Width * r), h = (int)(bmp.Height * r);
                g.DrawImage(bmp, box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
            }
            else
            {
                TextRenderer.DrawText(g, known ? "Açılamadı" : "Yükleniyor...", _nameFont, box, Color.FromArgb(120, 136, 130),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (!known) Request(path);
            }

            TextRenderer.DrawText(g, Path.GetFileName(path), _nameFont,
                new Rectangle(b.X, b.Bottom - nameH, b.Width, nameH), Color.FromArgb(51, 65, 60),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void Request(string path)
        {
            lock (_gate)
            {
                if (!_pending.Add(path)) return;
                _queue.AddLast(path);
                // Hizli kaydirmada gecilen fotograflar birikmesin; tekrar gorununce yeniden istenir
                while (_queue.Count > QueueLimit)
                {
                    _pending.Remove(_queue.First.Value);
                    _queue.RemoveFirst();
                }
                if (!_started)
                {
                    _started = true;
                    for (int i = 0; i < 2; i++)
                    {
                        Thread t = new Thread(Work);
                        t.IsBackground = true;
                        t.Priority = ThreadPriority.BelowNormal;
                        t.Start();
                    }
                }
                Monitor.PulseAll(_gate);
            }
        }

        private void Work()
        {
            while (true)
            {
                string path;
                lock (_gate)
                {
                    while (!_stopped && (_paused || _queue.Count == 0)) Monitor.Wait(_gate);
                    if (_stopped) return;
                    path = _queue.Last.Value; // en son gorunen once
                    _queue.RemoveLast();
                }

                Bitmap bmp = null;
                try
                {
                    HeicPicture p = Decoder.Load(path, Ui.P(132), Ui.P(132));
                    if (p != null) bmp = p.Image;
                }
                catch { }

                lock (_gate)
                {
                    _pending.Remove(path);
                    if (!_cache.ContainsKey(path)) _cacheOrder.AddLast(path);
                    _cache[path] = bmp;
                    while (_cacheOrder.Count > CacheLimit)
                    {
                        // Dispose edilmez: arayuz o sirada ciziyor olabilir, cop toplayici halleder
                        _cache.Remove(_cacheOrder.First.Value);
                        _cacheOrder.RemoveFirst();
                    }
                }
                try { this.BeginInvoke((MethodInvoker)delegate { _list.Invalidate(); }); }
                catch { return; }
            }
        }

        protected override void Dispose(bool disposing)
        {
            lock (_gate) { _stopped = true; Monitor.PulseAll(_gate); }
            base.Dispose(disposing);
        }
    }

    // Fotografi buyuk gosterir: ok tuslari / yan dugmelerle gezinme, Esc ile kapatma.
    internal sealed class ViewerForm : Form
    {
        private readonly List<string> _files;
        private readonly PictureBox _pic = new PictureBox();
        private readonly Label _info = new Label();
        private int _index;
        private int _gen;

        public ViewerForm(List<string> files, int index)
        {
            _files = files;
            _index = index;
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            this.StartPosition = FormStartPosition.CenterParent;
            this.Size = new Size((int)(wa.Width * 0.7), (int)(wa.Height * 0.85));
            this.MinimumSize = new Size(Ui.P(420), Ui.P(360));
            this.BackColor = Color.FromArgb(11, 25, 21);
            this.ShowInTaskbar = false;
            this.MinimizeBox = false;
            this.KeyPreview = true;

            _pic.Dock = DockStyle.Fill;
            _pic.SizeMode = PictureBoxSizeMode.Zoom;

            _info.Dock = DockStyle.Bottom;
            _info.Height = Ui.P(34);
            _info.TextAlign = ContentAlignment.MiddleCenter;
            _info.ForeColor = Color.FromArgb(209, 221, 216);
            _info.Font = Ui.F("Segoe UI", 9f);

            this.Controls.Add(_pic);
            this.Controls.Add(NavButton("‹", "Önceki fotoğraf", DockStyle.Left, -1));
            this.Controls.Add(NavButton("›", "Sonraki fotoğraf", DockStyle.Right, 1));
            this.Controls.Add(_info);
            this.Shown += delegate { ShowCurrent(); };
        }

        private ModernButton NavButton(string text, string name, DockStyle dock, int step)
        {
            ModernButton b = new ModernButton();
            b.Text = text;
            b.AccessibleName = name;
            b.Font = Ui.F("Segoe UI", 18f);
            b.Width = Ui.P(48);
            b.Dock = dock;
            b.TabStop = false;
            b.NormalColor = Color.FromArgb(11, 25, 21);
            b.HoverColor = Color.FromArgb(24, 56, 46);
            b.PressedColor = Color.FromArgb(11, 93, 69);
            b.Click += delegate { Step(step); };
            return b;
        }

        private void Step(int step)
        {
            int next = _index + step;
            if (next < 0 || next >= _files.Count) return;
            _index = next;
            ShowCurrent();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { this.Close(); return true; }
            if (keyData == Keys.Left) { Step(-1); return true; }
            if (keyData == Keys.Right) { Step(1); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ShowCurrent()
        {
            int gen = ++_gen;
            string path = _files[_index];
            string pos = (_index + 1) + " / " + _files.Count;
            this.Text = Path.GetFileName(path) + "  (" + pos + ")";
            _info.Text = "Yükleniyor...";
            Size max = Screen.FromControl(this).Bounds.Size;
            ThreadPool.QueueUserWorkItem(delegate
            {
                HeicPicture p = null;
                try { if (gen == _gen) p = Decoder.Load(path, max.Width, max.Height); }
                catch { }
                try
                {
                    this.BeginInvoke((MethodInvoker)delegate
                    {
                        if (gen != _gen) { if (p != null) p.Image.Dispose(); return; }
                        Image old = _pic.Image;
                        _pic.Image = p != null ? p.Image : null;
                        if (old != null) old.Dispose();
                        _info.Text = p == null
                            ? "Bu fotoğraf açılamadı."
                            : Path.GetFileName(path) + "   ·   " + p.Width + " × " + p.Height + (p.Date != null ? "   ·   " + p.Date : "");
                    });
                }
                catch { if (p != null) p.Image.Dispose(); }
            });
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _gen++;
            if (_pic.Image != null) { _pic.Image.Dispose(); _pic.Image = null; }
            base.OnFormClosed(e);
        }
    }
}
