// The window: life cycle, themes, retained layout.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
using Path = System.IO.Path;

partial class Shell : Window
{
    static readonly string[] Accents = { "#9278E8", "#E04B53", "#E79955", "#49BD7D", "#32ADC5", "#5388EE", "#DF4D9C" };
    static readonly List<Shell> windows = new List<Shell>();
    static int nextWindow;
    public static string dir = AppDomain.CurrentDomain.BaseDirectory, assets = Path.Combine(dir, "assets");
    static string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;

    readonly int window;
    readonly string root, profile;
    readonly bool incog;
    State s;
    Dictionary<string, string> words = new Dictionary<string, string>();
    string locale = "", page = "", lastPage = "";
    string lookKey, chromeKey, sideKey, homeKey;
    bool full, auto, light, closingLastTab;
    int category;
    Grid rootGrid = new Grid(), stage = new Grid(), webs = new Grid(), home = new Grid(), homeBase = new Grid();
    DockPanel frame = new DockPanel();
    Border sideHost = new Border();
    FrameworkElement toolbarHost;
    TextBox address;
    TextBlock metric;
    Button menuButton, profileButton, star, reload, connection, zoomBadge, arrow, maximize, extensionButton;
    Brush fg, muted, accent, panel, line, glass;
    ToolTip warning;
    DispatcherTimer resize = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };

    string L(string value)
    {
        if (String.IsNullOrEmpty(value))
            return value;
        string v;
        return words.TryGetValue(value.Trim(), out v) ? value.Replace(value.Trim(), v) : value;
    }
    void LoadTranslations()
    {
        string code =
            s.lang == "" ? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : s.lang;
        if (code == locale)
            return;
        locale = code;
        words = json.Deserialize<Dictionary<string, string>>(Call("catalog", 0, code));
    }
    void AddressError(string message)
    {
        Notify(L(message), address, 3);
        address.Focus();
        address.SelectAll();
    }
    void Notify(string message, UIElement near, int seconds)
    {
        if (warning != null)
            warning.IsOpen = false;
        var tip = new ToolTip { Content = message, PlacementTarget = near, Placement = PlacementMode.Bottom,
                                StaysOpen = true, IsOpen = true };
        warning = tip;
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timeout.Tick += (o, e) =>
        {
            timeout.Stop();
            tip.IsOpen = false;
        };
        timeout.Start();
    }
    void Change(string op, int id = 0, string a = "", string b = "", string c = "")
    {
        var r = Call(op, id, a, b, c);
        if (r == "")
            return;
        var fresh = json.Deserialize<State>(r);
        bool shared = fresh.preferences != null && op != "init" && op != "state";
        fresh.Inherit(s);
        s = fresh;
        if (shared && windows.Count > 1)
            foreach (var other in windows.Where(w => w != this).ToArray())
                other.Later(() =>
                            {
                                if (!other.IsLoaded)
                                    return;
                                other.Change("state");
                                other.RefreshSites();
                                other.Render();
                            });
    }
    void CloseTab(int id)
    {
        if (transfers.ContainsKey(id) && !Yes("Прервать загрузки и закрыть вкладку?"))
            return;
        if (!s.preferences.keep_last && s.tabs.Length == 1 && s.current == id)
        {
            closingLastTab = true;
            Close();
            closingLastTab = false;
            return;
        }
        if (s.current == id && page != "tabs" && page != "resources")
            page = "";
        int opener;
        bool back = openers.TryGetValue(id, out opener) && s.current == id && s.Find(opener) != null;
        Change("close", id);
        if (back)
            Change("switch", opener);
        Render();
    }
    void Act(string op, int id = 0, string a = "", string b = "", string c = "")
    {
        if (op=="wall" && design.background!="" || op=="theme" && design.theme>=0)
        {
            if(op=="theme")design.theme=-1;else design.solid=design.background="";
            s.layout.custom=json.Serialize(design);
            Change("interface",0,json.Serialize(s.layout));
        }
        Change(op, id, a, b, c);
        if (op == "protect" || op == "rule" || op == "theme" || op == "downloadDir")
            RefreshSites();
        if (op == "protect")
            ProtectionChanged();
        Render();
        if (new[] { "clear", "forget", "period", "retention", "nohistory" }.Contains(op))
            TidyIcons();
    }
    static readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
    static Brush B(string color)
    {
        Brush b;
        if (!brushes.TryGetValue(color, out b))
        {
            b = (Brush) new BrushConverter().ConvertFromString(color);
            if (b.CanFreeze)
                b.Freeze();
            if (brushes.Count > 400)
                brushes.Clear();
            brushes[color] = b;
        }
        return b;
    }
    static Thickness M(double n)
    {
        return new Thickness(n);
    }
    static StackPanel Row()
    {
        return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = V.Center };
    }
    static void Put(DockPanel p, UIElement e, Dock side = Dock.Left)
    {
        DockPanel.SetDock(e, side);
        p.Children.Add(e);
    }
    TextBlock T(string str, double size = 14, Brush color = null)
    {
        return new TextBlock { Text = L(str), FontSize = size, Foreground = color ?? fg,
                               TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = V.Center };
    }
    static readonly FontFamily Symbols = new FontFamily(new Uri(assets + Path.DirectorySeparatorChar), "./#Slendy Icons");
    TextBlock I(string glyph, double size = 18, Brush color = null)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size * Shape.icons / 100.0, Foreground = color ?? fg, FontFamily = Symbols,
                               VerticalAlignment = V.Center, HorizontalAlignment = H.Center };
        icon.SetValue(BaseSize,size);
        return icon;
    }
    void Highlight(Button x, bool selected)
    {
        x.Background = selected ? B(light ? "#DFDDD9" : "#363638") : Brushes.Transparent;
        x.BorderBrush = Brushes.Transparent;
    }
    Button Btn(object obj, Action click, string tip = "", double w = double.NaN, double h = 36, bool selected = false)
    {
        var x = new Button { Content = obj is string ? L((string)obj) : obj,
                             Width = w,
                             Height = h,
                             Margin = M(2),
                             Foreground = fg,
                             FontSize = 13,
                             HorizontalContentAlignment = H.Center,
                             VerticalContentAlignment = V.Center };
        if (tip != "")
            Describe(x, tip);
        if (selected)
            Highlight(x, true);
        x.Click += (o, e) =>
        {
            e.Handled = true;
            click();
        };
        return x;
    }
    void Describe(Button x, string tip)
    {
        if (tip.Contains("Ctrl+T"))
            tip = L("Новая вкладка") + " · " + s.keys["new"];
        else if (tip.Contains("Ctrl+D"))
            tip = L("Закладки") + " · " + s.keys["bookmark"];
        else
            tip = L(tip);
        x.ToolTip = tip;
        AutomationProperties.SetName(x, tip);
    }
    Button TopIcon(string glyph, string tip, Action click)
    {
        var b = Btn(I(glyph, 14), click, tip, 32, 30);
        b.Padding = M(0);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        return b;
    }
    Button IconBtn(string glyph, string tip, Action click, bool selected = false)
    {
        return Btn(I(glyph), click, tip, 39, 37, selected);
    }
    Border Box(UIElement child, double radius = 14, Brush color = null)
    {
        return new Border { Child = child, CornerRadius = new CornerRadius(radius * Shape.radius / 14.0), Background = color ?? glass,
                            BorderBrush = line, BorderThickness = M(1) };
    }
    TextBox Field(string text = "")
    {
        return new TextBox {
            FontSize = 15, Foreground = fg, Background = Brushes.Transparent,    BorderThickness = M(0),
            Text = text,   Padding = M(6),  VerticalContentAlignment = V.Center, CaretBrush = accent
        };
    }
    static Dictionary<string, BitmapImage> cache = new Dictionary<string, BitmapImage>();
    static BitmapImage Decode(string path, int pixels)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.UriSource = new Uri(path);
        img.DecodePixelWidth = pixels;
        img.EndInit();
        img.Freeze();
        return img;
    }
    Image Pic(string file, int n)
    {
        var path = Path.Combine(assets, file);
        var key = path + n;
        BitmapImage img;
        if (!cache.TryGetValue(key, out img))
            cache[key] = img = Decode(path, n * 2);
        return new Image { Source = img, Width = n, Height = n, Stretch = Stretch.Uniform };
    }
    /// Menus are built when they open. Pairs of caption and action, a null caption is a separator.
    static readonly ContextMenu Placeholder = new ContextMenu();
    void LazyMenu(FrameworkElement el, Func<object[]> items)
    {
        el.ContextMenu = Placeholder;
        el.ContextMenuOpening += (o, e) =>
        {
            e.Handled = true;
            var menu=items();
            var id=HitId(el);
            if(id!="workspace" && !editing)menu=menu.Concat(new object[]{null,null}).Concat(StudioMenu(id)).ToArray();
            DropMenu(el, menu, false);
        };
    }
    void DropMenu(FrameworkElement el, object[] list, bool below)
    {
        var m = new ContextMenu { PlacementTarget = el };
        if (below)
            m.Placement = PlacementMode.Bottom;
        for (int i = 0; i + 1 < list.Length; i += 2)
        {
            if (list[i] == null)
            {
                if (m.Items.Count > 0 && i + 2 < list.Length)
                    m.Items.Add(new Separator());
                continue;
            }
            var fn = (Action)list[i + 1];
            var text = list[i] as string;
            var entry = new MenuItem { Header = text != null ? L(text) : list[i] };
            entry.Click += (x, y) => fn();
            m.Items.Add(entry);
        }
        m.Opened += (o, e) => Pop(m, 150);
        m.IsOpen = m.Items.Count > 0;
    }
    void Menu(FrameworkElement el, params object[] items)
    {
        LazyMenu(el, () => items);
    }
    void Open(string name)
    {
        if (Flyouts.Contains(name))
        {
            Flyout(name);
            return;
        }
        Show(page == name ? "" : name);
    }
    void Show(string name)
    {
        CloseFlyout();
        page = name;
        Render();
    }
    void New(string url = "")
    {
        if (url != "" && (url = Call("resolve", 0, url)) == "")
            return;
        page = "";
        Act("new", 0, url);
        if (url == "" && !full)
        {
            address.Focus();
            address.SelectAll();
        }
    }
    void SelectTab(int id)
    {
        page = "";
        Act("switch", id);
    }
    void Maximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    void Launch(string arg)
    {
        Process.Start(exe, arg);
    }
    void NewWindow(string url = "")
    {
        if (incog)
        {
            Launch("--private" + (url == "" ? "" : " \"" + url + "\""));
            return;
        }
        var w = new Shell(profile, false, root, ++nextWindow);
        if (url != "")
            w.Arrive(new[] { url }, false);
        w.Show();
    }
    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            // The installer calls these, no window opens.
            if (args.Length == 1 && (args[0] == "--register" || args[0] == "--unregister"))
            {
                if (args[0] == "--register")
                    Defaults.Register(exe);
                else
                    Defaults.Unregister(exe);
                return;
            }
            StartupProfile();
            bool incog = args.Contains("--private");
            string profile = args.FirstOrDefault(x => x.StartsWith("--profile=")) ?? "--profile=Main";
            profile = new string(profile.Substring(10).Where(char.IsLetterOrDigit).Take(32).ToArray());
            if (profile == "")
                profile = "Main";
            var links = args.Where(x => !x.StartsWith("-")).ToArray();
            bool created;
            var guard = new System.Threading.Mutex(
                true, @"Local\Slendy-" + (incog ? Guid.NewGuid().ToString() : profile.ToUpperInvariant()), out created);
            if (!created)
            {
                if (!Courier.Send(profile, links))
                    MessageBox.Show("Этот профиль уже открыт. Выберите другой профиль в меню Slendy.", "Slendy");
                return;
            }
            var app = new Application();
            app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Load(
                typeof(Shell).Assembly.GetManifestResourceStream("style.xaml"));
            try
            {
                CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                if (MessageBox.Show("Установите Microsoft Edge WebView2 Runtime. Открыть сайт Microsoft?", "Slendy",
                                    MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/");
                return;
            }
            string root = incog ? Path.Combine(Path.GetTempPath(), "Slendy-" + Guid.NewGuid().ToString("N"))
                                : Path.Combine(ProfilesFolder, profile);
            var win = new Shell(profile, incog, root, 0);
            win.Arrive(links, false);
            if (!incog)
                Courier.Listen(profile, x => app.Dispatcher.BeginInvoke((Action)(() =>
                                        {
                                            var front = windows.FirstOrDefault(w => w.IsActive) ?? windows.LastOrDefault();
                                            if (front != null)
                                                front.Arrive(x, true);
                                        })));
            // A failed command must not take the other tabs with it. The session is saved first.
            app.DispatcherUnhandledException += (o, e) =>
            {
                e.Handled = true;
                Raw(0, "flush", 0, "", "", "");
                // An open message lets timers run, so a repeated error must not open another one.
                if (complaining || e.Exception.Message == complaint)
                    return;
                complaining = true;
                complaint = e.Exception.Message;
                MessageBox.Show(complaint, "Slendy · Ошибка");
                complaining = false;
            };
            app.Run(win);
            if (incog)
                Erase(root);
            GC.KeepAlive(guard);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.ToString(), "Slendy · Ошибка");
        }
    }
    WindowChrome border;
    static bool complaining;
    static string complaint;
    static string ProfilesFolder
    {
        get {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Slendy",
                                "Profiles");
        }
    }
    /// Remembers which methods a start needs and compiles them on a second core next time.
    static void StartupProfile()
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                      "Slendy", "Startup");
            Directory.CreateDirectory(folder);
            System.Runtime.ProfileOptimization.SetProfileRoot(folder);
            System.Runtime.ProfileOptimization.StartProfile(
                "start-" + typeof(Shell).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8) + ".jit");
        }
        catch (Exception)
        {
        }
    }
    static void Erase(string folder)
    {
        for (int tries = 0; tries < 25 && Directory.Exists(folder); tries++)
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
                System.Threading.Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException)
            {
                System.Threading.Thread.Sleep(150);
            }
    }
    /// Links from Windows or from a second start.
    void Arrive(string[] links, bool raise)
    {
        Action open = () =>
        {
            foreach (var link in links)
            {
                var target = link.StartsWith("slendy://") ? link : Raw(window, "resolve", 0, link, "", "");
                if (target.StartsWith("!"))
                    continue;
                if (s.Active.url == "" || target.StartsWith("slendy://"))
                    Go(target);
                else
                    New(target);
            }
            if (!raise)
                return;
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        };
        if (IsLoaded)
            open();
        else
            Loaded += (o, e) => open();
    }
    Shell(string profile, bool incog, string root, int window)
    {
        this.profile = profile;
        this.incog = incog;
        this.root = root;
        this.window = window;
        Change(window == 0 ? "init" : "state", incog ? 1 : 0, root);
        if (window == 0 && !s.preferences.gpu_window)
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        MinWidth = 650;
        MinHeight = 450;
        PlaceWindow();
        WindowStyle = WindowStyle.None;
        border = new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = M(6), GlassFrameThickness = M(0),
                                    CornerRadius = new CornerRadius(14) };
        WindowChrome.SetWindowChrome(this, border);
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        Title = "Slendy" + (incog ? " · InPrivate" : " · " + profile);
        rootGrid.Margin = M(1);
        rootGrid.Children.Add(frame);
        home.ClipToBounds = true;
        home.Children.Add(homeBase);
        stage.Children.Add(home);
        stage.Children.Add(webs);
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto,
                                      new GridLength(1, GridUnitType.Star) })
            webs.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Content = rootGrid;
        windows.Add(this);
        Loaded += (o, e) =>
        {
            Render();
            StartTimers();
            StartFilters();
            if (window == 0 && !incog) CheckBrowserUpdate(false);
            if (window == 0)
                TidyIcons(8000);
        };
        board.IsVisibleChanged+=(o,e)=>SyncWidgets();
        Closed+=(o,e)=>SuspendWidgets();
        StateChanged += (o, e) =>
        {
            SyncWidgets();
            SyncMovie();
            rootGrid.Margin = M(WindowState == WindowState.Maximized ? 0 : 1);
            if (gif != null)
                gif.Play(true);
        };
        SizeChanged += (o, e) =>
        {
            resize.Stop();
            resize.Start();
        };
        resize.Tick += (o, e) =>
        {
            resize.Stop();
            Relayout();
        };
        InstallMouse();
        InstallFlyouts();
        InstallStudio();
        PreviewKeyDown += Keys;
        Activated += (o, e) =>
        {
            Wake();
            CheckDefaults();
        };
        Deactivated += (o, e) => CloseHints();
        // In Gaming Mode the wallpaper moves only while the owner looks at the browser.
        Activated += (o, e) =>
        {
            if (gif != null)
                gif.Play(true);
        };
        LocationChanged += (o, e) => CloseHints();
        Closing += (o, e) => Leave(e);
    }
    void PlaceWindow()
    {
        Width = Math.Min(1490, SystemParameters.WorkArea.Width - 24);
        Height = Math.Min(880, SystemParameters.WorkArea.Height - 20);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Tests put every window of the process on a monitor the owner does not use.
        var origin = (Environment.GetEnvironmentVariable("SLENDY_TEST_ORIGIN") ?? "").Split(',');
        int ox, oy;
        if (origin.Length == 2 && int.TryParse(origin[0], out ox) && int.TryParse(origin[1], out oy))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = ox + window * 30;
            Top = oy + window * 30;
            Width = 1400;
            Height = 860;
            return;
        }
        var b = s.bounds.Split(',');
        if (b.Length != 5 || window != 0)
            return;
        var n = b.Select(int.Parse).ToArray();
        var area = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var title = new Rect(n[0] + 40, n[1], Math.Max(1, n[2] - 80), 30);
        if (n[2] < MinWidth || n[3] < MinHeight || !area.Contains(title))
            return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = n[0];
        Top = n[1];
        Width = n[2];
        Height = n[3];
        if (n[4] == 1)
            WindowState = WindowState.Maximized;
    }
    void Leave(System.ComponentModel.CancelEventArgs e)
    {
        if (downloading > 0 && !Yes("Прервать загрузки и выйти?"))
        {
            e.Cancel = true;
            return;
        }
        var r = RestoreBounds;
        if (window == 0 && !r.IsEmpty)
            Change("bounds", 0,
                   String.Join(",", (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height,
                               (full ? before : WindowState) == WindowState.Maximized ? 1 : 0));
        if (closingLastTab)
            Change("close", s.current);
        windows.Remove(this);
        DropHome();
        ticker.Stop();
        resize.Stop();
        foreach (var x in views.Values)
            x.Dispose();
        views.Clear();
        if (window != 0)
            Call("leave");
        Call("flush");
    }
    double HeaderHeight
    {
        get {
            return design.headerHeight > 0 ? design.headerHeight : new[] { 36, 40, 46 }[s.density];
        }
    }
    double SideWidth
    {
        get {
            return design.sideWidth > 0 ? Math.Min(design.sideWidth,ActualWidth*.38) : Compact ? 52 : Math.Max(216, Math.Min(252, ActualWidth * .17));
        }
    }
    /// Compact: icons only. Auto is compact while a site is on screen and full on the home page.
    bool Compact
    {
        get {
            return s.side == 1 || s.side == 3 && page == "" && Shows(s.Active);
        }
    }
    bool Shows(Tab t)
    {
        return t.url != "" || popups.Contains(t.id);
    }
    void Look()
    {
        int currentTheme=design.theme<0?s.theme:design.theme;
        light = currentTheme == 1 ||
                currentTheme == 2 && Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                    "AppsUseLightTheme", 1)) != 0;
        var key = String.Join("|", light, s.accent, s.opacity, s.density, locale, Shape.radius,
                              s.palette == null ? "" : String.Join(",", s.palette.Select(x => x.Key + x.Value)));
        if (key == lookKey)
            return;
        lookKey = key;
        chromeKey = sideKey = homeKey = null;
        fg = Paint("text", light ? "#202136" : "#EFECE7");
        muted = Paint("muted", light ? "#454261" : "#C1BEB9");
        accent = B(s.accent);
        panel = Paint("background", light ? "#F6F5F2" : "#1A1A1C");
        line = Paint("border", light ? "#44847BB0" : "#52595857");
        glass = B("#" + ((int)(s.opacity * 2.55)).ToString("X2") +
                  Own("surface", light ? "#F3F4FC" : "#303033").Substring(1));
        Background = panel;
        Foreground = fg;
        rootGrid.Background=panel;
        frame.Background = panel;
        home.Background = panel;
        var shared = Application.Current.Resources;
        shared["Ink"] = fg;
        shared["Surface"] = Paint("surface", light ? "#FFFCFCFF" : "#FF242426");
        shared["Edge"] = line;
        shared["Accent"] = accent;
        shared["Thumb"] = B(light ? "#669B96B8" : "#66807BA6");
        shared["Round"] = new CornerRadius(6 * Shape.radius / 14.0);
        shared["Press"]=B("#378C8881");
        shared["Hover"] = new SolidColorBrush(Color.FromArgb(46, ((SolidColorBrush)accent).Color.R,
                                                             ((SolidColorBrush)accent).Color.G, ((SolidColorBrush)accent).Color.B));
    }
    /// Slendy Studio: a color the owner chose for one element, or the color of the look.
    string Own(string element, string fallback)
    {
        string v;
        return s.palette != null && s.palette.TryGetValue(element, out v) ? v : fallback;
    }
    Brush Paint(string element, string fallback)
    {
        return B(Own(element, fallback));
    }
    /// Cheap when nothing visible changed: every part compares its own inputs first.
    void Render()
    {
        if (!IsLoaded)
            return;
        LoadTranslations();
        LoadDesign();
        Look();
        border.CaptionHeight = (HeaderHeight - 4) * Ui;
        var shape = Shape;
        var chrome = String.Join("|", String.Join(",", shape.address), String.Join(",", shape.header), String.Join(",", shape.commands), full, VerticalTabs, shape.toolbar, shape.sidebar, shape.scale, shape.icons, shape.radius, s.side == 2, s.preferences.home_button, s.preferences.extensions, s.keys["new"],
                                 s.keys["bookmark"],
                                 s.preferences.bar ? String.Join("\n", s.favorites.Select(l => l.url + l.title + l.stamp))
                                                   : "-");
        if (chrome != chromeKey)
        {
            chromeKey = chrome;
            BuildFrame();
        }
        if (!full && s.side != 2)
        {
            var key = String.Join("|", s.side, Compact, s.space, page, s.Active.url == "", VerticalTabs, shape.icons, shape.radius,
                                  String.Join("\n", s.spaces));
            if (key != sideKey)
            {
                sideKey = key;
                sideHost.Child = Sidebar(Compact);
                StylePart("rail",sideHost);
                Peek(false);
            }
            sideHost.Width = SideWidth;
        }
        RefreshTabs();
        Stage();
        UpdateBar();
        DrawFlyout();
        lastPage = page;
        if (metric != null && DateTime.UtcNow - last > TimeSpan.FromSeconds(4) || page == "resources" && detail != null)
            Measure();
    }
    void BuildFrame()
    {
        string draft = address != null && address.IsKeyboardFocused ? address.Text : null;
        int caret = draft == null ? 0 : address.CaretIndex;
        frame.Children.Clear();
        metric = null;
        arc = null;
        sideKey = null;
        if (full)
        {
            stripRow = null;
            barHost = null;
        }
        else
        {
            barHost = null;
            var header = Header();
            StylePart("top",header);
            Scaled(header);
            Put(frame, header, Detached("top")?Dock.Bottom:Dock.Top);
            // The address bar can stand above or below the page, the side panel left or right.
            var below = Shape.toolbar == 1 ? Dock.Bottom : Dock.Top;
            toolbarHost = Toolbar();
            StylePart("tools",toolbarHost);
            Scaled(toolbarHost);
            Put(frame, toolbarHost, below);
            BuildDocks();
            if (s.preferences.bar)
            {
                var bar = FavoritesBar();
                Scaled(bar);
                Put(frame, bar, below);
            }
            Scaled(sideHost);
            if (s.side != 2)
                Put(frame, sideHost, Shape.sidebar == 1 ? Dock.Right : Dock.Left);
        }
        if (findBar != null)
            Put(frame, findBar, Dock.Top);
        frame.Children.Add(stage);
        if (draft != null && !full)
            Later(() =>
                  {
                      address.Focus();
                      address.Text = draft;
                      address.CaretIndex = Math.Min(caret, draft.Length);
                  });
    }
    /// Sites, home page or a panel over the home page.
    void Stage()
    {
        var active = s.Active;
        bool site = page == "" && Shows(active) && !editing;
        var visible = new List<int>();
        if (site)
            visible.AddRange(pair.Contains(active.id) ? pair : new List<int> { active.id });
        foreach (var kv in views.ToArray())
        {
            if (s.Find(kv.Key) == null)
                Drop(kv.Key);
            else if (!visible.Contains(kv.Key))
                Hide(kv.Key, kv.Value);
        }
        home.Visibility = site ? Visibility.Collapsed : Visibility.Visible;
        if (site)
        {
            ClosePanel();
            if (welcome != null || wallpaper != null || gif != null)
                DropHome();
            webs.Background = panel;
            Arrange(visible);
            foreach (var id in visible)
                ShowSite(s.Find(id));
        }
        else
        {
            // The layer of the sites lies above the home page.
            webs.Background = null;
            if (InSettings(page))
            {
                if (welcome != null || wallpaper != null) DropHome();
                home.Background = panel;
                Panel();
            }
            else
            {
                Home();
                if (page != "") Panel();
                else ClosePanel();
            }
        }
    }
    void DropHome()
    {
        StopGif();
        StopMovie();
        shading=null;
        monochrome=null;
        ClearBoard();
        homeBase.Children.Clear();
        homeKey = null;
        wallpaper = null;
        welcome = null;
    }
    /// Window size only moves things. Panels keep their text, scroll position and focus.
    void Relayout()
    {
        if (!IsLoaded || s == null)
            return;
        if (!full && s.side != 2)
            sideHost.Width = SideWidth;
        RefreshTabs();
        SizePanel();
        if (home.IsVisible && !InSettings(page))
            Home();
    }
    DockPanel Header()
    {
        var p = new DockPanel { Height = HeaderHeight, Background = Paint("header", light ? "#E9E8E5" : "#202022"),
                                Margin = new Thickness(5, 2, 5, 0) };
        p.PreviewMouseWheel += (o, e) =>
        {
            if (s.preferences.wheel)
            {
                e.Handled = true;
                page = "";
                Act("next", e.Delta > 0 ? 1 : 0);
            }
        };
        var items = new Dictionary<string, UIElement>();
        var title = Row();
        title.Children.Add(Pic("logo.png", 30));
        var brand = T(incog ? "InPrivate" : "Slendy", 15);
        brand.FontWeight = FontWeights.SemiBold;
        brand.Margin = new Thickness(4, 0, 16, 0);
        title.Children.Add(brand);
        items["brand"] = title;
        items["sidebar"] = TopIcon("\uE700", "Боковая панель", () => Act("side"));
        items["close"] = TopIcon("\uE8BB", "Закрыть", Close);
        items["maximize"] = maximize = TopIcon("\uE922", "Развернуть", Maximize);
        items["minimize"] = TopIcon("\uE921", "Свернуть", () => WindowState = WindowState.Minimized);
        items["findtab"] = TopIcon("\uE721", "Найти вкладку", () => Open("tabs"));
        var order = Shape.header;
        int split = Array.IndexOf(order, "tabstrip");
        foreach (var id in order.Take(split)) Put(p, items[id]);
        foreach (var id in order.Skip(split + 1).Reverse()) Put(p, items[id], Dock.Right);
        var row = Row();
        StylePart("tabs",row);
        if (VerticalTabs)
            row.Children.Add(TopIcon("\uE710", "Новая вкладка · Ctrl+T", () => New()));
        else
            ResetStrip(row, true);
        p.Children.Add(new ScrollViewer { Content = row, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                                          HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                                          Focusable = false, HorizontalContentAlignment = H.Left });
        return p;
    }
}
