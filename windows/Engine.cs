// WebView2 adapter: environment, page events, sleeping, measurements, commands.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using Path = System.IO.Path;
/// Tells the shell that a window covers its monitor on purpose. Without it the taskbar may come back over
/// a video as soon as a window of another monitor gets the focus.
static class Taskbar
{
    [ComImport, Guid("602D4995-B13A-429b-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList2
    {
        void HrInit();
        void AddTab(IntPtr window);
        void DeleteTab(IntPtr window);
        void ActivateTab(IntPtr window);
        void SetActiveAlt(IntPtr window);
        void MarkFullscreenWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool full);
    }
    static ITaskbarList2 list;
    public static void Mark(IntPtr window, bool full)
    {
        try
        {
            if (list == null)
            {
                var found = (ITaskbarList2)Activator.CreateInstance(
                    Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090")));
                found.HrInit();
                list = found;
            }
            list.MarkFullscreenWindow(window, full);
        }
        catch (COMException)
        {
            // Explorer is restarting. The next change asks again.
            list = null;
        }
    }
}
static class Engines
{
    /// The SDK throws on every read after the engine process has crashed. Such a page counts as absent.
    public static CoreWebView2 Alive(this WebView2 view)
    {
        try
        {
            return view.CoreWebView2;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
interface BrowserEngine
{
    void Go(string url);
    void Drop(int id);
    Task Sleep(int id);
}
partial class Shell : BrowserEngine
{
    static Task<CoreWebView2Environment> environment;
    Dictionary<int, WebView2> views = new Dictionary<int, WebView2>();
    // Steps made before the live page existed, and tabs that are just moving to one of them.
    Dictionary<int, Trail> trails = new Dictionary<int, Trail>();
    HashSet<int> rewinding = new HashSet<int>(), tracing = new HashSet<int>();
    Dictionary<int, CoreWebView2> cores = new Dictionary<int, CoreWebView2>();
    Dictionary<int, DateTime> inactive = new Dictionary<int, DateTime>();
    Dictionary<int, ImageSource> favicons = new Dictionary<int, ImageSource>();
    Dictionary<int, int> openers = new Dictionary<int, int>(), transfers = new Dictionary<int, int>(),
                         blockedOn = new Dictionary<int, int>();
    Dictionary<int, string> mainUri = new Dictionary<int, string>();
    Dictionary<int, byte[]> pageUri = new Dictionary<int, byte[]>();
    HashSet<int> loading = new HashSet<int>(), granted = new HashSet<int>(), edited = new HashSet<int>(),
                 connected = new HashSet<int>(),
                 popups = new HashSet<int>();
    List<int> pair = new List<int>();
    static List<CoreWebView2DownloadOperation> downloads = new List<CoreWebView2DownloadOperation>();
    int downloading, blocked;
    string lastBlock = "", blockedPopup = "";
    WindowState before;
    GridSplitter divider;
    bool Gaming
    {
        get {
            return s.gaming || auto;
        }
    }
    CoreWebView2 Core
    {
        get {
            return CoreOf(s.current);
        }
    }
    CoreWebView2 CoreOf(int id)
    {
        WebView2 v;
        return views.TryGetValue(id, out v) ? v.Alive() : null;
    }
    static readonly string[] Pages = { "settings", "downloads", "history",  "favorites",  "resources", "tabs",
                                       "profiles", "menu",      "keys",     "browsing",   "site",      "extensions",
                                       "import",   "logins",    "layout",   "wallpapers" };
    public void Go(string input)
    {
        if (input.StartsWith("slendy://"))
        {
            var name = input.Substring(9).TrimEnd('/');
            if (name == "bookmarks")
                name = "favorites";
            if (Flyouts.Contains(name))
                ShowFlyout(name);
            else if (Pages.Contains(name))
            {
                Show(name);
            }
            else if (name == "home")
                New();
            return;
        }
        string url = Call("resolve", 0, input);
        if (url == "")
            return;
        barText = null;
        page = "";
        CloseFlyout();
        var core = Core;
        if (core == null && s.Active.url != url)
            Change("branch", s.current);
        Change("source", s.current, url);
        Render();
        if (core != null)
            core.Navigate(url);
        FocusPage();
    }
    void FocusPage()
    {
        WebView2 v;
        if (page == "" && views.TryGetValue(s.current, out v) && v.IsVisible && v.Alive() != null)
            v.Focus();
        else
            Focus();
    }
    public new void Drop(int id)
    {
        WebView2 v;
        if (views.TryGetValue(id, out v))
        {
            CoreWebView2 core;
            if (cores.TryGetValue(id, out core))
            {
                gestureIds.Remove(core);
                watched.Remove(core);
                cores.Remove(id);
            }
            views.Remove(id);
            try
            {
                webs.Children.Remove(v);
                v.Dispose();
            }
            catch (InvalidOperationException)
            {
                // The engine has crashed, there is nothing left to release.
            }
        }
        if (s.Find(id) == null)
        {
            favicons.Remove(id);
            openers.Remove(id);
        }
        trails.Remove(id);
        rewinding.Remove(id);
        blockedOn.Remove(id);
        inactive.Remove(id);
        loading.Remove(id);
        granted.Remove(id);
        edited.Remove(id);
        connected.Remove(id);
        popups.Remove(id);
        mainUri.Remove(id);
        pageUri.Remove(id);
        if (pair.Contains(id))
            pair.Clear();
    }
    bool Live(int id, WebView2 v)
    {
        WebView2 now;
        return views.TryGetValue(id, out now) && now == v;
    }
    void Later(Action fn)
    {
        Dispatcher.BeginInvoke(fn);
    }
    Task<CoreWebView2Environment> Environs()
    {
        if (environment == null || environment.IsFaulted)
            environment = CoreWebView2Environment.CreateAsync(
                null, Path.Combine(root, "Web"),
                new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = s.preferences.extensions && !incog,
                                                     Language = locale,
                                                     // The engine's own upgrade: it tries HTTPS and falls back to http.
                                                     AdditionalBrowserArguments = s.preferences.https_first
                                                         ? "--enable-features=HttpsUpgrades" : "" });
        return environment;
    }
    void Hide(int id, WebView2 v)
    {
        if (v.Visibility != Visibility.Visible)
            return;
        var web = v.Alive();
        if (web != null)
        {
            if (s.mode != 0 && !web.IsDocumentPlayingAudio && !Busy(id))
                web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            Remember(id, web);
        }
        inactive[id] = DateTime.UtcNow;
        v.Visibility = Visibility.Collapsed;
    }
    bool Busy(int id)
    {
        return granted.Contains(id) || transfers.ContainsKey(id);
    }
    void Arrange(List<int> visible)
    {
        bool two = visible.Count == 2;
        foreach (var id in visible)
        {
            WebView2 v;
            if (!views.TryGetValue(id, out v))
                continue;
            Grid.SetColumn(v, two && id == visible[1] ? 2 : 0);
            Grid.SetColumnSpan(v, two ? 1 : 3);
        }
        if (two && divider == null)
        {
            divider = new GridSplitter { Width = 6, Background = line,
                                         HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(divider, 1);
            webs.Children.Add(divider);
        }
        if (!two && divider != null)
        {
            webs.Children.Remove(divider);
            divider = null;
            foreach (var i in new[] { 0, 2 })
                webs.ColumnDefinitions[i].Width = new GridLength(1, GridUnitType.Star);
        }
    }
    void Split(int id)
    {
        pair.Clear();
        if (id != s.current && s.Find(id) != null && Shows(s.Active))
        {
            pair.Add(s.current);
            pair.Add(id);
        }
        page = "";
        Render();
    }
    bool OnScreen(int id)
    {
        return page == "" && (id == s.current || pair.Contains(id) && pair.Contains(s.current));
    }
    WebView2 CreateView(int id)
    {
        var v = new WebView2();
        if (!OnScreen(id))
        {
            v.Visibility = Visibility.Collapsed;
            inactive[id] = DateTime.UtcNow;
        }
        Grid.SetColumnSpan(v, 3);
        views.Add(id, v);
        webs.Children.Add(v);
        loading.Add(id);
        // In a split view the page that takes the focus becomes the current tab.
        v.GotFocus += (o, e) =>
        {
            CloseFlyout();
            if (id == s.current || !pair.Contains(id) || !Live(id, v) || page != "")
                return;
            Change("switch", id);
            RefreshTabs();
        };
        return v;
    }
    async Task Prepare(int id, WebView2 v)
    {
        var env = await Environs();
        if (!Live(id, v))
            return;
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = incog;
        await v.EnsureCoreWebView2Async(env, options);
        if (Live(id, v))
            await Wire(id, v, v.CoreWebView2);
    }
    async void ShowSite(Tab t)
    {
        WebView2 v;
        int id = t.id;
        if (views.TryGetValue(id, out v))
        {
            if (v.Alive() != null)
            {
                var web = v.Alive();
                if (web.IsSuspended)
                    web.Resume();
                web.IsMuted = t.mute;
                web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            v.Visibility = Visibility.Visible;
            inactive.Remove(id);
            edited.Remove(id);
            connected.Remove(id);
            return;
        }
        v = CreateView(id);
        if (OnScreen(id) && pair.Contains(id))
            Arrange(pair);
        try
        {
            await Prepare(id, v);
            var tab = s.Find(id);
            if (!Live(id, v) || tab == null)
                return;
            v.CoreWebView2.Navigate(tab.url);
            if (id == s.current && !address.IsKeyboardFocused)
                FocusPage();
        }
        catch (Exception ex)
        {
            if (!Live(id, v))
                return;
            Drop(id);
            page = "tabs";
            Render();
            Tell("WebView2 · " + ex.Message);
        }
    }
    /// Keeps window.opener, which the sign-in windows of Google, Apple and others depend on.
    async void Adopt(CoreWebView2NewWindowRequestedEventArgs e, CoreWebView2Deferral deferral, int opener, string url)
    {
        int id = s.next;
        try
        {
            Change("popup", opener, Web(url) ? url : "");
            if (s.Find(id) == null)
                return;
            openers[id] = opener;
            popups.Add(id);
            page = "";
            var v = CreateView(id);
            Render();
            await Prepare(id, v);
            if (Live(id, v))
            {
                e.NewWindow = v.CoreWebView2;
                FocusPage();
            }
        }
        catch (Exception)
        {
            Drop(id);
            CloseTab(id);
        }
        finally
        {
            e.Handled = true;
            deferral.Complete();
        }
    }
    static bool Web(string uri)
    {
        return uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }
    /// Documents the user opened: a page of the web must not lead to files of this computer.
    static readonly HashSet<string> documents = new HashSet<string>();
    static bool Document(string uri)
    {
        return uri.StartsWith("file:///", StringComparison.OrdinalIgnoreCase);
    }
    /// Our own navigation to a file, a step back to one, or a click from one document to another.
    bool MayOpen(int id, string uri, string from, bool clicked)
    {
        var t = s.Find(id);
        if (Raw(window, "resolve", 0, uri, "", "") != uri)
            return false;
        if (t != null && t.url == uri || clicked && Document(from))
            documents.Add(uri);
        return documents.Contains(uri);
    }
    async Task Wire(int id, WebView2 v, CoreWebView2 core)
    {
        cores[id] = core;
        trails[id] = Read<Trail>("steps", id) ?? new Trail();
        core.HistoryChanged += (o, e) => Trace(id, v, core);
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        var tab = s.Find(id);
        core.IsMuted = tab != null && tab.mute;
        ApplySiteOptions(core);
        WatchRequests(core);
        core.NavigationStarting += (o, e) =>
        {
            Uri u;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out u))
            {
                e.Cancel = true;
                return;
            }
            if (u.Scheme == "file")
            {
                if (!MayOpen(id, e.Uri, core.Source, e.IsUserInitiated))
                {
                    e.Cancel = true;
                    return;
                }
            }
            else if (u.Scheme != "http" && u.Scheme != "https")
            {
                // Other schemes go to the engine, which asks before it starts an application.
                e.Cancel =
                    new[] { "edge", "chrome", "javascript", "vbscript", "view-source" }.Contains(u.Scheme);
                return;
            }
            if (u.UserInfo != "")
            {
                e.Cancel = true;
                return;
            }
            mainUri[id] = e.Uri;
            if (SiteKey(e.Uri) != SiteKey(core.Source))
                favicons.Remove(id);
            pageUri[id] = Utf(e.Uri);
            loading.Add(id);
            granted.Remove(id);
            blockedOn.Remove(id);
            Change("source", id, e.Uri);
            Soon();
        };
        core.SourceChanged += (o, e) =>
        {
            if (!Live(id, v) || !Web(core.Source) && !documents.Contains(core.Source))
                return;
            pageUri[id] = Utf(core.Source);
            // Single-page sites change the address without a navigation.
            if (e.IsNewDocument || loading.Contains(id))
                Change("source", id, core.Source, core.DocumentTitle);
            else
                Change("visit", id, core.Source, core.DocumentTitle, DateTime.Now.ToString("g"));
            ApplyScale(v, core.Source);
            Soon();
            if (rewinding.Contains(id))
                Trace(id, v, core);
        };
        core.ContentLoading += (o, e) => HideAds(core);
        core.DOMContentLoaded += (o, e) => HideGeneric(core);
        core.NavigationCompleted += (o, e) =>
        {
            if (!Live(id, v))
                return;
            loading.Remove(id);
            if (rewinding.Contains(id))
                Trace(id, v, core);
            var t = s.Find(id);
            if (v.Visibility != Visibility.Visible && s.mode != 0 && !core.IsDocumentPlayingAudio && !Busy(id))
                core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            if (t != null && (Web(core.Source) || documents.Contains(core.Source)))
            {
                if (e.IsSuccess)
                    Change("visit", id, core.Source, core.DocumentTitle, DateTime.Now.ToString("g"));
                else if (core.Source != t.url)
                    Change("source", id, core.Source, core.DocumentTitle);
                if (t.scroll > 0 && e.IsSuccess)
                    Restore(core, t.scroll);
            }
            Soon();
        };
        core.DocumentTitleChanged += (o, e) =>
        {
            if (!Live(id, v) || !Web(core.Source) && !documents.Contains(core.Source))
                return;
            Change("source", id, core.Source, core.DocumentTitle);
            Soon();
        };
        core.IsDocumentPlayingAudioChanged += (o, e) => Soon();
        core.FaviconChanged += (o, e) => TakeIcon(id, v, core);
        core.ContainsFullScreenElementChanged += (o, e) =>
        {
            if (Live(id, v) && (id == s.current || !core.ContainsFullScreenElement))
                SetFull(core.ContainsFullScreenElement);
        };
        // The WPF control answers window.close() by closing the whole browser window. Its handler is private,
        // the SDK version is fixed, and tests/ui.ps1 covers this.
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var field in v.GetType().GetFields(hidden))
        {
            var own = field.FieldType.GetMethod("CoreWebView2_WindowCloseRequested", hidden);
            if (own != null)
                core.WindowCloseRequested -= (EventHandler<object>)Delegate.CreateDelegate(typeof(EventHandler<object>),
                                                                                           field.GetValue(v), own);
        }
        core.WindowCloseRequested += (o, e) => Later(() =>
                                                     {
                                                         if (Live(id, v))
                                                             CloseTab(id);
                                                     });
        core.NewWindowRequested += (o, e) =>
        {
            string target = e.Uri;
            bool web = Web(target);
            if (!e.IsUserInitiated ||
                !web && target != "" && !target.StartsWith("about:") && !target.StartsWith("blob:"))
            {
                e.Handled = true;
                if (web)
                    Later(() => PopupBlocked(id, target));
                return;
            }
            bool shifted = e.Name == "SlendyShiftLink" || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            bool modified = e.Name == "SlendyBackgroundLink" || e.Name == "SlendyShiftLink" ||
                            Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ||
                            Mouse.MiddleButton == MouseButtonState.Pressed;
            if (modified && web)
            {
                e.Handled = true;
                bool front = shifted ^ s.preferences.foreground;
                Later(() =>
                      {
                          if (Live(id, v))
                              OpenLink(target, "", front && id == s.current, id);
                      });
                return;
            }
            var deferral = e.GetDeferral();
            Later(() => Adopt(e, deferral, id, target));
        };
        core.ContextMenuRequested += (o, e) => PageMenu(id, core, e);
        core.PermissionRequested += (o, e) =>
        {
            granted.Add(id);
            e.State = CoreWebView2PermissionState.Default;
        };
        core.WebResourceRequested += (o, e) =>
        {
            string uri = e.Request.Uri;
            string main;
            byte[] from;
            if (e.ResourceContext == CoreWebView2WebResourceContext.Document && mainUri.TryGetValue(id, out main) &&
                    main == uri ||
                !pageUri.TryGetValue(id, out from))
                return;
            var bytes = Utf(uri);
            if (verdict(bytes, (UIntPtr)bytes.Length, from, (UIntPtr)from.Length, (int)e.ResourceContext) == 0)
                return;
            blocked++;
            int n;
            blockedOn.TryGetValue(id, out n);
            blockedOn[id] = n + 1;
            Uri u;
            if (Uri.TryCreate(uri, UriKind.Absolute, out u))
                lastBlock = u.Host;
            e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "Content-Length: 0");
        };
        core.DownloadStarting += (o, e) => Download(id, v, core, e);
        core.ProcessFailed += (o, e) =>
        {
            if (!Live(id, v))
                return;
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                EngineLost();
                return;
            }
            if (e.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited)
                return;
            Later(() =>
                  {
                      if (!Live(id, v))
                          return;
                      Drop(id);
                      if (id == s.current)
                          page = "tabs";
                      Render();
                  });
        };
        await core.AddScriptToExecuteOnDocumentCreatedAsync(LinkScript);
        if (Live(id, v) && s.preferences.gestures)
            await RegisterGesture(core);
    }
    static bool reviving;
    static DateTime lastLoss;
    /// The engine process serves every window of the profile and takes all pages with it. Every tab reports
    /// the loss, one pass answers: all dead pages go first, then the visible ones load again.
    void EngineLost()
    {
        if (reviving)
            return;
        reviving = true;
        Later(() =>
              {
                  reviving = false;
                  environment = null;
                  // A page that crashes the engine again at once is not reloaded without the user.
                  bool again = DateTime.UtcNow - lastLoss < TimeSpan.FromSeconds(30);
                  lastLoss = DateTime.UtcNow;
                  downloads.Clear();
                  var all = windows.ToArray();
                  foreach (var w in all)
                  {
                      w.CloseFind();
                      foreach (var id in w.views.Keys.ToArray())
                          w.Drop(id);
                      w.transfers.Clear();
                      w.downloading = 0;
                      if (w.full)
                          w.SetFull(false);
                      if (again && w.Shows(w.s.Active))
                          w.page = "tabs";
                  }
                  foreach (var w in all)
                  {
                      w.Render();
                      w.Notify(w.L(again ? "Движок снова остановился. Выберите вкладку, чтобы загрузить её."
                                         : "Движок остановился. Вкладки загружаются заново."),
                               w.address, 6);
                  }
              });
    }
#pragma warning disable 0649
    class Entry
    {
        public string url;
    }
    class EntryList
    {
        public int currentIndex;
        public Entry[] entries;
    }
#pragma warning restore 0649
    /// Copies the steps the engine knows into the session, so they outlive the page. Pages may report many
    /// changes at once, a short pause answers all of them.
    async void Trace(int id, WebView2 v, CoreWebView2 core)
    {
        if (!tracing.Add(id))
            return;
        try
        {
            await Task.Delay(120);
            // Changes from here on start a new pass.
            tracing.Remove(id);
            if (!Live(id, v))
                return;
            if (rewinding.Contains(id))
            {
                var now = s.Find(id);
                if (now == null || core.Source != now.url)
                    return;
                // The page was opened as an earlier step, so the engine starts counting from it.
                await core.CallDevToolsProtocolMethodAsync("Page.resetNavigationHistory", "{}");
                rewinding.Remove(id);
                if (!Live(id, v))
                    return;
            }
            var known = json.Deserialize<EntryList>(
                await core.CallDevToolsProtocolMethodAsync("Page.getNavigationHistory", "{}"));
            Trail old;
            if (!Live(id, v) || rewinding.Contains(id) || !trails.TryGetValue(id, out old) || known.entries == null)
                return;
            if (known.entries.Length > 1)
                old.ahead = new string[0];
            var steps = new Trail {
                back = old.back.Concat(known.entries.Take(known.currentIndex).Select(x => x.url)).ToArray(),
                ahead = known.entries.Skip(known.currentIndex + 1).Select(x => x.url).Concat(old.ahead).ToArray()
            };
            Change("trail", id, json.Serialize(steps));
        }
        catch (Exception)
        {
            // The page was closed meanwhile.
        }
    }
    /// One step of the current tab: by the engine while it has one, then by the saved steps.
    void NavigateHistory(bool forward)
    {
        if (page != "")
        {
            Open(page);
            return;
        }
        int id = s.current;
        var web = Core;
        if (web != null && !rewinding.Contains(id) && (forward ? web.CanGoForward : web.CanGoBack))
        {
            if (forward)
                web.GoForward();
            else
                web.GoBack();
            return;
        }
        if (!CanStep(forward))
            return;
        barText = null;
        Change("walk", id, forward ? "ahead" : "back");
        var url = s.Active.url;
        if (url == "")
            Drop(id);
        else if (web != null)
        {
            trails[id] = Read<Trail>("steps", id) ?? new Trail();
            rewinding.Add(id);
            loading.Add(id);
            web.Navigate(url);
        }
        Render();
    }
    bool CanStep(bool forward)
    {
        var web = Core;
        if (web != null && !rewinding.Contains(s.current) && (forward ? web.CanGoForward : web.CanGoBack))
            return true;
        var steps = Read<Trail>("steps", s.current);
        return steps != null && (forward ? steps.ahead : steps.back).Length > 0;
    }
    bool soon;
    /// Title, icon, address and sound events arrive in bursts. One refresh answers all of them.
    void Soon()
    {
        if (soon)
            return;
        soon = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
                                                                       {
                                                                           soon = false;
                                                                           RefreshTabs();
                                                                       }));
    }
    void PopupBlocked(int id, string target)
    {
        if (id != s.current || full)
            return;
        blockedPopup = target;
        Notify(L("Всплывающее окно заблокировано") + " · " + new Uri(target).Host, address, 4);
    }
    void SetFull(bool on)
    {
        if (full == on)
            return;
        full = on;
        if (on)
        {
            before = WindowState;
            // WindowChrome cuts a maximized window to the work area: the taskbar would show through the cut.
            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            // The limits of a maximized window are read again only on a state change.
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, border);
            WindowState = before;
        }
        Taskbar.Mark(new System.Windows.Interop.WindowInteropHelper(this).Handle, on);
        Render();
    }
    async void Download(int id, WebView2 v, CoreWebView2 core, CoreWebView2DownloadStartingEventArgs e)
    {
        var d = e.DownloadOperation;
        var previousUrl = core.Source;
        if (TakeStoreDownload(previousUrl, e))
            return;
        var previousTitle = core.DocumentTitle;
        bool ended = false, counted = false;
        Action finish = () =>
        {
            if (ended || d.State == CoreWebView2DownloadState.InProgress)
                return;
            ended = true;
            if (counted && downloading > 0)
            {
                downloading--;
                int n;
                if (transfers.TryGetValue(id, out n) && n > 1)
                    transfers[id] = n - 1;
                else
                    transfers.Remove(id);
            }
            if (d.State == CoreWebView2DownloadState.Completed)
            {
                Change("complete", 0, d.ResultFilePath, d.BytesReceived.ToString(), DateTime.Now.ToString("g"));
                if (!full)
                    Notify(L("Загрузка завершена") + " · " + Path.GetFileName(d.ResultFilePath), arrow, 4);
            }
            UpdateBar();
        };
        d.StateChanged += (x, y) =>
        {
            finish();
            if (page == "downloads" || flyout == "downloads")
                Later(Render);
        };
        if (s.preferences.ask_download)
        {
            using (var deferral = e.GetDeferral())
            {
                await Dispatcher.InvokeAsync(() =>
                                             {
                                                 try
                                                 {
                                                     var dlg = new Microsoft.Win32.SaveFileDialog {
                                                         FileName = Path.GetFileName(e.ResultFilePath),
                                                         InitialDirectory = Path.GetDirectoryName(e.ResultFilePath),
                                                         OverwritePrompt = true, AddExtension = false
                                                     };
                                                     if (dlg.ShowDialog(this) == true)
                                                         e.ResultFilePath = dlg.FileName;
                                                     else
                                                         e.Cancel = true;
                                                 }
                                                 catch (Exception)
                                                 {
                                                     e.Cancel = true;
                                                 }
                                             });
                if (e.Cancel)
                    return;
            }
        }
        Later(() =>
              {
                  if (!Live(id, v) || s.Find(id) == null)
                      return;
                  loading.Remove(id);
                  if (Web(previousUrl) && previousUrl != d.Uri)
                      Change("source", id, previousUrl, previousTitle);
                  else if (popups.Contains(id))
                  {
                      // A window opened only for this file has nothing to show.
                      if (s.tabs.Length > 1 && !transfers.ContainsKey(id))
                          CloseTab(id);
                  }
                  else if (s.Find(id).url == d.Uri)
                      Change("download", id);
                  Render();
              });
        downloads.Insert(0, d);
        if (d.State == CoreWebView2DownloadState.InProgress)
        {
            counted = true;
            downloading++;
            int old;
            transfers.TryGetValue(id, out old);
            transfers[id] = old + 1;
        }
        UpdateBar();
        finish();
    }
    // ---- Sleeping and unloading. Decisions are made by the core, see policy.rs.
