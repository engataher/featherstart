// Featherstart UI: WPF window loaded from embedded XAML, tray icon, global hotkey, theme handling.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

[assembly: AssemblyTitle("Featherstart")]
[assembly: AssemblyProduct("Featherstart")]
[assembly: AssemblyDescription("Startup control, one-key memory cleanup and local AI model unloading for Windows")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Featherstart contributors. MIT License.")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace Featherstart
{
    public class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void On(string n)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(n));
        }
    }

    public class StartupItem : Bindable
    {
        internal StartupEntry Entry;
        internal Func<StartupItem, bool, bool> Changer;
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public ImageSource Icon { get; set; }
        string mem; public string MemoryText { get { return mem; } set { mem = value; On("MemoryText"); } }
        bool running; public bool IsRunning { get { return running; } set { running = value; On("IsRunning"); } }
        bool allowed;
        public bool Allowed
        {
            get { return allowed; }
            set
            {
                if (value == allowed) return;
                if (Changer != null && !Changer(this, value))
                {
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate { On("Allowed"); }));
                    return;
                }
                allowed = value; On("Allowed"); On("AllowedText");
            }
        }
        public void SetAllowed(bool v) { allowed = v; On("Allowed"); On("AllowedText"); }
        public string AllowedText { get { return allowed ? "On" : "Off"; } }
    }

    public class RunningItem : Bindable
    {
        internal AppGroup Group;
        internal Func<RunningItem, bool, bool> Changer;
        public string Name { get; set; }
        string sub; public string Subtitle { get { return sub; } set { sub = value; On("Subtitle"); } }
        public ImageSource Icon { get; set; }
        public long Bytes { get; set; }
        string mem; public string MemoryText { get { return mem; } set { mem = value; On("MemoryText"); } }
        double bar; public double BarWidth { get { return bar; } set { bar = value; On("BarWidth"); } }
        bool starts;
        public bool StartsWithWindows
        {
            get { return starts; }
            set
            {
                if (value == starts) return;
                if (Changer != null && !Changer(this, value))
                {
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate { On("StartsWithWindows"); }));
                    return;
                }
                starts = value; On("StartsWithWindows"); On("StartsText");
            }
        }
        public void SetStarts(bool v) { starts = v; On("StartsWithWindows"); On("StartsText"); }
        public string StartsText { get { return starts ? "On" : "Off"; } }
    }

    static class Fmt
    {
        public static string Size(long bytes)
        {
            double mb = bytes / 1048576.0;
            if (mb >= 1024) return (mb / 1024).ToString("0.0", CultureInfo.CurrentCulture) + " GB";
            return mb.ToString("N0", CultureInfo.CurrentCulture) + " MB";
        }
        public static string MB(long mb) { return Size(mb * 1048576L); }
    }

    class Shell
    {
        public const string AppName = "Featherstart";
        const int HOTKEY_ID = 0xF5A7;

        readonly Window win;
        readonly bool startHidden;
        readonly string exePath = Assembly.GetExecutingAssembly().Location;
        readonly bool isAdmin = Native.IsAdmin();
        readonly ObservableCollection<StartupItem> startupItems = new ObservableCollection<StartupItem>();
        readonly ObservableCollection<RunningItem> runningItems = new ObservableCollection<RunningItem>();
        readonly Dictionary<string, ImageSource> iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, FileVersionInfo> infoCache = new Dictionary<string, FileVersionInfo>(StringComparer.OrdinalIgnoreCase);
        List<StartupEntry> entries = new List<StartupEntry>();
        WinForms.NotifyIcon tray;
        WinForms.ToolStripMenuItem trayFreeItem;
        DispatcherTimer memTimer, listTimer, toastTimer;
        Action dialogAction;
        bool reallyQuit, cleaning, aiBusy, shownTrayHint, dark;
        string filter = "";

        T F<T>(string name) where T : class { return (T)win.FindName(name); }

        public Shell(bool hidden)
        {
            startHidden = hidden;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                win = (Window)XamlReader.Load(s);

            ApplyTheme(ReadDarkMode());
            BitmapFrame appIcon = LoadAppIcon();
            if (appIcon != null) { win.Icon = appIcon; F<Image>("AppIcon").Source = appIcon; }
            if (isAdmin) { F<Border>("AdminPill").Visibility = Visibility.Visible; win.Title = AppName + " (Administrator)"; }

            ListBox sl = F<ListBox>("StartupList"), rl = F<ListBox>("RunningList");
            sl.ItemsSource = startupItems;
            rl.ItemsSource = runningItems;
            ICollectionView sv = CollectionViewSource.GetDefaultView(startupItems);
            sv.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
            sv.Filter = o => Matches(((StartupItem)o).Name, ((StartupItem)o).Subtitle);
            ICollectionView rv = CollectionViewSource.GetDefaultView(runningItems);
            rv.SortDescriptions.Add(new SortDescription("Bytes", ListSortDirection.Descending));
            rv.Filter = o => Matches(((RunningItem)o).Name, ((RunningItem)o).Subtitle);

            F<Button>("BtnFree").Click += delegate { FreeMemory(); };
            F<Button>("BtnAi").Click += delegate { UnloadAi(); };
            F<Button>("BtnElevate").Click += delegate { RestartAsAdmin(); };
            F<Button>("DlgCancel").Click += delegate { CloseDialog(); };
            F<Button>("DlgOk").Click += delegate { Action a = dialogAction; CloseDialog(); if (a != null) a(); };
            F<RadioButton>("TabStartup").Checked += delegate { SwitchTab(); };
            F<RadioButton>("TabRunning").Checked += delegate { SwitchTab(); };
            F<TextBox>("Filter").TextChanged += delegate { filter = F<TextBox>("Filter").Text.Trim(); sv.Refresh(); rv.Refresh(); UpdateEmpty(); };
            rl.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnRowButton));
            rl.KeyDown += delegate (object o, KeyEventArgs e) { if (e.Key == Key.Delete && rl.SelectedItem != null) ConfirmEnd((RunningItem)rl.SelectedItem); };

            CheckBox self = F<CheckBox>("ChkSelf");
            self.IsChecked = StartupManager.SelfStartEnabled(AppName);
            self.Checked += delegate { SetSelfStart(true); };
            self.Unchecked += delegate { SetSelfStart(false); };

            win.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && F<Grid>("Dialog").Visibility == Visibility.Visible) { CloseDialog(); e.Handled = true; }
                else if (e.Key == Key.F5) { Reload(); e.Handled = true; }
                else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { F<TextBox>("Filter").Focus(); e.Handled = true; }
            };
            win.SourceInitialized += delegate { OnSourceInitialized(); };
            win.Closing += OnClosing;
            win.IsVisibleChanged += delegate { if (win.IsVisible) { Reload(); listTimer.Start(); } else listTimer.Stop(); };
            SystemEvents.UserPreferenceChanged += delegate (object o, UserPreferenceChangedEventArgs e)
            {
                if (e.Category == UserPreferenceCategory.General)
                    win.Dispatcher.BeginInvoke(new Action(delegate { bool d = ReadDarkMode(); if (d != dark) { ApplyTheme(d); ApplyTitleBar(); } }));
            };

            BuildTray();

            memTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            memTimer.Tick += delegate { UpdateMemory(); };
            memTimer.Start();
            listTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            listTimer.Tick += delegate { RefreshRunningNumbers(); };
            toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            toastTimer.Tick += delegate { toastTimer.Stop(); Fade(F<Border>("Toast"), 0); };
            UpdateMemory();
            SetStatus("Startup changes apply the next time you sign in.");
        }

        // Renders the window to a PNG and quits. Used for screenshots: --snapshot file.png [dark|light] [running]
        public void Snapshot(string file, string theme, bool running)
        {
            if (theme == "dark") ApplyTheme(true);
            if (theme == "light") ApplyTheme(false);
            if (running) F<RadioButton>("TabRunning").IsChecked = true;
            win.ShowInTaskbar = false;
            win.Left = -4000;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Show();
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += delegate
            {
                t.Stop();
                UpdateMemory();
                win.UpdateLayout();
                FrameworkElement root = (FrameworkElement)win.Content;
                double scale = 1.5;
                RenderTargetBitmap bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                    dc.DrawRectangle((Brush)win.Resources["Bg"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                bmp.Render(dv);
                bmp.Render(root);
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (FileStream fs = File.Create(file)) enc.Save(fs);
                Quit();
            };
            t.Start();
        }

        public void Start()
        {
            if (startHidden) new WindowInteropHelper(win).EnsureHandle();
            else win.Show();
        }

        public void ShowWindow()
        {
            if (!win.IsVisible) win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Activate();
        }

        // ---------------------------------------------------------------- theme
        static bool ReadDarkMode()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch { return false; }
        }

        void ApplyTheme(bool isDark)
        {
            dark = isDark;
            string[][] t = isDark ? new[] {
                new[]{"Bg","#1C1C1B"}, new[]{"Surface","#262625"}, new[]{"SurfaceHover","#2E2E2D"}, new[]{"Selected","#213A33"},
                new[]{"Stroke","#363634"}, new[]{"Divider","#30302F"}, new[]{"Text","#F2F2F0"}, new[]{"TextSub","#B4B4AE"},
                new[]{"TextMuted","#85857F"}, new[]{"Accent","#5FC4A6"}, new[]{"AccentHover","#74D0B4"}, new[]{"OnAccent","#0E2620"},
                new[]{"Warn","#E0A23A"}, new[]{"Danger","#C4392B"}, new[]{"DangerHover","#D44A3B"}, new[]{"DangerText","#FF8A7A"},
                new[]{"DangerSoft","#3A2422"}, new[]{"Track","#343432"}, new[]{"Scroll","#4A4A47"}, new[]{"InfoBg","#33291A"},
                new[]{"InfoStroke","#4D3D22"}, new[]{"ToastBg","#F2F2F0"}, new[]{"ToastText","#1C1C1A"} }
            : new[] {
                new[]{"Bg","#F3F3F1"}, new[]{"Surface","#FFFFFF"}, new[]{"SurfaceHover","#F5F5F3"}, new[]{"Selected","#E6F0EC"},
                new[]{"Stroke","#E3E3E0"}, new[]{"Divider","#EDEDEA"}, new[]{"Text","#1C1C1A"}, new[]{"TextSub","#5E5E5A"},
                new[]{"TextMuted","#8A8A85"}, new[]{"Accent","#1F6F5C"}, new[]{"AccentHover","#195C4C"}, new[]{"OnAccent","#FFFFFF"},
                new[]{"Warn","#A15C07"}, new[]{"Danger","#B42318"}, new[]{"DangerHover","#9A1D14"}, new[]{"DangerText","#B42318"},
                new[]{"DangerSoft","#FCEBEA"}, new[]{"Track","#E8E8E5"}, new[]{"Scroll","#C8C8C4"}, new[]{"InfoBg","#FFF7E6"},
                new[]{"InfoStroke","#F2DDB0"}, new[]{"ToastBg","#1F1F1D"}, new[]{"ToastText","#FFFFFF"} };
            foreach (string[] kv in t)
            {
                SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(kv[1]));
                b.Freeze();
                win.Resources[kv[0]] = b;
            }
            UpdateMemory();
        }

        void ApplyTitleBar()
        {
            IntPtr hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;
            int on = dark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, 20, ref on, 4);                     // immersive dark mode
            Color bg = ((SolidColorBrush)win.Resources["Bg"]).Color;
            int caption = bg.R | (bg.G << 8) | (bg.B << 16);
            Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4);                // caption colour (Windows 11)
            Color stroke = ((SolidColorBrush)win.Resources["Stroke"]).Color;
            int border = stroke.R | (stroke.G << 8) | (stroke.B << 16);
            Native.DwmSetWindowAttribute(hwnd, 34, ref border, 4);                 // border colour (Windows 11)
        }

        static BitmapFrame LoadAppIcon()
        {
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
                return s == null ? null : BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- window plumbing
        void OnSourceInitialized()
        {
            ApplyTitleBar();
            HwndSource src = HwndSource.FromHwnd(new WindowInteropHelper(win).Handle);
            src.AddHook(WndProc);
            RegisterHotkey(src.Handle);
        }

        // First free shortcut wins; the keycaps, tray menu and tooltip all show the one in use.
        static readonly object[][] HotkeyChoices = {
            new object[] { 0x2u | 0x1u, 0x4Du, new[] { "Ctrl", "Alt", "M" } },
            new object[] { 0x2u | 0x1u, 0x46u, new[] { "Ctrl", "Alt", "F" } },
            new object[] { 0x2u | 0x4u | 0x1u, 0x4Du, new[] { "Ctrl", "Shift", "Alt", "M" } },
            new object[] { 0x2u | 0x1u, 0x7Bu, new[] { "Ctrl", "Alt", "F12" } },
        };
        uint hkMods, hkKey;
        public string HotkeyText = "";

        void RegisterHotkey(IntPtr hwnd)
        {
            foreach (object[] c in HotkeyChoices)
            {
                if (Native.RegisterHotKey(hwnd, HOTKEY_ID, (uint)c[0] | 0x4000, (uint)c[1]))
                {
                    hkMods = (uint)c[0]; hkKey = (uint)c[1];
                    string[] keys = (string[])c[2];
                    HotkeyText = string.Join("+", keys);
                    F<ItemsControl>("KeyCaps").ItemsSource = keys;
                    tray.Text = AppName + " - " + HotkeyText + " frees memory";
                    trayFreeItem.Text = "Free memory now        " + HotkeyText;
                    return;
                }
            }
            HotkeyText = "";
            F<ItemsControl>("KeyCaps").ItemsSource = new[] { "no shortcut free" };
            SetStatus("Every shortcut Featherstart tries is taken by other apps. The button still works.");
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312 && wParam.ToInt32() == HOTKEY_ID) { FreeMemory(); handled = true; }
            return IntPtr.Zero;
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (!reallyQuit)
            {
                e.Cancel = true;
                win.Hide();
                if (!shownTrayHint)
                {
                    shownTrayHint = true;
                    tray.ShowBalloonTip(3000, AppName + " is still running", (HotkeyText.Length > 0 ? HotkeyText + " frees memory. " : "") + "Right-click the tray icon to quit.", WinForms.ToolTipIcon.None);
                }
                return;
            }
            Native.UnregisterHotKey(new WindowInteropHelper(win).Handle, HOTKEY_ID);
            tray.Visible = false;
            tray.Dispose();
        }

        public void Quit()
        {
            reallyQuit = true;
            win.Close();
            Application.Current.Shutdown();
        }

        void BuildTray()
        {
            System.Drawing.Icon ico = null;
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
                if (s != null) ico = new System.Drawing.Icon(s, WinForms.SystemInformation.SmallIconSize);
            }
            catch { }
            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Open " + AppName, null, delegate { ShowWindow(); });
            trayFreeItem = new WinForms.ToolStripMenuItem("Free memory now", null, delegate { FreeMemory(); });
            menu.Items.Add(trayFreeItem);
            menu.Items.Add("Unload local AI models", null, delegate { ShowWindow(); UnloadAi(); });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { Quit(); });
            tray = new WinForms.NotifyIcon
            {
                Icon = ico ?? System.Drawing.SystemIcons.Application,
                Text = AppName,
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.MouseClick += delegate (object o, WinForms.MouseEventArgs e) { if (e.Button == WinForms.MouseButtons.Left) ShowWindow(); };
        }

        // ---------------------------------------------------------------- feedback
        void SetStatus(string s) { F<TextBlock>("StatusText").Text = s; }

        void Toast(string text)
        {
            if (!win.IsVisible)
            {
                tray.ShowBalloonTip(3500, AppName, text, WinForms.ToolTipIcon.None);
                return;
            }
            F<TextBlock>("ToastText").Text = text;
            Fade(F<Border>("Toast"), 1);
            toastTimer.Stop();
            toastTimer.Start();
        }

        static void Fade(UIElement el, double to)
        {
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)));
        }

        void Confirm(string title, string body, IEnumerable<string> items, string action, Action onConfirm)
        {
            F<TextBlock>("DlgTitle").Text = title;
            F<TextBlock>("DlgBody").Text = body;
            List<string> list = items == null ? new List<string>() : items.ToList();
            F<ItemsControl>("DlgItems").ItemsSource = list;
            F<Border>("DlgListBox").Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            F<Button>("DlgOk").Content = action;
            dialogAction = onConfirm;
            F<Grid>("Dialog").Visibility = Visibility.Visible;
            F<Button>("DlgCancel").Focus();
        }

        void CloseDialog()
        {
            F<Grid>("Dialog").Visibility = Visibility.Collapsed;
            dialogAction = null;
        }

        // ---------------------------------------------------------------- memory card
        void UpdateMemory()
        {
            if (win == null || win.FindName("FreeBig") == null) return;
            ulong total, avail;
            Native.Memory(out total, out avail);
            double used = total == 0 ? 0 : 1.0 - (double)avail / total;
            F<Run>("FreeBig").Text = (avail / 1024.0).ToString("0.0", CultureInfo.CurrentCulture);
            F<TextBlock>("MemDetail").Text = string.Format(CultureInfo.CurrentCulture, "{0:0.0} of {1:0.0} GB in use  ·  {2:0}%",
                (total - avail) / 1024.0, total / 1024.0, used * 100);
            Grid host = F<Grid>("BarHost");
            Border bar = F<Border>("BarUsed");
            double w = host.ActualWidth > 0 ? host.ActualWidth : 500;
            bar.Width = Math.Max(8, w * used);
            bar.Background = (Brush)win.Resources[used >= 0.9 ? "Danger" : used >= 0.75 ? "Warn" : "Accent"];
        }

        void FreeMemory()
        {
            if (cleaning) return;
            cleaning = true;
            Button b = F<Button>("BtnFree");
            b.IsEnabled = false;
            b.Content = "Freeing...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                CleanResult r = null;
                string error = null;
                try { r = MemoryCleaner.Clean(); } catch (Exception ex) { error = ex.Message; }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    cleaning = false;
                    b.IsEnabled = true;
                    b.Content = "Free memory";
                    UpdateMemory();
                    if (error != null) { Toast("Couldn't free memory: " + error); return; }
                    string msg = r.FreedMB >= 64 ? "Freed " + Fmt.MB(r.FreedMB) + "." : "Memory was already lean. Nothing worth freeing.";
                    if (!r.Elevated) msg += " As administrator it can also clear the file cache.";
                    Toast(msg);
                    SetStatus("Last cleanup " + DateTime.Now.ToString("t", CultureInfo.CurrentCulture) + ": " + (r.FreedMB >= 0 ? "+" : "") + Fmt.MB(r.FreedMB));
                    if (win.IsVisible) RefreshRunningNumbers();
                }));
            });
        }

        // ---------------------------------------------------------------- local AI
        void UnloadAi()
        {
            if (aiBusy) return;
            aiBusy = true;
            Button b = F<Button>("BtnAi");
            b.IsEnabled = false;
            b.Content = "Checking...";
            ulong before = Native.AvailableMB();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> log = new List<string>();
                List<AiProc> procs = new List<AiProc>();
                try { log = LocalAI.SoftUnload(); procs = LocalAI.Find(); } catch (Exception ex) { log.Add("Error: " + ex.Message); }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    aiBusy = false;
                    b.IsEnabled = true;
                    b.Content = "Unload local AI models";
                    if (procs.Count > 0)
                    {
                        string body = (log.Count > 0 ? string.Join(". ", log) + ". " : "")
                            + "These local AI processes are still holding memory. Ending them stops any chat or generation in progress.";
                        Confirm("End local AI processes?", body, procs.Select(p => p.Label), "End processes", delegate
                        {
                            foreach (AiProc p in procs) { try { LocalAI.Kill(p.Pid); } catch { } }
                            ReportAi(log.Count + procs.Count, before);
                        });
                    }
                    else if (log.Count > 0) ReportAi(log.Count, before);
                    else Toast("No local AI models are loaded.");
                }));
            });
        }

        void ReportAi(int actions, ulong before)
        {
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            t.Tick += delegate
            {
                t.Stop();
                long freed = (long)Native.AvailableMB() - (long)before;
                Toast(freed >= 64 ? "Local AI unloaded. Freed " + Fmt.MB(freed) + "." : "Local AI unloaded.");
                UpdateMemory();
                Reload();
            };
            t.Start();
        }

        // ---------------------------------------------------------------- lists
        bool Matches(string a, string b)
        {
            if (filter.Length == 0) return true;
            return (a ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || (b ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void SwitchTab()
        {
            bool startup = F<RadioButton>("TabStartup").IsChecked == true;
            F<Grid>("StartupPane").Visibility = startup ? Visibility.Visible : Visibility.Collapsed;
            F<Grid>("RunningPane").Visibility = startup ? Visibility.Collapsed : Visibility.Visible;
            Reload();
        }

        void UpdateEmpty()
        {
            bool startup = F<RadioButton>("TabStartup").IsChecked == true;
            ICollectionView v = CollectionViewSource.GetDefaultView(startup ? (object)startupItems : runningItems);
            bool empty = v.IsEmpty;
            TextBlock t = F<TextBlock>("EmptyText");
            t.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            t.Text = filter.Length > 0 ? "No apps match “" + filter + "”." : (startup ? "Nothing is set to start with Windows." : "No apps are running.");
        }

        FileVersionInfo Info(string path)
        {
            FileVersionInfo fi;
            if (infoCache.TryGetValue(path ?? "", out fi)) return fi;
            try { fi = File.Exists(path) ? FileVersionInfo.GetVersionInfo(path) : null; } catch { fi = null; }
            infoCache[path ?? ""] = fi;
            return fi;
        }

        string DisplayName(string path, string fallback)
        {
            FileVersionInfo fi = Info(path);
            if (fi != null && !string.IsNullOrWhiteSpace(fi.FileDescription)) return fi.FileDescription.Trim();
            if (fi != null && !string.IsNullOrWhiteSpace(fi.ProductName)) return fi.ProductName.Trim();
            return fallback;
        }

        string Publisher(string path)
        {
            FileVersionInfo fi = Info(path);
            return fi != null && !string.IsNullOrWhiteSpace(fi.CompanyName) ? fi.CompanyName.Trim() : null;
        }

        ImageSource IconFor(string path, string name)
        {
            ImageSource img;
            string key = path ?? name;
            if (iconCache.TryGetValue(key, out img)) return img;
            try
            {
                if (File.Exists(path))
                    using (System.Drawing.Icon ic = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        if (ic != null)
                        {
                            img = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            img.Freeze();
                        }
                    }
            }
            catch { img = null; }
            if (img == null) img = LetterTile(name);
            iconCache[key] = img;
            return img;
        }

        // Muted letter tile for apps without an icon of their own.
        static ImageSource LetterTile(string name)
        {
            string[] palette = { "#4F6D7A", "#7A5C4F", "#5C7A4F", "#6B5B7A", "#7A6B4F", "#4F7A72" };
            string letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1).ToUpperInvariant();
            int idx = Math.Abs((name ?? "").GetHashCode()) % palette.Length;
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette[idx])), null, new Rect(0, 0, 48, 48), 10, 10);
                FormattedText ft = new FormattedText(letter, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 26, Brushes.White);
                dc.DrawText(ft, new Point((48 - ft.Width) / 2, (48 - ft.Height) / 2));
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        void Reload()
        {
            entries = StartupManager.Load(exePath);
            List<AppGroup> groups = RunningApps.Load();
            Dictionary<string, AppGroup> byPath = groups.ToDictionary(g => g.Path, StringComparer.OrdinalIgnoreCase);
            long max = groups.Count == 0 ? 1 : Math.Max(1, groups.Max(g => g.Bytes));

            // Startup list, merged in place so scroll position and focus survive.
            Dictionary<string, StartupItem> oldS = startupItems.ToDictionary(i => i.Entry.Key);
            HashSet<string> seen = new HashSet<string>();
            foreach (StartupEntry e in entries)
            {
                if (!seen.Add(e.Key)) continue;
                StartupItem it;
                if (!oldS.TryGetValue(e.Key, out it))
                {
                    string pub = Publisher(e.ExePath);
                    it = new StartupItem
                    {
                        Name = DisplayName(e.ExePath, e.Name),
                        Subtitle = (pub != null ? pub + "  ·  " : "") + (e.AllUsers ? "All users" : "This user") + (e.Kind == "startup folder" ? ", startup folder" : ""),
                        Icon = IconFor(e.ExePath, e.Name),
                        Changer = ChangeStartup
                    };
                    startupItems.Add(it);
                }
                it.Entry = e;
                it.SetAllowed(e.Enabled);
                AppGroup g;
                it.IsRunning = byPath.TryGetValue(e.ExePath ?? "", out g);
                it.MemoryText = g != null ? Fmt.Size(g.Bytes) : "Not running";
            }
            foreach (StartupItem it in startupItems.Where(i => !seen.Contains(i.Entry.Key)).ToList()) startupItems.Remove(it);

            // Running list.
            Dictionary<string, RunningItem> oldR = runningItems.ToDictionary(i => i.Group.Path, StringComparer.OrdinalIgnoreCase);
            foreach (AppGroup g in groups)
            {
                RunningItem it;
                if (!oldR.TryGetValue(g.Path, out it))
                {
                    it = new RunningItem
                    {
                        Name = DisplayName(g.Path, Path.GetFileNameWithoutExtension(g.Path)),
                        Icon = IconFor(g.Path, Path.GetFileNameWithoutExtension(g.Path)),
                        Changer = ChangeRunningStartup
                    };
                    runningItems.Add(it);
                }
                UpdateRunning(it, g, max);
            }
            foreach (RunningItem it in runningItems.Where(i => !byPath.ContainsKey(i.Group.Path)).ToList()) runningItems.Remove(it);

            CollectionViewSource.GetDefaultView(startupItems).Refresh();
            CollectionViewSource.GetDefaultView(runningItems).Refresh();

            F<Run>("CountStartup").Text = "  " + startupItems.Count;
            F<Run>("CountRunning").Text = "  " + runningItems.Count;
            UpdateEmpty();

            int allUsers = entries.Count(e => e.AllUsers);
            Border bar = F<Border>("AdminBar");
            if (!isAdmin && allUsers > 0)
            {
                F<TextBlock>("AdminBarText").Text = (allUsers == 1 ? "1 startup app is" : allUsers + " startup apps are")
                    + " set up for all users. Changing those needs administrator rights.";
                bar.Visibility = Visibility.Visible;
            }
            else bar.Visibility = Visibility.Collapsed;
        }

        void UpdateRunning(RunningItem it, AppGroup g, long max)
        {
            it.Group = g;
            it.Bytes = g.Bytes;
            it.MemoryText = Fmt.Size(g.Bytes);
            it.BarWidth = Math.Max(2, 64.0 * g.Bytes / max);
            string pub = Publisher(g.Path);
            it.Subtitle = (g.Pids.Count == 1 ? "1 process" : g.Pids.Count + " processes") + (pub != null ? "  ·  " + pub : "");
            StartupEntry s = StartupFor(g.Path);
            it.SetStarts(s != null && s.Enabled);
        }

        // Timer: update the numbers without reordering rows under the pointer.
        void RefreshRunningNumbers()
        {
            if (F<Grid>("Dialog").Visibility == Visibility.Visible) return;
            List<AppGroup> groups = RunningApps.Load();
            Dictionary<string, AppGroup> byPath = groups.ToDictionary(g => g.Path, StringComparer.OrdinalIgnoreCase);
            long max = groups.Count == 0 ? 1 : Math.Max(1, groups.Max(g => g.Bytes));
            foreach (RunningItem it in runningItems)
            {
                AppGroup g;
                if (byPath.TryGetValue(it.Group.Path, out g)) UpdateRunning(it, g, max);
                else { it.MemoryText = "Closed"; it.BarWidth = 0; }
            }
            foreach (StartupItem it in startupItems)
            {
                AppGroup g;
                it.IsRunning = byPath.TryGetValue(it.Entry.ExePath ?? "", out g);
                it.MemoryText = g != null ? Fmt.Size(g.Bytes) : "Not running";
            }
        }

        StartupEntry StartupFor(string exe)
        {
            return entries.FirstOrDefault(s => string.Equals(s.ExePath, exe, StringComparison.OrdinalIgnoreCase));
        }

        // ---------------------------------------------------------------- actions
        bool ChangeStartup(StartupItem it, bool allow)
        {
            try
            {
                StartupManager.SetEnabled(it.Entry, allow);
                SetStatus((allow ? "Allowed at startup: " : "Blocked at startup: ") + it.Name);
                StartupEntry e = it.Entry;
                foreach (RunningItem r in runningItems)
                    if (string.Equals(r.Group.Path, e.ExePath, StringComparison.OrdinalIgnoreCase)) r.SetStarts(allow);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                Toast(it.Name + " is set up for all users. Restart as administrator to change it.");
                return false;
            }
            catch (Exception ex)
            {
                Toast("Couldn't change " + it.Name + ": " + ex.Message);
                return false;
            }
        }

        bool ChangeRunningStartup(RunningItem it, bool allow)
        {
            StartupEntry s = StartupFor(it.Group.Path);
            try
            {
                if (s != null) StartupManager.SetEnabled(s, allow);
                else if (allow) StartupManager.AddUserRun(it.Name, it.Group.Path);
                else return true;
                SetStatus((allow ? "Allowed at startup: " : "Blocked at startup: ") + it.Name);
                win.Dispatcher.BeginInvoke(new Action(Reload), DispatcherPriority.Background);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                Toast(it.Name + " is set up for all users. Restart as administrator to change it.");
                return false;
            }
            catch (Exception ex)
            {
                Toast("Couldn't change " + it.Name + ": " + ex.Message);
                return false;
            }
        }

        void OnRowButton(object sender, RoutedEventArgs e)
        {
            Button b = e.OriginalSource as Button;
            RunningItem it = b == null ? null : b.Tag as RunningItem;
            if (it != null) ConfirmEnd(it);
        }

        void ConfirmEnd(RunningItem it)
        {
            string procs = it.Group.Pids.Count == 1 ? "1 process" : it.Group.Pids.Count + " processes";
            Confirm("End " + it.Name + "?", "Anything unsaved in it will be lost. It is using " + it.MemoryText + " across " + procs + ".",
                null, "End app", delegate
                {
                    ulong before = Native.AvailableMB();
                    RunningApps.End(it.Group);
                    DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                    t.Tick += delegate
                    {
                        t.Stop();
                        long freed = (long)Native.AvailableMB() - (long)before;
                        Toast("Ended " + it.Name + (freed >= 64 ? ". Freed " + Fmt.MB(freed) + "." : "."));
                        UpdateMemory();
                        Reload();
                    };
                    t.Start();
                });
        }

        void SetSelfStart(bool on)
        {
            try
            {
                StartupManager.SetSelfStart(AppName, exePath, on);
                SetStatus(on ? AppName + " will open in the tray when you sign in." : AppName + " won't open at sign-in.");
            }
            catch (Exception ex) { Toast("Couldn't change that setting: " + ex.Message); }
        }

        void RestartAsAdmin()
        {
            IntPtr hwnd = new WindowInteropHelper(win).Handle;
            Native.UnregisterHotKey(hwnd, HOTKEY_ID);
            Program.ReleaseInstance();
            try
            {
                Process.Start(new ProcessStartInfo(exePath, "--restarted") { Verb = "runas", UseShellExecute = true });
                Quit();
            }
            catch
            {
                // UAC prompt dismissed: carry on as before.
                Program.TakeInstance(true);
                RegisterHotkey(hwnd);
            }
        }
    }

    static class Program
    {
        const string MutexName = "Featherstart.SingleInstance";
        const string ShowEventName = "Featherstart.Show";
        static Mutex mutex;

        public static bool TakeInstance(bool wait)
        {
            bool created;
            mutex = new Mutex(true, MutexName, out created);
            if (!created && wait)
            {
                try { created = mutex.WaitOne(5000); } catch (AbandonedMutexException) { created = true; }
            }
            return created;
        }

        public static void ReleaseInstance()
        {
            try { if (mutex != null) { mutex.ReleaseMutex(); mutex.Dispose(); mutex = null; } } catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool hidden = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
            int snap = Array.FindIndex(args, a => a.Equals("--snapshot", StringComparison.OrdinalIgnoreCase));
            if (snap >= 0 && snap + 1 < args.Length)
            {
                Application sapp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Shell s = new Shell(false);
                s.Snapshot(Path.GetFullPath(args[snap + 1]),
                    args.Contains("dark") ? "dark" : args.Contains("light") ? "light" : null, args.Contains("running"));
                sapp.Run();
                return;
            }
            EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            if (!TakeInstance(args.Contains("--restarted")))
            {
                showEvent.Set(); // ask the running copy to come forward
                return;
            }

            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e)
            {
                try
                {
                    string log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Featherstart", "error.log");
                    Directory.CreateDirectory(Path.GetDirectoryName(log));
                    File.AppendAllText(log, DateTime.Now.ToString("s") + "  " + e.Exception + Environment.NewLine);
                }
                catch { }
                e.Handled = true;
            };

            Shell shell = new Shell(hidden);
            Thread waiter = new Thread(delegate ()
            {
                while (true)
                {
                    showEvent.WaitOne();
                    app.Dispatcher.BeginInvoke(new Action(shell.ShowWindow));
                }
            }) { IsBackground = true };
            waiter.Start();

            shell.Start();
            app.Run();
            ReleaseInstance();
        }
    }
}
