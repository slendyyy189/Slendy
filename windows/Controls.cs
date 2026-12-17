// Mouse, navigation options, find bar, page menu, request filters and extensions.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using H = System.Windows.HorizontalAlignment;
using Path = System.IO.Path;

partial class Shell
{
    static readonly Dictionary<string, string> CommandNames =
        new Dictionary<string, string> { { "new", "Новая вкладка" },
                                         { "open", "Открыть файл" },
                                         { "close", "Закрыть вкладку" },
                                         { "restore", "Вернуть закрытую вкладку" },
                                         { "next", "Следующая вкладка" },
                                         { "previous", "Предыдущая вкладка" },
                                         { "address", "Адресная строка" },
                                         { "find", "Найти на странице" },
                                         { "bookmark", "Закладка" },
                                         { "history", "История" },
                                         { "downloads", "Загрузки" },
                                         { "window", "Новое окно" },
                                         { "private", "Приватное окно" },
                                         { "reload", "Обновить" },
                                         { "refresh", "Обновить без кэша" },
                                         { "fullscreen", "Полный экран" },
                                         { "devtools", "Инструменты разработчика" },
                                         { "back", "Назад" },
                                         { "forward", "Вперёд" },
                                         { "print", "Печать" },
                                         { "tabs", "Найти вкладку" },
                                         { "duplicate", "Дублировать вкладку" },
                                         { "mute", "Звук вкладки" },
                                         { "home", "Домашняя страница" },
                                         { "settings", "Настройки" },
                                         { "interface", "Slendy Interface Studio" },
                                         { "menu", "Главное меню" },
                                         { "favorites", "Закладки" },
                                         { "bar", "Панель закладок" },
                                         { "bookmarkAll", "Все вкладки в закладки" },
                                         { "moveLeft", "Сдвинуть вкладку влево" },
                                         { "moveRight", "Сдвинуть вкладку вправо" },
                                         { "resources", "Диспетчер ресурсов" },
                                         { "save", "Сохранить страницу" },
                                         { "stop", "Остановить загрузку / закрыть панель" },
                                         { "zoomIn", "Увеличить масштаб" },
                                         { "zoomOut", "Уменьшить масштаб" },
                                         { "zoomReset", "Сбросить масштаб" },
                                         { "findNext", "Следующее совпадение" },
                                         { "findPrevious", "Предыдущее совпадение" },
                                         { "closeWindow", "Закрыть окно" },
                                         { "privacy", "Приватность и очистка данных" },
                                         { "sidebar", "Боковая панель" },
                                         { "search", "Поиск в адресной строке" },
                                         { "split", "Две страницы рядом" },
                                         { "pip", "Картинка в картинке" },
                                         { "tab1", "Вкладка 1" },
                                         { "tab2", "Вкладка 2" },
                                         { "tab3", "Вкладка 3" },
                                         { "tab4", "Вкладка 4" },
                                         { "tab5", "Вкладка 5" },
                                         { "tab6", "Вкладка 6" },
                                         { "tab7", "Вкладка 7" },
                                         { "tab8", "Вкладка 8" },
                                         { "tab9", "Последняя вкладка" } };
    string KeyText(string command)
    {
        return CommandNames.ContainsKey(command) ? L(CommandNames[command]) : command;
    }
    void InstallMouse()
    {
        SourceInitialized += (o, e) =>
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(WindowMessages);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Box4
    {
        public int left, top, right, bottom;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int size;
        public Box4 monitor, work;
        public int flags;
    }
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr window, int fallback);
    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    const int HTCAPTION = 2, HTMAXBUTTON = 9;
    IntPtr WindowMessages(IntPtr h, int message, IntPtr wp, IntPtr lp, ref bool handled)
    {
        int hit = message >= 0xA0 && message <= 0xA9 ? (int)wp.ToInt64() : 0;
        switch (message)
        {
        case 0x24: // WM_GETMINMAXINFO: the taskbar stays visible unless the page is full screen.
            var info = new MonitorInfo { size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref info))
                break;
            var area = full ? info.monitor : info.work;
            Marshal.WriteInt32(lp, 8, area.right - area.left);
            Marshal.WriteInt32(lp, 12, area.bottom - area.top);
            Marshal.WriteInt32(lp, 16, area.left - info.monitor.left);
            Marshal.WriteInt32(lp, 20, area.top - info.monitor.top);
            // The smallest size, in physical pixels.
            var scale = PresentationSource.FromVisual(this);
            double dpi = scale == null || scale.CompositionTarget == null
                             ? 1
                             : scale.CompositionTarget.TransformToDevice.M11;
            Marshal.WriteInt32(lp, 24, (int)(MinWidth * dpi));
            Marshal.WriteInt32(lp, 28, (int)(MinHeight * dpi));
            handled = true;
            break;
        case 0x84: // WM_NCHITTEST: Windows 11 shows Snap Layouts over a real maximize button.
            if (!full && OverMaximize(lp))
            {
                handled = true;
                return (IntPtr)HTMAXBUTTON;
            }
            break;
        case 0xA0: // WM_NCMOUSEMOVE
            if (maximize != null)
                maximize.Background = hit == HTMAXBUTTON ? B("#267F79DE") : Brushes.Transparent;
            break;
        case 0x2A2: // WM_NCMOUSELEAVE
            if (maximize != null)
                maximize.Background = Brushes.Transparent;
            break;
        case 0xA1: // WM_NCLBUTTONDOWN
            handled = hit == HTMAXBUTTON;
            CloseFlyout();
            break;
        case 0xA2: // WM_NCLBUTTONUP
            if (hit == HTMAXBUTTON)
            {
                handled = true;
                Later(Maximize);
            }
            break;
        // Side buttons outside of a site: WM_NCXBUTTONUP on the title bar, WM_XBUTTONUP elsewhere.
        // Sites get them from Chromium. Handled here, Windows does not repeat them as WM_APPCOMMAND.
        case 0xAC:
        case 0x20C:
            SideButton((int)((wp.ToInt64() >> 16) & 0xFFFF), ref handled);
            return handled ? (IntPtr)1 : IntPtr.Zero;
        case 0x319: // WM_APPCOMMAND: back and forward from mouse drivers and keyboards.
            SideButton((int)((lp.ToInt64() >> 16) & 0xFFF), ref handled);
            return handled ? (IntPtr)1 : IntPtr.Zero;
        case 0xA7: // WM_NCMBUTTONDOWN. Left dragging and double-click stay with Windows.
            if (!full && hit == HTCAPTION)
            {
                handled = true;
                Later(() => New());
            }
            break;
        }
        return IntPtr.Zero;
    }
    // 1 is back and 2 is forward in all three messages.
    void SideButton(int button, ref bool handled)
    {
        if (button != 1 && button != 2)
            return;
        handled = true;
        Later(() => NavigateHistory(button == 2));
    }
    bool OverMaximize(IntPtr lp)
    {
        if (maximize == null || !maximize.IsVisible)
            return false;
        long at = lp.ToInt64();
        var p = maximize.PointFromScreen(new Point((short)(at & 0xFFFF), (short)((at >> 16) & 0xFFFF)));
        return p.X >= 0 && p.Y >= 0 && p.X < maximize.ActualWidth && p.Y < maximize.ActualHeight;
    }
    void OpenLink(string url, string title, bool foreground, int parent)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || !(uri.Scheme == "http" || uri.Scheme == "https") ||
            uri.UserInfo != "" || url.Length > 8192 || s.Find(parent) == null)
            return;
        int next = s.next;
        Change(foreground ? "foreground" : "background", parent, url, title);
        var tab = s.Find(next);
        if (tab == null)
            return;
        if (foreground)
        {
            page = "";
            Render();
            return;
        }
        RefreshTabs();
        if (!s.preferences.lazy)
            ShowSite(tab);
    }
    void LinkMouse(Button b, Link l)
    {
        b.PreviewMouseDown += (o, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle ||
                (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
            {
                e.Handled = true;
                OpenLink(l.url, l.title, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ^ s.preferences.foreground,
                         s.current);
            }
        };
    }
    void GoHome()
    {
        if (s.preferences.homepage != "")
        {
            Go(s.preferences.homepage);
            return;
        }
        page = "";
        if (transfers.ContainsKey(s.current))
        {
            New();
            return;
        }
        if (s.Active.url != "")
            Change("branch", s.current);
        Drop(s.current);
        Act("home", s.current);
    }
    // ---- Find on page
    Border findBar;
    TextBox findText;
    TextBlock findCount;
    CoreWebView2 findIn;
    DispatcherTimer findDelay;
    void OpenFind()
    {
        if (findBar == null)
        {
            var p = new DockPanel { Height = 38 };
            Put(p, I("\uE721", 14, muted));
            ((FrameworkElement)p.Children[0]).Margin = new Thickness(12, 0, 4, 0);
            Put(p, TopIcon("\uE8BB", "Закрыть", CloseFind), Dock.Right);
            Put(p, TopIcon("\uE70D", "Следующее совпадение", () => FindStep(true)), Dock.Right);
            Put(p, TopIcon("\uE70E", "Предыдущее совпадение", () => FindStep(false)), Dock.Right);
            findCount = T("", 13, muted);
            findCount.Margin = new Thickness(8, 0, 8, 0);
            Put(p, findCount, Dock.Right);
            findText = Field();
            AutomationProperties.SetName(findText, L("Найти на странице"));
            p.Children.Add(findText);
            findBar = Box(p, 12, panel);
            findBar.Width = 430;
            findBar.HorizontalAlignment = H.Right;
            findBar.Margin = new Thickness(0, 2, 14, 4);
            DockPanel.SetDock(findBar, Dock.Top);
            frame.Children.Insert(frame.Children.Count - 1, findBar);
            findDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            findDelay.Tick += (o, e) =>
            {
                findDelay.Stop();
                StartFind();
            };
            findText.TextChanged += (o, e) =>
            {
                if (findDelay == null)
                    return;
                findDelay.Stop();
                findDelay.Start();
            };
            findText.PreviewKeyDown += (o, e) =>
            {
                if (e.Key != Key.Enter)
                    return;
                e.Handled = true;
                if (findDelay.IsEnabled)
                {
                    findDelay.Stop();
                    StartFind();
                }
                else
                    FindStep(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            };
        }
        findText.Focus();
        findText.SelectAll();
    }
    async void StartFind()
    {
        var web = Core;
        if (web == null || findBar == null)
            return;
        if (findIn != null && findIn != web)
            StopFind();
        if (findText.Text == "")
        {
            web.Find.Stop();
            findCount.Text = "";
            return;
        }
        if (findIn != web)
        {
            findIn = web;
            web.Find.MatchCountChanged += FindChanged;
            web.Find.ActiveMatchIndexChanged += FindChanged;
        }
        var options = web.Environment.CreateFindOptions();
        options.FindTerm = findText.Text;
        options.SuppressDefaultFindDialog = true;
        options.ShouldHighlightAllMatches = true;
        try
        {
            await web.Find.StartAsync(options);
            FindChanged(null, null);
        }
        catch (Exception)
        {
        }
    }
    void FindChanged(object o, object e)
    {
        if (findBar == null || findIn == null)
            return;
        int all = findIn.Find.MatchCount;
        findCount.Text = all <= 0 ? L("Нет совпадений") : Math.Max(1, findIn.Find.ActiveMatchIndex) + " / " + all;
    }
    void FindStep(bool forward)
    {
        if (findIn == null || findIn != Core)
            StartFind();
        else if (forward)
            findIn.Find.FindNext();
        else
            findIn.Find.FindPrevious();
    }
    void StopFind()
    {
        if (findIn == null)
            return;
        try
        {
            findIn.Find.MatchCountChanged -= FindChanged;
            findIn.Find.ActiveMatchIndexChanged -= FindChanged;
            findIn.Find.Stop();
        }
        catch (Exception)
        {
            // The page was closed together with its search.
        }
        findIn = null;
    }
    void CloseFind()
    {
        if (findBar == null)
            return;
        StopFind();
        findDelay.Stop();
        findDelay = null;
        frame.Children.Remove(findBar);
        findBar = null;
        FocusPage();
    }
    // ---- Additions to the engine's own page menu
    void PageMenu(int id, CoreWebView2 core, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        try
        {
            var target = e.ContextMenuTarget;
            var env = core.Environment;
            int at = 0;
            Action<string, Action> add = (text, fn) =>
            {
                var item = env.CreateContextMenuItem(L(text), null, CoreWebView2ContextMenuItemKind.Command);
                item.CustomItemSelected += (o, x) => Later(fn);
                e.MenuItems.Insert(at++, item);
            };
            if (target.HasLinkUri && Web(target.LinkUri))
            {
                string link = target.LinkUri, name = target.HasLinkText ? target.LinkText : "";
                // "Open link in new window" of the engine means the same here.
                foreach (var old in e.MenuItems.Where(x => x.Name == "openLinkInNewWindow").ToArray())
                    e.MenuItems.Remove(old);
                add("Открыть ссылку в новой вкладке", () => OpenLink(link, name, false, id));
                add("Открыть ссылку в новом окне", () => NewWindow(link));
                add("Открыть ссылку в приватном окне", () => Launch("--private \"" + link + "\""));
            }
            if (target.HasSelection && target.SelectionText.Trim() != "" && !target.IsEditable)
            {
                string text = target.SelectionText.Trim();
                if (text.Length > 500)
                    text = text.Substring(0, 500);
                var shown = text.Replace("\r", " ").Replace("\n", " ");
                shown = shown.Length > 28 ? shown.Substring(0, 28) + "…" : shown;
                var engine = s.engine.Contains("{q}") ? "" : " " + s.engine;
                add(L("Искать") + engine + " «" + shown.Replace("&", "&&") + "»",
                    () =>
                    {
                        var url = Raw(window, "resolve", 0, "  " + text.Replace("\n", " ") + " ", "", "");
                        if (!url.StartsWith("!"))
                            OpenLink(url, "", true, id);
                    });
            }
            if (target.Kind == CoreWebView2ContextMenuTargetKind.Video)
                add("Картинка в картинке", PictureInPicture);
            if (at > 0)
                e.MenuItems.Insert(at, env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
        }
        catch (Exception)
        {
            // The default menu remains usable.
        }
    }
    // ---- Site options
    void ApplySiteOptions(CoreWebView2 core)
    {
        core.Settings.IsSwipeNavigationEnabled = s.preferences.swipes;
        var p = core.Profile;
        p.IsGeneralAutofillEnabled = !incog && s.preferences.autofill;
        p.IsPasswordAutosaveEnabled = !incog && s.preferences.autofill;
        var scheme = s.theme == 2   ? CoreWebView2PreferredColorScheme.Auto
                     : s.theme == 1 ? CoreWebView2PreferredColorScheme.Light
                                    : CoreWebView2PreferredColorScheme.Dark;
        if (p.PreferredColorScheme != scheme)
            p.PreferredColorScheme = scheme;
        // The engine's own tracker lists work inside the network process and cost the window nothing.
        var level = s.protection == 0   ? CoreWebView2TrackingPreventionLevel.None
                    : s.protection == 1 ? CoreWebView2TrackingPreventionLevel.Balanced
                                        : CoreWebView2TrackingPreventionLevel.Strict;
        if (p.PreferredTrackingPreventionLevel != level)
            p.PreferredTrackingPreventionLevel = level;
        if (s.preferences.downloads != "" && Directory.Exists(s.preferences.downloads) &&
            p.DefaultDownloadFolderPath != s.preferences.downloads)
            p.DefaultDownloadFolderPath = s.preferences.downloads;
    }
    void RefreshSites()
    {
        foreach (var v in views.Values)
            if (v.Alive() != null)
            {
                ApplySiteOptions(v.Alive());
                WatchRequests(v.Alive());
            }
    }
    // ---- Request filters. Without subscriptions the engine reports only the listed domains,
    // so ordinary requests never leave the network process.
    Dictionary<CoreWebView2, string[]> watched = new Dictionary<CoreWebView2, string[]>();
    static bool listsReady;
    void WatchRequests(CoreWebView2 core)
    {
        var want = s.protection == 0 ? new string[0]
                   : listsReady      ? new[] { "*" }
                                     : (Read<string[]>("domains") ?? new string[0])
                                           .SelectMany(d => new[] { "*://" + d + "/*", "*://*." + d + "/*",
                                                                    "*://" + d + ":*/*" })
                                           .ToArray();
        string[] have;
        if (watched.TryGetValue(core, out have))
        {
            if (have.SequenceEqual(want))
                return;
            foreach (var old in have)
                core.RemoveWebResourceRequestedFilter(old, CoreWebView2WebResourceContext.All,
                                                      CoreWebView2WebResourceRequestSourceKinds.All);
        }
        foreach (var filter in want)
            core.AddWebResourceRequestedFilter(filter, CoreWebView2WebResourceContext.All,
                                               CoreWebView2WebResourceRequestSourceKinds.All);
        watched[core] = want;
    }
    async void HideAds(CoreWebView2 core)
    {
        if (!listsReady || s.protection == 0 || !Web(core.Source))
            return;
        var css = Raw(window, "cosmetic", 0, core.Source, "", "");
        if (css == "" || css.StartsWith("!"))
            return;
        var text = new StringBuilder();
        Quote(text, css);
        try
        {
            await core.ExecuteScriptAsync("(()=>{const s=new CSSStyleSheet();s.replaceSync(" + text +
                                          ");document.adoptedStyleSheets=[...document.adoptedStyleSheets,s]})()");
        }
        catch (Exception)
        {
        }
    }
    /// Generic list rules hide elements by class or id on any site. The page is asked which classes and
    /// ids it uses, only new ones each pass; the core answers with the matching rules (filters::generic).
    /// Three passes: the parsed document, then content added by scripts after 2 and 6 seconds.
    async void HideGeneric(CoreWebView2 core)
    {
        foreach (var wait in new[] { 0, 2000, 4000 })
        {
            if (wait > 0)
                await Task.Delay(wait);
            if (!listsReady || s.protection == 0)
                return;
            string at, found;
            try
            {
                at = core.Source;
                if (!Web(at))
                    return;
                found = await core.ExecuteScriptAsync(
                    "(()=>{const k='" + Marker + "c';if(!window[k])Object.defineProperty(window,k,{value:new Set()});" +
                    "const seen=window[k],c=[],i=[];let n=0;for(const e of document.querySelectorAll('[class],[id]')){" +
                    "if(++n>20000||c.length+i.length>8000)break;for(const x of e.classList)if(!seen.has('.'+x)){seen.add('.'+x);" +
                    "c.push(x)}if(e.id&&!seen.has('#'+e.id)){seen.add('#'+e.id);i.push(e.id)}}return{c:c.join(' '),i:i.join(' ')}})()");
            }
            catch (Exception)
            {
                return;
            }
            var names = json.Deserialize<Dictionary<string, string>>(found);
            if (names == null || core.Source != at || (names["c"] == "" && names["i"] == ""))
                continue;
            var css = Raw(window, "cosmetic", 0, at, names["c"] == "" ? " " : names["c"], names["i"]);
            if (css == "" || css.StartsWith("!"))
                continue;
            var text = new StringBuilder();
            Quote(text, css);
            try
            {
                await core.ExecuteScriptAsync("(()=>{const s=new CSSStyleSheet();s.replaceSync(" + text +
                                              ");document.adoptedStyleSheets=[...document.adoptedStyleSheets,s]})()");
            }
            catch (Exception)
            {
                return;
            }
        }
    }
    static readonly Dictionary<string, string> Subscriptions = new Dictionary<string, string> {
        { "easylist.txt", "https://easylist.to/easylist/easylist.txt" },
        { "easyprivacy.txt", "https://easylist.to/easylist/easyprivacy.txt" },
        { "ruadlist.txt", "https://easylist-downloads.adblockplus.org/advblock.txt" },
        { "easylistgermany.txt", "https://easylist.to/easylistgermany/easylistgermany.txt" },
        // Strict level only: cookie notices, pop-ups, widgets and more ad servers. Can break some sites.
        { @"strict\fanboy-annoyance.txt", "https://secure.fanboy.co.nz/fanboy-annoyance.txt" },
        { @"strict\peter-lowe.txt",
          "https://pgl.yoyo.org/adservers/serverlist.php?hostformat=adblockplus&showintro=0&mimetype=plaintext" }
    };
    static string ListFolder
    {
        get {
            return Path.Combine(Path.GetDirectoryName(ProfilesFolder), "Filters");
        }
    }
    static string listStatus = "";
    static bool listsBusy;
    IEnumerable<string> WantedLists()
    {
        yield return "easylist.txt";
        yield return "easyprivacy.txt";
        if (locale == "ru")
            yield return "ruadlist.txt";
        if (locale == "de")
            yield return "easylistgermany.txt";
        if (s.protection == 2)
        {
            yield return @"strict\fanboy-annoyance.txt";
            yield return @"strict\peter-lowe.txt";
        }
    }
    /// The strict level loads more lists: compile them again, download what is missing.
    async void ProtectionChanged()
    {
        if (!s.preferences.lists)
            return;
        await LoadLists();
        if (WantedLists().Any(n => !File.Exists(Path.Combine(ListFolder, n))))
            await UpdateLists();
    }
    /// Called after the window is visible. Nothing is downloaded unless the user enabled the lists.
    async void StartFilters()
    {
        if (window != 0 || !s.preferences.lists)
            return;
        await LoadLists();
        var stale = WantedLists()
                        .Select(n => Path.Combine(ListFolder, n))
                        .Any(f => !File.Exists(f) || DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(5));
        if (!stale)
            return;
        await Task.Delay(20000);
        if (s.preferences.lists)
            await UpdateLists();
    }
    async Task LoadLists()
    {
        int from = window;
        string strict = s.protection == 2 ? "strict" : "";
        var n = await Task.Run(() => Raw(from, "filters", 0, ListFolder, strict, ""));
        listsReady = !n.StartsWith("!") && n != "0";
        if (listsReady)
        {
            var dates = WantedLists().Select(x => Path.Combine(ListFolder, x)).Where(File.Exists)
                                     .Select(File.GetLastWriteTime).ToArray();
            listStatus = dates.Length == 0 ? "" : dates.Length + " · " + dates.Max().ToString("g");
        }
        foreach (var w in windows)
            w.RefreshSites();
    }
    async Task UpdateLists()
    {
        if (listsBusy)
            return;
        listsBusy = true;
        string problem = "";
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Directory.CreateDirectory(Path.Combine(ListFolder, "strict"));
            foreach (var name in WantedLists().ToArray())
            {
                string to = Path.Combine(ListFolder, name);
                try
                {
                    using (var client = new WebClient { Encoding = Encoding.UTF8 })
                    {
                        var text = await client.DownloadStringTaskAsync(Subscriptions[name]);
                        if (text.Length > 20000000 || Raw(window, "plausible", 0, text.Substring(0, Math.Min(text.Length, 4000)), "", "") != "1")
                            throw new InvalidDataException(name);
                        await Task.Run(() =>
                                       {
                                           File.WriteAllText(to + ".part", text);
                                           if (File.Exists(to))
                                               File.Delete(to);
                                           File.Move(to + ".part", to);
                                       });
                    }
                }
                catch (Exception ex)
                {
                    problem = ex.Message;
                }
            }
            await LoadLists();
            if (problem != "")
                listStatus += "   ! " + problem;
        }
        finally
        {
            listsBusy = false;
        }
        if (page == "settings")
            Render();
    }
    async void ToggleLists()
    {
        Change("pref", 0, "lists");
        if (s.preferences.lists)
        {
            listStatus = "…";
            Render();
            await UpdateLists();
        }
        else
        {
            await Aside("unfilter");
            listsReady = false;
            listStatus = "";
            foreach (var w in windows)
                w.RefreshSites();
        }
        Render();
    }
    // ---- Gestures and switches
    Dictionary<CoreWebView2, string> gestureIds = new Dictionary<CoreWebView2, string>();
    async Task RegisterGesture(CoreWebView2 web)
    {
        var token = await web.AddScriptToExecuteOnDocumentCreatedAsync(GestureScript);
        if (s.preferences.gestures)
            gestureIds[web] = token;
        else
            web.RemoveScriptToExecuteOnDocumentCreated(token);
    }
    async void ToggleOption(string key)
    {
        if (key == "lists")
        {
            ToggleLists();
            return;
        }
        Change("pref", 0, key);
        Render();
        if (key == "gestures")
            foreach (var v in views.Values.ToArray())
            {
                var web = v.Alive();
                if (web == null)
                    continue;
                string token;
                if (gestureIds.TryGetValue(web, out token))
                {
                    web.RemoveScriptToExecuteOnDocumentCreated(token);
                    gestureIds.Remove(web);
                }
                if (s.preferences.gestures)
                    await RegisterGesture(web);
            }
        if (key == "swipes" || key == "autofill")
            RefreshSites();
    }
    void SwitchRow(StackPanel p, string name, string key, bool value)
    {
        SwitchRow(p, name, value, () => ToggleOption(key));
    }
    void Zoom(string action)
    {
        if (Core == null)
            return;
        Change("zoom", 0, action);
        foreach (var t in s.tabs)
        {
            WebView2 view;
            if (views.TryGetValue(t.id, out view) && view.Alive() != null)
                ApplyScale(view, t.url);
        }
        UpdateBar();
        DrawFlyout();
    }
    void ApplyScale(WebView2 view, string uri)
    {
        double factor = int.Parse(Call("scale", 0, uri)) / 100.0;
        if (view != null && view.Alive() != null && Math.Abs(view.ZoomFactor - factor) > .001)
            view.ZoomFactor = factor;
    }
    // No host bridge. Only trusted, modified link clicks open a web URL. The second half remembers
    // that the user edited a form, so the tab is neither suspended nor unloaded. The last part counts
    // open WebSocket, EventSource and WebRTC connections: suspending a page closes its WebSockets for
    // good (tests/web/Compat.cs), which broke chats, friend lists and online status.
    static readonly string LinkScript = @"(()=>{const open=window.open.bind(window);
 const follow=e=>{
 if(!e.isTrusted||e.altKey||!(e.button===1||e.button===0&&e.ctrlKey))return;
 const a=e.composedPath().find(n=>n instanceof HTMLAnchorElement||n instanceof HTMLAreaElement);
 if(!a||!a.href||a.hasAttribute('download')||!/^https?:/i.test(a.href))return;
 e.preventDefault();e.stopImmediatePropagation();
 open(a.href,e.shiftKey?'SlendyShiftLink':'SlendyBackgroundLink','noopener');
 };
 addEventListener('auxclick',follow,true);addEventListener('click',follow,true);
 let edited=false;
 const own=Object.defineProperty;
 own(window,'" + Marker + @"',{value:()=>edited});
 addEventListener('input',e=>{if(e.isTrusted)edited=true},{capture:true,passive:true});
 addEventListener('submit',()=>{edited=false},true);
 })();" + Connections.Script(Marker + "l");
    const string GestureScript = @"(()=>{let start=null;
 addEventListener('pointerdown',e=>{start=e.isTrusted&&e.button===2?[e.clientX,e.clientY]:null},true);
 addEventListener('contextmenu',e=>{if(!start||!e.isTrusted)return;
 const x=e.clientX-start[0],y=e.clientY-start[1];start=null;
 if(Math.abs(x)<85||Math.abs(x)<2*Math.abs(y))return;
 e.preventDefault();if(x<0)history.back();else history.forward();
 },true);})();";
}
