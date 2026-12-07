using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace APlagueTaleArabicInstaller
{
    internal sealed class DpiControlSnapshot
    {
        public Control Control;
        public Rectangle BaseBounds;
        public Padding BasePadding;
        public string FontFamily;
        public float BaseFontSize;
        public FontStyle FontStyle;
        public int BaseCornerRadius;
        public bool IsDockedFill;
    }

    internal sealed class DpiScaler
    {
        private const int WM_DPICHANGED = 0x02E0;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private readonly Form _form;
        private readonly Size _baseClientSize;
        private readonly List<DpiControlSnapshot> _snapshots = new List<DpiControlSnapshot>();
        private float _currentScale = 0.0f;

        private DpiScaler(Form form, Size baseClientSize)
        {
            _form = form;
            _baseClientSize = baseClientSize;
            CaptureTree(form);
        }

        private void CaptureTree(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                var rb = c as RoundedButton;
                _snapshots.Add(new DpiControlSnapshot
                {
                    Control = c,
                    BaseBounds = c.Bounds,
                    BasePadding = c.Padding,
                    FontFamily = c.Font.FontFamily.Name,
                    BaseFontSize = c.Font.Size,
                    FontStyle = c.Font.Style,
                    BaseCornerRadius = rb != null ? rb.CornerRadius : 0,
                    IsDockedFill = c.Dock == DockStyle.Fill
                });
                if (c.Controls.Count > 0)
                    CaptureTree(c);
            }
        }

        public static DpiScaler Attach(Form form, Size baseClientSize)
        {
            return new DpiScaler(form, baseClientSize);
        }

        public void ApplyInitialDpi()
        {
            float scale = 1.0f;
            try
            {
                if (_form.IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(_form.Handle);
                    if (dpi >= 96) scale = dpi / 96.0f;
                }
            }
            catch { }
            ApplyScale(scale);
        }

        public bool HandleWndProc(ref Message m)
        {
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                if (newDpi >= 72)
                {
                    var suggested = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    _form.Location = new Point(suggested.Left, suggested.Top);
                    ApplyScale(newDpi / 96.0f);
                }
                m.Result = IntPtr.Zero;
                return true;
            }
            return false;
        }

        public void ApplyScale(float scale)
        {
            if (Math.Abs(scale - _currentScale) < 0.005f)
                return;

            _currentScale = scale;
            _form.SuspendLayout();
            try
            {
                _form.Font = new Font("Segoe UI", 10F * scale, FontStyle.Regular);

                foreach (var s in _snapshots)
                {
                    var c = s.Control;
                    if (!s.IsDockedFill)
                    {
                        c.Bounds = new Rectangle(
                            (int)Math.Round(s.BaseBounds.X * scale),
                            (int)Math.Round(s.BaseBounds.Y * scale),
                            (int)Math.Round(s.BaseBounds.Width * scale),
                            (int)Math.Round(s.BaseBounds.Height * scale));
                    }
                    c.Padding = new Padding(
                        (int)Math.Round(s.BasePadding.Left * scale),
                        (int)Math.Round(s.BasePadding.Top * scale),
                        (int)Math.Round(s.BasePadding.Right * scale),
                        (int)Math.Round(s.BasePadding.Bottom * scale));
                    c.Font = new Font(s.FontFamily, s.BaseFontSize * scale, s.FontStyle);
                    var rb = c as RoundedButton;
                    if (rb != null)
                    {
                        rb.CornerRadius = Math.Max(2, (int)Math.Round(s.BaseCornerRadius * scale));
                    }
                    var dp = c as DarkProgressBar;
                    if (dp != null)
                    {
                        dp.DpiScale = scale;
                    }
                }
            }
            finally
            {
                _form.ResumeLayout(true);
            }

            // Enforce exact scaled ClientSize after layout so non-client DPI border changes never shift it
            var targetClient = new Size(
                (int)Math.Round(_baseClientSize.Width * scale),
                (int)Math.Round(_baseClientSize.Height * scale));
            if (_form.ClientSize != targetClient)
                _form.ClientSize = targetClient;
            _form.Invalidate(true);
        }
    }
    internal class RoundedButton : Button
    {
        public int CornerRadius { get; set; }
        public Color BorderColor { get; set; }

        public RoundedButton()
        {
            CornerRadius = 8;
            BorderColor = Color.Transparent;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (var path = CreateRoundedPath(new Rectangle(0, 0, Width, Height), CornerRadius))
            {
                Region = new Region(path);
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            base.OnPaint(pevent);
            if (BorderColor != Color.Transparent)
            {
                pevent.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = CreateRoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), CornerRadius))
                using (var pen = new Pen(BorderColor, 1.5F))
                {
                    pevent.Graphics.DrawPath(pen, path);
                }
            }
        }

        internal static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class DarkProgressBar : Control
    {
        private int _value;
        public float DpiScale { get; set; }
        public int Value
        {
            get { return _value; }
            set
            {
                _value = Math.Max(0, Math.Min(100, value));
                Invalidate();
            }
        }

        public DarkProgressBar()
        {
            DpiScale = 1.0f;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            int rad = Math.Max(3, (int)Math.Round(6 * DpiScale));

            using (var trackPath = RoundedButton.CreateRoundedPath(rect, rad))
            using (var trackBrush = new SolidBrush(Color.FromArgb(24, 34, 52)))
            using (var borderPen = new Pen(Color.FromArgb(51, 65, 85), 1F))
            {
                g.FillPath(trackBrush, trackPath);
                if (_value > 0)
                {
                    int fillW = Math.Max(12, (int)((Width - 2) * (_value / 100.0)));
                    var fillRect = new Rectangle(1, 1, fillW, Height - 3);
                    using (var fillPath = RoundedButton.CreateRoundedPath(fillRect, Math.Max(2, rad - 1)))
                    using (var grad = new LinearGradientBrush(fillRect, Color.FromArgb(212, 168, 83), Color.FromArgb(180, 112, 34), LinearGradientMode.Horizontal))
                    {
                        g.FillPath(grad, fillPath);
                    }
                }
                g.DrawPath(borderPen, trackPath);
            }

            string pct = _value + "%";
            using (var fnt = new Font("Segoe UI", 8.5F * DpiScale, FontStyle.Bold))
            using (var txtBrush = new SolidBrush(_value > 52 ? Color.FromArgb(15, 23, 42) : Color.FromArgb(226, 232, 240)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(pct, fnt, txtBrush, new RectangleF(0, 0, Width, Height), sf);
            }
        }
    }

    public class MainForm : Form
    {
        // Dark Plague Theme Palette
        private static readonly Color BgDark = Color.FromArgb(14, 19, 29);
        private static readonly Color HeaderDark = Color.FromArgb(17, 24, 39);
        private static readonly Color CardDark = Color.FromArgb(23, 32, 48);
        private static readonly Color CardBorder = Color.FromArgb(44, 58, 82);
        private static readonly Color InputDark = Color.FromArgb(11, 16, 24);
        private static readonly Color GoldAccent = Color.FromArgb(212, 168, 83);
        private static readonly Color CrimsonAccent = Color.FromArgb(153, 27, 27);
        private static readonly Color TextPrimary = Color.FromArgb(248, 250, 252);
        private static readonly Color TextMuted = Color.FromArgb(203, 213, 225);

        private TextBox txtGameDir;
        private RoundedButton btnBrowse;
        private RoundedButton btnDetect;
        private Label lblFolderStatus;
        private Label lblPackageStatus;
        private DarkProgressBar progressBar;
        private TextBox txtLog;
        private Label lblMainNotice;
        private RoundedButton btnInstall;
        private RoundedButton btnRestore;
        private RoundedButton btnAbout;
        private RoundedButton btnTerms;
        private RoundedButton btnExit;
        private DpiScaler _dpiScaler;

        public MainForm(string initialDir)
        {
            InitializeUi();
            _dpiScaler = DpiScaler.Attach(this, new Size(760, 668));
            if (!string.IsNullOrWhiteSpace(initialDir))
            {
                txtGameDir.Text = initialDir;
                RefreshFolderStatus();
            }
            else
            {
                string detected = InstallerEngine.DetectGameFolder();
                if (!string.IsNullOrEmpty(detected))
                {
                    txtGameDir.Text = detected;
                    AppendLog("تم اكتشاف مسار مقترح للعبة: " + detected + " (يُرجى تأكيد المسار أو تغييره يدويًا).");
                }
                else
                {
                    AppendLog("يرجى تحديد مجلد تثبيت لعبة \u202AA Plague Tale: Innocence\u202C يدويًا.");
                }
                RefreshFolderStatus();
            }
        }

        internal static Icon LoadAppIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return null;
            }
        }

        internal static Image LoadEmbeddedImage(string resourceName)
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                foreach (string name in asm.GetManifestResourceNames())
                {
                    if (name.EndsWith("." + resourceName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, resourceName, StringComparison.OrdinalIgnoreCase))
                    {
                        using (var s = asm.GetManifestResourceStream(name))
                        {
                            if (s != null) return Image.FromStream(s);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        internal static void OpenUrl(IWin32Window owner, string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "تعذر فتح المتصفح تلقائيًا. يمكنك زيارة الرابط يدويًا:\n" + url + "\n\n" + ex.Message, "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
        }

        internal static void OpenTikTokProfile(IWin32Window owner)
        {
            OpenUrl(owner, "https://www.tiktok.com/@fps.07");
        }

        internal static void OpenSupportUrl(IWin32Window owner)
        {
            OpenUrl(owner, "https://creators.sa/esma3il");
        }

        internal static RoundedButton CreateTikTokButton(Point location, Size size, IWin32Window owner)
        {
            var btn = new RoundedButton
            {
                Text = "  @FPS.07  •  TikTok",
                Location = location,
                Size = size,
                BackColor = Color.FromArgb(20, 28, 43),
                ForeColor = GoldAccent,
                BorderColor = GoldAccent,
                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
                CornerRadius = 8,
                RightToLeft = RightToLeft.No,
                UseCompatibleTextRendering = true,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleCenter,
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(8, 0, 8, 0)
            };
            var ttImg = LoadEmbeddedImage("tiktok_icon.png");
            if (ttImg != null) btn.Image = ttImg;
            btn.Click += (s, e) => OpenTikTokProfile(owner);
            return btn;
        }

        internal static RoundedButton CreateDonateButton(Point location, Size size, IWin32Window owner)
        {
            var btn = new RoundedButton
            {
                Text = "ادعمني ☕ ",
                Location = location,
                Size = size,
                BackColor = Color.FromArgb(46, 30, 22),
                ForeColor = Color.FromArgb(253, 230, 138),
                BorderColor = GoldAccent,
                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
                CornerRadius = 8,
                RightToLeft = RightToLeft.Yes,
                UseCompatibleTextRendering = true,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleCenter,
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(8, 0, 8, 0)
            };
            var dImg = LoadEmbeddedImage("donate_icon.png");
            if (dImg != null) btn.Image = dImg;
            btn.Click += (s, e) => OpenSupportUrl(owner);
            return btn;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_dpiScaler != null) _dpiScaler.ApplyInitialDpi();
        }

        protected override void WndProc(ref Message m)
        {
            if (_dpiScaler != null && _dpiScaler.HandleWndProc(ref m))
                return;
            base.WndProc(ref m);
        }

        private void InitializeUi()
        {
            Text = "مثبّت التعريب العربي — \u202AA Plague Tale: Innocence\u202C";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(760, 668);
            StartPosition = FormStartPosition.CenterScreen;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            Font = new Font("Segoe UI", 10F, FontStyle.Regular);
            BackColor = BgDark;
            ForeColor = TextPrimary;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            var appIcon = LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            // Header Banner (height 124) with Game Cover Portrait on Visual Left
            var pnlHeader = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(760, 126),
                BackColor = HeaderDark
            };

            var picCover = new PictureBox
            {
                Location = new Point(572, 2),
                Size = new Size(180, 122),
                SizeMode = PictureBoxSizeMode.StretchImage,
                BackColor = HeaderDark
            };
            var hdrImg = LoadEmbeddedImage("header_art.png");
            if (hdrImg != null) picCover.Image = hdrImg;

            var lblBadge = new Label
            {
                Text = "مثبّت تعريب عربي غير رسمي • إعداد \u200E@FPS.07\u200E",
                ForeColor = GoldAccent,
                Font = new Font("Segoe UI", 9.25F, FontStyle.Bold),
                Location = new Point(22, 14),
                Size = new Size(540, 24),
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var lblTitle = new Label
            {
                Text = "التعريب العربي الكامل للعبة \u202AA Plague Tale: Innocence\u202C",
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 13.25F, FontStyle.Bold),
                Location = new Point(16, 42),
                Size = new Size(550, 34),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var lblSub = new Label
            {
                Text = "خط \u202AAmiri Bold v4\u202C • واجهة \u202Av6\u202C • ترجمة مدقّقة (\u202A10,076\u202C سطرًا) • نسخ احتياطي آمن",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                Location = new Point(22, 82),
                Size = new Size(544, 26),
                TextAlign = ContentAlignment.MiddleLeft
            };

            var pnlGoldLine = new Panel
            {
                Location = new Point(0, 124),
                Size = new Size(760, 2),
                BackColor = GoldAccent
            };

            pnlHeader.Controls.Add(picCover);
            pnlHeader.Controls.Add(lblBadge);
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSub);
            pnlHeader.Controls.Add(pnlGoldLine);
            Controls.Add(pnlHeader);

            // Folder Card Panel (replaces GroupBox to avoid RTL title clipping)
            var pnlFolderCard = new Panel
            {
                Location = new Point(22, 140),
                Size = new Size(716, 126),
                BackColor = CardDark
            };
            pnlFolderCard.Paint += (s, e) =>
            {
                using (var p = new Pen(CardBorder, 1F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlFolderCard.Width - 1, pnlFolderCard.Height - 1);
            };

            var lblFolderHeader = new Label
            {
                Text = "1. مجلد تثبيت اللعبة",
                Location = new Point(16, 10),
                Size = new Size(684, 26),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = GoldAccent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            txtGameDir = new TextBox
            {
                Location = new Point(214, 46),
                Size = new Size(486, 28),
                Font = new Font("Segoe UI", 9.75F),
                BackColor = InputDark,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                RightToLeft = RightToLeft.No
            };
            txtGameDir.TextChanged += (s, e) => RefreshFolderStatus();

            btnBrowse = new RoundedButton
            {
                Text = "استعراض...",
                Location = new Point(110, 44),
                Size = new Size(94, 31),
                BackColor = Color.FromArgb(37, 50, 74),
                ForeColor = TextPrimary,
                BorderColor = Color.FromArgb(71, 85, 105),
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                CornerRadius = 6
            };
            btnBrowse.Click += BtnBrowse_Click;

            btnDetect = new RoundedButton
            {
                Text = "اكتشاف",
                Location = new Point(16, 44),
                Size = new Size(86, 31),
                BackColor = Color.FromArgb(37, 50, 74),
                ForeColor = GoldAccent,
                BorderColor = Color.FromArgb(146, 114, 54),
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                CornerRadius = 6
            };
            btnDetect.Click += (s, e) =>
            {
                string d = InstallerEngine.DetectGameFolder();
                if (!string.IsNullOrEmpty(d))
                {
                    txtGameDir.Text = d;
                    AppendLog("تم العثور على مجلد اللعبة: " + d);
                }
                else
                {
                    MessageBox.Show(this, "لم يتم العثور على مجلد اللعبة تلقائيًا. يرجى استخدام زر «استعراض...» لتحديد المجلد يدويًا.", "اكتشاف تلقائي", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                }
            };

            lblFolderStatus = new Label
            {
                Location = new Point(16, 84),
                Size = new Size(684, 32),
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "بانتظار تحديد مجلد اللعبة..."
            };

            pnlFolderCard.Controls.Add(lblFolderHeader);
            pnlFolderCard.Controls.Add(txtGameDir);
            pnlFolderCard.Controls.Add(btnBrowse);
            pnlFolderCard.Controls.Add(btnDetect);
            pnlFolderCard.Controls.Add(lblFolderStatus);
            Controls.Add(pnlFolderCard);

            // Package Info Label
            lblPackageStatus = new Label
            {
                Location = new Point(22, 276),
                Size = new Size(716, 26),
                Font = new Font("Segoe UI", 9.25F),
                ForeColor = TextMuted,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "الحزمة المدمجة: \u202AAll.psc\u202C + \u202AFONT\\ENGLISH.DPC\u202C + \u202ATRTEXT\\tt01.pc\u202C (تحقق تلقائي عبر \u202ASHA-256\u202C)"
            };
            Controls.Add(lblPackageStatus);

            // Dark Gold ProgressBar
            progressBar = new DarkProgressBar
            {
                Location = new Point(22, 308),
                Size = new Size(716, 24),
                Value = 0
            };
            Controls.Add(progressBar);

            // Log Card
            var pnlLogWrap = new Panel
            {
                Location = new Point(22, 340),
                Size = new Size(716, 146),
                BackColor = InputDark,
                Padding = new Padding(8, 6, 8, 6)
            };
            pnlLogWrap.Paint += (s, e) =>
            {
                using (var p = new Pen(CardBorder, 1F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlLogWrap.Width - 1, pnlLogWrap.Height - 1);
            };

            txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = InputDark,
                ForeColor = Color.FromArgb(226, 232, 240),
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.25F)
            };
            pnlLogWrap.Controls.Add(txtLog);
            Controls.Add(pnlLogWrap);

            // Brief Notice Card on Main Screen (generous height for 125% DPI)
            var pnlNotice = new Panel
            {
                Location = new Point(22, 496),
                Size = new Size(716, 56),
                BackColor = Color.FromArgb(38, 26, 28)
            };
            pnlNotice.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(140, 48, 56), 1F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlNotice.Width - 1, pnlNotice.Height - 1);
                using (var bar = new SolidBrush(GoldAccent))
                    e.Graphics.FillRectangle(bar, pnlNotice.Width - 4, 0, 4, pnlNotice.Height);
            };

            lblMainNotice = new Label
            {
                Location = new Point(12, 5),
                Size = new Size(688, 46),
                ForeColor = Color.FromArgb(253, 230, 138),
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "تنويه: هذا البرنامج مجاني للاستخدام الشخصي فقط (للتواصل التجاري: \u200E@FPS.07\u200E)، وهذه الترجمة عمل شخصي من هاوٍ وقد تحتوي على أخطاء بسيطة وليست ترجمة رسمية."
            };
            pnlNotice.Controls.Add(lblMainNotice);
            Controls.Add(pnlNotice);

            // Row 1: Primary Installer Action Buttons (RTL: x=22 is visual RIGHT)
            btnInstall = new RoundedButton
            {
                Text = "تثبيت التعريب",
                Location = new Point(22, 562),
                Size = new Size(216, 42),
                BackColor = Color.FromArgb(21, 128, 61),
                ForeColor = Color.White,
                BorderColor = Color.FromArgb(34, 197, 94),
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                CornerRadius = 8
            };
            btnInstall.Click += BtnInstall_Click;

            btnRestore = new RoundedButton
            {
                Text = "إزالة التعريب واستعادة الأصل",
                Location = new Point(248, 562),
                Size = new Size(276, 42),
                BackColor = Color.FromArgb(180, 83, 9),
                ForeColor = Color.White,
                BorderColor = Color.FromArgb(217, 119, 6),
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                CornerRadius = 8
            };
            btnRestore.Click += BtnRestore_Click;

            btnExit = new RoundedButton
            {
                Text = "إغلاق",
                Location = new Point(608, 562),
                Size = new Size(130, 42),
                BackColor = Color.FromArgb(36, 48, 68),
                ForeColor = TextPrimary,
                BorderColor = CardBorder,
                Font = new Font("Segoe UI", 10F),
                CornerRadius = 8
            };
            btnExit.Click += (s, e) => Close();

            Controls.Add(btnInstall);
            Controls.Add(btnRestore);
            Controls.Add(btnExit);

            // Row 2: Footer bar below notice text — "حول البرنامج" right-aligned, followed by TikTok & Donate
            var pnlFooterLine = new Panel
            {
                Location = new Point(22, 614),
                Size = new Size(716, 1),
                BackColor = CardBorder
            };
            btnAbout = new RoundedButton
            {
                Text = "حول البرنامج",
                Location = new Point(22, 622),
                Size = new Size(134, 36),
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = GoldAccent,
                BorderColor = GoldAccent,
                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
                CornerRadius = 8
            };
            btnAbout.Click += BtnAbout_Click;

            btnTerms = new RoundedButton
            {
                Text = "شروط الاستخدام",
                Location = new Point(166, 622),
                Size = new Size(154, 36),
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = GoldAccent,
                BorderColor = GoldAccent,
                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
                CornerRadius = 8
            };
            btnTerms.Click += BtnTerms_Click;

            var btnTikTok = CreateTikTokButton(new Point(330, 622), new Size(218, 36), this);
            var btnDonate = CreateDonateButton(new Point(558, 622), new Size(180, 36), this);

            Controls.Add(pnlFooterLine);
            Controls.Add(btnAbout);
            Controls.Add(btnTerms);
            Controls.Add(btnTikTok);
            Controls.Add(btnDonate);
        }

        private void BtnAbout_Click(object sender, EventArgs e)
        {
            using (var dlg = new AboutForm())
            {
                dlg.ShowDialog(this);
            }
        }

        private void BtnTerms_Click(object sender, EventArgs e)
        {
            using (var dlg = new TermsForm())
            {
                dlg.ShowDialog(this);
            }
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "اختر المجلد الرئيسي للعبة A Plague Tale: Innocence (الذي يحتوي على APlagueTaleInnocence_x64.exe)";
                dlg.ShowNewFolderButton = false;
                if (Directory.Exists(txtGameDir.Text))
                    dlg.SelectedPath = txtGameDir.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    txtGameDir.Text = dlg.SelectedPath;
                }
            }
        }

        private void RefreshFolderStatus()
        {
            var st = InstallerEngine.InspectGameFolder(txtGameDir.Text.Trim());
            lblFolderStatus.Text = st.Summary;
            if (!st.IsValidGameFolder)
                lblFolderStatus.ForeColor = Color.FromArgb(248, 113, 113);
            else if (st.IsAlreadyLocalized)
                lblFolderStatus.ForeColor = Color.FromArgb(74, 222, 128);
            else
                lblFolderStatus.ForeColor = Color.FromArgb(96, 165, 250);
        }

        private void AppendLog(string msg)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), msg);
                return;
            }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine);
        }

        private void SetProgressSafe(int val)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<int>(SetProgressSafe), val);
                return;
            }
            progressBar.Value = val;
        }

        private void SetBusy(bool busy)
        {
            btnInstall.Enabled = !busy;
            btnRestore.Enabled = !busy;
            btnBrowse.Enabled = !busy;
            btnDetect.Enabled = !busy;
            btnAbout.Enabled = !busy;
            if (btnTerms != null) btnTerms.Enabled = !busy;
            txtGameDir.Enabled = !busy;
        }

        private bool EnsureWritePermissionsOrElevate(string gameDir)
        {
            if (InstallerEngine.HasWriteAccess(gameDir))
                return true;

            var dr = MessageBox.Show(
                this,
                "يتطلب تعديل الملفات داخل هذا المجلد صلاحيات المسؤول (Administrator).\nهل تريد إعادة تشغيل برنامج التثبيت بصلاحيات المسؤول الآن؟",
                "طلب صلاحيات المسؤول",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);

            if (dr == DialogResult.Yes)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        Arguments = "--dir \"" + gameDir + "\"",
                        Verb = "runas",
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                    Application.Exit();
                }
                catch
                {
                    MessageBox.Show(this, "لم يتم منح صلاحيات المسؤول، لذلك تعذر المتابعة.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                }
            }
            return false;
        }

        private async void BtnInstall_Click(object sender, EventArgs e)
        {
            string gameDir = txtGameDir.Text.Trim();
            var st = InstallerEngine.InspectGameFolder(gameDir);
            if (!st.IsValidGameFolder)
            {
                MessageBox.Show(this, st.Summary, "مجلد غير صحيح", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return;
            }

            string runInfo;
            if (InstallerEngine.IsGameRunning(gameDir, out runInfo))
            {
                MessageBox.Show(this, runInfo + "\nيرجى إغلاق اللعبة تمامًا ثم إعادة المحاولة.", "اللعبة قيد التشغيل", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return;
            }

            if (!EnsureWritePermissionsOrElevate(gameDir))
                return;

            SetBusy(true);
            SetProgressSafe(0);
            string err = "";
            bool ok = await Task.Run(() => InstallerEngine.InstallLocalization(gameDir, SetProgressSafe, AppendLog, out err));
            SetBusy(false);
            RefreshFolderStatus();

            if (ok)
            {
                MessageBox.Show(
                    this,
                    "تم تثبيت التعريب العربي بنجاح والتحقق من بصمات SHA-256!\n\nملاحظة: تأكد من بقاء لغة اللعبة مضبوطة على English من الإعدادات.\nحُفظت النسخة الأصلية داخل مجلد _ArabicPatchBackup.",
                    "تم التثبيت بنجاح",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1,
                    MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
            else
            {
                MessageBox.Show(this, err, "فشل التثبيت", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
        }

        private async void BtnRestore_Click(object sender, EventArgs e)
        {
            string gameDir = txtGameDir.Text.Trim();
            var st = InstallerEngine.InspectGameFolder(gameDir);
            if (!st.IsValidGameFolder)
            {
                MessageBox.Show(this, st.Summary, "مجلد غير صحيح", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return;
            }

            if (!st.HasBackup)
            {
                MessageBox.Show(this, "لم يتم العثور على مجلد _ArabicPatchBackup داخل مجلد اللعبة المحدد.", "النسخة الاحتياطية غير موجودة", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return;
            }

            string runInfo;
            if (InstallerEngine.IsGameRunning(gameDir, out runInfo))
            {
                MessageBox.Show(this, runInfo + "\nيرجى إغلاق اللعبة تمامًا قبل استعادة الملفات الأصلية.", "اللعبة قيد التشغيل", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                return;
            }

            if (!EnsureWritePermissionsOrElevate(gameDir))
                return;

            var confirm = MessageBox.Show(
                this,
                "هل تريد إزالة التعريب واستعادة ملفات اللعبة الأصلية من _ArabicPatchBackup؟\n(ستظل النسخة الاحتياطية محفوظة ولن تُحذف.)",
                "تأكيد الاستعادة",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            if (confirm != DialogResult.Yes) return;

            SetBusy(true);
            SetProgressSafe(0);
            string err = "";
            bool ok = await Task.Run(() => InstallerEngine.RestoreBackup(gameDir, SetProgressSafe, AppendLog, out err));
            SetBusy(false);
            RefreshFolderStatus();

            if (ok)
            {
                MessageBox.Show(this, "تمت استعادة الملفات الأصلية والتحقق من بصماتها بنجاح!", "تمت الاستعادة", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
            else
            {
                MessageBox.Show(this, err, "فشل الاستعادة", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
        }
    }

    public class AboutForm : Form
    {
        private DpiScaler _dpiScaler;

        public AboutForm()
        {
            Text = "حول البرنامج";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(640, 504);
            StartPosition = FormStartPosition.CenterParent;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(14, 19, 29);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Segoe UI", 10F);

            var appIcon = MainForm.LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            var pnlTop = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(640, 68),
                BackColor = Color.FromArgb(17, 24, 39)
            };
            var lblHeader = new Label
            {
                Text = "حول البرنامج — شروط الاستخدام والتنويه",
                ForeColor = Color.FromArgb(212, 168, 83),
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                Location = new Point(20, 12),
                Size = new Size(600, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var lblSub = new Label
            {
                Text = "مثبّت تعريب غير رسمي للعبة \u202AA Plague Tale: Innocence\u202C • إعداد \u200E@FPS.07\u200E",
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Segoe UI", 9.25F),
                Location = new Point(20, 40),
                Size = new Size(600, 22),
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var pnlTopAccent = new Panel
            {
                Location = new Point(0, 66),
                Size = new Size(640, 2),
                BackColor = Color.FromArgb(212, 168, 83)
            };
            pnlTop.Controls.Add(lblHeader);
            pnlTop.Controls.Add(lblSub);
            pnlTop.Controls.Add(pnlTopAccent);
            Controls.Add(pnlTop);

            var pnlTerms = new Panel
            {
                Location = new Point(22, 84),
                Size = new Size(596, 214),
                BackColor = Color.FromArgb(23, 32, 48)
            };
            pnlTerms.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(153, 27, 27), 1.2F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlTerms.Width - 1, pnlTerms.Height - 1);
            };

            var lblTermsTitle = new Label
            {
                Text = "مهم – شروط الاستخدام",
                Font = new Font("Segoe UI", 11.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 113, 113),
                Location = new Point(16, 12),
                Size = new Size(564, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var lblTermsBody = new Label
            {
                Text = "هذا البرنامج مجاني بالكامل للاستخدام الشخصي، ولا يُسمح ببيعه أو استخدامه لأغراض تجارية أو تحقيق أرباح منه دون الحصول على إذن مسبق من صاحب البرنامج.\n\nللاستخدام التجاري أو التعاون وتقاسم الأرباح، يرجى التواصل عبر تيك توك:",
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.FromArgb(241, 245, 249),
                Location = new Point(16, 44),
                Size = new Size(564, 114),
                TextAlign = ContentAlignment.TopLeft
            };
            var btnAboutTikTok = MainForm.CreateTikTokButton(new Point(16, 164), new Size(214, 36), this);
            var btnAboutDonate = MainForm.CreateDonateButton(new Point(240, 164), new Size(168, 36), this);
            pnlTerms.Controls.Add(lblTermsTitle);
            pnlTerms.Controls.Add(lblTermsBody);
            pnlTerms.Controls.Add(btnAboutTikTok);
            pnlTerms.Controls.Add(btnAboutDonate);
            Controls.Add(pnlTerms);

            var pnlTrans = new Panel
            {
                Location = new Point(22, 312),
                Size = new Size(596, 124),
                BackColor = Color.FromArgb(30, 28, 24)
            };
            pnlTrans.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(180, 130, 50), 1.2F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlTrans.Width - 1, pnlTrans.Height - 1);
            };

            var lblTransTitle = new Label
            {
                Text = "تنويه بخصوص الترجمة",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                ForeColor = Color.FromArgb(251, 191, 36),
                Location = new Point(16, 12),
                Size = new Size(564, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var lblTransBody = new Label
            {
                Text = "تم تدقيق الترجمة كاملة، ومع ذلك قد توجد بعض الأخطاء اللغوية أو الترجمية البسيطة. هذه النسخة عمل شخصي من هاوٍ، وليست ترجمة احترافية أو رسمية.",
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.FromArgb(241, 245, 249),
                Location = new Point(16, 46),
                Size = new Size(564, 66),
                TextAlign = ContentAlignment.TopLeft
            };
            pnlTrans.Controls.Add(lblTransTitle);
            pnlTrans.Controls.Add(lblTransBody);
            Controls.Add(pnlTrans);

            var btnClose = new RoundedButton
            {
                Text = "إغلاق",
                Location = new Point(250, 450),
                Size = new Size(140, 38),
                BackColor = Color.FromArgb(36, 48, 68),
                ForeColor = Color.White,
                BorderColor = Color.FromArgb(212, 168, 83),
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                CornerRadius = 8,
                DialogResult = DialogResult.OK
            };
            Controls.Add(btnClose);
            AcceptButton = btnClose;
            _dpiScaler = DpiScaler.Attach(this, new Size(640, 504));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_dpiScaler != null) _dpiScaler.ApplyInitialDpi();
        }

        protected override void WndProc(ref Message m)
        {
            if (_dpiScaler != null && _dpiScaler.HandleWndProc(ref m))
                return;
            base.WndProc(ref m);
        }
    }

    public class TermsForm : Form
    {
        private DpiScaler _dpiScaler;

        public TermsForm()
        {
            Text = "شروط الاستخدام وإخلاء المسؤولية";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(680, 560);
            StartPosition = FormStartPosition.CenterParent;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Color.FromArgb(14, 19, 29);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Segoe UI", 10F);

            var appIcon = MainForm.LoadAppIcon();
            if (appIcon != null) Icon = appIcon;

            var pnlTop = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(680, 68),
                BackColor = Color.FromArgb(17, 24, 39)
            };
            var lblHeader = new Label
            {
                Text = "شروط الاستخدام وإخلاء المسؤولية",
                ForeColor = Color.FromArgb(212, 168, 83),
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                Location = new Point(20, 12),
                Size = new Size(640, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var lblSub = new Label
            {
                Text = "مثبّت تعريب غير رسمي للعبة \u202AA Plague Tale: Innocence\u202C • صاحب المشروع: \u200E@FPS.07\u200E",
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Segoe UI", 9.25F),
                Location = new Point(20, 40),
                Size = new Size(640, 22),
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var pnlTopAccent = new Panel
            {
                Location = new Point(0, 66),
                Size = new Size(680, 2),
                BackColor = Color.FromArgb(212, 168, 83)
            };
            pnlTop.Controls.Add(lblHeader);
            pnlTop.Controls.Add(lblSub);
            pnlTop.Controls.Add(pnlTopAccent);
            Controls.Add(pnlTop);

            var pnlBorder = new Panel
            {
                Location = new Point(22, 82),
                Size = new Size(636, 406),
                BackColor = Color.FromArgb(23, 32, 48),
                Padding = new Padding(2)
            };
            pnlBorder.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(44, 58, 82), 1.2F))
                    e.Graphics.DrawRectangle(p, 0, 0, pnlBorder.Width - 1, pnlBorder.Height - 1);
            };

            var pnlScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(23, 32, 48)
            };

            var sections = new[]
            {
                new[] {
                    "1. طبيعة البرنامج",
                    "هذا البرنامج أداة غير رسمية لتثبيت تعريب لعبة \u202AA Plague Tale: Innocence\u202C، وهو مشروع شخصي مستقل وغير تابع لشركة \u202AAsobo Studio\u202C أو \u202AFocus Entertainment\u202C أو أي جهة رسمية مرتبطة باللعبة.",
                    "62"
                },
                new[] {
                    "2. حقوق العمل",
                    "التعريب والتعديلات والملفات التي أعددتها هي عمل شخصي، ولا يُسمح بنسبتها إلى شخص آخر أو ادعاء ملكيتها أو إعادة بيعها دون موافقتي المسبقة.",
                    "48"
                },
                new[] {
                    "3. الاستخدام الشخصي",
                    "البرنامج والتعريب متاحان مجانًا للاستخدام الشخصي فقط. يُمنع بيع البرنامج أو التعريب أو استغلالهما تجاريًا أو تحقيق أرباح منهما دون الحصول على إذن كتابي مسبق.\nللاستفسارات والتعاون التجاري وتقاسم الأرباح، يرجى التواصل عبر \u202ATikTok: @FPS.07\u202C",
                    "82"
                },
                new[] {
                    "4. منع إعادة التوزيع التجاري",
                    "يُمنع بيع البرنامج أو إعادة نشره ضمن حزم مدفوعة أو استخدامه كجزء من خدمة تجارية دون موافقة مسبقة.",
                    "48"
                },
                new[] {
                    "5. إخلاء المسؤولية التقنية",
                    "يُقدَّم البرنامج كما هو، دون ضمان خلوه من الأخطاء أو توافقه مع جميع إصدارات اللعبة والأجهزة والأنظمة. يتحمل المستخدم مسؤولية التأكد من ملاءمته لجهازه والاحتفاظ بنسخة احتياطية من ملفاته الأصلية.",
                    "66"
                },
                new[] {
                    "6. حدود المسؤولية",
                    "لا أتحمل مسؤولية الأضرار أو فقدان البيانات أو تعطل اللعبة أو النظام الناتج عن سوء الاستخدام أو التعديلات الخارجية أو عدم توافق بيئة المستخدم، وذلك في الحدود التي يسمح بها النظام.",
                    "66"
                },
                new[] {
                    "7. طبيعة الترجمة",
                    "هذا التعريب مشروع هواة غير رسمي، وقد يحتوي على أخطاء لغوية أو تقنية بسيطة رغم المراجعة والتدقيق. ولا يمثل ترجمة رسمية أو معتمدة من مطوري اللعبة أو ناشرها.",
                    "54"
                },
                new[] {
                    "8. الموافقة على الشروط",
                    "باستخدام البرنامج، يقر المستخدم باطلاعه على هذه الشروط وفهمها وموافقته عليها، مع عدم الانتقاص من أي حقوق إلزامية يقررها النظام المعمول به.",
                    "54"
                }
            };

            int curY = 14;
            int contentW = 588;
            foreach (var sec in sections)
            {
                var lblSecTitle = new Label
                {
                    Text = sec[0],
                    Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                    ForeColor = Color.FromArgb(212, 168, 83),
                    Location = new Point(16, curY),
                    Size = new Size(contentW, 24),
                    UseCompatibleTextRendering = true,
                    TextAlign = ContentAlignment.MiddleLeft
                };
                curY += 26;

                int bodyH = int.Parse(sec[2]);
                var lblSecBody = new Label
                {
                    Text = sec[1],
                    Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
                    ForeColor = Color.FromArgb(241, 245, 249),
                    Location = new Point(16, curY),
                    Size = new Size(contentW, bodyH),
                    UseCompatibleTextRendering = true,
                    TextAlign = ContentAlignment.TopLeft
                };
                curY += bodyH + 12;

                pnlScroll.Controls.Add(lblSecTitle);
                pnlScroll.Controls.Add(lblSecBody);
            }

            var lblOwner = new Label
            {
                Text = "صاحب المشروع: \u200E@FPS.07\u200E",
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 113, 113),
                Location = new Point(16, curY),
                Size = new Size(contentW, 30),
                UseCompatibleTextRendering = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            pnlScroll.Controls.Add(lblOwner);

            pnlBorder.Controls.Add(pnlScroll);
            Controls.Add(pnlBorder);

            var btnClose = new RoundedButton
            {
                Text = "إغلاق",
                Location = new Point(270, 504),
                Size = new Size(140, 40),
                BackColor = Color.FromArgb(36, 48, 68),
                ForeColor = Color.White,
                BorderColor = Color.FromArgb(212, 168, 83),
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                CornerRadius = 8,
                DialogResult = DialogResult.OK
            };
            Controls.Add(btnClose);
            AcceptButton = btnClose;
            _dpiScaler = DpiScaler.Attach(this, new Size(680, 560));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_dpiScaler != null) _dpiScaler.ApplyInitialDpi();
        }

        protected override void WndProc(ref Message m)
        {
            if (_dpiScaler != null && _dpiScaler.HandleWndProc(ref m))
                return;
            base.WndProc(ref m);
        }
    }
}
