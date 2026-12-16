// Internal pages over the home page: settings, history, downloads, resources and the others.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
using Path = System.IO.Path;
partial class Shell
{
    static readonly Dictionary<string, string> Titles =
        new Dictionary<string, string> { { "settings", "Настройки" },
                                         { "favorites", "Закладки" },
                                         { "history", "История" },
                                         { "downloads", "Загрузки" },
                                         { "resources", "Диспетчер ресурсов" },
                                         { "tabs", "Вкладки" },
                                         { "profiles", "Профили" },
                                         { "browsing", "Вкладки и управление" },
                                         { "layout", "Интерфейс" },
                                         { "wallpapers", "Обои" },
                                         { "keys", "Горячие клавиши" },
                                         { "extensions", "Расширения" },
                                         { "import", "Перенос данных" },
                                         { "logins", "Пароли" },
                                         { "site", "О сайте" },
                                         { "menu", "Меню" } };
    /// Sections of the settings window: page, number of the group, sign, name.
    static readonly string[][] Sections = { new[] { "settings", "0", "\uE771", "Внешний вид", "look" },
                                            new[] { "layout", "", "\uE8A1", "Интерфейс", "layout" },
                                            new[] { "browsing", "", "\uE7C4", "Вкладки и управление", "browsing" },
                                            new[] { "settings", "1", "\uEC4A", "Производительность", "speed" },
                                            new[] { "settings", "2", "\uEA18", "Приватность", "privacy" },
                                            new[] { "keys", "", "\uE765", "Горячие клавиши", "keys" },
                                            new[] { "extensions", "", "\uEA86", "Расширения", "extensions" },
                                            new[] { "logins", "", "\uE8D7", "Пароли", "logins" },
                                            new[] { "import", "", "\uE8B5", "Перенос данных", "import" },
                                            new[] { "wallpapers", "", "\uEB9F", "Обои", "" } };
    /// The pages in the order the owner arranged them. The gallery of wallpapers is reached from the menu.
    IEnumerable<string[]> OrderedSections()
    {
        var order = Shape.order ?? new string[0];
        return Sections.Where(x => x[4] != "").OrderBy(x =>
                                                       {
                                                           int i = Array.IndexOf(order, x[4]);
                                                           return i < 0 ? 99 : i;
                                                       });
    }
    static bool InSettings(string name)
    {
        return Sections.Any(x => x[0] == name);
    }
    Sample lastSample;
    Dictionary<string, TextBlock> gauges = new Dictionary<string, TextBlock>();
    bool journalTools;
    TextBlock detail;
    Border panelBox;
    ScrollViewer panelView;
    TextBox panelFilter;
    string panelPage = "", panelQuery = "";
    int historyRows;
    Dictionary<int, TextBlock> weights = new Dictionary<int, TextBlock>();
    double PanelWidth(string name)
    {
        double room = ActualWidth - (s.side == 2 ? 0 : SideWidth) - 30;
        return Math.Max(300, Math.Min(InSettings(name) ? 1480 : 780, room));
    }
    void SizePanel()
    {
        if (panelBox != null)
            panelBox.Width = PanelWidth(panelPage.Split('|')[0]);
    }
    void ClosePanel()
    {
        if (panelBox == null)
            return;
        home.Children.Remove(panelBox);
        panelBox = null;
        panelView = null;
        panelFilter = null;
        detail = null;
        gauges.Clear();
        weights.Clear();
        panelPage = "";
        panelQuery = "";
        drafts.Clear();
    }
    /// The same page keeps its place, its filter and the focused control when it is drawn again.
    void Panel()
    {
        bool settings = InSettings(page);
        var place = page + (page == "settings" ? "|" + category : "");
        bool again = panelPage == place && panelBox != null;
        double offset = 0;
        string focused = null, writing = null;
        int caret = -1;
        if (again)
        {
            offset = panelView.VerticalOffset;
            if (panelFilter != null && panelFilter.IsKeyboardFocused)
                caret = panelFilter.CaretIndex;
            else if ((writing = editors.Where(x => x.Value.IsKeyboardFocused).Select(x => x.Key).FirstOrDefault()) != null)
                caret = editors[writing].CaretIndex;
            else
                focused = FocusKey(panelBox);
        }
        else
        {
            ClosePanel();
            historyRows = 60;
        }
        panelPage = place;
        panelFilter = null;
        detail = null;
        gauges.Clear();
        weights.Clear();
        editors.Clear();
        var p = new StackPanel { Margin = new Thickness(20, 4, 20, 20) };
        var view = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                      Focusable = false };
        var inside = new DockPanel();
        var border = Box(inside, 18, Paint("surface", light ? "#FAF9F9FF" : "#FF242426"));
        border.Margin = settings ? M(0) : M(15);
        if (settings) border.CornerRadius = new CornerRadius(0);
        border.Width = PanelWidth(page);
        border.MaxHeight = settings ? double.PositiveInfinity : 760;
        if (settings) border.VerticalAlignment = V.Stretch;
        if (settings)
            Put(inside, SectionList(border.Width < 640));
        var head = new DockPanel { Margin = new Thickness(22, 14, 14, 8) };
        Put(inside, head, Dock.Top);
        Put(head, Mini("\uE8BB", "Закрыть", () => Open(page)), Dock.Right);
        var name = page == "settings" ? Sections.First(x => x[0] == page && x[1] == category.ToString())[3] : Titles[page];
        var title = T(name, settings ? 28 : 19);
        title.FontWeight = FontWeights.SemiBold;
        head.Children.Add(title);
        panelTop = new StackPanel { Margin = new Thickness(20, 0, 20, 0) };
        Put(inside, panelTop, Dock.Top);
        inside.Children.Add(view);
        switch (page)
        {
        case "browsing":
        case "settings":
            Settings(p);
            break;
        case "keys":
            KeysPage(p);
            break;
        case "layout":
            LayoutPage(p);
            break;
        case "wallpapers":
            WallpapersPage(p);
            break;
        case "downloads":
            DownloadsPage(p);
            break;
        case "history":
            HistoryPage(p);
            break;
        case "favorites":
            FavoritesPage(p);
            break;
        case "extensions":
            ExtensionsPage(p);
            break;
        case "import":
            ImportPage(p);
            break;
        case "logins":
            LoginsPage(p);
            break;
        default:
            TabsPage(p);
            break;
        }
        if (panelBox != null)
            home.Children.Remove(panelBox);
        panelBox = border;
        panelView = view;
        home.Children.Add(border);
        if (offset > 0)
            view.ScrollToVerticalOffset(offset);
        if (!again)
            Rise(view, 16, 260);
        Scaled(border);
        if (writing != null && editors.ContainsKey(writing))
        {
            var field = editors[writing];
            Later(() =>
                  {
                      field.Focus();
                      field.CaretIndex = Math.Min(caret, field.Text.Length);
                  });
        }
        else if (panelFilter != null && writing == null && (caret >= 0 || !again))
        {
            var field = panelFilter;
            Later(() =>
                  {
                      field.Focus();
                      field.CaretIndex = caret < 0 ? field.Text.Length : Math.Min(caret, field.Text.Length);
                  });
        }
        else if (focused != null)
            Later(() => FocusBack(border, focused));
        else if (!again)
            Focus();
    }
    StackPanel panelTop;
    /// The left side of the settings window. In a narrow window only the signs stay.
    FrameworkElement SectionList(bool narrow)
    {
        var list = new StackPanel { Margin = new Thickness(10, 14, 10, 10) };
        if (!narrow)
        {
            var title = T("Настройки", 19);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(12, 4, 0, 16);
            list.Children.Add(title);
        }
        var ordered = OrderedSections().ToList();
        foreach (var item in ordered)
        {
            var part = item;
            bool here = page == part[0] && (part[1] == "" || part[1] == category.ToString());
            Action go = () =>
            {
                if (part[1] != "")
                    category = int.Parse(part[1]);
                Show(part[0]);
            };
            Button b;
            if (narrow)
                b = IconBtn(part[2], part[3], go);
            else
                b = Item(part[2], part[3], "", go, 40);
            if (here)
                Highlight(b, true);
            AutomationProperties.SetItemStatus(b, here ? "selected" : "");
            Reorderable(list, b, part[4], ordered);
            list.Children.Add(b);
        }
        return new Border { Child = list, Width = narrow ? 62 : 238, BorderBrush = line,
                            BorderThickness = new Thickness(0, 0, 1, 0) };
    }
    static IEnumerable<Button> Buttons(DependencyObject from)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>())
        {
            var b = child as Button;
            if (b != null)
                yield return b;
            else
                foreach (var inner in Buttons(child))
                    yield return inner;
        }
    }
    /// A filter field whose text survives a redraw of the page.
    void Filter(StackPanel p, Action show)
    {
        var f = Field(panelQuery);
        AutomationProperties.SetName(f, L("Поиск"));
        panelFilter = f;
        var line = new DockPanel();
        var sign = I("\uE721", 14, muted);
        sign.Margin = new Thickness(12, 0, 2, 0);
        Put(line, sign);
        var area = new Grid();
        var hint = T("Поиск", 14, muted);
        hint.Margin = new Thickness(8, 0, 0, 0);
        hint.IsHitTestVisible = false;
        hint.Visibility = panelQuery == "" ? Visibility.Visible : Visibility.Hidden;
        area.Children.Add(hint);
        area.Children.Add(f);
        line.Children.Add(area);
        var box = Box(line, 12, Soft);
        box.Margin = new Thickness(0, 4, 0, 10);
        panelTop.Children.Add(box);
        f.TextChanged += (o, e) =>
        {
            panelQuery = f.Text;
            hint.Visibility = panelQuery == "" ? Visibility.Visible : Visibility.Hidden;
            historyRows = 60;
            show();
        };
    }
    static string TextOf(object e)
    {
        var text = e as TextBlock;
        if (text != null)
            return text.Text;
        var button = e as Button;
        if (button != null)
            return AutomationProperties.GetName(button) + " " + TextOf(button.Content);
        var group = e as Panel;
        if (group != null)
            return String.Join(" ", group.Children.Cast<object>().Select(TextOf));
        var frame = e as Border;
        return frame != null ? TextOf(frame.Child) : e as string ?? "";
    }
    static string Size(double bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int n = 0;
        while (bytes >= 1024 && n < 4)
        {
            bytes /= 1024;
            n++;
        }
        return bytes.ToString(n == 0 || bytes >= 100 ? "F0" : "F1") + " " + units[n];
    }
    /// A command of the page. It is dimmed while there is nothing to act on.
    void MenuCommand(StackPanel p, string glyph, string command)
    {
        string keys;
        s.keys.TryGetValue(command, out keys);
        bool ready = command == "split" ? pair.Count == 2 || Shows(s.Active) : Command(command) != null;
        if (new[] { "find", "print", "save", "pip", "split", "devtools" }.Contains(command))
            ready &= page == "";
        p.Children.Add(Item(glyph, CommandNames[command], keys ?? "",
                             !ready ? (Action)null : () =>
                                                     {
                                                         CloseFlyout(true);
                                                         var fn = Command(command);
                                                         if (fn != null)
                                                             fn();
                                                     },
                             30));
    }
    static readonly Dictionary<string,string> MenuIcons = new Dictionary<string,string>
    {
        {"new","\uE710"},
        {"window","\uE78B"},
        {"private","\uE727"},
        {"open","\uE8E5"},
        {"history","\uE81C"},
        {"downloads","\uE896"},
        {"favorites","\uE734"},
        {"tabs","\uE7C4"},
        {"find","\uE721"},
        {"print","\uE749"},
        {"save","\uE74E"},
        {"pip","\uE8A7"},
        {"split","\uE89F"},
        {"devtools","\uE943"},
        {"resources","\uE9D9"},
        {"settings","\uE713"},
        {"closeWindow","\uE711"},
    };
    void MenuZoom(StackPanel p)
    {
        var zoom = new DockPanel { Height = 36 };
        var sign = I("\uE8A3", 15, muted);
        sign.Width = 24;
        sign.Margin = new Thickness(12, 0, 10, 0);
        Put(zoom, sign);
        var screen = Mini("\uE740", "Полный экран", () => SetFull(true));
        Put(zoom, screen, Dock.Right);
        bool site = Core != null && page == "";
        var plus = Mini("\uE710", "Увеличить", () => Zoom("zoomIn"));
        var value = Btn(site ? Call("scale", 0, s.Active.url) + "%" : "100%", () => Zoom("zoomReset"), "Сбросить", 56, 30);
        var minus = Mini("\uE738", "Уменьшить", () => Zoom("zoomOut"));
        foreach (var b in new[] { plus, value, minus })
        {
            b.IsEnabled = site;
            b.Opacity = site ? 1 : .4;
            Put(zoom, b, Dock.Right);
        }
        zoom.Children.Add(T("Масштаб", 13));
        p.Children.Add(zoom);
    }
    void MenuNotes(StackPanel p)
    {
        p.Children.Add(Item("\uE70B", "Заметки", "",
                             () =>
                             {
                                 var n = Write("\uE70B", "Заметки", "Хранятся только в этом профиле", s.notes);
                                 if (n != null)
                                     Act("notes", 0, n);
                             },
                             30));
    }
    void MenuPage(StackPanel p)
    {
        foreach (var id in Shape.menu)
        {
            string glyph;
            if (MenuIcons.TryGetValue(id, out glyph)) { MenuCommand(p, glyph, id); continue; }
            switch (id)
            {
            case "zoom": MenuZoom(p); break;
            case "extensions": p.Children.Add(Item("\uEA86", "Расширения", "", () => Open("extensions"), 30)); break;
            case "logins": p.Children.Add(Item("\uE8D7", "Пароли", "", () => Open("logins"), 30)); break;
            case "import": p.Children.Add(Item("\uE8B5", "Перенос данных", "", () => Open("import"), 30)); break;
            case "notes": MenuNotes(p); break;
            case "update":
                if (!incog) p.Children.Add(Item("\uE895", "Обновление Slendy", availableUpdate == null ? "" : availableUpdate.ToString(), () => CheckBrowserUpdate(true), 30));
                break;
            }
        }
        var version = T("", 11, muted);
        version.Text = "Slendy " + typeof(Shell).Assembly.GetName().Version.ToString(3) + " · WebView2 " +
                       CoreWebView2Environment.GetAvailableBrowserVersionString();
        version.HorizontalAlignment = H.Center;
        version.Margin = new Thickness(0, 6, 0, 4);
        version.Opacity = .7;
        p.Children.Add(version);
    }
    /// The parts of a chord as separate keys.
    FrameworkElement Chord(string chord)
    {
        var row = Row();
        foreach (var part in chord.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var text = T("", 12);
            text.Text = part;
            row.Children.Add(new Border { Child = text, Background = Soft, BorderBrush = line, BorderThickness = M(1),
                                          CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3),
                                          Margin = new Thickness(4, 0, 0, 0) });
        }
        return row;
    }
    void KeysPage(StackPanel p)
    {
        var list = new StackPanel();
        Action show = () =>
        {
            foreach (FrameworkElement row in list.Children)
                row.Visibility = ((string)row.Tag).IndexOf(panelQuery, StringComparison.OrdinalIgnoreCase) >= 0
                                     ? Visibility.Visible
                                     : Visibility.Collapsed;
        };
        Filter(p, show);
        foreach (var item in s.keys)
        {
            var key = item.Key;
            var row = new DockPanel();
            Put(row, Chord(item.Value), Dock.Right);
            var name = T("", 13);
            name.Text = KeyText(key);
            name.Margin = new Thickness(4, 0, 12, 0);
            row.Children.Add(name);
            var b = Btn(row,
                        () =>
                        {
                            var combo = AskChord(key);
                            if (!String.IsNullOrEmpty(combo))
                                Act("bind", 0, key, combo);
                        },
                        "", double.NaN, 40);
            b.HorizontalContentAlignment = H.Stretch;
            b.Tag = KeyText(key) + " " + item.Value;
            AutomationProperties.SetName(b, KeyText(key) + " · " + item.Value);
            list.Children.Add(b);
        }
        show();
        p.Children.Add(list);
        p.Children.Add(Rule(line));
        p.Children.Add(Item("\uE7A7", "Сбросить сочетания", "", () =>
                                                                 {
                                                                     if (Yes("Сбросить сочетания?"))
                                                                         Act("resetKeys");
                                                                 }));
    }
    void ProfilesPage(StackPanel p)
    {
        p.Children.Add(Note("Отдельные cookies, закладки и сессии"));
        if (Directory.Exists(ProfilesFolder))
            foreach (var path in Directory.GetDirectories(ProfilesFolder))
            {
                string name = Path.GetFileName(path);
                if (!name.All(char.IsLetterOrDigit))
                    continue;
                bool here = !incog && name.Equals(profile, StringComparison.OrdinalIgnoreCase);
                var row = new DockPanel();
                var badge = (Border)Badge(name, "");
                badge.CornerRadius = new CornerRadius(16);
                Put(row, badge);
                if (here)
                    Put(row, I("\uE73E", 13, accent), Dock.Right);
                var text = T("", 13);
                text.Text = name;
                row.Children.Add(text);
                var b = Btn(row,
                            () =>
                            {
                                CloseFlyout();
                                if (!here)
                                    Launch("--profile=" + name);
                            },
                            "", double.NaN, 46);
                b.HorizontalContentAlignment = H.Stretch;
                AutomationProperties.SetName(b, name);
                AutomationProperties.SetItemStatus(b, here ? "selected" : "");
                p.Children.Add(b);
            }
        p.Children.Add(Rule(line));
        p.Children.Add(Item("\uE710", "Создать профиль", "",
                             () =>
                             {
                                 var name = Ask("\uE77B", "Новый профиль", "", "Имя из букв и цифр. У профиля свои закладки, cookies и вкладки.", "Создать");
                                 if (!String.IsNullOrEmpty(name) && name.All(char.IsLetterOrDigit))
                                     Launch("--profile=" + name);
                             }));
        p.Children.Add(Item("\uE727", "Приватное окно", "", () =>
                                                             {
                                                                 CloseFlyout();
                                                                 Launch("--private");
                                                             }));
    }
    void DownloadRows(StackPanel p, int most)
    {
        foreach (var item in downloads.Take(most).ToArray())
            try
            {
                p.Children.Add(DownloadRow(item));
            }
            catch (Exception)
            {
                // Its page was closed, the engine has released the record. The journal below still has it.
                downloads.Remove(item);
            }
    }
    void DownloadsFlyout(StackPanel p)
    {
        Label(p, "Загрузки");
        if (downloads.Count == 0)
            p.Children.Add(Note("Загрузок в этом окне пока нет."));
        DownloadRows(p, 5);
        p.Children.Add(Rule(line));
        p.Children.Add(Way("\uE81C", "Показать все загрузки", s.keys["downloads"], () => Show("downloads")));
    }
    void DownloadsPage(StackPanel p)
    {
        var folder = s.preferences.downloads;
        p.Children.Add(Way("\uE8B7", "Папка загрузок", folder == "" ? L("Системная") : folder,
                           () =>
                           {
                               using (var d = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = folder })
                               {
                                   if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                                       Act("downloadDir", 0, d.SelectedPath);
                               }
                           }));
        p.Children.Add(Rule(line));
        if (downloads.Count == 0 && s.completed.Length == 0)
            Empty(p, "\uE896", "Загрузок в этом окне пока нет.");
        DownloadRows(p, int.MaxValue);
        if (s.completed.Length == 0)
            return;
        var head = new DockPanel { Tag = "label", Margin = new Thickness(0, 10, 0, 4) };
        Put(head, Small("Очистить журнал", () =>
                                           {
                                               if (Yes("Очистить журнал загрузок?"))
                                                   Act("clearDownloads");
                                           },
                        "\uE74D"),
            Dock.Right);
        var name = T("Журнал загрузок", 14);
        name.FontWeight = FontWeights.SemiBold;
        head.Children.Add(name);
        p.Children.Add(head);
        foreach (var log in s.completed)
        {
            var row = new DockPanel { Margin = new Thickness(9, 6, 9, 6) };
            Put(row, Badge(Path.GetExtension(log.filename).TrimStart('.'), ""));
            row.Children.Add(Lines(log.filename, Size(log.bytes) + "  ·  " + log.when));
            p.Children.Add(row);
        }
    }
    void Start(string file, string arguments = "")
    {
        try
        {
            Process.Start(file, arguments);
        }
        catch (Exception ex)
        {
            Tell(ex.Message);
        }
    }
    FrameworkElement DownloadRow(CoreWebView2DownloadOperation d)
    {
        var dock = new DockPanel { Margin = new Thickness(9, 6, 5, 6) };
        var file = d.ResultFilePath;
        var name = Path.GetFileName(file);
        bool active = d.State == CoreWebView2DownloadState.InProgress;
        Put(dock, Badge(Path.GetExtension(name).TrimStart('.'), ""));
        Action<string, string, Action> tool = (glyph, tip, click) => Put(dock, Mini(glyph, tip, click), Dock.Right);
        if (d.State == CoreWebView2DownloadState.Completed)
        {
            tool("\uE838", "Папка", () => Start("explorer.exe", "/select,\"" + file + "\""));
            tool("\uE8A7", "Открыть", () => Start(file));
        }
        else
        {
            if (active || d.CanResume)
                tool("\uE711", "Отменить", () =>
                                           {
                                               d.Cancel();
                                               Render();
                                           });
            if (d.CanResume)
                tool("\uE768", "Продолжить", () =>
                                             {
                                                 d.Resume();
                                                 Render();
                                             });
            else if (active)
                tool("\uE769", "Пауза", () =>
                                        {
                                            d.Pause();
                                            Render();
                                        });
            else if (Web(d.Uri))
            {
                var uri = d.Uri;
                tool("\uE72C", "Повторить", () =>
                                            {
                                                downloads.Remove(d);
                                                New(uri);
                                            });
            }
        }
        var state = d.State == CoreWebView2DownloadState.Completed ? Size(d.BytesReceived)
                    : active ? Call("progress", d.GetHashCode() & 0xFFFFFF, d.BytesReceived.ToString(),
                                    (d.TotalBytesToReceive ?? 0).ToString(), "1")
                    : d.CanResume ? L("Пауза") + " · " + Size(d.BytesReceived)
                                  : L("Прервано") + " · " + d.InterruptReason;
        var text = (StackPanel)Lines(name, state);
        if (active && d.TotalBytesToReceive.HasValue && d.TotalBytesToReceive.Value > 0)
        {
            double part = Math.Min(1, d.BytesReceived / (double)d.TotalBytesToReceive.Value);
            var rail = new Grid { Height = 4, Margin = new Thickness(0, 5, 8, 0) };
            rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
            rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
            rail.Children.Add(new Border { Background = accent, CornerRadius = new CornerRadius(2) });
            var rest = new Border { Background = line, CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(rest, 1);
            rail.Children.Add(rest);
            text.Children.Add(rail);
        }
        dock.Children.Add(text);
        return dock;
    }
    void HistoryPage(StackPanel p)
    {
        var list = new StackPanel();
        Action show = null;
        show = () =>
        {
            list.Children.Clear();
            var found = Read<Journal>("history", 0, panelQuery, "0", historyRows.ToString());
            if (found == null || found.items.Length == 0)
            {
                Empty(list, "\uE81C", "Нет записей");
                return;
            }
            string day = null;
            foreach (var item in found.items)
            {
                var l = item;
                var at = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(l.at).ToLocalTime();
                var name = l.at == 0                                  ? L("Раньше")
                           : at.Date == DateTime.Today                ? L("Сегодня")
                           : at.Date == DateTime.Today.AddDays(-1) ? L("Вчера")
                                                                      : at.ToString("D");
                if (name != day)
                    Label(list, day = name);
                var row = new DockPanel();
                Put(row, Mini("\uE74D", "Удалить", () => Act("forget", 0, l.url)), Dock.Right);
                row.Children.Add(LinkRow(l, l.at == 0 ? l.stamp : at.ToString("t")));
                list.Children.Add(row);
            }
            if (found.total > found.items.Length)
                list.Children.Add(Small(L("Ещё") + " · " + (found.total - found.items.Length),
                                      () =>
                                      {
                                          historyRows += 100;
                                          show();
                                      }));
        };
        Filter(p, show);
        var fold = Item("\uE713", "Хранение и очистка", "", () =>
                                                             {
                                                                 journalTools = !journalTools;
                                                                 Render();
                                                             });
        ((DockPanel)fold.Content).Children.Insert(0, I(journalTools ? "\uE70E" : "\uE70D", 11, muted));
        DockPanel.SetDock(((DockPanel)fold.Content).Children[0], Dock.Right);
        p.Children.Add(fold);
        if (journalTools)
        {
            SwitchRow(p, "Не сохранять историю Slendy", s.nohistory, () => Act("nohistory"));
            int[] days = { 7, 30, 90, 0 };
            Label(p, "Хранить");
            Options(p, new[] { "7 дней", "30 дней", "90 дней", "Всегда" }, Array.IndexOf(days, s.retention),
                    i => Act("retention", days[i]));
            Label(p, "Удалить");
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            Options(p, new[] { "За час", "За день", "За неделю", "Всё" }, -1,
                    i =>
                    {
                        if (!Yes(i == 3 ? "Очистить весь список посещений Slendy?" : "Удалить записи за этот период?"))
                            return;
                        if (i == 3)
                            Act("clear");
                        else
                            Act("period", 0, (now - new[] { 3600, 86400, 604800 }[i]).ToString());
                    });
        }
        p.Children.Add(Rule(line));
        show();
        p.Children.Add(list);
    }
    Button LinkRow(Link l, string side)
    {
        var row = new DockPanel();
        Put(row, Badge(l.title, l.url, SiteIcon(l.url)));
        var when = T("", 12, muted);
        when.Text = side;
        when.Margin = new Thickness(14, 0, 6, 0);
        Put(row, when, Dock.Right);
        row.Children.Add(Lines(l.title == "" ? l.url : l.title, l.url));
        var b = Btn(row, () => New(l.url), l.url, double.NaN, 50);
        LinkMouse(b, l);
        b.HorizontalContentAlignment = H.Stretch;
        return b;
    }
    void FavoritesPage(StackPanel p)
    {
        var list = new StackPanel();
        int max = 100;
        Action show = null;
        show = () =>
        {
            list.Children.Clear();
            var words = panelQuery.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var links = s.favorites
                            .Where(x => words.All(w => (x.title + " " + x.url + " " + x.stamp)
                                                           .IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                            .ToArray();
            if (links.Length == 0)
                Empty(list, "\uE734", "Нет записей");
            foreach (var item in links.Take(max))
            {
                var l = item;
                var row = new DockPanel();
                Put(row,
                    Mini("\uE74D", "Удалить",
                            () =>
                            {
                                if (Yes("Удалить запись?"))
                                    Act("unstar", 0, l.url);
                            }),
                    Dock.Right);
                Put(row,
                    Mini("\uE70F", "Изменить",
                            () =>
                            {
                                var answer = Form("\uE734", "Изменить закладку", "", "Сохранить", "Название",
                                                  l.title, "Адрес", l.url, "Папка / Подпапка", l.stamp);
                                if (answer != null && answer[0] != "" && answer[1] != "")
                                    Act("favorite", Array.IndexOf(s.favorites, l), answer[0], answer[1], answer[2]);
                            }),
                    Dock.Right);
                row.Children.Add(LinkRow(l, l.stamp));
                list.Children.Add(row);
            }
            if (links.Length > max)
                list.Children.Add(Small("Ещё", () =>
                                             {
                                                 max += 200;
                                                 show();
                                             }));
        };
        Filter(p, show);
        var tools = new WrapPanel();
        tools.Children.Add(Small("Из другого браузера", () => Show("import"), "\uE8B5"));
        tools.Children.Add(Small("Импорт HTML", ImportLinks, "\uE8E5"));
        tools.Children.Add(Small("Экспорт HTML", ExportLinks, "\uEDE1"));
        tools.Children.Add(Small("По алфавиту", () => Act("sort"), "\uE8CB"));
        p.Children.Add(tools);
        show();
        p.Children.Add(list);
    }
    async void ImportLinks()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "HTML|*.html;*.htm" };
        if (d.ShowDialog(this) != true)
            return;
        try
        {
            if (new FileInfo(d.FileName).Length > 4194304)
            {
                Tell("HTML > 4 MiB");
                return;
            }
            var html = await Task.Run(() => File.ReadAllText(d.FileName));
            var n = Call("import", 0, html);
            if (n != "")
                Tell(L("Добавлено") + ": " + n);
            Act("state");
        }
        catch (Exception ex)
        {
            Tell(ex.Message);
        }
    }
    async void ExportLinks()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "HTML|*.html", FileName = "Slendy.html" };
        if (d.ShowDialog(this) != true)
            return;
        var html = Call("export");
        try
        {
            await Task.Run(() => File.WriteAllText(d.FileName, html));
        }
        catch (Exception ex)
        {
            Tell(ex.Message);
        }
    }
    /// Open tabs. The resource page adds measurements to the same list.
    void TabsPage(StackPanel p)
    {
        bool resources = page == "resources";
        if (resources)
        {
            var cards = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (var name in new[] { "RAM", "CPU", "GPU", "Windows" })
            {
                var value = T("…", 17);
                value.FontWeight = FontWeights.SemiBold;
                value.Margin = new Thickness(0, 5, 0, 0);
                gauges[name] = value;
                var column = new StackPanel { Margin = new Thickness(14, 10, 8, 11) };
                column.Children.Add(T(name == "Windows" ? "RAM · Windows" : name, 12, muted));
                column.Children.Add(value);
                var card = Box(column, 12, Soft);
                card.Margin = new Thickness(0, 4, 8, 4);
                cards.Children.Add(card);
            }
            p.Children.Add(cards);
            detail = Note("");
            p.Children.Add(detail);
            ShowSample();
            p.Children.Add(Note("Private Bytes · Slendy + WebView2, общие процессы"));
            p.Children.Add(Way("\uEC4A", "Производительность", "", () =>
                                                                   {
                                                                       category = 1;
                                                                       Show("settings");
                                                                   }));
            p.Children.Add(Rule(line));
        }
        var list = new StackPanel();
        Tab first = null;
        Action show = () =>
        {
            list.Children.Clear();
            weights.Clear();
            first = null;
            foreach (var item in s.tabs.Where(x => (x.title + " " + x.url)
                                                       .IndexOf(panelQuery, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var t = item;
                first = first ?? t;
                list.Children.Add(TabRow(t, resources));
            }
            if (resources)
                Weigh();
        };
        Filter(p, show);
        panelFilter.KeyDown += (o, e) =>
        {
            if (e.Key != Key.Enter || first == null)
                return;
            e.Handled = true;
            SelectTab(first.id);
            FocusPage();
        };
        show();
        p.Children.Add(list);
    }
    void ShowSample()
    {
        if (detail == null || lastSample == null)
            return;
        var data = lastSample;
        gauges["RAM"].Text = data.@private + " " + L("МБ");
        gauges["CPU"].Text = Percent(data.cpu);
        gauges["GPU"].Text = Percent(data.gpu);
        gauges["Windows"].Text = data.ram_load + "%";
        gauges["Windows"].ToolTip = data.ram_used + " / " + data.ram_total + " " + L("МБ");
        detail.Text = systemStats;
    }
    FrameworkElement TabRow(Tab t, bool resources)
    {
        WebView2 v;
        views.TryGetValue(t.id, out v);
        var status = t.url == ""                                            ? "Главная"
                     : v == null                                            ? "Выгружена"
                     : v.Alive() != null && v.Alive().IsSuspended ? "Сон"
                     : t.id == s.current                                    ? "Активна"
                                                                            : "Фон";
        var r = new DockPanel();
        Put(r, Mini("\uE8BB", "Закрыть", () => CloseTab(t.id)), Dock.Right);
        Put(r, Mini("\uE718", "Исключение из сна", () => Act("keep", t.id), t.keep), Dock.Right);
        if (v != null && t.id != s.current)
        {
            if (!t.pin && !t.keep && !Busy(t.id))
                Put(r,
                    Mini("\uE708", "Сон",
                         async () =>
                         {
                             await Sleep(t.id);
                             Render();
                         }),
                    Dock.Right);
            Put(r,
                Mini("\uE7E8", "Выгрузить",
                     () =>
                     {
                         if (!transfers.ContainsKey(t.id) && Yes("Несохранённые данные страницы могут пропасть. Выгрузить?"))
                         {
                             Drop(t.id);
                             Render();
                         }
                     }),
                Dock.Right);
        }
        var row = new DockPanel();
        Put(row, Badge("S", t.url, TabIcon(t)));
        if (resources)
        {
            var weight = T("", 13, muted);
            weight.Margin = new Thickness(8, 0, 8, 0);
            weights[t.id] = weight;
            Put(row, weight, Dock.Right);
        }
        row.Children.Add(Lines(t.title == "" ? t.url == "" ? L("Новая вкладка") : t.url : t.title,
                               L(status) + "  ·  " + L(s.spaces[t.space]) + (t.url == "" ? "" : "  ·  " + t.url)));
        var b = Btn(row, () => SelectTab(t.id), t.url == "" ? "Новая вкладка" : t.url, double.NaN, 50);
        b.HorizontalContentAlignment = H.Stretch;
        if (t.id == s.current)
            b.Background = Soft;
        r.Children.Add(b);
        return r;
    }
    /// Private memory of the renderers behind every tab. A shared process is marked, not divided.
    async void Weigh()
    {
        if (environment == null || environment.Status != TaskStatus.RanToCompletion || views.Count == 0)
            return;
        try
        {
            var pages = new Dictionary<uint, int>();
            foreach (var kv in views)
                if (kv.Value.Alive() != null)
                    pages[kv.Value.Alive().FrameId] = kv.Key;
            var processes = await environment.Result.GetProcessExtendedInfosAsync();
            var owners = new Dictionary<int, HashSet<int>>();
            foreach (var process in processes)
            {
                var own = new HashSet<int>();
                foreach (var frameInfo in process.AssociatedFrameInfos)
                {
                    var top = frameInfo;
                    while (top.ParentFrameInfo != null)
                        top = top.ParentFrameInfo;
                    int tab;
                    if (pages.TryGetValue(top.FrameId, out tab))
                        own.Add(tab);
                }
                if (own.Count > 0)
                    owners[process.ProcessInfo.ProcessId] = own;
            }
            var ids = owners.Keys.ToArray();
            if (ids.Length == 0)
                return;
            var sizes = json.Deserialize<int[]>(await Aside("memory", String.Join(",", ids)));
            foreach (var label in weights)
            {
                int total = 0;
                bool shared = false;
                for (int i = 0; i < ids.Length; i++)
                    if (owners[ids[i]].Contains(label.Key))
                    {
                        total += sizes[i];
                        shared |= owners[ids[i]].Count > 1;
                    }
                label.Value.Text = total == 0 ? "" : (shared ? "≈ " : "") + total + " " + L("МБ");
                label.Value.ToolTip = shared ? L("Процесс общий для нескольких вкладок") : null;
            }
        }
        catch (Exception)
        {
            // Needs a page that is still alive. The next visit of the page tries again.
        }
    }
    void SitePage(StackPanel p)
    {
        Uri u;
        if (!Uri.TryCreate(s.Active.url, UriKind.Absolute, out u))
        {
            p.Children.Add(Note("Откройте сайт, чтобы увидеть его настройки."));
            return;
        }
        if (u.IsFile)
        {
            var file = new DockPanel { Margin = new Thickness(9, 8, 9, 8) };
            Put(file, Badge("", s.Active.url, TabIcon(s.Active)));
            file.Children.Add(Lines(Path.GetFileName(u.LocalPath), L("Файл на этом компьютере")));
            p.Children.Add(file);
            return;
        }
        bool safe = u.Scheme == "https";
        var warn = B("#F4A461");
        var head = new DockPanel { Margin = new Thickness(9, 8, 9, 8) };
        Put(head, Badge("", s.Active.url, TabIcon(s.Active)));
        head.Children.Add(Lines(u.IdnHost, safe ? "HTTPS" : "HTTP"));
        p.Children.Add(head);
        var state = new DockPanel { Margin = new Thickness(12, 2, 10, 8) };
        var sign = I(safe ? "\uE72E" : "\uE7BA", 14, safe ? accent : warn);
        sign.Margin = new Thickness(0, 0, 12, 0);
        Put(state, sign);
        var note = T(safe ? "Соединение зашифровано" : "Соединение не защищено. Не вводите пароли.", 13, safe ? fg : warn);
        note.TextWrapping = TextWrapping.Wrap;
        state.Children.Add(note);
        p.Children.Add(state);
        p.Children.Add(Rule(line));
        int n;
        blockedOn.TryGetValue(s.current, out n);
        bool off = s.exceptions.Contains(u.IdnHost);
        SwitchRow(p, "Блокировка рекламы и трекеров", !off && s.protection > 0,
                  () =>
                  {
                      bool idle = s.protection == 0;
                      if (idle)
                          Act("protect", 1);
                      if (off || !idle)
                          Act("except", 0, u.AbsoluteUri);
                      Reload(false);
                  });
        p.Children.Add(Note(L("Заблокировано на странице") + " · " + n));
        bool awake = s.awake.Contains(u.Host);
        SwitchRow(p, "Не усыплять этот сайт", awake, () => Act("awake", 0, u.AbsoluteUri));
        var web = Core;
        if (web == null)
            return;
        p.Children.Add(Rule(line));
        Label(p, "Разрешения");
        var permissions = new StackPanel();
        p.Children.Add(permissions);
        Permissions(permissions, web, u);
        p.Children.Add(Rule(line));
        var count = T("", 12, muted);
        var cookies = Item("\uE74D", "Удалить cookies сайта", "",
                            async () =>
                            {
                                if (!Yes("Удалить cookies этого сайта? Вход на нём может сброситься."))
                                    return;
                                foreach (var c in await web.CookieManager.GetCookiesAsync(u.AbsoluteUri))
                                    web.CookieManager.DeleteCookie(c);
                                Render();
                            });
        DockPanel.SetDock(count, Dock.Right);
        ((DockPanel)cookies.Content).Children.Insert(0, count);
        p.Children.Add(cookies);
        CountCookies(cookies, count, web, u);
        p.Children.Add(Way("\uE713", "Приватность", "", () =>
                                                        {
                                                            category = 2;
                                                            Show("settings");
                                                        }));
    }
    async void CountCookies(Button b, TextBlock count, CoreWebView2 web, Uri u)
    {
        try
        {
            var found = await web.CookieManager.GetCookiesAsync(u.AbsoluteUri);
            count.Text = found.Count.ToString();
            b.IsEnabled = found.Count > 0;
            b.Opacity = found.Count > 0 ? 1 : .4;
        }
        catch (Exception)
        {
            b.Visibility = Visibility.Collapsed;
        }
    }
    static readonly Dictionary<CoreWebView2PermissionKind, string> PermissionNames =
        new Dictionary<CoreWebView2PermissionKind, string> { { CoreWebView2PermissionKind.Camera, "Камера" },
                                                             { CoreWebView2PermissionKind.Microphone, "Микрофон" },
                                                             { CoreWebView2PermissionKind.Geolocation, "Местоположение" },
                                                             { CoreWebView2PermissionKind.Notifications, "Уведомления" },
                                                             { CoreWebView2PermissionKind.ClipboardRead,
                                                               "Буфер обмена" } };
    async void Permissions(StackPanel into, CoreWebView2 web, Uri u)
    {
        try
        {
            var origin = u.GetLeftPart(UriPartial.Authority);
            int count = 0;
            foreach (var item in await web.Profile.GetNonDefaultPermissionSettingsAsync())
            {
                var setting = item;
                if (setting.PermissionOrigin.TrimEnd('/') != origin)
                    continue;
                count++;
                string name;
                if (!PermissionNames.TryGetValue(setting.PermissionKind, out name))
                    name = setting.PermissionKind.ToString();
                into.Children.Add(
                    Item(setting.PermissionState == CoreWebView2PermissionState.Allow ? "\uE73E" : "\uE711", name,
                        L(setting.PermissionState == CoreWebView2PermissionState.Allow ? "Разрешено" : "Запрещено") +
                            "   ×",
                        async () =>
                        {
                            await web.Profile.SetPermissionStateAsync(setting.PermissionKind, setting.PermissionOrigin,
                                                                      CoreWebView2PermissionState.Default);
                            Render();
                        }));
            }
            if (count == 0)
                into.Children.Add(Note("Сайт ничего не запрашивал или спросит снова."));
        }
        catch (Exception)
        {
        }
    }
#pragma warning disable 0649
    class ExtensionInfo
    {
        public string name, version, description, author, icon, options, popup, folder;
        public int manifest;
        public string[] permissions, hosts;
    }
#pragma warning restore 0649
    void ExtensionsPage(StackPanel p)
    {
        p.Children.Add(Note("Расширения Chromium, Manifest V2 и V3: из Chrome Web Store или из распакованной папки. " +
                            "На странице расширения в магазине нажмите «Установить в Slendy» в адресной строке: " +
                            "Slendy скачает пакет с сервера Google и проверит его подписи, как Chrome. Работают " +
                            "расширения, которым хватает возможностей WebView2; платные и требующие входа в Chrome — нет."));
        if (incog)
            return;
        SwitchRow(p, "Разрешить расширения · после перезапуска", "extensions", s.preferences.extensions);
        if (!s.preferences.extensions)
            return;
        var web = ExtensionHost();
        if (web == null)
        {
            p.Children.Add(Note("Откройте любой сайт, чтобы управлять расширениями."));
            return;
        }
        p.Children.Add(Item("\uE719", "Открыть Chrome Web Store", "", () => New("https://chromewebstore.google.com/category/extensions")));
        p.Children.Add(Item("\uE710", "Добавить папку расширения…", "", () => AddExtension(web)));
        var list = new StackPanel();
        p.Children.Add(list);
        ListExtensions(list, web, false);
    }
    CoreWebView2 ExtensionHost()
    {
        var view = views.Values.FirstOrDefault(v => v.Alive() != null);
        return view == null ? null : view.Alive();
    }
    async void AddExtension(CoreWebView2 web)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "manifest.json|manifest.json" };
        if (d.ShowDialog(this) != true || d.FileName.StartsWith(@"\\"))
            return;
        var info = ReadExtension(Path.GetDirectoryName(d.FileName));
        if (info == null)
        {
            Tell(L("Это не расширение Chromium") + ": " + failure);
            return;
        }
        string sites = info.hosts.Length == 0 ? L("нет") : String.Join(", ", info.hosts.Take(4)) +
                       (info.hosts.Length > 4 ? " …" : "");
        if (!Yes(info.name + " " + info.version + "\n\n" + L("Доступ к сайтам") + ": " + sites + "\n" +
                 L("Разрешения") + ": " + (info.permissions.Length == 0 ? L("нет") : String.Join(", ", info.permissions)) +
                 "\n\n" + L("Расширение сможет читать и менять эти страницы. Добавить его?")))
            return;
        // The engine cannot load long paths, so the extension lives in the profile.
        failure = "";
        var folder = Call("extensionImport", 0, Path.GetDirectoryName(d.FileName), root);
        if (failure != "")
        {
            Tell(failure);
            failure = null;
            return;
        }
        failure = null;
        try
        {
            var ext = await web.Profile.AddBrowserExtensionAsync(folder);
            Call("extensionRemember", 0, folder, ext.Id);
        }
        catch (Exception ex)
        {
            Call("extensionForget", 0, root, folder);
            Tell(L("Движок не принял расширение") + ": " + ex.Message);
        }
        Render();
    }
    ExtensionInfo ReadExtension(string folder)
    {
        failure = "";
        var text = Call("extension", 0, folder, locale);
        bool ok = failure == "";
        if (ok)
            failure = null;
        return ok ? json.Deserialize<ExtensionInfo>(text) : null;
    }
    Dictionary<string, string> ExtensionFolders()
    {
        var all = new Dictionary<string, string>();
        foreach (var pair in json.Deserialize<string[][]>(Call("extensionFolders", 0, root)) ?? new string[0][])
            all[pair[0]] = pair[1];
        return all;
    }
    void OpenExtensionPage(string id, string page)
    {
        CloseFlyout();
        New("chrome-extension://" + id + "/" + page);
    }
    /// The page in settings, or the compact list of the toolbar button.
    async void ListExtensions(StackPanel into, CoreWebView2 web, bool compact)
    {
        IReadOnlyList<CoreWebView2BrowserExtension> installed;
        try
        {
            installed = await web.Profile.GetBrowserExtensionsAsync();
        }
        catch (Exception)
        {
            into.Children.Add(Note("Расширения заработают после перезапуска Slendy."));
            return;
        }
        var folders = ExtensionFolders();
        if (installed.Count == 0)
            into.Children.Add(Note("Расширений нет."));
        foreach (var item in installed)
        {
            var extension = item;
            string folder;
            var info = folders.TryGetValue(extension.Id, out folder) ? ReadExtension(folder) : null;
            if (compact && !extension.IsEnabled)
                continue;
            var row = new DockPanel { Margin = new Thickness(9, 6, 5, 6) };
            FrameworkElement sign = Badge(extension.Name, "");
            if (info != null && info.icon != "")
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(info.icon);
                    bmp.DecodePixelWidth = 48;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    sign = new Image { Source = bmp, Width = 24, Height = 24, Margin = new Thickness(0, 0, 10, 0),
                                       VerticalAlignment = VerticalAlignment.Top };
                }
                catch (Exception)
                {
                }
            Put(row, sign);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            if (info != null && info.popup != "" && extension.IsEnabled)
                buttons.Children.Add(Small("Открыть", () => OpenExtensionPage(extension.Id, info.popup)));
            if (info != null && info.options != "" && extension.IsEnabled)
                buttons.Children.Add(Small("Настройки", () => OpenExtensionPage(extension.Id, info.options)));
            var store = folder != null ? Call("storeOrigin", 0, folder) : "";
            if (!compact && store != "")
                buttons.Children.Add(Small("Обновить", () => InstallFromStore(store)));
            if (!compact)
            {
                buttons.Children.Add(Small(extension.IsEnabled ? "Выключить" : "Включить", async () =>
                {
                    await extension.EnableAsync(!extension.IsEnabled);
                    Render();
                }));
                buttons.Children.Add(Small("Удалить", async () =>
                {
                    if (!Yes(L("Удалить расширение?") + " " + extension.Name))
                        return;
                    await extension.RemoveAsync();
                    if (folder != null)
                        Call("extensionForget", 0, root, folder);
                    Render();
                }));
            }
            // In the settings the buttons go under the text, so a long description keeps its width.
            if (compact)
                Put(row, buttons, Dock.Right);
            var text = new StackPanel();
            var title = T("", 13);
            title.Text = extension.Name + (info != null && info.version != "" ? "  " + info.version : "") +
                         (extension.IsEnabled ? "" : "  · " + L("выключено"));
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(title);
            if (!compact && info != null)
            {
                var lines = new List<string>();
                if (info.description != "")
                    lines.Add(info.description);
                lines.Add("Manifest V" + info.manifest + (info.author != "" ? " · " + info.author : ""));
                lines.Add(L("Доступ к сайтам") + ": " +
                          (info.hosts.Length == 0 ? L("нет")
                           : info.hosts.Any(h => h == "<all_urls>" || h.StartsWith("*://*/"))
                               ? L("все сайты") : String.Join(", ", info.hosts.Take(3)) + (info.hosts.Length > 3 ? " …" : "")));
                if (info.permissions.Length > 0)
                    lines.Add(L("Разрешения") + ": " + String.Join(", ", info.permissions));
                var more = T("", 12, muted);
                more.Text = String.Join("\n", lines);
                more.TextWrapping = TextWrapping.Wrap;
                text.Children.Add(more);
            }
            else if (!compact)
            {
                var more = T("", 12, muted);
                more.Text = L("Установлено до 0.6.0: подробности недоступны.");
                text.Children.Add(more);
            }
            if (!compact)
            {
                buttons.Margin = new Thickness(-6, 6, 0, 0);
                buttons.HorizontalAlignment = HorizontalAlignment.Left;
                text.Children.Add(buttons);
            }
            row.Children.Add(text);
            into.Children.Add(row);
        }
    }
    void ExtensionsFlyout(StackPanel p)
    {
        Label(p, "Расширения");
        var web = ExtensionHost();
        if (!s.preferences.extensions || web == null)
            p.Children.Add(Note(s.preferences.extensions ? "Откройте любой сайт, чтобы управлять расширениями."
                                                         : "Расширения выключены."));
        else
            ListExtensions(p, web, true);
        p.Children.Add(Item("\uE713", "Управление расширениями", "", () =>
                                                                      {
                                                                          CloseFlyout();
                                                                          Open("extensions");
                                                                      }));
    }
    /// The chosen picture is copied into the profile, so moving or deleting the original keeps it.
    void KeepWallpaper(string file)
    {
        var info = new FileInfo(file);
        if (info.Length > GifPlayer.MaxBytes)
        {
            Tell(L("Файл слишком большой, предел 60 МБ"));
            return;
        }
        StopGif();
        var dest = Path.Combine(root, "wallpaper-" + DateTime.UtcNow.Ticks + info.Extension.ToLowerInvariant());
        try
        {
            foreach (var old in Directory.GetFiles(root, "wallpaper-*"))
                File.Delete(old);
            File.Copy(file, dest);
        }
        catch (Exception)
        {
            dest = file;
        }
        Act("wall", 0, dest);
    }
    /// A heading with a bar of the accent color, in the settings window and in menus.
    void Label(StackPanel p, string name)
    {
        var t = T(name, flyout == "" ? 15 : 14);
        t.FontWeight = FontWeights.SemiBold;
        if (flyout != "")
        {
            t.Tag = "label";
            t.Margin = new Thickness(10, 6, 0, 7);
            p.Children.Add(t);
            return;
        }
        var row = new DockPanel { Tag = "label", Margin = new Thickness(6, 20, 0, 9) };
        row.Children.Add(t);
        p.Children.Add(row);
    }
    void Options(StackPanel p, string[] names, int selected, Action<int> click)
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        for (int i = 0; i < names.Length; i++)
        {
            int j = i;
            var b = Btn(names[j], () => click(j), names[j], double.NaN, 34, i == selected);
            b.ToolTip = null;
            b.Margin = M(1);
            b.Padding = M(1);
            AutomationProperties.SetItemStatus(b, i == selected ? "selected" : "");
            row.Children.Add(b);
        }
        var frame = Box(row, 13, Soft);
        frame.Margin = new Thickness(9, 2, 9, 4);
        p.Children.Add(frame);
    }
    void SliderRow(StackPanel p, string label, string key, int value, int max)
    {
        var row = new DockPanel { Margin = new Thickness(10, 4, 9, 4) };
        var name = T(label, 13);
        name.Width = 210;
        Put(row, name);
        var v = T(value.ToString(), 13, muted);
        v.TextAlignment = TextAlignment.Right;
        v.Width = 36;
        Put(row, v, Dock.Right);
        var slider = new Slider { Minimum = key == "opacity" ? 25 : 0,
                                  Maximum = max,
                                  Value = value,
                                  Foreground = accent,
                                  Margin = M(5),
                                  IsSnapToTickEnabled = true,
                                  IsMoveToPointEnabled = true };
        AutomationProperties.SetName(slider, L(label));
        slider.ValueChanged += (o, e) => v.Text = ((int)slider.Value).ToString();
        slider.PreviewMouseLeftButtonUp += (o, e) => Later(() => Act(key, (int)slider.Value));
        slider.KeyUp += (o, e) =>
        {
            // Tab only moves the focus here, the value is the same.
            if ((int)slider.Value != value)
                Act(key, (int)slider.Value);
        };
        row.Children.Add(slider);
        p.Children.Add(row);
    }
    void Settings(StackPanel p)
    {
        var body = new StackPanel();
        Action show = () =>
        {
            body.Children.Clear();
            if (panelQuery.Trim() == "")
            {
                if (page == "browsing")
                    BrowsingOptions(body);
                else if (category == 0)
                    Appearance(body);
                else if (category == 1)
                    Performance(body);
                else
                    Privacy(body);
                return;
            }
            Appearance(body);
            Performance(body);
            Privacy(body);
            BrowsingOptions(body);
            Narrow(body, panelQuery.Trim());
        };
        Filter(p, show);
        show();
        p.Children.Add(body);
    }
    /// Leaves the rows that mention the query, and whole sections whose label does.
    void Narrow(StackPanel body, string query)
    {
        FrameworkElement label = null;
        bool section = false;
        int found = 0;
        foreach (FrameworkElement row in body.Children)
        {
            bool match = TextOf(row).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            if ("label".Equals(row.Tag))
            {
                label = row;
                section = match;
                row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                continue;
            }
            bool show = match || section;
            row.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show)
                continue;
            found++;
            if (label != null)
                label.Visibility = Visibility.Visible;
        }
        if (found == 0)
            Empty(body, "\uE721", "Нет совпадений");
    }
    static readonly string[] StudioElements = { "background", "header", "sidebar", "surface", "address",
                                                "tab", "text", "muted", "border", "selection" };
    static readonly string[] StudioNames = { "Фон окна", "Верхняя панель", "Боковая панель", "Меню и карточки",
                                             "Адресная строка", "Вкладки", "Текст", "Второстепенный текст",
                                             "Рамки", "Выделение" };
    /// Slendy Studio: ready themes, a color for each element, a theme file to share.
    void Studio(StackPanel p)
    {
        Label(p, "Slendy Studio · темы");
        var themes = Read<List<Dictionary<string, object>>>("themes") ?? new List<Dictionary<string, object>>();
        var wrap = new WrapPanel { Margin = new Thickness(8, 0, 8, 0) };
        foreach (var t in themes)
        {
            var name = (string)t["name"];
            var colors = (Dictionary<string, object>)t["palette"];
            object bg;
            var swatch = new Grid { Width = 26, Height = 18 };
            swatch.Children.Add(new Border { CornerRadius = new CornerRadius(5),
                                             Background = B(colors.TryGetValue("background", out bg) ? (string)bg
                                                            : Convert.ToInt32(t["theme"]) == 1 ? "#F4F4FA" : "#15161F"),
                                             BorderBrush = line, BorderThickness = M(1) });
            swatch.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                                             Background = B((string)t["accent"]) });
            var content = Row();
            content.Children.Add(swatch);
            var label = T(name, 12.5, fg);
            label.Margin = new Thickness(8, 0, 0, 0);
            label.VerticalAlignment = V.Center;
            content.Children.Add(label);
            var b = Btn(content, () => Act("studio", 0, name), "Тема · " + name, double.NaN, 36);
            b.Padding = new Thickness(10, 0, 12, 0);
            wrap.Children.Add(b);
        }
        p.Children.Add(wrap);
        Label(p, "Slendy Studio · цвета элементов");
        p.Children.Add(Note("Нажмите на кружок и выберите цвет. Серая точка — цвет темы."));
        var defaults = new Dictionary<string, string> {
            { "background", light ? "#F4F4FA" : "#15161F" }, { "header", light ? "#EBEAF5" : "#101017" },
            { "sidebar", light ? "#F3F4FC" : "#1A1A26" }, { "surface", light ? "#FCFCFF" : "#1C1D28" },
            { "address", light ? "#F3F4FC" : "#212130" }, { "tab", light ? "#E4E3F0" : "#1E1E2C" },
            { "text", light ? "#202136" : "#F4F4F8" }, { "muted", light ? "#454261" : "#C6C5D8" },
            { "border", light ? "#847BB0" : "#ACA7D3" }, { "selection", s.accent } };
        var grid = new WrapPanel { Margin = new Thickness(4, 0, 4, 0) };
        var back = Own("background", defaults["background"]);
        for (int i = 0; i < StudioElements.Length; i++)
        {
            var element = StudioElements[i];
            var mine = Own(element, "");
            var cell = new DockPanel { Width = 250, Margin = new Thickness(4, 2, 4, 2) };
            Put(cell, ColorButton(StudioNames[i], mine, defaults[element],
                                  hex => Act("paint", 0, element, hex), () => Act("paint", 0, element, "")));
            var title = T(StudioNames[i], 13);
            title.Margin = new Thickness(8, 0, 0, 0);
            cell.Children.Add(title);
            if (element == "text" && mine != "")
            {
                var ratio = Call("contrast", 0, mine, back);
                double r;
                if (double.TryParse(ratio, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out r) && r < 4.5)
                    title.Text = L(StudioNames[i]) + " · " + L("Плохо читается");
            }
            grid.Children.Add(cell);
        }
        p.Children.Add(grid);
        var files = Row();
        files.Margin = new Thickness(8, 4, 8, 0);
        files.Children.Add(Btn("Экспорт темы…", ExportTheme, "Экспорт темы", double.NaN, 34));
        files.Children.Add(Btn("Импорт темы…", ImportTheme, "Импорт темы", double.NaN, 34));
        files.Children.Add(Btn("Сбросить цвета", () => Act("studio", 0, "Slendy Original"), "Сбросить цвета", double.NaN, 34));
        p.Children.Add(files);
    }
    void ExportTheme()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "Slendy theme|*.json", FileName = "slendy-theme.json" };
        if (d.ShowDialog(this) != true)
            return;
        var theme = new Dictionary<string, object> { { "name", "Моя тема" }, { "theme", s.theme }, { "accent", s.accent },
                                                     { "palette", s.palette ?? new Dictionary<string, string>() } };
        File.WriteAllText(d.FileName, json.Serialize(theme), new System.Text.UTF8Encoding(false));
    }
    void ImportTheme()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Slendy theme|*.json" };
        if (d.ShowDialog(this) != true || d.FileName.StartsWith(@"\\"))
            return;
        if (new FileInfo(d.FileName).Length > 65536)
        {
            Tell(L("Файл темы слишком большой"));
            return;
        }
        var problem = Try("studio", File.ReadAllText(d.FileName));
        if (problem != "")
            Tell(L("Это не файл темы Slendy"));
        Render();
    }
    void Appearance(StackPanel p)
    {
        Label(p, "Обои");
        var pictures = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var item in Gallery.Where(g => g[0].EndsWith(".jpg")))
        {
            var entry = item;
            var preview = new StackPanel();
            var photo = Pic(entry[0], 224);
            photo.Width = double.NaN;
            photo.Height = 110;
            photo.Stretch = Stretch.UniformToFill;
            preview.Children.Add(photo);
            preview.Children.Add(T(entry[1], 13));
            var option = Btn(preview, () => Act("wall", 0, entry[0]), entry[1], double.NaN, 148,
                             entry[0] == s.wallpaper && !s.preferences.minimal);
            option.HorizontalContentAlignment = H.Stretch;
            pictures.Children.Add(option);
        }
        p.Children.Add(pictures);
        p.Children.Add(Way("\uEB9F", "Галерея обоев", "", () => Show("wallpapers")));
        Label(p, "Интерфейс");
        LayoutSlider(p, "Масштаб интерфейса · %", "scale", Shape.scale, 75, 150);
        LayoutSlider(p, "Размер значков · %", "icons", Shape.icons, 70, 160);
        p.Children.Add(Small("Редактор интерфейса", StartEditor, "\uE70F"));
        Label(p, "Тема");
        Options(p, new[] { "Тёмная", "Светлая", "Системная" }, s.theme, i => Act("theme", i));
        Label(p, "Акцентный цвет");
        var row = Row();
        row.Margin = new Thickness(8, 0, 8, 0);
        foreach (var item in Accents)
        {
            var color = item;
            var dot = new System.Windows.Shapes.Ellipse { Width = 22, Height = 22, Fill = B(color) };
            var b = Btn(dot, () => Act("accent", 0, color), color, 40, 40, color == s.accent);
            b.Padding = M(0);
            row.Children.Add(b);
        }
        bool own = !Accents.Contains(s.accent);
        var custom = ColorButton("Свой цвет", own ? s.accent : "", s.accent, hex => Act("accent", 0, hex), null);
        if (own)
            Highlight(custom, true);
        row.Children.Add(custom);
        p.Children.Add(row);
        Studio(p);
        Label(p, "Язык");
        var languages = new[] { "ru", "en", "de" };
        Options(p, new[] { "Русский", "English", "Deutsch" }, Array.IndexOf(languages, locale),
                i => Act("lang", 0, languages[i]));
        Label(p, "Плотность интерфейса");
        Options(p, new[] { "Компактная", "Стандартная", "Просторная" }, s.density, i => Act("density", i));
        Label(p, "Боковая панель");
        Options(p, new[] { "Полная", "Значки", "Скрыта", "Авто" }, s.side, i => Act("sidemode", i));
        SwitchRow(p, "Вертикальные вкладки", s.vertical, () => Act("vertical"));
        Label(p, "Обои");
        if (s.preferences.minimal)
            p.Children.Add(Note("Обои выключены переключателем «Отключить обои для экономии памяти» в разделе «Производительность». " +
                                "Выбор обоев включит их снова.", B("#F4A461")));
        string[] files = { "mountain", "night", "gradient", "off" };
        Options(p, new[] { "Горы", "Сумерки", "Градиент", "Без фона" }, Array.IndexOf(files, s.wallpaper),
                i => Act("wall", 0, files[i]));
        p.Children.Add(Way("\uEB9F", "Выбрать изображение…", "",
                           () =>
                           {
                               var dlg = new Microsoft.Win32.OpenFileDialog {
                                   Filter = "PNG, JPEG, GIF, WebP|*.png;*.jpg;*.jpeg;*.gif;*.webp"
                               };
                               if (dlg.ShowDialog(this) == true && !dlg.FileName.StartsWith(@"\\"))
                                   KeepWallpaper(dlg.FileName);
                           }));
        SliderRow(p, "Яркость · %", "brightness", s.brightness, 100);
        SliderRow(p, "Размытие фона · px", "blur", s.blur, 50);
        SliderRow(p, "Непрозрачность панелей · %", "opacity", s.opacity, 100);
    }
    void Performance(StackPanel p)
    {
        Label(p, "Режим");
        Options(p, new[] { "Performance", "Balanced", "Ultra Lite" }, s.mode, i => Act("mode", i));
        Label(p, "Память");
        Choice(p, "Усыплять фоновые вкладки через", new[] { 1, 5, 10, 15, 30, 60, 0 }, s.timers[s.mode],
               n => n == 0 ? L("Никогда") : n < 60 ? n + " " + L("мин") : n / 60 + " " + L("ч"), n => Act("timer", n));
        p.Children.Add(Note("Вкладки со звуком, загрузками, формами, чатами и другими живыми соединениями не " +
                            "усыпляются никогда."));
        if (s.awake.Length > 0)
        {
            Label(p, "Сайты, которые не усыпляются");
            foreach (var site in s.awake)
            {
                var host = site;
                var row = new DockPanel { Margin = new Thickness(11, 3, 5, 3) };
                Put(row, Small("Убрать", () => Act("awake", 0, "https://" + host + "/")), Dock.Right);
                row.Children.Add(T(host, 13));
                p.Children.Add(row);
            }
        }
        Choice(p, "Предел памяти", new[] { 0, 1024, 2048, 4096, 8192 }, s.budget,
               n => n == 0           ? L("Авто")
                    : n % 1024 == 0 ? n / 1024 + " GB"
                                    : n + " MB",
               n => Act("budget", n));        p.Children.Add(Way("\uE9D9", "Диспетчер ресурсов", "", () => Show("resources")));
        SwitchRow(p, "Выгружать давно спящие вкладки", "unload", s.preferences.unload);
        SwitchRow(p, "Рисовать окно видеокартой · после перезапуска", "gpu_window", s.preferences.gpu_window);
        Label(p, "Игры");
        SwitchRow(p, "Gaming Mode", Gaming, () => Act("gaming"));
        EditRow(p, "games", "Игры для автостарта", "Gaming Mode включается сам, пока запущена одна из этих программ. " +
                                                       "Перечислите их через запятую.",
                s.games, "cs2.exe, dota2.exe", "Сохранить", text => Try("games", text));
    }
    void Searching(StackPanel p)
    {
        Label(p, "Поиск");
        var names = new[] { "Google", "Bing", "DuckDuckGo", "Brave", "Яндекс", "Yahoo", "Ecosia" };
        var wrap = new WrapPanel { Margin = new Thickness(9, 0, 9, 4) };
        foreach (var item in names)
        {
            var n = item;
            var b = Small(n, () => Act("engine", 0, n));
            if (n == s.engine)
                Highlight(b, true);
            AutomationProperties.SetItemStatus(b, n == s.engine ? "selected" : "");
            wrap.Children.Add(b);
        }
        p.Children.Add(wrap);
        EditRow(p, "engine", "Своя поисковая система", "Адрес HTTPS, в котором {q} стоит на месте запроса.",
                names.Contains(s.engine) ? "" : s.engine, "https://example.com/search?q={q}", "Сохранить",
                text => Try("engine", text == "" ? "Google" : text));
        SwitchRow(p, "Подсказки при вводе адреса", "suggestions", s.preferences.suggestions);
        if (!s.preferences.suggestions)
            return;
        SwitchRow(p, "Популярные запросы от поисковой системы", "online", s.preferences.online);
        p.Children.Add(Note("Набранный текст отправляется выбранной поисковой системе. Адреса, почта, длинные числа и " +
                            "приватные окна исключены."));
    }
    /// A few ready values. A different one that was set earlier stays in the list.
    void Choice(StackPanel p, string title, int[] values, int now, Func<int, string> text, Action<int> set)
    {
        var all = values.Union(new[] { now }).OrderBy(x => x).ToArray();
        var name = T(title, 13);
        name.Margin = new Thickness(11, 8, 10, 4);
        p.Children.Add(name);
        Options(p, all.Select(text).ToArray(), Array.IndexOf(all, now), i => set(all[i]));
    }    void Privacy(StackPanel p)
    {
        Label(p, "Блокировка рекламы и трекеров");
        Options(p, new[] { "Выкл", "Стандарт", "Строго" }, s.protection, i => Act("protect", i));
        if (s.protection == 2)
            p.Children.Add(Note("Строгий режим добавляет списки Fanboy Annoyances и Peter Lowe: убирает окна о cookies, " +
                                "всплывающие виджеты и больше рекламных серверов. Отдельные сайты могут работать хуже — " +
                                "добавьте их в исключения."));
        SwitchRow(p, "Подписки EasyList · скачать и обновлять", "lists", s.preferences.lists);
        if (s.preferences.lists)
            p.Children.Add(Item("\uE72C", "Обновить подписки", listStatus, async () => await UpdateLists()));
        p.Children.Add(Note(L("Заблокировано в окне") + " · " + blocked + (lastBlock == "" ? "" : "  ·  " + lastBlock)));
        if (s.Active.url != "")
            p.Children.Add(Way("\uE946", "О сайте", "", () => Open("site")));
        EditRow(p, "rule", "Заблокировать домен", "Запросы к нему и его поддоменам не будут выполняться.", "",
                "ads.example.com", "Добавить", text =>
                                               {
                                                   var problem = Try("rule", text);
                                                   if (problem == "")
                                                       RefreshSites();
                                                   return problem;
                                               });        foreach (var item in s.rules)
        {
            var d = item;
            p.Children.Add(Item("\uE733", d, "×", () => Act("rule", 0, d)));
        }
        foreach (var item in s.exceptions)
        {
            var d = item;
            p.Children.Add(Item("\uE73E", d, L("Исключение") + "   ×", () => Act("except", 0, d)));
        }
        SwitchRow(p, "HTTPS-First · после перезапуска", "https_first", s.preferences.https_first);
        p.Children.Add(Note("Ссылки http:// сначала открываются по HTTPS. Если сайт его не поддерживает, " +
                            "движок возвращается к http."));
        p.Children.Add(Way("\uE968", "Зашифрованный DNS Windows", "", () =>
                                                                  {
                                                                      try { Process.Start("ms-settings:network-status"); }
                                                                      catch (Exception) { }
                                                                  }));
        p.Children.Add(Note("WebView2 не даёт браузеру включить DNS по HTTPS только для себя. Windows 11 шифрует DNS " +
                            "для всех программ: Параметры → Сеть → свойства подключения → Шифрование DNS."));
        p.Children.Add(Way("\uE727", "Приватное окно", "", () => Launch("--private")));
        var view = views.Values.FirstOrDefault(v => v.Alive() != null);
        if (view == null)
            return;
        Label(p, "Очистить данные сайтов");
        var web = view.Alive();
        Options(p, new[] { "Кэш", "Cookies", "Всё" }, -1,
                async i =>
                {
                    if (!Yes(i == 0   ? "Удалить кэш этого профиля?"
                             : i == 1 ? "Удалить cookies и данные сайтов? Вход на сайтах сбросится."
                                      : "Удалить cookies, кэш и историю WebView2 этого профиля?"))
                        return;
                    if (i == 2)
                        await web.Profile.ClearBrowsingDataAsync();
                    else
                        await web.Profile.ClearBrowsingDataAsync(i == 0 ? CoreWebView2BrowsingDataKinds.DiskCache |
                                                                              CoreWebView2BrowsingDataKinds.CacheStorage
                                                                        : CoreWebView2BrowsingDataKinds.AllSite);
                    Tell("Готово");
                });
    }
    void BrowsingOptions(StackPanel p)
    {
        var v = s.preferences;
        if (!incog)
            DefaultBrowser(p);
        Searching(p);
        Label(p, "Вкладки");
        SwitchRow(p, "Начинать с новой вкладки", "fresh", v.fresh);
        SwitchRow(p, "Загружать фоновые ссылки при выборе", "lazy", v.lazy);
        SwitchRow(p, "Открывать ссылки рядом с текущей", "adjacent", v.adjacent);
        SwitchRow(p, "Переходить к ссылке по клику колёсиком", "foreground", v.foreground);
        SwitchRow(p, "Листать вкладки колёсиком на панели", "wheel", v.wheel);
        SwitchRow(p, "Оставлять окно после последней вкладки", "keep_last", v.keep_last);
        Label(p, "Навигация");
        SwitchRow(p, "Панель закладок", "bar", v.bar);
        SwitchRow(p, "Кнопка «Домой»", "home_button", v.home_button);
        EditRow(p, "homepage", "Домашняя страница", "Открывается кнопкой «Домой». Пустое поле — главная страница Slendy.",
                v.homepage, "example.com", "Сохранить", text => Try("homepage", text));        SwitchRow(p, "Навигация жестами сенсорной панели", "swipes", v.swipes);
        SwitchRow(p, "Жесты правой кнопкой · после обновления", "gestures", v.gestures);
        Label(p, "Данные и отображение");
        if (!incog)
            SwitchRow(p, "Автозаполнение форм WebView2", "autofill", v.autofill);
        SwitchRow(p, "Спрашивать, куда сохранить файл", "ask_download", v.ask_download);
        SwitchRow(p, "Отключить обои для экономии памяти", "minimal", v.minimal);
    }
}
