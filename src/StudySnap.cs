using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace StudySnap
{
    internal static class NativeMethods
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_SHOWINSTANCE = 0x8001;
        public const int MOD_ALT = 0x0001;
        public const int MOD_CONTROL = 0x0002;
        public const int MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public const int WmNclButtonDown = 0x00A1;
        public const int HtCaption = 2;

        public static readonly IntPtr HwndTopmost = new IntPtr(-1);
        public const uint SwpNoSize = 0x0001;
        public const uint SwpNoMove = 0x0002;
        public const uint SwpNoActivate = 0x0010;

        public static void EnableDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch
            {
            }
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();

            if (args.Length >= 2 && args[0] == "--selftest")
            {
                Environment.ExitCode = SelfTest.Run(args[1]);
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "StudySnap_SingleInstance_2026", out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr existing = NativeMethods.FindWindow(null, "截图工具");
                    if (existing != IntPtr.Zero)
                    {
                        NativeMethods.PostMessage(existing, NativeMethods.WM_SHOWINSTANCE, IntPtr.Zero, IntPtr.Zero);
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                GC.KeepAlive(mutex);
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private const int HotkeyId = 0x2711;
        private static readonly Keys[] CandidateKeys = new Keys[] { Keys.Q, Keys.X, Keys.G };
        private static readonly string[] CandidateNames = new string[] { "Ctrl+Alt+Q", "Ctrl+Alt+X", "Ctrl+Alt+G" };

        private readonly float uiScale;
        private readonly Button snapButton;
        private readonly ToolStripMenuItem pinMenuItem;
        private readonly NotifyIcon trayIcon;
        private readonly ContextMenuStrip menu;
        private readonly List<PinForm> pins = new List<PinForm>();
        private CaptureOverlay overlay;
        private string activeHotkey;
        private bool exiting;
        private bool firstShown;

        public MainForm()
        {
            uiScale = GetUiScale();

            SuspendLayout();
            Text = "截图工具";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = SystemColors.Control;
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(S(216), S(34));
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }
            if (Icon == null) Icon = SystemIcons.Application;

            snapButton = new Button();
            snapButton.Font = new Font("Segoe UI", 9f);
            snapButton.Bounds = new Rectangle(0, 0, S(216) - S(26), S(34));
            snapButton.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom;
            snapButton.UseVisualStyleBackColor = true;
            snapButton.Text = "截图";
            snapButton.TextAlign = ContentAlignment.MiddleCenter;
            snapButton.Click += delegate { BeginCapture(); };
            Controls.Add(snapButton);

            Label grip = new Label();
            grip.Text = "☰";
            grip.Font = new Font("Segoe UI", 10f);
            grip.ForeColor = SystemColors.ControlDarkDark;
            grip.BackColor = SystemColors.Control;
            grip.TextAlign = ContentAlignment.MiddleCenter;
            grip.Bounds = new Rectangle(S(216) - S(26), 0, S(26), S(34));
            grip.Anchor = AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
            grip.Cursor = Cursors.SizeAll;
            Point gripDown = Point.Empty;
            bool gripMoved = false;
            grip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    gripDown = Cursor.Position;
                    gripMoved = false;
                }
            };
            grip.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || gripMoved) return;
                int dist = Math.Abs(Cursor.Position.X - gripDown.X) + Math.Abs(Cursor.Position.Y - gripDown.Y);
                if (dist > 5)
                {
                    gripMoved = true;
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(Handle, NativeMethods.WmNclButtonDown,
                        (IntPtr)NativeMethods.HtCaption, IntPtr.Zero);
                }
            };
            grip.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !gripMoved)
                {
                    menu.Show(Cursor.Position);
                }
                gripMoved = false;
            };
            Controls.Add(grip);

            menu = new ContextMenuStrip();
            pinMenuItem = new ToolStripMenuItem("窗口置顶");
            pinMenuItem.CheckOnClick = true;
            pinMenuItem.Checked = true;
            pinMenuItem.Click += delegate { TopMost = pinMenuItem.Checked; };
            menu.Items.Add(pinMenuItem);
            menu.Items.Add(new ToolStripMenuItem("截图", null, delegate { BeginCapture(); }));
            menu.Items.Add(new ToolStripMenuItem("隐藏到托盘", null, delegate { Hide(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
            ContextMenuStrip = menu;

            trayIcon = new NotifyIcon();
            trayIcon.Icon = Icon;
            trayIcon.Text = "截图工具";
            trayIcon.Visible = true;
            trayIcon.ContextMenuStrip = menu;
            trayIcon.DoubleClick += delegate { ShowMain(); };

            var toolTip = new ToolTip();
            toolTip.SetToolTip(snapButton, "点击截图；右键有菜单；拖动空隙可移动");
            ResumeLayout(false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen border = new Pen(SystemColors.ControlDark))
            {
                e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - S(14), work.Top + S(14));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            RegisterHotkey();
            UpdateHotkeyUi();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!firstShown)
            {
                firstShown = true;
                try
                {
                    trayIcon.ShowBalloonTip(2200, "截图工具已启动",
                        "按 " + (activeHotkey != null ? activeHotkey : "小条上的按钮") + " 框选截图，截图会钉在桌面最顶层；右键小条可隐藏或退出。",
                        ToolTipIcon.Info);
                }
                catch
                {
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                BeginCapture();
                return;
            }
            if (m.Msg == NativeMethods.WM_SHOWINSTANCE)
            {
                ShowMain();
                return;
            }
            if (m.Msg == 0x0084)
            {
                m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
            if (menu != null) menu.Dispose();
            base.OnFormClosed(e);
        }

        private int S(int value)
        {
            return (int)Math.Round(value * uiScale);
        }

        private void RegisterHotkey()
        {
            activeHotkey = null;
            for (int i = 0; i < CandidateKeys.Length; i++)
            {
                if (NativeMethods.RegisterHotKey(Handle, HotkeyId,
                        NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT,
                        (uint)CandidateKeys[i]))
                {
                    activeHotkey = CandidateNames[i];
                    break;
                }
            }
        }

        private void UpdateHotkeyUi()
        {
            if (activeHotkey != null)
            {
                snapButton.Text = "截图 " + activeHotkey;
                trayIcon.Text = "截图工具 · " + activeHotkey;
            }
            else
            {
                snapButton.Text = "截图（点我）";
            }
        }

        private void ShowMain()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            NativeMethods.SetForegroundWindow(Handle);
        }

        private void BeginCapture()
        {
            if (overlay != null)
            {
                overlay.Activate();
                return;
            }
            wasVisible = Visible;
            if (Visible) Hide();

            System.Windows.Forms.Timer delay = new System.Windows.Forms.Timer();
            delay.Interval = 180;
            delay.Tick += delegate
            {
                delay.Stop();
                delay.Dispose();
                try
                {
                    OpenOverlay();
                }
                catch (Exception ex)
                {
                    if (wasVisible) ShowMain();
                    MessageBox.Show("无法截图：" + ex.Message, "截图工具",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            delay.Start();
        }

        private bool wasVisible;

        private void OpenOverlay()
        {
            Bitmap shot = CaptureScreen();
            CaptureOverlay form = new CaptureOverlay(this, shot, uiScale);
            overlay = form;
            form.FormClosed += delegate
            {
                if (overlay == form) overlay = null;
                if (wasVisible) ShowMain();
            };
            try
            {
                form.Show();
                form.Activate();
                NativeMethods.SetForegroundWindow(form.Handle);
            }
            catch
            {
                form.Dispose();
                overlay = null;
                throw;
            }
        }

        internal void CreatePin(Bitmap bitmap, Point preferredLocation)
        {
            PinForm pin = new PinForm(bitmap, uiScale, preferredLocation);
            pins.Add(pin);
            pin.FormClosed += delegate
            {
                pins.Remove(pin);
            };
            pin.Show();
            pin.Activate();
        }

        internal static Bitmap CaptureScreen()
        {
            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            Bitmap bitmap = new Bitmap(virtualScreen.Width, virtualScreen.Height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(virtualScreen.Left, virtualScreen.Top, 0, 0, virtualScreen.Size);
            }
            return bitmap;
        }

        private void ExitApp()
        {
            exiting = true;
            if (overlay != null) overlay.Close();
            for (int i = pins.Count - 1; i >= 0; i--)
            {
                try { pins[i].Close(); } catch { }
            }
            trayIcon.Visible = false;
            Close();
        }

        private static float GetUiScale()
        {
            try
            {
                using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                {
                    return Math.Max(1f, graphics.DpiX / 96f);
                }
            }
            catch
            {
                return 1f;
            }
        }
    }

    internal sealed class CaptureOverlay : Form
    {
        private readonly MainForm ownerForm;
        private readonly float uiScale;
        private readonly Font badgeFont;
        private readonly Font hintFont;
        private Bitmap screen;
        private Point dragStart;
        private Point dragCurrent;
        private bool dragging;

        public CaptureOverlay(MainForm owner, Bitmap screenBitmap, float scale)
        {
            ownerForm = owner;
            screen = screenBitmap;
            uiScale = scale;
            badgeFont = new Font("Segoe UI", 9f);
            hintFont = new Font("Segoe UI", 9.5f);

            Text = "选择截图区域";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            DoubleBuffered = true;
            BackColor = Color.Black;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            if (screen != null) graphics.DrawImageUnscaled(screen, 0, 0);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb(120, 8, 10, 14)))
            {
                graphics.FillRectangle(dim, ClientRectangle);
            }

            Rectangle rect = dragging ? MakeRect(dragStart, dragCurrent) : Rectangle.Empty;
            if (rect.Width > 0 && rect.Height > 0 && screen != null)
            {
                graphics.DrawImage(screen, rect, rect, GraphicsUnit.Pixel);
                using (Pen border = new Pen(Color.FromArgb(64, 166, 255), Math.Max(1f, 2f * uiScale)))
                {
                    graphics.DrawRectangle(border, rect.X, rect.Y, Math.Max(0, rect.Width - 1), Math.Max(0, rect.Height - 1));
                }
                DrawSizeBadge(graphics, rect);
            }

            DrawTopHint(graphics);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0201)
            {
                Point point = RawPoint(m.LParam);
                dragging = true;
                dragStart = ClampPoint(point);
                dragCurrent = dragStart;
                Invalidate();
                return;
            }
            if (m.Msg == 0x0200)
            {
                if (dragging)
                {
                    dragCurrent = ClampPoint(RawPoint(m.LParam));
                    Invalidate();
                }
                return;
            }
            if (m.Msg == 0x0202)
            {
                if (dragging) CompleteSelection(RawPoint(m.LParam));
                return;
            }
            if (m.Msg == 0x0204)
            {
                Close();
                return;
            }
            base.WndProc(ref m);
        }

        private void CompleteSelection(Point point)
        {
            dragging = false;
            dragCurrent = ClampPoint(point);

            Rectangle rect = MakeRect(dragStart, dragCurrent);
            if (rect.Width < S(4) || rect.Height < S(4))
            {
                Close();
                return;
            }

            Bitmap pin;
            try
            {
                pin = screen.Clone(rect, PixelFormat.Format32bppArgb);
            }
            catch
            {
                Close();
                return;
            }

            Point preferred = new Point(Math.Min(rect.X + S(24), SystemInformation.VirtualScreen.Right - 100),
                Math.Min(rect.Y + S(24), SystemInformation.VirtualScreen.Bottom - 100));
            ownerForm.CreatePin(pin, preferred);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (screen != null)
            {
                screen.Dispose();
                screen = null;
            }
            badgeFont.Dispose();
            hintFont.Dispose();
            base.OnFormClosed(e);
        }

        private void DrawSizeBadge(Graphics graphics, Rectangle rect)
        {
            string text = rect.Width + " × " + rect.Height;
            Size size = TextRenderer.MeasureText(text, badgeFont);
            int padX = S(9);
            int padY = S(4);
            int width = size.Width + padX * 2;
            int height = size.Height + padY * 2;
            int x = rect.X;
            int y = rect.Y - height - S(6);
            if (y < 0) y = rect.Y + S(6);
            if (x + width > ClientSize.Width) x = ClientSize.Width - width - S(2);
            if (x < 0) x = 0;

            Rectangle box = new Rectangle(x, y, width, height);
            using (GraphicsPath path = RoundedRect(box, S(5)))
            using (SolidBrush background = new SolidBrush(Color.FromArgb(225, 30, 33, 40)))
            {
                graphics.FillPath(background, path);
            }
            TextRenderer.DrawText(graphics, text, badgeFont, box, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawTopHint(Graphics graphics)
        {
            string text = "拖动鼠标框选区域　　松开后钉在桌面　　Esc 取消";
            Size size = TextRenderer.MeasureText(text, hintFont);
            int padX = S(18);
            int padY = S(9);
            int width = size.Width + padX * 2;
            int height = size.Height + padY * 2;
            Rectangle box = new Rectangle((ClientSize.Width - width) / 2, S(26), width, height);
            using (GraphicsPath path = RoundedRect(box, S(8)))
            using (SolidBrush background = new SolidBrush(Color.FromArgb(215, 28, 31, 38)))
            {
                graphics.FillPath(background, path);
            }
            TextRenderer.DrawText(graphics, text, hintFont, box, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private Point ClampPoint(Point point)
        {
            int x = Math.Max(0, Math.Min(ClientSize.Width - 1, point.X));
            int y = Math.Max(0, Math.Min(ClientSize.Height - 1, point.Y));
            return new Point(x, y);
        }

        private static Rectangle MakeRect(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X);
            int y = Math.Min(a.Y, b.Y);
            return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = radius * 2;
            if (diameter <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Point RawPoint(IntPtr lParam)
        {
            int value = lParam.ToInt32();
            return new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
        }

        private int S(int value)
        {
            return (int)Math.Round(value * uiScale);
        }
    }

    internal sealed class PinForm : Form
    {
        private static readonly string ConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StudySnap.txt");

        private const int Grip = 7;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        private readonly float uiScale;
        private readonly Bitmap image;
        private readonly HitPictureBox pictureBox;
        private readonly HitPanel toolbar;
        private readonly Label statusLabel;
        private readonly Button saveButton;
        private readonly Button closeButton;
        private readonly System.Windows.Forms.Timer topmostTimer;
        private bool moving;
        private Point moveCursor;
        private Point moveForm;

        public PinForm(Bitmap bitmap, float scale, Point preferredLocation)
        {
            image = bitmap;
            uiScale = scale;

            topmostTimer = new System.Windows.Forms.Timer();
            topmostTimer.Interval = 400;
            topmostTimer.Tick += delegate
            {
                NativeMethods.SetWindowPos(Handle, NativeMethods.HwndTopmost, 0, 0, 0, 0,
                    NativeMethods.SwpNoSize | NativeMethods.SwpNoMove | NativeMethods.SwpNoActivate);
            };
            topmostTimer.Start();

            Text = "截图预览";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = true;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(32, 35, 41);
            Font = new Font("Segoe UI", 9f);
            KeyPreview = true;
            MinimumSize = new Size(S(180), S(120));

            Rectangle work = Screen.FromPoint(preferredLocation).WorkingArea;
            int toolbarHeight = S(34);
            int borderWidth = S(2);
            Size display = new Size(
                Math.Max(MinimumSize.Width, bitmap.Width + borderWidth * 2),
                Math.Max(MinimumSize.Height, bitmap.Height + toolbarHeight + borderWidth * 2));
            float zoom = Math.Min(1f, Math.Min(
                (work.Width * 0.85f - borderWidth * 2) / (float)bitmap.Width,
                (work.Height * 0.85f - toolbarHeight - borderWidth * 2) / (float)bitmap.Height));
            if (zoom < 1f)
            {
                display = new Size(
                    Math.Max(MinimumSize.Width, (int)Math.Round(bitmap.Width * zoom) + borderWidth * 2),
                    Math.Max(MinimumSize.Height, (int)Math.Round(bitmap.Height * zoom) + toolbarHeight + borderWidth * 2));
            }
            ClientSize = display;
            Size final = ClientSize;

            pictureBox = new HitPictureBox();
            pictureBox.EdgeHit = EdgeHitTest;
            pictureBox.Image = image;
            pictureBox.SizeMode = PictureBoxSizeMode.StretchImage;
            pictureBox.BackColor = Color.FromArgb(24, 26, 30);
            pictureBox.Bounds = new Rectangle(borderWidth, borderWidth,
                final.Width - borderWidth * 2, final.Height - toolbarHeight - borderWidth * 2);
            pictureBox.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pictureBox.Cursor = Cursors.SizeAll;
            pictureBox.MouseDown += DragStart;
            pictureBox.MouseMove += DragMove;
            pictureBox.MouseUp += DragEnd;
            Controls.Add(pictureBox);

            toolbar = new HitPanel();
            toolbar.EdgeHit = EdgeHitTest;
            toolbar.BackColor = Color.FromArgb(32, 35, 41);
            toolbar.Bounds = new Rectangle(borderWidth, final.Height - toolbarHeight - borderWidth,
                final.Width - borderWidth * 2, toolbarHeight);
            toolbar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            toolbar.MouseDown += DragStart;
            toolbar.MouseMove += DragMove;
            toolbar.MouseUp += DragEnd;

            statusLabel = new Label();
            statusLabel.AutoSize = false;
            statusLabel.AutoEllipsis = true;
            statusLabel.BackColor = Color.Transparent;
            statusLabel.ForeColor = Color.FromArgb(160, 168, 178);
            statusLabel.Font = new Font("Segoe UI", 8.5f);
            statusLabel.Text = image.Width + "×" + image.Height + "　拖边缘缩放　Esc 关闭";
            statusLabel.Bounds = new Rectangle(S(10), 0, S(60), toolbarHeight);
            statusLabel.Anchor = AnchorStyles.Left;

            int pad = S(10);
            int gap = S(8);
            int buttonHeight = S(24);
            int closeWidth = S(52);
            int saveWidth = S(86);
            closeButton = MakeButton("关闭", closeWidth, delegate { Close(); });
            saveButton = MakeButton("另存为...", saveWidth, delegate { SaveImage(); });
            closeButton.Location = new Point(final.Width - closeWidth - pad, (toolbarHeight - buttonHeight) / 2);
            saveButton.Location = new Point(closeButton.Left - gap - saveWidth, (toolbarHeight - buttonHeight) / 2);
            closeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            saveButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            int statusWidth = Math.Max(S(40), saveButton.Left - S(6) - S(10));
            statusLabel.Width = statusWidth;

            toolbar.Controls.Add(statusLabel);
            toolbar.Controls.Add(saveButton);
            toolbar.Controls.Add(closeButton);
            Controls.Add(toolbar);

            int x = preferredLocation.X;
            int y = preferredLocation.Y;
            if (x + Width > work.Right - S(8)) x = work.Right - S(8) - Width;
            if (y + Height > work.Bottom - S(8)) y = work.Bottom - S(8) - Height;
            if (x < work.Left + S(8)) x = work.Left + S(8);
            if (y < work.Top + S(8)) y = work.Top + S(8);
            Location = new Point(x, y);
        }

        private Button MakeButton(string text, int width, EventHandler onClick)
        {
            Button button = new Button();
            button.Text = text;
            button.Font = new Font("Segoe UI", 8.5f);
            button.Size = new Size(width, S(24));
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(72, 77, 86);
            button.BackColor = Color.FromArgb(58, 62, 70);
            button.ForeColor = Color.White;
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            button.Click += onClick;
            return button;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int inset = S(1);
            using (Pen pen = new Pen(Color.FromArgb(0, 120, 215), S(2)))
            {
                e.Graphics.DrawRectangle(pen, inset, inset,
                    ClientSize.Width - inset * 2 - 1, ClientSize.Height - inset * 2 - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084)
            {
                int hit = EdgeHitTest(m.LParam);
                if (hit != 0)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private int EdgeHitTest(IntPtr lParam)
        {
            int x = (short)((long)lParam & 0xFFFF);
            int y = (short)(((long)lParam >> 16) & 0xFFFF);
            int grip = S(Grip);
            bool inLeft = x - Left < grip;
            bool inRight = Right - 1 - x < grip;
            bool inTop = y - Top < grip;
            bool inBottom = Bottom - 1 - y < grip;
            if (inTop && inLeft) return HTTOPLEFT;
            if (inTop && inRight) return HTTOPRIGHT;
            if (inBottom && inLeft) return HTBOTTOMLEFT;
            if (inBottom && inRight) return HTBOTTOMRIGHT;
            if (inLeft) return HTLEFT;
            if (inRight) return HTRIGHT;
            if (inTop) return HTTOP;
            if (inBottom) return HTBOTTOM;
            return 0;
        }

        private sealed class HitPictureBox : PictureBox
        {
            public Func<IntPtr, int> EdgeHit;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0084 && EdgeHit != null)
                {
                    int hit = EdgeHit(m.LParam);
                    if (hit != 0)
                    {
                        m.Result = (IntPtr)hit;
                        return;
                    }
                }
                if (m.Msg == NativeMethods.WmNclButtonDown && EdgeHit != null)
                {
                    int ht = m.WParam.ToInt32();
                    if (ht >= HTLEFT && ht <= HTBOTTOMRIGHT)
                    {
                        Form parent = (Form)Parent;
                        if (parent != null)
                        {
                            NativeMethods.ReleaseCapture();
                            NativeMethods.SendMessage(parent.Handle, NativeMethods.WmNclButtonDown, m.WParam, m.LParam);
                            return;
                        }
                    }
                }
                base.WndProc(ref m);
            }
        }

        private sealed class HitPanel : Panel
        {
            public Func<IntPtr, int> EdgeHit;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0084 && EdgeHit != null)
                {
                    int hit = EdgeHit(m.LParam);
                    if (hit != 0)
                    {
                        m.Result = (IntPtr)hit;
                        return;
                    }
                }
                if (m.Msg == NativeMethods.WmNclButtonDown && EdgeHit != null)
                {
                    int ht = m.WParam.ToInt32();
                    if (ht >= HTLEFT && ht <= HTBOTTOMRIGHT)
                    {
                        Form parent = (Form)Parent;
                        if (parent != null)
                        {
                            NativeMethods.ReleaseCapture();
                            NativeMethods.SendMessage(parent.Handle, NativeMethods.WmNclButtonDown, m.WParam, m.LParam);
                            return;
                        }
                    }
                }
                base.WndProc(ref m);
            }
        }

        private void SaveImage()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "保存截图";
                dialog.Filter = "PNG 图片|*.png";
                dialog.FileName = "截图工具_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                string lastDir = LoadLastDir();
                if (lastDir != null && Directory.Exists(lastDir))
                {
                    dialog.InitialDirectory = lastDir;
                }
                else
                {
                    string pictures = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "截图工具");
                    try
                    {
                        Directory.CreateDirectory(pictures);
                    }
                    catch
                    {
                    }
                    dialog.InitialDirectory = pictures;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        image.Save(dialog.FileName, ImageFormat.Png);
                        RememberDir(Path.GetDirectoryName(dialog.FileName));
                        statusLabel.Text = "已保存：" + Path.GetFileName(dialog.FileName);
                        statusLabel.ForeColor = Color.FromArgb(158, 230, 150);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "保存失败：" + ex.Message, "截图工具",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        internal static string LoadLastDir()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return null;
                string line = File.ReadAllLines(ConfigPath, Encoding.UTF8).FirstOrDefault();
                if (string.IsNullOrWhiteSpace(line)) return null;
                return Directory.Exists(line.Trim()) ? line.Trim() : null;
            }
            catch
            {
                return null;
            }
        }

        private static void RememberDir(string directory)
        {
            try
            {
                File.WriteAllText(ConfigPath, directory, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private void DragStart(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            moving = true;
            moveCursor = Cursor.Position;
            moveForm = Location;
        }

        private void DragMove(object sender, MouseEventArgs e)
        {
            if (!moving) return;
            Location = new Point(
                moveForm.X + (Cursor.Position.X - moveCursor.X),
                moveForm.Y + (Cursor.Position.Y - moveCursor.Y));
        }

        private void DragEnd(object sender, MouseEventArgs e)
        {
            moving = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            DragStart(this, e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DragMove(this, e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            DragEnd(this, e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (topmostTimer != null)
            {
                topmostTimer.Stop();
                topmostTimer.Dispose();
            }
            pictureBox.Image = null;
            if (image != null) image.Dispose();
            base.OnFormClosed(e);
        }

        private int S(int value)
        {
            return (int)Math.Round(value * uiScale);
        }
    }

    internal static class SelfTest
    {
        public static int Run(string outputDirectory)
        {
            StringBuilder log = new StringBuilder();
            bool ok = true;
            try
            {
                Directory.CreateDirectory(outputDirectory);

                Rectangle virtualScreen = SystemInformation.VirtualScreen;
                log.AppendLine("virtual_screen=" + virtualScreen.Width + "x" + virtualScreen.Height);

                using (Bitmap shot = MainForm.CaptureScreen())
                {
                    string fullPath = Path.Combine(outputDirectory, "selftest_full.png");
                    shot.Save(fullPath, ImageFormat.Png);
                    log.AppendLine("capture=OK size=" + shot.Width + "x" + shot.Height +
                                   " bytes=" + new FileInfo(fullPath).Length);

                    int cropWidth = Math.Max(16, Math.Min(320, shot.Width / 2));
                    int cropHeight = Math.Max(16, Math.Min(200, shot.Height / 2));
                    Rectangle cropRect = new Rectangle(shot.Width / 4, shot.Height / 4, cropWidth, cropHeight);
                    using (Bitmap cropped = shot.Clone(cropRect, PixelFormat.Format32bppArgb))
                    {
                        string cropPath = Path.Combine(outputDirectory, "selftest_crop.png");
                        cropped.Save(cropPath, ImageFormat.Png);
                        log.AppendLine("crop=OK size=" + cropped.Width + "x" + cropped.Height);

                        string pinDir = Path.Combine(outputDirectory, "pin");
                        Directory.CreateDirectory(pinDir);
                        string pinPath = Path.Combine(pinDir, "pin_save.png");
                        cropped.Save(pinPath, ImageFormat.Png);
                        log.AppendLine("png_save=OK bytes=" + new FileInfo(pinPath).Length);
                        if (!File.Exists(pinPath)) ok = false;
                    }
                }
            }
            catch (Exception ex)
            {
                ok = false;
                log.AppendLine("exception=" + ex);
            }

            log.AppendLine("result=" + (ok ? "PASS" : "FAIL"));
            File.WriteAllText(Path.Combine(outputDirectory, "selftest_result.txt"), log.ToString(), Encoding.UTF8);
            return ok ? 0 : 1;
        }
    }
}
