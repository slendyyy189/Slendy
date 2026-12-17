// Retained tab strip. Elements live as long as their tab and change only what is different.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Wpf;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

class TabView
{
    public Grid root;
    public Button button;
    public Border icon, mark;
    public TextBlock title;
    public string symbol, name;
    public object picture;
    public double width;
    public bool selected, faded;
}
partial class Shell
{
    Dictionary<int, TabView> strip = new Dictionary<int, TabView>();
    Dictionary<string, Button> chips = new Dictionary<string, Button>();
    StackPanel stripRow;
    Button addTab;
    int shown;
    bool VerticalTabs
    {
        get {
            return s.vertical && s.side == 0;
        }
    }
    void ResetStrip(StackPanel row, bool withAdd)
    {
        strip.Clear();
        chips.Clear();
        stripRow = row;
        shown = 0;
        Register("tabs",row);
        addTab = withAdd && !Detached("newTab") ? TopIcon("\uE710", "Новая вкладка · Ctrl+T", () => New()) : null;
        if (addTab!=null) StylePart("newTab",addTab);
    }
    void RefreshTabs()
    {
        if (full || stripRow == null)
            return;
        bool vertical = VerticalTabs;
        var tabs = s.tabs.Where(t => t.space == s.space).ToArray();
        int visible = tabs.Count(t => !Folded(t));
        int pinned = vertical ? 0 : tabs.Count(t => t.pin && !Folded(t));
        double room = ActualWidth - 410 - pinned * 46 - s.groups.Count * 70;
        double width = vertical ? Math.Max(180, SideWidth - 60)
                                : Math.Max(92, Math.Min(design.tabWidth, room / Math.Max(1, visible - pinned) - 4));
        var order = new List<UIElement>();
        string run = "";
        foreach (var t in tabs)
        {
            if (t.group != run && t.group != "")
                order.Add(Chip(t.group));
            run = t.group;
            if (Folded(t))
                continue;
            TabView view;
            if (!strip.TryGetValue(t.id, out view))
            {
                strip[t.id] = view = CreateTab(t.id, vertical);
                if(shown!=0 && !editing)Rise(view.root,5,170);
            }
            Update(view, t, t.pin && !vertical ? 42 : width, vertical);
            order.Add(view.root);
        }
        foreach (var id in strip.Keys.Where(k => s.Find(k) == null).ToArray())
            strip.Remove(id);
        foreach (var name in chips.Keys.Where(k => !s.groups.ContainsKey(k)).ToArray())
            chips.Remove(name);
        if (addTab != null)
            order.Add(addTab);
        var row = stripRow.Children;
        for (int i = 0; i < order.Count; i++)
        {
            if (i < row.Count && row[i] == order[i])
                continue;
            int old = row.IndexOf(order[i]);
            if (old >= 0)
                row.RemoveAt(old);
            row.Insert(i, order[i]);
        }
        if (row.Count > order.Count)
            row.RemoveRange(order.Count, row.Count - order.Count);
        if (shown != s.current)
        {
            shown = s.current;
            TabView active;
            if (strip.TryGetValue(s.current, out active))
                Later(() => active.root.BringIntoView());
        }
        UpdateBar();
    }
    bool Folded(Tab t)
    {
        Group g;
        return t.id != s.current && t.group != "" && s.groups.TryGetValue(t.group, out g) && g.folded;
    }
    Button Chip(string name)
    {
        Button b;
        var g = s.groups[name];
        if (!chips.TryGetValue(name, out b))
        {
            b = Btn("", () => Act("groupFold", 0, name), name, double.NaN, 24);
            b.Padding = new Thickness(9, 0, 9, 1);
            b.MaxWidth = 130;
            b.FontSize = 12;
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            LazyMenu(b, () => GroupMenu(name));
            b.AllowDrop = true;
            b.Drop += (o, e) =>
            {
                if (e.Data.GetDataPresent(typeof(int)))
                    Act("group", (int)e.Data.GetData(typeof(int)), name);
            };
            chips[name] = b;
        }
        int count = s.tabs.Count(t => t.group == name && t.space == s.space);
        var label = g.folded ? name + " · " + count : name;
        if (!label.Equals(b.Content))
            b.Content = label;
        var tone = g.color + (g.folded ? "+" : "-");
        if (!tone.Equals(b.Tag))
        {
            b.Tag = tone;
            b.BorderBrush = B(g.color);
            b.Background = B("#" + (g.folded ? "90" : "38") + g.color.Substring(1));
            AutomationProperties.SetItemStatus(b, g.folded ? "folded" : "open");
        }
        return b;
    }
    object[] GroupMenu(string name)
    {
        var items = new List<object> { "Свернуть или развернуть", (Action)(() => Act("groupFold", 0, name)),
                                       "Переименовать", (Action)(() =>
                                                                 {
                                                                     var to = Ask("\uE8B7", "Название группы", name);
                                                                     if (String.IsNullOrEmpty(to) || to == name)
                                                                         return;
                                                                     var color = s.groups[name].color;
                                                                     foreach (var t in s.tabs.Where(x => x.group == name)
                                                                                  .ToArray())
                                                                         Change("group", t.id, to);
                                                                     Act("groupColor", 0, to, color);
                                                                 }),
                                       "Разгруппировать", (Action)(() =>
                                                                   {
                                                                       foreach (var t in s.tabs.Where(x => x.group == name)
                                                                                    .ToArray())
                                                                           Change("group", t.id, "");
                                                                       Render();
                                                                   }),
                                       "Закрыть группу", (Action)(() => Act("groupClose", 0, name)), null, null };
        for (int i = 0; i < Accents.Length; i++)
        {
            var color = Accents[i];
            items.Add(new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Fill = B(color) });
            items.Add((Action)(() => Act("groupColor", 0, name, color)));
        }
        return items.ToArray();
    }
    TabView CreateTab(int id, bool vertical)
    {
        var view = new TabView { icon = new Border { Width = 20, Height = 20, VerticalAlignment = V.Center },
                                 title = T("", 13),
                                 mark = new Border { Height = 2, CornerRadius = new CornerRadius(1),
                                                     VerticalAlignment = V.Bottom, Margin = new Thickness(12, 0, 12, 1),
                                                     IsHitTestVisible = false },
                                 root = new Grid() };
        var dock = new DockPanel();
        Put(dock, view.icon);
        view.title.Margin = new Thickness(6, 0, 0, 0);
        dock.Children.Add(view.title);
        var b = Btn(dock, () => SelectTab(id), "", double.NaN, vertical ? 36 : HeaderHeight - 6);
        view.button = b;
        b.HorizontalContentAlignment = H.Stretch;
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        var x = Btn(I("\uE8BB", 10), () => CloseTab(id), "Закрыть", 26, 26);
        x.Padding = M(0);
        x.HorizontalAlignment = H.Right;
        x.Margin = new Thickness(0, 0, 4, 0);
        AutomationProperties.SetAutomationId(x, "CloseTab" + id);
        WindowChrome.SetIsHitTestVisibleInChrome(x, true);
        LazyMenu(b, () => TabMenu(id));
        b.AllowDrop = true;
        Point start = new Point();
        b.PreviewMouseLeftButtonDown += (o, e) => start = e.GetPosition(b);
        b.PreviewMouseMove += (o, e) =>
        {
            if (b.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(b) - start).Length > 9)
            {
                // No target took the tab: it was dropped outside the strip, as in Chrome.
                // A copy of the tab follows the mouse, so the owner sees what is carried.
                var ghost = Carry(b, id);
                GiveFeedbackEventHandler follow = (sender, y) =>
                {
                    y.UseDefaultCursors = false;
                    Mouse.SetCursor(Cursors.Arrow);
                    MoveGhost(ghost);
                    y.Handled = true;
                };
                b.GiveFeedback += follow;
                DragDropEffects result;
                try
                {
                    result = DragDrop.DoDragDrop(b, id, DragDropEffects.Move);
                }
                finally
                {
                    b.GiveFeedback -= follow;
                    ghost.Close();
                }
                if (result == DragDropEffects.None)
                    Detach(id);
            }
        };
        b.Drop += (o, e) =>
        {
            if (!e.Data.GetDataPresent(typeof(int)))
                return;
            int moved = (int)e.Data.GetData(typeof(int));
            var target = s.Find(id);
            if (target == null || s.Find(moved) == null || moved == id)
                return;
            Change("order", moved, id.ToString());
            if (s.Find(moved).group != target.group)
                Change("group", moved, target.group);
            Render();
        };
        view.root.Children.Add(b);
        view.root.Children.Add(x);
        view.root.Children.Add(view.mark);
        view.root.PreviewMouseDown += (o, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                CloseTab(id);
            }
        };
        return view;
    }
    void Update(TabView view, Tab t, double width, bool vertical)
    {
        WebView2 v;
        views.TryGetValue(t.id, out v);
        var core = v == null ? null : v.Alive();
        string symbol = t.mute                                        ? "\uE74F"
                        : core != null && core.IsDocumentPlayingAudio ? "\uE767"
                        : loading.Contains(t.id)                      ? "\uE895"
                        : core != null && core.IsSuspended            ? "\uE708"
                                                                      : "";
        var favicon = TabIcon(t);
        object picture = symbol != "" ? (object)symbol : t.url == "" ? "logo" : (object)favicon ?? "globe";
        if (!picture.Equals(view.picture))
        {
            view.picture = picture;
            view.icon.Child = symbol != ""      ? I(symbol, 14)
                              : t.url == ""     ? Pic("logo.png", 19)
                              : favicon != null ? new Image { Source = favicon, Width = 16, Height = 16 }
                                                : (UIElement)I("\uE774", 15);
        }
        bool compact = t.pin && !vertical;
        var title = t.url == "" && !popups.Contains(t.id) ? L("Новая вкладка") : t.title == "" ? t.url : t.title;
        if (view.title.Text != title)
            view.title.Text = title;
        // The name is the contract of screen readers and of the UI tests.
        var name = t.title + "\n" + t.url;
        if (view.name != name)
        {
            view.name = name;
            view.button.ToolTip = t.url == "" ? L("Новая вкладка") : name;
            AutomationProperties.SetName(view.button, name);
        }
        if (view.width != width)
        {
            view.width = width;
            view.button.Width = width;
            view.button.Padding = compact ? new Thickness(9, 0, 0, 0) : new Thickness(8, 0, 30, 0);
            view.title.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            view.root.Children[1].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }
        bool selected = t.id == s.current;
        if (view.selected != selected)
        {
            view.selected = selected;
            Highlight(view.button, selected);
            if (!selected && Own("tab", "") != "")
                view.button.Background = Paint("tab", "");
            AutomationProperties.SetItemStatus(view.button, selected ? "selected" : "");
        }
        bool faded = t.url != "" && v == null;
        if (view.faded != faded)
        {
            view.faded = faded;
            view.icon.Opacity = view.title.Opacity = faded ? .55 : 1;
        }
        Group g;
        var tone = t.group != "" && s.groups.TryGetValue(t.group, out g) ? g.color
                   : pair.Contains(t.id)                                 ? s.accent
                                                                         : null;
        if (view.symbol != tone)
        {
            view.symbol = tone;
            view.mark.Background = tone == null ? null : B(tone);
        }
    }
    object[] TabMenu(int id)
    {
        var t = s.Find(id);
        if (t == null)
            return new object[0];
        var items = new List<object> {
            "Закрыть", (Action)(() => CloseTab(id)),
            "Дублировать", (Action)(() => Act("duplicate", id)),
            t.pin ? "Открепить" : "Закрепить", (Action)(() => Act("pin", id)),
            t.mute ? "Включить звук" : "Без звука", (Action)(() => Act("mute", id)),
            null, null,
            "Новая группа…", (Action)(() =>
                                      {
                                          var name = Ask("\uE8B7", "Название группы", t.group, "Вкладки с одним названием стоят рядом");
                                          if (name != null)
                                              Act("group", id, name);
                                      })
        };
        foreach (var name in s.groups.Keys.Where(k => k != t.group))
        {
            var target = name;
            items.Add(L("В группу") + " · " + target);
            items.Add((Action)(() => Act("group", id, target)));
        }
        if (t.group != "")
        {
            items.Add("Убрать из группы");
            items.Add((Action)(() => Act("group", id, "")));
        }
        items.Add(null);
        items.Add(null);
        if (t.url != "")
        {
            if (id != s.current && Shows(s.Active))
            {
                items.Add("Показать рядом с текущей");
                items.Add((Action)(() => Split(id)));
            }
            items.Add("Открыть в новом окне");
            items.Add((Action)(() =>
                               {
                                   NewWindow(t.url);
                                   CloseTab(id);
                               }));
            items.Add(t.keep ? "Разрешить сон вкладки" : "Не усыплять и не выгружать");
            items.Add((Action)(() => Act("keep", id)));
            if (!s.preferences.unload)
            {
                items.Add(t.discard ? "Отключить автовыгрузку" : "Разрешить автовыгрузку");
                items.Add((Action)(() =>
                                   {
                                       if (t.discard || Yes("Разрешить выгрузку этой вкладки после сна? Данные форм " +
                                                            "и позиция страницы могут пропасть."))
                                           Act("discard", id);
                                   }));
            }
        }
        items.Add("Закрыть остальные");
        items.Add((Action)(() => Act("others", id)));
        items.Add("Закрыть справа");
        items.Add((Action)(() => Act("right", id)));
        if (s.closed > 0)
        {
            items.Add("Вернуть закрытую");
            items.Add((Action)(() => Act("restore")));
        }
        items.Add(null);
        items.Add(null);
        for (int i = 0; i < s.spaces.Length; i++)
        {
            int j = i;
            if (j == t.space)
                continue;
            items.Add("→ " + L(s.spaces[j]));
            items.Add((Action)(() => Act("move", id, j.ToString())));
        }
        return items.ToArray();
    }
    /// A tab dropped over another window of this profile moves there. Dropped elsewhere outside the
    /// strip it opens in a new window at the mouse. The page loads again at its address and scroll
    /// position: WebView2 cannot hand a live page to another window.
    void Detach(int id)
    {
        var t = s.Find(id);
        if (t == null || t.url == "" || incog)
            return;
        var mouse = System.Windows.Forms.Control.MousePosition;
        var screen = new Point(mouse.X, mouse.Y);
        foreach (var other in Application.Current.Windows.OfType<Shell>())
        {
            if (other == this || other.incog || other.profile != profile || !other.IsVisible ||
                other.WindowState == WindowState.Minimized)
                continue;
            var there = other.PointFromScreen(screen);
            if (there.X < 0 || there.Y < 0 || there.X > other.ActualWidth || there.Y > other.ActualHeight)
                continue;
            other.Arrive(new[] { t.url }, true);
            CloseTab(id);
            return;
        }
        var here = PointFromScreen(screen);
        bool inside = here.X >= 0 && here.Y >= 0 && here.X <= ActualWidth && here.Y <= ActualHeight;
        if (inside && (here.Y < (HeaderHeight + 30) * Ui ||
                       sideHost.IsVisible && sideHost.InputHitTest(sideHost.PointFromScreen(screen)) != null))
            return;
        if (s.tabs.Count(x => x.space == s.space) < 2)
            return;
        var w = new Shell(profile, false, root, ++nextWindow);
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = Left + here.X - 120;
        w.Top = Top + here.Y - 18;
        w.Width = Math.Min(ActualWidth, 1280);
        w.Height = Math.Min(ActualHeight, 860);
        // The new window stays on the monitor where the tab was dropped.
        var area = System.Windows.Forms.Screen.FromPoint(mouse).WorkingArea;
        var near = PointFromScreen(new Point(area.Left, area.Top));
        var far = PointFromScreen(new Point(area.Right, area.Bottom));
        w.Width = Math.Min(w.Width, far.X - near.X);
        w.Height = Math.Min(w.Height, far.Y - near.Y);
        w.Left = Math.Max(Left + near.X, Math.Min(w.Left, Left + far.X - w.Width));
        w.Top = Math.Max(Top + near.Y, Math.Min(w.Top, Top + far.Y - w.Height));
        w.Arrive(new[] { t.url }, false);
        w.Show();
        CloseTab(id);
    }
}