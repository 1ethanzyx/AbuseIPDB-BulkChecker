// AbuseIPDB Bulk Checker - native Windows app (C# / WinForms, .NET Framework 4.x)
// Credit: https://github.com/krlplm/AbuseIPDB-bulkcheck/tree/master
//
// Build: double-click Build.bat (uses the C# compiler already included with Windows).

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("AbuseIPDB Bulk Checker")]
[assembly: System.Reflection.AssemblyDescription("Bulk IP reputation checker using the AbuseIPDB API")]
[assembly: System.Reflection.AssemblyVersion("2.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.1.0.0")]

namespace AbuseIPChecker
{
    // ================================================================ paths & settings
    static class Paths
    {
        public const string OutputFileName = "output.csv";
        public const string CreditUrl = "https://github.com/krlplm/AbuseIPDB-bulkcheck/tree/master";

        public static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbuseIPChecker"); }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(SettingsDir, "settings.json"); }
        }

        // C:\Users\<user>\Documents\OSINT\AbuseIPChecker
        public static string DefaultOutputFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"OSINT\AbuseIPChecker"); }
        }
    }

    class AppSettings
    {
        public string Theme { get; set; }
        public string OutputFolder { get; set; }
        public bool RememberKey { get; set; }
        public string ApiKeyEncrypted { get; set; }

        public AppSettings()
        {
            Theme = "Light";
            OutputFolder = Paths.DefaultOutputFolder;
            RememberKey = false;
            ApiKeyEncrypted = "";
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(Paths.SettingsFile))
                {
                    AppSettings s = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(Paths.SettingsFile));
                    if (s != null)
                    {
                        if (s.Theme != "Dark") s.Theme = "Light";
                        if (string.IsNullOrWhiteSpace(s.OutputFolder)) s.OutputFolder = Paths.DefaultOutputFolder;
                        if (s.ApiKeyEncrypted == null) s.ApiKeyEncrypted = "";
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Paths.SettingsDir);
                File.WriteAllText(Paths.SettingsFile, new JavaScriptSerializer().Serialize(this));
            }
            catch { }
        }
    }

    // API key is protected with Windows DPAPI: only the same Windows user on the same PC can decrypt it.
    static class KeyVault
    {
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }

        public static string Unprotect(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try
            {
                byte[] dec = ProtectedData.Unprotect(Convert.FromBase64String(b64), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(dec);
            }
            catch { return ""; }
        }
    }

    // ================================================================ drawing helpers
    static class Gfx
    {
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = radius * 2;
            d = Math.Min(d, Math.Min(r.Width, r.Height));
            if (d < 1) d = 1;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // a + (b - a) * t
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    // The app logo: a white magnifying glass on a dark blue gradient tile, drawn in code (also used as the window icon).
    static class LogoArt
    {
        public static void Draw(Graphics g, float w, float h)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            GraphicsState state = g.Save();
            g.ScaleTransform(w / 64f, h / 64f);

            using (GraphicsPath tile = Gfx.Round(new Rectangle(0, 0, 64, 64), 15))
            using (LinearGradientBrush grad = new LinearGradientBrush(new PointF(0, 0), new PointF(64, 64), Color.FromArgb(36, 92, 232), Color.FromArgb(10, 26, 92)))
            {
                g.FillPath(grad, tile);
            }

            using (Pen lens = new Pen(Color.White, 5f))
            {
                g.DrawEllipse(lens, 14f, 14f, 26f, 26f);
            }
            using (Pen handle = new Pen(Color.White, 6f))
            {
                handle.StartCap = LineCap.Round;
                handle.EndCap = LineCap.Round;
                g.DrawLine(handle, 37f, 37f, 49f, 49f);
            }
            using (SolidBrush dot = new SolidBrush(Color.White))
            {
                g.FillEllipse(dot, 24f, 24f, 6f, 6f);
            }

            g.Restore(state);
        }

        public static Icon MakeIcon()
        {
            using (Bitmap bmp = new Bitmap(64, 64))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    Draw(g, 64, 64);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }

    // ================================================================ custom controls
    class LogoControl : Control
    {
        public Color Surround = Color.White;

        public LogoControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(48, 48);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Surround);
            LogoArt.Draw(e.Graphics, Width, Height);
        }
    }

    // Rounded card / text-field container
    class RoundedPanel : Panel
    {
        public string Role = "card";   // "card" or "field"
        public int Radius = 12;
        public Color Fill = Color.White;
        public Color Outline = Color.LightGray;
        public Color ActiveOutline = Color.Blue;
        public bool Active;
        public TextBox Input;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Gfx.Round(r, Radius))
            using (SolidBrush b = new SolidBrush(Fill))
            using (Pen pen = new Pen(Active ? ActiveOutline : Outline, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
        }
    }

    class FlatButton : Button
    {
        public string Kind = "secondary";   // "primary", "secondary", "ghost"
        public Color Surround = Color.White;
        public Color Fill = Color.LightGray;
        public Color HoverFill = Color.Gray;
        public Color PressFill = Color.DarkGray;
        public Color Outline = Color.Empty;
        public Color TextColor = Color.Black;
        public Color DisabledText = Color.Gray;
        public int Radius = 10;
        bool hover, down;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surround);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = Fill;
            if (!Enabled) fill = Gfx.Mix(Fill, Surround, 0.55f);
            else if (down) fill = PressFill;
            else if (hover) fill = HoverFill;

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Gfx.Round(r, Radius))
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
                if (Outline != Color.Empty)
                {
                    using (Pen pen = new Pen(Outline, 1f)) { g.DrawPath(pen, path); }
                }
            }

            Color tc = Enabled ? TextColor : DisabledText;
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, tc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    class SlimProgress : Control
    {
        public Color Track = Color.LightGray;
        public Color Bar = Color.Blue;
        public Color Surround = Color.White;
        int min = 0, max = 100, val = 0;

        public SlimProgress()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 8;
        }

        public int Minimum { get { return min; } set { min = value; Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; Invalidate(); } }
        public int Value { get { return val; } set { val = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surround);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int rad = Height / 2;
            using (GraphicsPath track = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), rad))
            using (SolidBrush tb = new SolidBrush(Track))
            {
                g.FillPath(tb, track);
            }
            int range = max - min;
            if (range > 0 && val > min)
            {
                int w = (int)((Width - 1) * (double)(val - min) / range);
                if (w < Height) w = Height;
                if (w > Width - 1) w = Width - 1;
                using (GraphicsPath fill = Gfx.Round(new Rectangle(0, 0, w, Height - 1), rad))
                using (SolidBrush fb = new SolidBrush(Bar))
                {
                    g.FillPath(fb, fill);
                }
            }
        }
    }

    class ToggleSwitch : Control
    {
        public Color OnColor = Color.Blue;
        public Color OffColor = Color.Gray;
        public Color Knob = Color.White;
        public Color Surround = Color.White;
        bool isChecked;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surround);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath pill = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
            using (SolidBrush tb = new SolidBrush(isChecked ? OnColor : OffColor))
            {
                g.FillPath(tb, pill);
            }
            int d = Height - 6;
            int x = isChecked ? Width - d - 3 : 3;
            using (SolidBrush kb = new SolidBrush(Knob))
            {
                g.FillEllipse(kb, x, 3, d, d);
            }
        }
    }

    // ================================================================ theming
    class Palette
    {
        public Color Back, Card, Field, Border, Text, Muted, Button, Accent;
    }

    static class Theming
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static string Current = "Light";

        static Color C(string hex) { return ColorTranslator.FromHtml(hex); }

        public static Palette Get(string name)
        {
            if (name == "Dark")
            {
                return new Palette
                {
                    Back = C("#14161A"), Card = C("#1E2127"), Field = C("#15181D"), Border = C("#2D323B"),
                    Text = C("#E8EAED"), Muted = C("#8B93A1"), Button = C("#2A2F38"), Accent = C("#4D8DFF")
                };
            }
            return new Palette
            {
                Back = C("#F4F6F9"), Card = C("#FFFFFF"), Field = C("#F1F3F7"), Border = C("#E1E5EC"),
                Text = C("#14171C"), Muted = C("#6B7280"), Button = C("#E9ECF1"), Accent = C("#2F6BFF")
            };
        }

        public static void Apply(Form f, string theme)
        {
            Current = theme;
            Palette p = Get(theme);
            f.BackColor = p.Back;
            f.ForeColor = p.Text;
            ApplyChildren(f, p);
            if (f.IsHandleCreated) SetTitleBar(f);
        }

        static Color Under(Control parent, Palette p)
        {
            RoundedPanel rp = parent as RoundedPanel;
            return rp != null ? rp.Fill : p.Back;
        }

        static void ApplyChildren(Control parent, Palette p)
        {
            Color under = Under(parent, p);
            foreach (Control c in parent.Controls)
            {
                string tag = c.Tag as string;

                RoundedPanel rp = c as RoundedPanel;
                FlatButton fb = c as FlatButton;
                SlimProgress sp = c as SlimProgress;
                ToggleSwitch ts = c as ToggleSwitch;
                LogoControl lc = c as LogoControl;
                LinkLabel ll = c as LinkLabel;

                if (rp != null)
                {
                    rp.BackColor = under;
                    rp.Outline = p.Border;
                    rp.ActiveOutline = p.Accent;
                    rp.Fill = rp.Role == "card" ? p.Card : p.Field;
                    rp.Invalidate();
                }
                else if (fb != null)
                {
                    fb.Surround = under;
                    if (fb.Kind == "primary")
                    {
                        fb.Fill = p.Accent;
                        fb.HoverFill = Gfx.Mix(p.Accent, Color.White, 0.15f);
                        fb.PressFill = Gfx.Mix(p.Accent, Color.Black, 0.2f);
                        fb.Outline = Color.Empty;
                        fb.TextColor = Color.White;
                    }
                    else if (fb.Kind == "ghost")
                    {
                        fb.Fill = under;
                        fb.HoverFill = p.Button;
                        fb.PressFill = Gfx.Mix(p.Button, p.Text, 0.1f);
                        fb.Outline = p.Border;
                        fb.TextColor = p.Text;
                    }
                    else
                    {
                        fb.Fill = p.Button;
                        fb.HoverFill = Gfx.Mix(p.Button, p.Text, 0.08f);
                        fb.PressFill = Gfx.Mix(p.Button, p.Text, 0.16f);
                        fb.Outline = Color.Empty;
                        fb.TextColor = p.Text;
                    }
                    fb.DisabledText = p.Muted;
                    fb.Invalidate();
                }
                else if (sp != null)
                {
                    sp.Surround = under;
                    sp.Track = Gfx.Mix(p.Border, under, 0.0f);
                    sp.Bar = p.Accent;
                    sp.Invalidate();
                }
                else if (ts != null)
                {
                    ts.Surround = under;
                    ts.OnColor = p.Accent;
                    ts.OffColor = Gfx.Mix(p.Muted, under, 0.45f);
                    ts.Knob = Color.White;
                    ts.Invalidate();
                }
                else if (lc != null)
                {
                    lc.Surround = under;
                    lc.Invalidate();
                }
                else if (c is TextBoxBase)
                {
                    c.BackColor = (parent is RoundedPanel) ? under : p.Field;
                    c.ForeColor = p.Text;
                }
                else if (ll != null)
                {
                    ll.BackColor = under;
                    ll.LinkColor = p.Accent;
                    ll.ActiveLinkColor = Gfx.Mix(p.Accent, Color.White, 0.25f);
                    ll.VisitedLinkColor = p.Accent;
                }
                else if (c is Label)
                {
                    c.BackColor = under;
                    c.ForeColor = tag == "muted" ? p.Muted : p.Text;
                }
                else
                {
                    c.BackColor = under;
                    c.ForeColor = p.Text;
                }

                if (c.Controls.Count > 0) ApplyChildren(c, p);
            }
        }

        // Dark title bar on Windows 10 (1809+) and Windows 11
        public static void SetTitleBar(Form f)
        {
            try
            {
                int v = Current == "Dark" ? 1 : 0;
                DwmSetWindowAttribute(f.Handle, 20, ref v, 4);
                DwmSetWindowAttribute(f.Handle, 19, ref v, 4);
            }
            catch { }
        }
    }

    // ================================================================ UI factory helpers
    static class UI
    {
        public static Label Lbl(string text, int x, int y, int w, int h, string font = "Segoe UI", float size = 10f,
            FontStyle style = FontStyle.Regular, ContentAlignment align = ContentAlignment.MiddleLeft, string tag = null)
        {
            Label l = new Label();
            l.AutoSize = false;
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, h);
            l.TextAlign = align;
            l.Font = new Font(font, size, style);
            l.Tag = tag;
            return l;
        }

        public static LinkLabel Link(string text, int x, int y, int w, int h, float size = 9f, ContentAlignment align = ContentAlignment.MiddleLeft)
        {
            LinkLabel l = new LinkLabel();
            l.AutoSize = false;
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, h);
            l.TextAlign = align;
            l.Font = new Font("Segoe UI", size);
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.Cursor = Cursors.Hand;
            return l;
        }

        public static FlatButton Btn(string text, int x, int y, int w, int h, string kind = "secondary", float size = 10f, string font = "Segoe UI")
        {
            FlatButton b = new FlatButton();
            b.Kind = kind;
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.Font = new Font(font, size);
            return b;
        }

        public static RoundedPanel Card(int x, int y, int w, int h)
        {
            RoundedPanel p = new RoundedPanel();
            p.Role = "card";
            p.Radius = 14;
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);
            return p;
        }

        public static RoundedPanel Field(int x, int y, int w, int h, bool readOnly = false, bool password = false, bool multiline = false)
        {
            RoundedPanel p = new RoundedPanel();
            p.Role = "field";
            p.Radius = 9;
            p.Location = new Point(x, y);
            p.Size = new Size(w, h);

            TextBox t = new TextBox();
            t.BorderStyle = BorderStyle.None;
            t.Font = new Font(multiline ? "Consolas" : "Segoe UI", multiline ? 9.5f : 10f);
            t.ReadOnly = readOnly;
            t.Multiline = multiline;
            t.UseSystemPasswordChar = password;
            if (multiline)
            {
                t.ScrollBars = ScrollBars.Vertical;
                t.Location = new Point(12, 10);
                t.Size = new Size(w - 24, h - 20);
            }
            else
            {
                t.Width = w - 24;
                t.Location = new Point(12, (h - t.Height) / 2);
            }
            t.Enter += delegate { p.Active = true; p.Invalidate(); };
            t.Leave += delegate { p.Active = false; p.Invalidate(); };
            p.Click += delegate { t.Focus(); };
            p.Controls.Add(t);
            p.Input = t;
            return p;
        }
    }

    // ================================================================ settings dialog
    class SettingsForm : Form
    {
        ToggleSwitch darkToggle;
        RoundedPanel folderField;
        public string Theme { get; private set; }
        public string Folder { get; private set; }

        public SettingsForm(AppSettings s)
        {
            Text = "Settings";
            ClientSize = new Size(440, 340);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;

            Label heading = UI.Lbl("Settings", 24, 16, 300, 30, "Segoe UI Semibold", 15f);

            // Appearance card
            RoundedPanel appearance = UI.Card(24, 60, 392, 60);
            Label darkLbl = UI.Lbl("Dark mode", 16, 0, 250, 60, "Segoe UI", 10.5f);
            darkToggle = new ToggleSwitch();
            darkToggle.Location = new Point(392 - 16 - 44, 18);
            appearance.Controls.AddRange(new Control[] { darkLbl, darkToggle });

            // Output folder card
            RoundedPanel folderCard = UI.Card(24, 132, 392, 118);
            Label folderLbl = UI.Lbl("OUTPUT FOLDER", 16, 12, 200, 16, "Segoe UI Semibold", 8.5f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            LinkLabel reset = UI.Link("Reset to default", 392 - 16 - 120, 10, 120, 18, 8.5f, ContentAlignment.MiddleRight);
            folderField = UI.Field(16, 34, 270, 34, true);
            folderField.Input.Text = s.OutputFolder;
            FlatButton browse = UI.Btn("Browse", 294, 34, 82, 34);
            Label hint = UI.Lbl("Results are saved as " + Paths.OutputFileName + " in this folder. An existing file is archived with a timestamp, not overwritten.",
                16, 76, 360, 32, "Segoe UI", 8.5f, FontStyle.Regular, ContentAlignment.TopLeft, "muted");
            folderCard.Controls.AddRange(new Control[] { folderLbl, reset, folderField, browse, hint });

            // Credit
            LinkLabel credit = UI.Link("Credit: krlplm / AbuseIPDB-bulkcheck on GitHub", 24, 262, 392, 20, 9f);

            FlatButton cancel = UI.Btn("Cancel", 236, 292, 84, 36, "ghost");
            FlatButton save = UI.Btn("Save", 328, 292, 88, 36, "primary");

            Controls.AddRange(new Control[] { heading, appearance, folderCard, credit, cancel, save });

            darkToggle.Checked = (s.Theme == "Dark");
            darkToggle.CheckedChanged += delegate { Theming.Apply(this, darkToggle.Checked ? "Dark" : "Light"); };

            browse.Click += delegate
            {
                using (FolderBrowserDialog fb = new FolderBrowserDialog())
                {
                    fb.Description = "Select the folder where results will be saved";
                    fb.ShowNewFolderButton = true;
                    if (Directory.Exists(folderField.Input.Text)) fb.SelectedPath = folderField.Input.Text;
                    if (fb.ShowDialog(this) == DialogResult.OK) folderField.Input.Text = fb.SelectedPath;
                }
            };

            reset.LinkClicked += delegate { folderField.Input.Text = Paths.DefaultOutputFolder; };
            credit.LinkClicked += delegate { try { Process.Start(Paths.CreditUrl); } catch { } };

            save.Click += delegate
            {
                string folder = folderField.Input.Text.Trim();
                if (folder.Length == 0)
                {
                    MessageBox.Show(this, "Please choose an output folder.", "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try { Directory.CreateDirectory(folder); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not create or access that folder:\r\n" + ex.Message, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                Theme = darkToggle.Checked ? "Dark" : "Light";
                Folder = folder;
                DialogResult = DialogResult.OK;
            };

            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };

            AcceptButton = save;
            CancelButton = cancel;

            Theming.Apply(this, s.Theme);
            Shown += delegate { Theming.SetTitleBar(this); };
        }
    }

    // ================================================================ background job types
    class CheckJob
    {
        public string ApiKey;
        public List<string> Ips;
    }

    class ProgressInfo
    {
        public int Index;
        public int Total;
        public string Ip;
    }

    class CheckResult
    {
        public List<Dictionary<string, object>> Rows = new List<Dictionary<string, object>>();
        public int Failed;
        public int Processed;
        public int Total;
        public string AbortMessage;
    }

    // ================================================================ main window
    class MainForm : Form
    {
        static readonly string[] Columns =
        {
            "ipAddress", "abuseConfidenceScore", "isp", "domain", "countryCode", "totalReports",
            "lastReportedAt", "isPublic", "isWhitelisted", "usageType", "hostnames"
        };

        AppSettings settings;
        RoundedPanel apiField, csvField, outField, logField;
        CheckBox rememberKey;
        Label statusLabel;
        FlatButton settingsButton, bulkCheck;
        SlimProgress progress;
        BackgroundWorker worker;
        Stopwatch stopwatch = new Stopwatch();

        public MainForm()
        {
            settings = AppSettings.Load();

            Text = "AbuseIPDB Bulk Checker";
            Icon = LogoArt.MakeIcon();
            ClientSize = new Size(480, 756);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            // header
            LogoControl logo = new LogoControl();
            logo.Location = new Point(24, 18);
            Label title = UI.Lbl("AbuseIPDB Bulk Checker", 82, 20, 270, 26, "Segoe UI Semibold", 15f);
            Label subtitle = UI.Lbl("Bulk IP reputation lookup", 84, 47, 270, 18, "Segoe UI", 9f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            settingsButton = UI.Btn("Settings", 364, 26, 92, 34, "ghost");

            // input card
            RoundedPanel inputCard = UI.Card(24, 88, 432, 176);
            Label keyLbl = UI.Lbl("API KEY", 16, 12, 200, 16, "Segoe UI Semibold", 8.5f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            LinkLabel getKey = UI.Link("No key? Click here", 232, 10, 184, 18, 8.5f, ContentAlignment.MiddleRight);
            apiField = UI.Field(16, 32, 400, 34, false, true);
            rememberKey = new CheckBox();
            rememberKey.Text = "Remember API key (encrypted, this Windows user only)";
            rememberKey.Location = new Point(16, 72);
            rememberKey.Size = new Size(400, 22);
            rememberKey.Font = new Font("Segoe UI", 9f);
            Label csvLbl = UI.Lbl("CSV INPUT  -  ONE IP PER LINE", 16, 106, 300, 16, "Segoe UI Semibold", 8.5f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            csvField = UI.Field(16, 126, 298, 34);
            FlatButton browseCsv = UI.Btn("Browse", 322, 126, 94, 34);
            inputCard.Controls.AddRange(new Control[] { keyLbl, getKey, apiField, rememberKey, csvLbl, csvField, browseCsv });

            // output card
            RoundedPanel outputCard = UI.Card(24, 276, 432, 86);
            Label outLbl = UI.Lbl("RESULTS SAVED TO", 16, 12, 300, 16, "Segoe UI Semibold", 8.5f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            outField = UI.Field(16, 34, 298, 34, true);
            FlatButton openFolder = UI.Btn("Open folder", 322, 34, 94, 34);
            outputCard.Controls.AddRange(new Control[] { outLbl, outField, openFolder });

            // run + progress + log
            bulkCheck = UI.Btn("RUN", 24, 378, 432, 48, "primary", 12f, "Segoe UI Semibold");
            progress = new SlimProgress();
            progress.Location = new Point(24, 442);
            progress.Size = new Size(432, 8);
            statusLabel = UI.Lbl("Ready", 24, 456, 432, 20, "Segoe UI", 9f, FontStyle.Regular, ContentAlignment.MiddleLeft, "muted");
            logField = UI.Field(24, 482, 432, 200, true, false, true);

            FlatButton exit = UI.Btn("RUN AWAY", 24, 698, 432, 40, "ghost", 10f, "Segoe UI Semibold");

            Controls.AddRange(new Control[]
            {
                logo, title, subtitle, settingsButton, inputCard, outputCard,
                bulkCheck, progress, statusLabel, logField, exit
            });

            worker = new BackgroundWorker();
            worker.WorkerReportsProgress = true;
            worker.DoWork += Worker_DoWork;
            worker.ProgressChanged += Worker_ProgressChanged;
            worker.RunWorkerCompleted += Worker_Completed;

            settingsButton.Click += delegate { ShowSettings(); };
            getKey.LinkClicked += delegate { try { Process.Start("https://www.abuseipdb.com/account/api"); } catch { } };
            browseCsv.Click += delegate { BrowseCsv(); };
            openFolder.Click += delegate { OpenOutputFolder(); };
            bulkCheck.Click += delegate { StartCheck(); };
            exit.Click += delegate { Close(); };
            Shown += delegate { Theming.SetTitleBar(this); };

            rememberKey.Checked = settings.RememberKey;
            if (settings.RememberKey) apiField.Input.Text = KeyVault.Unprotect(settings.ApiKeyEncrypted);
            UpdateOutputPath();
            Theming.Apply(this, settings.Theme);
        }

        // ------------------------------------------------------------ helpers
        void UpdateOutputPath()
        {
            outField.Input.Text = Path.Combine(settings.OutputFolder, Paths.OutputFileName);
        }

        void AddLog(string text)
        {
            logField.Input.AppendText(text + "\r\n");
        }

        void Warn(string text, string title)
        {
            MessageBox.Show(this, text, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void ShowSettings()
        {
            using (SettingsForm dlg = new SettingsForm(settings))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    settings.Theme = dlg.Theme;
                    settings.OutputFolder = dlg.Folder;
                    settings.Save();
                    UpdateOutputPath();
                }
            }
            Theming.Apply(this, settings.Theme);
        }

        void BrowseCsv()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Select a CSV of IP addresses";
                d.Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*";
                if (d.ShowDialog(this) == DialogResult.OK) csvField.Input.Text = d.FileName;
            }
        }

        void OpenOutputFolder()
        {
            try
            {
                Directory.CreateDirectory(settings.OutputFolder);
                Process.Start("explorer.exe", "\"" + settings.OutputFolder + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open the output folder:\r\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static bool IsValidIp(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char ch in s)
            {
                if (!(Uri.IsHexDigit(ch) || ch == ':' || ch == '.')) return false;
            }
            bool hasColon = s.IndexOf(':') >= 0;
            if (!hasColon && s.Split('.').Length != 4) return false; // stops "1" or "1.2" being accepted as IPv4
            IPAddress parsed;
            return IPAddress.TryParse(s, out parsed);
        }

        // ------------------------------------------------------------ run
        void StartCheck()
        {
            string apiKey = apiField.Input.Text.Trim();
            string csvPath = csvField.Input.Text.Trim();

            if (apiKey.Length == 0) { Warn("Please enter your AbuseIPDB API key.", "Missing API key"); return; }
            if (csvPath.Length == 0 || !File.Exists(csvPath)) { Warn("Please select a valid CSV input file.", "Missing input file"); return; }

            try { Directory.CreateDirectory(settings.OutputFolder); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not create the output folder:\r\n" + ex.Message + "\r\n\r\nChange it in Settings.",
                    "Output folder error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            settings.RememberKey = rememberKey.Checked;
            settings.ApiKeyEncrypted = rememberKey.Checked ? KeyVault.Protect(apiKey) : "";
            settings.Save();

            List<string> lines;
            try
            {
                lines = File.ReadAllLines(csvPath)
                    .Select(l => l.Split(',')[0].Trim().Trim('"').Trim())
                    .Where(l => l.Length > 0 && !l.Equals("ip", StringComparison.OrdinalIgnoreCase) && !l.Equals("ip address", StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not read the input file:\r\n" + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<string> valid = lines.Where(IsValidIp).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<string> invalid = lines.Where(l => !IsValidIp(l)).ToList();

            logField.Input.Text = "";
            if (valid.Count == 0) { Warn("No valid IP addresses were found in that file.", "Nothing to check"); return; }

            bulkCheck.Enabled = false;
            settingsButton.Enabled = false;
            progress.Minimum = 0;
            progress.Maximum = valid.Count;
            progress.Value = 0;

            stopwatch.Reset();
            stopwatch.Start();
            AddLog("Started check of " + valid.Count + " unique IPs at " + DateTime.Now.ToString("HH:mm:ss"));
            if (invalid.Count > 0)
            {
                AddLog("Skipped " + invalid.Count + " invalid line(s): " + string.Join(", ", invalid.Take(3).ToArray()) + (invalid.Count > 3 ? ", ..." : ""));
            }

            worker.RunWorkerAsync(new CheckJob { ApiKey = apiKey, Ips = valid });
        }

        void Worker_DoWork(object sender, DoWorkEventArgs e)
        {
            CheckJob job = (CheckJob)e.Argument;
            BackgroundWorker bw = (BackgroundWorker)sender;
            CheckResult result = new CheckResult();
            result.Total = job.Ips.Count;
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;

            for (int i = 0; i < job.Ips.Count; i++)
            {
                string ip = job.Ips[i];
                bw.ReportProgress(0, new ProgressInfo { Index = i + 1, Total = job.Ips.Count, Ip = ip });
                bool abort = false;

                try
                {
                    string json = Fetch(ip, job.ApiKey);
                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                    Dictionary<string, object> data = root != null && root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                    if (data == null) throw new Exception("Unexpected response from AbuseIPDB");
                    result.Rows.Add(data);
                }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    int code = r != null ? (int)r.StatusCode : 0;
                    if (code == 401 || code == 403)
                    {
                        result.AbortMessage = "ERROR: API key was rejected (HTTP " + code + "). Check the key and try again.";
                        abort = true;
                    }
                    else if (code == 429)
                    {
                        result.AbortMessage = "ERROR: AbuseIPDB rate limit reached (HTTP 429). Saving what was collected so far.";
                        abort = true;
                    }
                    else
                    {
                        result.Failed++;
                        bw.ReportProgress(0, "Failed: " + ip + " - " + ex.Message);
                    }
                }
                catch (Exception ex)
                {
                    result.Failed++;
                    bw.ReportProgress(0, "Failed: " + ip + " - " + ex.Message);
                }

                result.Processed = i + 1;
                if (abort) break;
            }

            e.Result = result;
        }

        static string Fetch(string ip, string apiKey)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.abuseipdb.com/api/v2/check?ipAddress=" + Uri.EscapeDataString(ip));
            req.Method = "GET";
            req.Accept = "application/json";
            req.Headers["Key"] = apiKey;
            req.UserAgent = "AbuseIPChecker/2.1";
            req.Timeout = 30000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            ProgressInfo pi = e.UserState as ProgressInfo;
            if (pi != null)
            {
                progress.Maximum = pi.Total;
                progress.Value = Math.Max(0, Math.Min(pi.Index - 1, pi.Total));
                statusLabel.Text = "Checking " + pi.Index + " of " + pi.Total + "  -  " + pi.Ip;
                return;
            }
            string msg = e.UserState as string;
            if (msg != null) AddLog(msg);
        }

        void Worker_Completed(object sender, RunWorkerCompletedEventArgs e)
        {
            stopwatch.Stop();
            bulkCheck.Enabled = true;
            settingsButton.Enabled = true;

            if (e.Error != null)
            {
                AddLog("ERROR: " + e.Error.Message);
                statusLabel.Text = "Error";
                return;
            }

            CheckResult result = (CheckResult)e.Result;
            progress.Value = Math.Min(result.Processed, progress.Maximum);
            if (result.AbortMessage != null) AddLog(result.AbortMessage);

            if (result.Rows.Count > 0)
            {
                try
                {
                    string outFile = Path.Combine(settings.OutputFolder, Paths.OutputFileName);
                    if (File.Exists(outFile))
                    {
                        string stamp = File.GetLastWriteTime(outFile).ToString("yyyyMMdd_HHmmss");
                        string archive = Path.Combine(settings.OutputFolder, "output_" + stamp + ".csv");
                        if (File.Exists(archive)) File.Delete(archive);
                        File.Move(outFile, archive);
                        AddLog("Previous results archived as " + Path.GetFileName(archive));
                    }
                    WriteCsv(outFile, result.Rows);
                    AddLog("Saved " + result.Rows.Count + " result(s) to:");
                    AddLog(outFile);
                }
                catch (Exception ex)
                {
                    AddLog("ERROR saving results: " + ex.Message);
                }
            }
            else
            {
                AddLog("No results were collected, so no file was written.");
            }

            TimeSpan t = stopwatch.Elapsed;
            double perIp = result.Processed > 0 ? Math.Round(t.TotalSeconds / result.Processed, 2) : 0;
            AddLog("");
            AddLog("Completed check at " + DateTime.Now.ToString("HH:mm:ss"));
            AddLog("Time elapsed: " + (int)Math.Floor(t.TotalMinutes) + " min " + t.Seconds + " sec");
            AddLog("Average per IP: " + perIp.ToString(System.Globalization.CultureInfo.InvariantCulture) + " sec");
            if (result.Failed > 0) AddLog(result.Failed + " IP(s) failed - see messages above.");
            statusLabel.Text = "Done - " + result.Rows.Count + " of " + result.Total + " checked";
        }

        // ------------------------------------------------------------ CSV output
        static void WriteCsv(string path, List<Dictionary<string, object>> rows)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Join(",", Columns));
            foreach (Dictionary<string, object> row in rows)
            {
                List<string> cells = new List<string>();
                foreach (string col in Columns)
                {
                    object v;
                    row.TryGetValue(col, out v);
                    cells.Add(CsvEscape(Format(v)));
                }
                sb.AppendLine(string.Join(",", cells.ToArray()));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        static string Format(object o)
        {
            if (o == null) return "";
            string s = o as string;
            if (s != null) return s;
            if (o is bool) return (bool)o ? "True" : "False";
            IEnumerable list = o as IEnumerable;
            if (list != null)
            {
                List<string> parts = new List<string>();
                foreach (object x in list) parts.Add(Format(x));
                return string.Join(";", parts.ToArray());
            }
            return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
        }

        static string CsvEscape(string v)
        {
            if (v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0) return "\"" + v.Replace("\"", "\"\"") + "\"";
            return v;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
