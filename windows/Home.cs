// Toolbar, address field with local suggestions, sidebar and the home page.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
using Path = System.IO.Path;
partial class Shell
{
    DockPanel Toolbar()
    {
        var p = new DockPanel { Height = new[] { 39, 44, 49 }[s.density], Margin = new Thickness(10, 0, 9, 4) };
        Put(p, TopIcon("\uE72B", "Назад", () => NavigateHistory(false)));
        Put(p, TopIcon("\uE72A", "Вперёд", () => NavigateHistory(true)));
        reload = TopIcon("\uE72C", "Обновить / остановить",
                         () =>
                         {
                             if (Core != null && loading.Contains(s.current))
                                 Core.Stop();
                             else
                                 Reload(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                         });
        Put(p, reload);
        if (s.preferences.home_button)
            Put(p, TopIcon("\uE80F", "Домашняя страница", GoHome));
        menuButton = TopIcon("\uE712", "Меню", () => Flyout("menu"));
        Put(p, menuButton, Dock.Right);
        profileButton = TopIcon("\uE77B", "Профили", () => Flyout("profiles"));
        Put(p, profileButton, Dock.Right);
        extensionButton = TopIcon("\uEA86", "Расширения", () => Flyout("extensions"));
        extensionButton.Visibility = s.preferences.extensions && !incog ? Visibility.Visible : Visibility.Collapsed;
        Put(p, extensionButton, Dock.Right);
        arrow = TopIcon("\uE896", "Загрузки", () => Flyout("downloads"));
        Put(p, arrow, Dock.Right);
        star = TopIcon("\uE734", "Закладка · Ctrl+D", Bookmark);
        Put(p, star, Dock.Right);
        var bar = new DockPanel();
        connection = TopIcon("\uEA18", "Адрес и защита",
                             () =>
                             {
                                 if (s.Active.url != "")
                                 {
                                     Open("site");
                                     return;
                                 }
                                 category = 2;
                                 Open("settings");
                             });
        Put(bar, connection);
        Put(bar, TopIcon("\uE72A", "Перейти", () => Go(address.Text)), Dock.Right);
        keyButton = TopIcon("\uE8D7", "Подставить логин и пароль", () => Flyout("logins"));
        keyButton.Visibility = Visibility.Collapsed;
        Put(bar, keyButton, Dock.Right);
        Put(bar, StoreButton(), Dock.Right);
        zoomBadge = Btn("", () => Zoom("zoomReset"), "Сбросить масштаб", double.NaN, 26);
        zoomBadge.Visibility = Visibility.Collapsed;
        zoomBadge.Padding = new Thickness(8, 0, 8, 0);
        Put(bar, zoomBadge, Dock.Right);
        address = Field();
        AutomationProperties.SetName(address, L("Адресная строка"));
        address.GotKeyboardFocus += (o, e) => address.SelectAll();
        barText = null;
        address.PreviewMouseLeftButtonDown += (o, e) =>
        {
            if (!address.IsKeyboardFocused)
            {
                e.Handled = true;
                address.Focus();
            }
        };
        Input(address);
        var ah = new Grid();
        var placeholder = T("  Введите запрос или URL", 15, muted);
        placeholder.IsHitTestVisible = false;
        ah.Children.Add(placeholder);
        ah.Children.Add(address);
        var field = address;
        field.TextChanged += (o, e) => placeholder.Visibility =
            field.Text == "" ? Visibility.Visible : Visibility.Hidden;
        bar.Children.Add(ah);
        var box = Box(bar, 22, Own("address", "") != "" ? Paint("address", "") : null);
        box.Margin = new Thickness(9, 3, 8, 3);
        box.BorderBrush = B("#897E70A9");
        p.Children.Add(box);
        return p;
    }
    void Bookmark()
    {
        if (s.Active.url == "")
            Open("favorites");
        else
            Act("bookmark");
    }
    string barText;
    int barTab;
    Popup hints;
    void CloseHints()
    {
        if (hints != null)
            hints.IsOpen = false;
    }
    TextBox hintsFor;
    static readonly Dictionary<string, string[]> asked = new Dictionary<string, string[]>();
    /// Asks the search engine without cookies. The core decides which text may be sent, see suggest.rs.
    async Task<string[]> Popular(string typed)
    {
        var address = Raw(window, "asking", 0, typed, locale, "");
        if (address == "" || address.StartsWith("!"))
            return new string[0];
        string[] known;
        if (asked.TryGetValue(address, out known))
            return known;
        var answer = await Task.Run(
            () =>
            {
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                    var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(address);
                    request.Timeout = request.ReadWriteTimeout = 2500;
                    request.AllowAutoRedirect = false;
                    using (var reply = (System.Net.HttpWebResponse)request.GetResponse())
                    using (var body = new StreamReader(reply.GetResponseStream(), System.Text.Encoding.UTF8))
                    {
                        if (reply.StatusCode != System.Net.HttpStatusCode.OK)
                            return null;
                        var text = new char[65536];
                        return new string(text, 0, body.ReadBlock(text, 0, text.Length));
                    }
                }
                catch (Exception)
                {
                    // No network or no answer: the suggestions of this computer stay.
                    return null;
                }
            });
        if (answer == null)
            return new string[0];
        var found = Read<string[]>("popular", 0, answer, typed) ?? new string[0];
        if (asked.Count > 60)
            asked.Clear();
        return asked[address] = found;
    }
    /// Suggestions come from open tabs, bookmarks and history on this computer and from the search engine.
    void Input(TextBox f)
    {
        var hits = new List<Hit>();
        var rows = new List<Button>();
        var web = new string[0];
        int chosen = 0, turn = 0, local = 0;
        bool own = false, erasing = false;
        string typed = "", main = "";
        Action<int> choose = null;
        Action<string> put = value =>
        {
            own = true;
            f.Text = value;
            f.CaretIndex = value.Length;
            own = false;
        };
        Action<int> run = i =>
        {
            CloseHints();
            if (i == 0)
                Go(main);
            else if (hits[i - 1].kind == "tab")
            {
                SelectTab(hits[i - 1].id);
                FocusPage();
            }
            else
                Go(hits[i - 1].url);
        };
        choose = i =>
        {
            Highlight(rows[chosen], false);
            chosen = i;
            Highlight(rows[chosen], true);
            put(i == 0 ? typed : hits[i - 1].url);
        };
        f.PreviewKeyDown += (o, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            erasing = key == Key.Back || key == Key.Delete;
            bool open = hints != null && hints.IsOpen && hintsFor == f;
            if (open && (key == Key.Down || key == Key.Up))
            {
                e.Handled = true;
                choose((chosen + (key == Key.Down ? 1 : rows.Count - 1)) % rows.Count);
            }
            if (open && key == Key.Escape)
            {
                // The first press closes the list and keeps the text.
                e.Handled = true;
                CloseHints();
                return;
            }
            if (key != Key.Enter)
                return;
            e.Handled = true;
            string input = f.Text.Trim();
            int at = open ? chosen : 0;
            CloseHints();
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
                New(input);
            else if (Keyboard.Modifiers == ModifierKeys.Control && input.Length > 0 &&
                     input.All(ch => Char.IsLetterOrDigit(ch) || ch == '-'))
                Go("https://www." + input + ".com/");
            else if (at > 0)
                run(at);
            else
                Go(input);
        };
        StackPanel list = null;
        Action<string, string, string, string, ImageSource> add = (glyph, text, side, tip, icon) =>
        {
            int at = rows.Count;
            var row = new DockPanel();
            FrameworkElement sign = icon == null ? I(glyph, 13, muted) : (FrameworkElement) new Image { Source = icon };
            if (icon != null)
                sign.Height = 16;
            sign.Width = 16;
            sign.Margin = new Thickness(4, 0, 12, 0);
            Put(row, sign);
            if (side != "")
            {
                var more = T("", 12, muted);
                more.Text = side;
                more.MaxWidth = 260;
                more.Margin = new Thickness(14, 0, 6, 0);
                Put(row, more, Dock.Right);
            }
            var name = T("", 13.5);
            // The typed part stands out, as in other browsers.
            int from = text.IndexOf(typed.Trim(), StringComparison.OrdinalIgnoreCase);
            int size = typed.Trim().Length;
            if (from < 0 || size == 0)
                name.Text = text;
            else
            {
                name.Inlines.Add(text.Substring(0, from));
                name.Inlines.Add(new System.Windows.Documents.Run(text.Substring(from, size)) {
                    FontWeight = FontWeights.SemiBold
                });
                name.Inlines.Add(text.Substring(from + size));
            }
            row.Children.Add(name);
            var b = Btn(row, () => run(at), "", double.NaN, 36);
            b.HorizontalContentAlignment = H.Stretch;
            b.Focusable = false;
            AutomationProperties.SetName(b, text + " " + tip);
            rows.Add(b);
            list.Children.Add(b);
        };
        Action searches = () =>
        {
            list.Children.RemoveRange(local, list.Children.Count - local);
            rows.RemoveRange(local, rows.Count - local);
            hits.RemoveRange(local - 1, hits.Count - local + 1);
            foreach (var text in web)
            {
                hits.Add(new Hit { kind = "search", title = text, url = text });
                add("\uE721", text, "", L("Поиск"), null);
            }
        };
        f.TextChanged += async (o, e) =>
        {
            if (own)
                return;
            int mine = ++turn;
            if (warning != null)
                warning.IsOpen = false;
            typed = f.Text;
            if (!s.preferences.suggestions || !f.IsKeyboardFocused || typed.Trim().Length < 2)
            {
                CloseHints();
                return;
            }
            var answer = Read<Answer>("suggest", 0, typed);
            var target = Raw(window, "resolve", 0, typed, "", "");
            hits.Clear();
            rows.Clear();
            chosen = 0;
            if (answer == null || target.StartsWith("!"))
            {
                CloseHints();
                return;
            }
            bool asks = Raw(window, "asking", 0, typed, locale, "") != "";
            hits.AddRange(answer.hits.Take(asks ? 3 : 7));
            string full = !erasing && answer.fill != "" && f.CaretIndex == typed.Length &&
                                  answer.fill.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                              ? typed + answer.fill.Substring(typed.Length)
                              : typed;
            if (full != typed)
                target = Raw(window, "resolve", 0, full, "", "");
            list = new StackPanel();
            Uri uri;
            bool search = !Uri.TryCreate(target, UriKind.Absolute, out uri) ||
                          !uri.IsFile && full.IndexOf(uri.Host, StringComparison.OrdinalIgnoreCase) < 0;
            add(search ? "\uE721" : "\uE774", full.Trim(),
                search ? s.engine.Contains("{q}") ? L("Поиск") : s.engine : L("Перейти"), "", search ? null : SiteIcon(target));
            foreach (var hit in hits.ToArray())
                add(hit.kind == "tab" ? "\uE8A7" : hit.kind == "star" ? "\uE735" : "\uE81C",
                    hit.title == "" ? hit.url : hit.title, hit.kind == "tab" ? L("Открытая вкладка") : hit.url, hit.url,
                    SiteIcon(hit.url));
            local = rows.Count;
            // Until the answer for the new text comes, fitting rows of the last one stay. The list does not jump.
            web = asks ? web.Where(x => x.StartsWith(typed.Trim(), StringComparison.OrdinalIgnoreCase) &&
                                        x.Length > typed.Trim().Length).ToArray()
                       : new string[0];
            searches();
            Highlight(rows[0], true);
            if (hints == null)
                hints = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Bottom };
            // As wide as the whole field with its frame. The search of the home page may be scaled.
            FrameworkElement field = f;
            while (!(field is Border) && VisualTreeHelper.GetParent(field) is FrameworkElement)
                field = (FrameworkElement)VisualTreeHelper.GetParent(field);
            var plate = Box(list, 14, B(light ? "#FFFCFCFF" : "#FF1C1D28"));
            plate.Padding = M(4);
            plate.Width = Math.Max(260, field.TransformToAncestor(this).TransformBounds(
                                            new Rect(0, 0, field.ActualWidth, field.ActualHeight)).Width);
            hintsFor = f;
            hints.PlacementTarget = field;
            hints.VerticalOffset = 4;
            hints.Child = plate;
            hints.IsOpen = true;
            main = full;
            if (full != typed)
            {
                own = true;
                f.Text = full;
                f.Select(typed.Length, full.Length - typed.Length);
                own = false;
            }
            if (!asks)
                return;
            await Task.Delay(90);
            if (mine != turn)
                return;
            var words = typed;
            var found = await Popular(words);
            // A row that is being chosen with the arrows must not change under the user.
            if (mine != turn || chosen != 0 || !hints.IsOpen || hintsFor != f || found.Length == 0)
                return;
            web = found.Where(x => !hits.Take(local - 1).Any(h => h.title.Equals(x, StringComparison.OrdinalIgnoreCase)))
                       .ToArray();
            searches();
        };
        f.LostKeyboardFocus += (o, e) =>
        {
            turn++;
            CloseHints();
        };
        f.Unloaded += (o, e) => CloseHints();
    }    static void Glyph(Button b, string glyph, Brush color = null)
    {
        var t = (TextBlock)b.Content;
        if (t.Text != glyph)
            t.Text = glyph;
        if (color != null && t.Foreground != color)
            t.Foreground = color;
    }
    void UpdateBar()
    {
        if (address == null)
            return;
        var u = s.Active.url;
        var text = page == "" ? u : "slendy://" + page;
        // An unfinished address stays until another tab is shown. A page that loads meanwhile does not erase it.
        if (barText != text || barTab != s.current)
        {
            bool draft = address.IsKeyboardFocused && barTab == s.current && address.Text != barText;
            barText = text;
            barTab = s.current;
            if (!draft && address.Text != text)
            {
                address.Text = text;
                if (address.IsKeyboardFocused)
                    address.SelectAll();
            }
        }
        UpdateKey();
        UpdateStore();
        bool plain = page == "" && u.StartsWith("http:");
        Glyph(connection, plain ? "\uE7BA" : "\uEA18", plain ? B("#F4A461") : muted);
        Glyph(star, u != "" && s.favorites.Any(l => l.url == u) ? "\uE735" : "\uE734");
        Glyph(reload, loading.Contains(s.current) ? "\uE8BB" : "\uE72C");
        Glyph(arrow, "\uE896", windows.Any(w => w.downloading > 0) ? accent : fg);
        var scale = u == "" ? "100" : Raw(window, "scale", 0, u, "", "");
        zoomBadge.Visibility = scale == "100" || page != "" ? Visibility.Collapsed : Visibility.Visible;
        if (!(scale + "%").Equals(zoomBadge.Content))
            zoomBadge.Content = scale + "%";
    }
    /// A place of the browser in the side panel: a sign with its name, or the sign alone in the narrow panel.
    Button SideBtn(string glyph, string name, string tip, bool mini, Action click, bool selected)
    {
        var r = Row();
        r.Children.Add(I(glyph, 17));
        if (!mini)
            r.Children.Add(T("    " + L(name)));
        var b = Btn(r, click, tip, mini ? 38 : double.NaN, 39, selected);
        b.HorizontalContentAlignment = mini ? H.Center : H.Left;
        b.Padding = new Thickness(mini ? 3 : 12, 3, 3, 3);
        AutomationProperties.SetName(b, L(name));
        return b;
    }
    /// In the Auto mode the compact sidebar opens over the page while the mouse rests on it. The page
    /// keeps its width. A popup has its own window, so it can lie above the site's window.
    Popup peek;
    System.Windows.Threading.DispatcherTimer peekTimer;
    void Peek(bool open)
    {
        if (peekTimer == null)
        {
            peekTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            peekTimer.Tick += (o, e) =>
            {
                peekTimer.Stop();
                bool want = s.side == 3 && Compact && !full && (sideHost.IsMouseOver || peek != null && peek.IsMouseOver);
                if (want && (peek == null || !peek.IsOpen))
                {
                    var wide = Sidebar(false);
                    wide.Width = Math.Max(216, Math.Min(252, ActualWidth * .17));
                    wide.Height = sideHost.ActualHeight;
                    Scaled(wide);
                    peek = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative,
                                       PlacementTarget = sideHost, Child = wide,
                                       HorizontalOffset = Shape.sidebar == 1 ? (sideHost.ActualWidth - wide.Width) * Ui : 0,
                                       PopupAnimation = s.mode == 2 ? PopupAnimation.None : PopupAnimation.Fade };
                    wide.MouseLeave += (a, b) => Peek(false);
                    peek.IsOpen = true;
                }
                else if (!want && peek != null)
                {
                    peek.IsOpen = false;
                    peek = null;
                }
            };
            sideHost.MouseEnter += (o, e) => Peek(true);
            sideHost.MouseLeave += (o, e) => Peek(false);
        }
        peekTimer.Stop();
        if (open || peek != null)
            peekTimer.Start();
    }
    Border Sidebar(bool mini)
    {
        var p = new DockPanel { Margin = mini ? new Thickness(3, 9, 5, 9) : M(9) };
        var a = new StackPanel();
        string[] names = { "Главная", "Закладки", "История", "Загрузки" },
                 tips = { "Главная · поиск и быстрые ссылки Slendy", "Закладки", "История", "Загрузки" },
                 syms = { "\uE80F", "\uE734", "\uE81C", "\uE896" }, ids = { "", "favorites", "history", "downloads" };
        for (int i = 0; i < 4; i++)
        {
            var id = ids[i];
            var b = SideBtn(syms[i], names[i], tips[i], mini,
                            () =>
                            {
                                if (id != "")
                                    Open(id);
                                else if (s.Active.url != "")
                                    New();
                                else
                                {
                                    page = "";
                                    Render();
                                }
                            },
                            page == id && (id != "" || s.Active.url == ""));
            a.Children.Add(b);
        }
        a.Children.Add(new Border { Height = 1, Background = line, Margin = M(6) });
        var header = new DockPanel();
        Put(header,
            IconBtn("\uE710", "Создать пространство",
                    () =>
                    {
                        var name = Ask("\uE81E", "Новое пространство", "", "Отдельный набор вкладок, например для работы или учёбы", "Создать");
                        if (!String.IsNullOrEmpty(name))
                            Act("create", 0, name);
                    }),
            Dock.Right);
        if (!mini)
            header.Children.Add(T("  Рабочие пространства", 12, muted));
        a.Children.Add(header);
        for (int i = 0; i < s.spaces.Length; i++)
        {
            int j = i;
            var r = Row();
            r.Children.Add(I(new[] { "\uE81E", "\uE770", "\uE7FC", "\uE7BE" }[i % 4], 17));
            if (!mini)
                r.Children.Add(T("    " + L(s.spaces[j])));
            var b = Btn(r,
                        () =>
                        {
                            page = "";
                            Act("space", j);
                        },
                        s.spaces[j], mini ? 38 : double.NaN, 39, j == s.space);
            b.HorizontalContentAlignment = mini ? H.Center : H.Left;
            b.Padding = new Thickness(mini ? 3 : 12, 3, 3, 3);
            b.AllowDrop = true;
            b.Drop += (o, e) =>
            {
                if (e.Data.GetDataPresent(typeof(int)))
                    Act("move", (int)e.Data.GetData(typeof(int)), j.ToString());
            };
            LazyMenu(b, () =>
                        {
                            var items = new List<object> {
                                "Переименовать", (Action)(() =>
                                                          {
                                                              var name = Ask("\uE70F", "Название пространства", s.spaces[j]);
                                                              if (!String.IsNullOrEmpty(name))
                                                                  Act("rename", j, name);
                                                          })
                            };
                            if (j > 0)
                            {
                                items.Add("Удалить");
                                items.Add((Action)(() =>
                                                   {
                                                       if (Yes("Перенести вкладки в первое пространство и удалить это " +
                                                               "пространство?"))
                                                           Act("removeSpace", j);
                                                   }));
                            }
                            return items.ToArray();
                        });
            a.Children.Add(b);
        }
        if (VerticalTabs)
        {
            a.Children.Add(new Border { Height = 1, Background = line, Margin = M(8) });
            var column = new StackPanel();
            a.Children.Add(column);
            ResetStrip(column, true);
        }
        metric = null;
        arc = null;
        if (!mini)
        {
            metric = T(lastStats, 13);
            var info = Row();
            var dial = new Grid { Width = 42, Height = 42, Margin = new Thickness(0, 0, 13, 0) };
            dial.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = line, StrokeThickness = 5, Margin = M(1) });
            arc = new System.Windows.Shapes.Path { Stroke = accent, StrokeThickness = 5,
                                                   StrokeEndLineCap = PenLineCap.Round };
            dial.Children.Add(arc);
            DrawDial();
            info.Children.Add(dial);
            info.Children.Add(metric);
            var box = Btn(info, () => Open("resources"), "Resource Center", double.NaN, 75);
            box.Background = glass;
            box.BorderBrush = line;
            Put(p, box, Dock.Bottom);
        }
        var settings = SideBtn("\uE713", "Настройки", "Настройки", mini,
                               () =>
                               {
                                   category = 0;
                                   Open("settings");
                               },
                               page == "settings");
        settings.Margin = new Thickness(2, 4, 2, 10);
        Put(p, settings, Dock.Bottom);
        p.Children.Add(new ScrollViewer { Content = a, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return Box(
            p, 16, Own("sidebar", "") != "" ? Paint("sidebar", "")
                   : light ? glass : new LinearGradientBrush(Color.FromRgb(26, 26, 38), Color.FromRgb(40, 39, 56), 70));
    }
    FrameworkElement Brand(Link tile)
    {
        var name = tile.title.ToLowerInvariant();
        if (name == "chatgpt")
            name = "openai";
        var colors =
            new Dictionary<string, string> { { "google", "#4285F4" },  { "youtube", "#FF1530" },
                                             { "discord", "#8795FF" }, { "steam", "#74B9EF" },
                                             { "twitch", "#AC68FF" },  { "github", light ? "#101019" : "#FFFFFF" },
                                             { "openai", "#51CFAB" } };
        if (colors.ContainsKey(name))
            try
            {
                var xml = new System.Xml.XmlDocument { XmlResolver = null };
                xml.Load(Path.Combine(assets, name + ".svg"));
                var data = Geometry.Parse(xml.GetElementsByTagName("path")[0].Attributes["d"].Value);
                var shape = new System.Windows.Shapes.Path { Data = data, Fill = B(colors[name]), Width = 33,
                                                             Height = 33, Stretch = Stretch.Uniform };
                if (name == "google")
                {
                    var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(.25, 1) };
                    var cs = new[] { "#EA4335", "#FBBC05", "#4285F4", "#34A853" };
                    double[] stops = { 0, .41, .58, .79, 1 };
                    for (int i = 0; i < 4; i++)
                    {
                        var col = ((SolidColorBrush)B(cs[i])).Color;
                        g.GradientStops.Add(new GradientStop(col, stops[i]));
                        g.GradientStops.Add(new GradientStop(col, stops[i + 1]));
                    }
                    shape.Fill = g;
                }
                if (name == "youtube")
                {
                    var container = new Grid();
                    container.Children.Add(new Border { Background = Brushes.White, Width = 16, Height = 13 });
                    container.Children.Add(shape);
                    return container;
                }
                return shape;
            }
            catch (Exception)
            {
            }
        return T(tile.title.Substring(0, 1).ToUpper(), 25, accent);
    }
    void EditTile(int i)
    {
        var tile = i < s.tiles.Length ? s.tiles[i] : new Link { title = "", url = "" };
        var answer = Form("\uE734", i < s.tiles.Length ? "Изменить ссылку" : "Новая ссылка", "Плитка на главной странице",
                          "Сохранить", "Название", tile.title, "Адрес", tile.url);
        if (answer != null && answer[0] != "" && answer[1] != "")
            Act("tile", i, answer[0], answer[1]);
    }
    Image wallpaper;
    Viewbox welcome;
    /// Wallpaper and content are kept. A resize or an opened panel only moves them.
    void Home()
    {
        Wallpaper();
        HomeMenuReady();
        var l = Shape;
        var key = String.Join("|", s.tiles.Select(t => t.title + "\n" + t.url)) + s.opacity + locale +
                  String.Join(",", l.clock, l.logo, l.search, l.tiles, l.tile, l.scale, l.icons, l.radius);
        if (welcome == null || key != homeKey)
        {
            bool first = welcome == null;
            homeKey = key;
            homeBase.Children.Remove(welcome);
            welcome = Welcome();
            homeBase.Children.Add(welcome);
            if (first)
                Rise(welcome, 18, 380);
        }
        welcome.Margin = new Thickness(18, 16, 18, 16);
        welcome.Visibility = page == "" ? Visibility.Visible : Visibility.Collapsed;
    }
    async void Wallpaper()
    {
        bool gradient = !s.preferences.minimal && s.wallpaper == "gradient";
        bool drawn = !s.preferences.minimal && (s.wallpaper ?? "").StartsWith("gallery:");
        home.Background = gradient ? new LinearGradientBrush(((SolidColorBrush)accent).Color, Colors.Black, 60)
                          : drawn  ? GalleryBrush(s.wallpaper)
                                   : panel;
        if (gradient || drawn || s.preferences.minimal || s.wallpaper == "off")
        {
            StopGif();
            homeBase.Children.Remove(wallpaper);
            wallpaper = null;
            return;
        }
        string file = s.wallpaper == "night"      ? "night.png"
                      : s.wallpaper == "mountain" ? "mountain.png"
                                                  : s.wallpaper;
        if (!Path.IsPathRooted(file) || file.StartsWith(@"\\"))
            file = Path.Combine(assets, Path.GetFileName(file));
        if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
        {
            AnimatedWallpaper(file);
            return;
        }
        var source = PresentationSource.FromVisual(this);
        double dpi = source == null || source.CompositionTarget == null
                         ? 1
                         : source.CompositionTarget.TransformToDevice.M11;
        // A few fixed sizes, so a resize does not decode the picture again and again.
        int width = s.mode == 2 ? 1080 : ActualWidth * dpi <= 1280 ? 1280 : ActualWidth * dpi <= 1920 ? 1920 : 2560;
        int blur = s.mode == 2 || Gaming ? 0 : s.blur;
        var key = file + "|" + width + "|" + blur;
        double opacity = s.brightness / 100.0 * (light ? .44 : 1);
        if (wallpaper != null && key.Equals(wallpaper.Tag))
        {
            wallpaper.Opacity = opacity;
            return;
        }
        var wall = new Image { Stretch = Stretch.UniformToFill, Opacity = opacity, Tag = key };
        StopGif();
        homeBase.Children.Remove(wallpaper);
        homeBase.Children.Insert(0, wall);
        wallpaper = wall;
        try
        {
            var picture = await Task.Run(() =>
                                         {
                                             using (var stream = File.OpenRead(file))
                                             {
                                                 var size = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation,
                                                                               BitmapCacheOption.None).PixelWidth;
                                                 return Decode(file, Math.Min(width, size));
                                             }
                                         });
            if (wallpaper == wall)
                wall.Source = blur == 0 ? picture : Blurred(picture, blur * picture.PixelWidth / Math.Max(1, ActualWidth));
        }
        catch (Exception)
        {
            // A removed or damaged picture leaves the plain background.
        }
    }
    GifPlayer gif;
    /// The animation runs only while the home page itself is on screen. Ultra Lite keeps the first
    /// frame. In Gaming Mode it stops only while another window, the game, has the focus: a switch
    /// left on must not freeze the picture the owner is looking at.
    bool HomeShows
    {
        get {
            return IsVisible && WindowState != WindowState.Minimized && home.IsVisible && page == "" &&
                   s.mode != 2 && (!Gaming || IsActive);
        }
    }
    void StopGif()
    {
        if (gif == null)
            return;
        gif.Dispose();
        gif = null;
    }
    void AnimatedWallpaper(string file)
    {
        var key = file + "|gif";
        double opacity = s.brightness / 100.0 * (light ? .44 : 1);
        if (wallpaper != null && key.Equals(wallpaper.Tag))
        {
            wallpaper.Opacity = opacity;
            if (gif != null)
                gif.Play(true);
            return;
        }
        StopGif();
        var wall = new Image { Stretch = Stretch.UniformToFill, Opacity = opacity, Tag = key };
        homeBase.Children.Remove(wallpaper);
        homeBase.Children.Insert(0, wall);
        wallpaper = wall;
        try
        {
            gif = new GifPlayer(file, () => HomeShows);
            wall.Source = gif.Source;
            gif.Play(true);
        }
        catch (Exception)
        {
            // A removed, damaged or too large picture leaves the plain background.
            StopGif();
        }
    }
    /// Blurs once. A live effect would be computed again with every frame.
    static BitmapSource Blurred(BitmapSource picture, double radius)
    {
        int w = picture.PixelWidth, h = picture.PixelHeight;
        var visual = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = radius } };
        using (var draw = visual.RenderOpen())
        {
            draw.DrawImage(picture, new Rect(-radius, -radius, w + radius * 2, h + radius * 2));
        }
        var result = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
    System.Windows.Threading.DispatcherTimer clockTimer;
    /// Time and date above the logo. The timer runs only while the home page is on screen.
    FrameworkElement Clock()
    {
        var box = new StackPanel { HorizontalAlignment = H.Center, Margin = new Thickness(0, 0, 0, 18) };
        var time = T("", 64);
        time.FontFamily = new FontFamily("Segoe UI Light");
        time.HorizontalAlignment = H.Center;
        var date = T("", 16, muted);
        date.HorizontalAlignment = H.Center;
        box.Children.Add(time);
        box.Children.Add(date);
        var culture = System.Globalization.CultureInfo.GetCultureInfo(locale == "en" ? "en-US" : locale == "de" ? "de-DE" : "ru-RU");
        Action draw = () =>
        {
            var now = DateTime.Now;
            time.Text = now.ToString("HH:mm");
            var day = now.ToString("dddd, d MMMM", culture);
            date.Text = char.ToUpper(day[0]) + day.Substring(1);
        };
        draw();
        if (clockTimer != null)
            clockTimer.Stop();
        clockTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
            { Interval = TimeSpan.FromSeconds(10) };
        clockTimer.Tick += (o, e) =>
        {
            if (HomeShows || IsVisible && home.IsVisible)
                draw();
        };
        clockTimer.Start();
        return box;
    }
    Viewbox Welcome()
    {
        var content = new StackPanel { Width = 785, VerticalAlignment = V.Center, HorizontalAlignment = H.Center,
                                       Margin = new Thickness(0, 0, 0, 70) };
        var lay = Shape;
        if (lay.clock)
            content.Children.Add(Clock());
        var logo = Row();
        logo.HorizontalAlignment = H.Center;
        logo.Children.Add(Pic("logo.png", 128));
        var word = T("Slendy", 71);
        word.FontFamily = new FontFamily("Segoe UI Light");
        word.Margin = new Thickness(10, 0, 0, 7);
        logo.Children.Add(word);
        if (lay.logo)
            content.Children.Add(logo);
        var slogan = T(incog ? "Приватное окно" : "Быстрый. Лёгкий. Твой.", 20, muted);
        slogan.HorizontalAlignment = H.Center;
        slogan.Margin = new Thickness(0, 1, 0, 49);
        if (lay.logo)
            content.Children.Add(slogan);
        else
            content.Children.Add(new Border { Height = 30 });
        var p = new DockPanel { Margin = new Thickness(16, 3, 6, 3) };
        Put(p, I("\uE721", 20));
        var f = Field();
        Input(f);
        var go = IconBtn("\uE72A", "Найти", () => Go(f.Text));
        go.Background = B("#23B9B0DF");
        Put(p, go, Dock.Right);
        var holder = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        var hint = T("  Поиск в интернете", 16, muted);
        hint.IsHitTestVisible = false;
        holder.Children.Add(hint);
        holder.Children.Add(f);
        f.TextChanged += (o, e) => hint.Visibility = f.Text == "" ? Visibility.Visible : Visibility.Hidden;
        p.Children.Add(holder);
        var search = Box(p, 29, glass);
        search.Height = 56;
        search.Width = 674;
        search.BorderBrush = B("#997D759D");
        if (lay.search)
            content.Children.Add(search);
        var row = new WrapPanel { HorizontalAlignment = H.Center, Margin = new Thickness(0, 32, 0, 0),
                                  Width = Math.Min(784, (lay.tile + 12) * (s.tiles.Length + 1)) };
        double k = lay.tile / 86.0;
        for (int i = 0; i <= s.tiles.Length; i++)
        {
            int j = i;
            var l = i == s.tiles.Length ? null : s.tiles[i];
            var stack = new StackPanel { Width = 80 * k };
            var icon = l == null ? I("\uE710", 24) : Brand(l);
            icon.HorizontalAlignment = H.Center;
            icon.Height = 34 * k;
            icon.Margin = new Thickness(0, 4 * k, 0, 11 * k);
            stack.Children.Add(icon);
            var txt = T(l == null ? "Добавить" : l.title, 13);
            txt.TextAlignment = TextAlignment.Center;
            stack.Children.Add(txt);
            var b = Btn(stack,
                        () =>
                        {
                            if (l == null)
                                EditTile(j);
                            else
                                Go(l.url);
                        },
                        l == null ? "Добавить" : l.url, lay.tile, lay.tile + 8);
            if (l != null)
                LinkMouse(b, l);
            b.Margin = M(6);
            Lively(b);
            AutomationProperties.SetName(b, l == null ? L("Добавить") : l.title);
            b.Background = light ? glass
                                 : new LinearGradientBrush(Color.FromArgb((byte)(s.opacity * 2.5), 46, 46, 63),
                                                           Color.FromArgb((byte)(s.opacity * 2.5), 20, 20, 30), 77);
            b.BorderBrush = line;
            b.Padding = M(1);
            if (l != null)
                Menu(b, "Изменить", (Action)(() => EditTile(j)), "Сдвинуть влево",
                     (Action)(() =>
                              {
                                  if (j > 0)
                                      Act("left", j);
                              }),
                     "Удалить",
                     (Action)(() =>
                              {
                                  if (Yes("Удалить плитку?"))
                                      Act("deleteTile", j);
                              }));
            row.Children.Add(b);
        }
        if (Shape.tiles)
            content.Children.Add(row);
        return new Viewbox { Child = content, StretchDirection = StretchDirection.DownOnly };
    }
}