#pragma warning disable 0649
    class Probe
    {
        public bool edited;
        public int y, live;
    }
    class Sample
    {
        public int count, missed, working, @private, ram_load, ram_used, ram_total;
        public double? cpu, system_cpu, gpu, system_gpu;
    }
#pragma warning restore 0649
    /// A random name: pages can neither rely on it nor recognise the browser by it.
    static readonly string Marker = "_" + Guid.NewGuid().ToString("N").Substring(0, 12);
    async Task<Probe> Inspect(CoreWebView2 web)
    {
        // A focused frame of another site may hold a form that cannot be checked, so it counts as edited.
        var script = "(()=>{const w=f=>{try{if(f['" + Marker + "']&&f['" + Marker +
                     "']())return true}catch(e){}for(let i=0;i<f.frames.length&&i<50;i++)try{if(w(f.frames[i]))return " +
                     "true}catch(e){}return false};const c=f=>{let n=0;try{n=f['" + Marker + "l']?f['" + Marker +
                     "l']():0}catch(e){}for(let i=0;i<f.frames.length&&i<50;i++)n+=c(f.frames[i]);return n};" +
                     "const a=document.activeElement;return{edited:w(window)||" +
                     "!!a&&a.tagName=='IFRAME',y:Math.max(0,Math.round(scrollY)),live:c(window)}})()";
        try
        {
            var run = web.ExecuteScriptAsync(script);
            if (await Task.WhenAny(run, Task.Delay(1500)) != run)
                return null;
            return json.Deserialize<Probe>(run.Result);
        }
        catch (Exception)
        {
            return null;
        }
    }
    async void Remember(int id, CoreWebView2 web)
    {
        var t = s.Find(id);
        if (t == null || !Web(web.Source))
            return;
        string at = t.url;
        var p = await Inspect(web);
        t = s.Find(id);
        if (p != null && t != null && t.url == at && t.scroll != p.y)
            Change("scroll", id, p.y.ToString());
    }
    static async void Restore(CoreWebView2 web, int y)
    {
        try
        {
            await web.ExecuteScriptAsync(
                "(()=>{let n=0,stop=false;for(const k of ['wheel','pointerdown','keydown'])addEventListener(k,()=>stop=" +
                "true,{once:true,passive:true});const f=()=>{if(stop)return;scrollTo(0," + y + ");if(Math.abs(scrollY-" +
                y + ")>4&&n++<15)setTimeout(f,200)};if(scrollY<5)f()})()");
        }
        catch (Exception)
        {
        }
    }
    public Task Sleep(int id)
    {
        return Doze(id, "manual");
    }
    int Flags(int id, WebView2 v)
    {
        var web = v.Alive();
        return (v.Visibility == Visibility.Visible ? 1 : 0) | (web.IsDocumentPlayingAudio ? 2 : 0) |
               (loading.Contains(id) ? 4 : 0) | (Busy(id) ? 8 : 0) | (web.IsSuspended ? 16 : 0) | (Gaming ? 32 : 0) |
               (edited.Contains(id) ? 64 : 0) | (connected.Contains(id) ? 128 : 0);
    }
    async Task Doze(int id, string manual = "")
    {
        WebView2 v;
        if (!views.TryGetValue(id, out v) || v.Alive() == null)
            return;
        var web = v.Alive();
        var found = await Inspect(web);
        if (!Live(id, v))
            return;
        if (found == null || found.edited)
            edited.Add(id);
        if (found != null && found.live > 0)
            connected.Add(id);
        if (manual != "" && Call("policy", id, Flags(id, v).ToString(), "0", manual) != "sleep")
            return;
        if (v.Visibility == Visibility.Visible || edited.Contains(id) || connected.Contains(id))
            return;
        try
        {
            web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            if (!await web.TrySuspendAsync() || !Live(id, v))
                return;
            if (v.Visibility == Visibility.Visible)
                web.Resume();
            Soon();
        }
        catch (COMException)
        {
        }
    }
    bool sweeping;
    async Task Sweep(DateTime now)
    {
        if (sweeping)
            return;
        sweeping = true;
        try
        {
            var list = new StringBuilder();
            foreach (var hidden in inactive)
            {
                WebView2 v;
                if (views.TryGetValue(hidden.Key, out v) && v.Alive() != null)
                    list.Append(hidden.Key)
                        .Append(':')
                        .Append(Flags(hidden.Key, v))
                        .Append(':')
                        .Append((long)(now - hidden.Value).TotalSeconds)
                        .Append(';');
            }
            if (list.Length == 0)
                return;
            foreach (var row in Call("sweep", pressure ? 1 : 0, list.ToString())
                         .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var part = row.Split(':');
                int id = int.Parse(part[0]);
                if (!inactive.ContainsKey(id))
                    continue;
                if (part[1] == "sleep")
                    await Doze(id);
                else
                {
                    Drop(id);
                    Soon();
                }
            }
        }
        finally
        {
            sweeping = false;
        }
    }
    string lastStats = "RAM   ·   CPU    …", systemStats = "";
    DateTime last, checkedAt;
    bool pressure, measuring;
    System.Windows.Shapes.Path arc;
    int load;
    void DrawDial()
    {
        if (arc == null || load == 0)
            return;
        double angle = Math.PI * 2 * Math.Min(99.9, load) / 100;
        var path = new PathFigure { StartPoint = new Point(21, 3) };
        path.Segments.Add(new ArcSegment(new Point(21 + 18 * Math.Sin(angle), 21 - 18 * Math.Cos(angle)),
                                         new Size(18, 18), 0, angle > Math.PI, SweepDirection.Clockwise, true));
        var geom = new PathGeometry();
        geom.Figures.Add(path);
        arc.Data = geom;
        arc.ToolTip = "RAM Windows · " + load + "%";
    }
    static string Percent(double? n)
    {
        return n.HasValue ? n.Value.ToString("F1") + "%" : "…";
    }
    HashSet<int> EngineProcesses()
    {
        var pids = new HashSet<int>();
        if (environment != null && environment.Status == TaskStatus.RanToCompletion && views.Count > 0)
            try
            {
                foreach (var p in environment.Result.GetProcessInfos())
                    pids.Add(p.ProcessId);
            }
            catch (Exception)
            {
            }
        return pids;
    }
    async void Measure()
    {
        if (measuring)
            return;
        measuring = true;
        last = DateTime.UtcNow;
        try
        {
            bool graphics = !Gaming && s.mode != 2 && metric != null || page == "resources";
            var data = json.Deserialize<Sample>(
                await Aside("measure", String.Join(",", EngineProcesses()), graphics ? 1 : 0));
            pressure = s.budget > 0 ? data.@private > s.budget : data.ram_load >= 88;
            lastStats = (pressure ? "! " : "") + "RAM    " + data.@private + " " + L("МБ") + "\nCPU     " + Percent(data.cpu) +
                        (graphics ? "\nGPU     " + Percent(data.gpu) : "");
            systemStats = "Working Set   " + data.working + " " + L("МБ") + "     ·     PID   " + data.count +
                          "     ·     " + L("Пропущено") + "   " + data.missed + "\nWindows:     CPU   " +
                          Percent(data.system_cpu) + "     ·     GPU   " + Percent(data.system_gpu);
            if (metric != null)
                metric.Text = lastStats;
            lastSample = data;
            ShowSample();
            load = data.ram_load;
            DrawDial();
        }
        finally
        {
            measuring = false;
        }
    }
    DispatcherTimer ticker = new DispatcherTimer(DispatcherPriority.Background);
    void Wake()
    {
        if (ticker.Interval.TotalSeconds > 2)
            ticker.Interval = TimeSpan.FromSeconds(2);
    }
    void StartTimers()
    {
        ticker.Interval = TimeSpan.FromSeconds(2);
        ticker.Tick += async (o, e) =>
        {
            var now = DateTime.UtcNow;
            bool idle = WindowState == WindowState.Minimized;
            // Nothing on screen needs the fast beat, and the sleep policy works with minutes.
            ticker.Interval = TimeSpan.FromSeconds(idle || Gaming || s.mode == 2 ? 6 : 2);
            if ((page == "downloads" || flyout == "downloads") && downloading > 0 && !idle)
                Render();
            if ((metric != null && !idle || page == "resources" && !idle || s.budget > 0) &&
                (now - last).TotalSeconds >= (Gaming        ? 14
                                              : s.mode == 2 ? 7
                                              : IsActive    ? 1
                                                            : 5))
                Measure();
            if ((now - checkedAt).TotalSeconds < 5)
                return;
            checkedAt = now;
            bool gaming = s.games != "" && await Aside("playing", s.games) == "1";
            if (auto != gaming)
            {
                auto = gaming;
                Render();
            }
            await Sweep(now);
        };
        ticker.Start();
    }
    // ---- Keyboard. Chords and their meaning belong to the core, see shortcuts.rs.
    void Keys(object o, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (editing && k == Key.Escape)
        {
            e.Handled = true;
            StopEditor();
            return;
        }
        if (editing)
        {
            if (Keyboard.FocusedElement is TextBox) return;
            if (mods == ModifierKeys.Control && (k==Key.Z || k==Key.Y)) StepHistory(k==Key.Y);
            else if (mods == ModifierKeys.Control && k==Key.S) SaveStudio();
            else if (k==Key.Tab || Keyboard.FocusedElement is Slider) return;
            else Nudge(k,mods);
            e.Handled=true;
            return;
        }
        bool function = k >= Key.F1 && k <= Key.F12 || k == Key.Escape;
        if (mods.HasFlag(ModifierKeys.Windows) ||
            (mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && !function || k == Key.LeftCtrl ||
            k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift)
            return;
        string command =
            Call("shortcut", 0, k.ToString(),
                 KeyFlags(mods));
        var fn = command == "" ? null : Command(command);
        if (fn == null)
            return;
        e.Handled = true;
        Later(fn);
    }
    /// Null when the command has nothing to act on, so the key reaches the page.
    Action Command(string command)
    {
        var web = Core;
        if (command.Length == 4 && command.StartsWith("tab") && char.IsDigit(command[3]))
            return () =>
            {
                page = "";
                Act("number", command[3] - '0');
            };
        switch (command)
        {
        case "interface": return StartEditor;
        case "closeWindow":
            return Close;
        case "duplicate":
            return () =>
            {
                page = "";
                Act("duplicate", s.current);
            };
        case "mute":
            return () => Act("mute", s.current);
        case "home":
            return GoHome;
        case "favorites":
        case "resources":
        case "menu":
        case "settings":
        case "tabs":
        case "history":
        case "downloads":
            return () => Open(command);
        case "privacy":
            return () =>
            {
                category = 2;
                Show("settings");
            };
        case "bar":
            return () => ToggleOption("bar");
        case "sidebar":
            return () => Act("side");
        case "bookmarkAll":
            return () =>
            {
                var name = Ask("\uE8F4", "Закладки из всех вкладок", s.spaces[s.space], "Папка, в которую они попадут");
                if (name != null)
                {
                    page = "favorites";
                    Act("bookmarkAll", 0, name);
                }
            };
        case "moveLeft":
        case "moveRight":
            return () => Act("shiftTab", command == "moveLeft" ? 0 : 1);
        case "open":
            return OpenFile;
        case "save":
            if (web == null)
                return null;
            return async () => await web.ShowSaveAsUIAsync();
        case "stop":
            if (flyout != "")
                return () => CloseFlyout(true);
            if (hints != null && hints.IsOpen)
                return CloseHints;
            if (findBar != null)
                return CloseFind;
            if (address != null && address.IsKeyboardFocused && address.Text != barText)
                return () =>
                {
                    address.Text = page == "" ? s.Active.url : "slendy://" + page;
                    address.SelectAll();
                    FocusPage();
                };
            if (page != "")
                return () => Open(page);
            if (full && (web == null || !web.ContainsFullScreenElement))
                return () => SetFull(false);
            if (web != null && loading.Contains(s.current))
                return web.Stop;
            return null;
        case "zoomReset":
        case "zoomIn":
        case "zoomOut":
            return () => Zoom(command);
        case "find":
            if (web == null || page != "")
                return null;
            return OpenFind;
        case "findNext":
        case "findPrevious":
            if (web == null || page != "")
                return null;
            return () =>
            {
                if (findBar == null)
                    OpenFind();
                else
                    FindStep(command == "findNext");
            };
        case "fullscreen":
            return () => SetFull(!full);
        case "devtools":
            if (web == null)
                return null;
            return web.OpenDevToolsWindow;
        case "print":
            if (web == null)
                return null;
            return () => web.ShowPrintUI();
        case "back":
            if (page == "" && !CanStep(false))
                return null;
            return () => NavigateHistory(false);
        case "forward":
            if (page == "" && !CanStep(true))
                return null;
            return () => NavigateHistory(true);
        case "restore":
            return () =>
            {
                page = "";
                Act("restore");
            };
        case "new":
            return () => New();
        case "close":
            return () => CloseTab(s.current);
        case "previous":
        case "next":
            return () =>
            {
                page = "";
                Act("next", command == "previous" ? 1 : 0);
            };
        case "window":
            return () => NewWindow();
        case "private":
            return () => Launch("--private");
        case "search":
        case "address":
            return () =>
            {
                if (full)
                    SetFull(false);
                address.Focus();
                if (command == "search")
                    address.Clear();
                else
                    address.SelectAll();
            };
        case "bookmark":
            return Bookmark;
        case "reload":
        case "refresh":
            if (web == null)
                return null;
            return () => Reload(command == "refresh");
        case "split":
            return ToggleSplit;
        case "pip":
            if (web == null)
                return null;
            return PictureInPicture;
        }
        return null;
    }
    async void Reload(bool bypass)
    {
        var web = Core;
        if (web == null)
            return;
        if (bypass)
            try
            {
                await web.CallDevToolsProtocolMethodAsync("Page.reload", "{\"ignoreCache\":true}");
                return;
            }
            catch (Exception)
            {
            }
        web.Reload();
    }
    void ToggleSplit()
    {
        if (pair.Count == 2)
        {
            pair.Clear();
            Render();
            return;
        }
        // The most recently used other page of this space.
        var other = s.tabs.Where(t => t.id != s.current && t.space == s.space && t.url != "")
                        .OrderByDescending(t => inactive.ContainsKey(t.id) ? inactive[t.id] : DateTime.MinValue)
                        .FirstOrDefault();
        if (other == null || !Shows(s.Active))
            Notify(L("Откройте два сайта, чтобы показать их рядом"), address, 3);
        else
            Split(other.id);
    }
    async void PictureInPicture()
    {
        try
        {
            await Core.CallDevToolsProtocolMethodAsync(
                "Runtime.evaluate",
                "{\"userGesture\":true,\"awaitPromise\":true,\"expression\":\"(async()=>{if(document." +
                    "pictureInPictureElement)return document.exitPictureInPicture();const v=[...document." +
                    "querySelectorAll('video')].filter(v=>v.readyState>1).sort((a,b)=>b.clientWidth*b.clientHeight-" +
                    "a.clientWidth*a.clientHeight)[0];if(v)await v.requestPictureInPicture()})()\"}");
        }
        catch (Exception)
        {
        }
    }
}
