// Building blocks of panels and menus: rows, switches, flyouts beside their buttons, questions.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Web.WebView2.Core;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
partial class Shell
{
    Brush Soft
    {
        get {
            return B(light ? "#0F35306B" : "#12FFFFFF");
        }
    }
    /// One line of a menu: sign, text on the left, shortcut or value on the right.
    Button Item(string glyph, string text, string side, Action click, double height = 38)
    {
        var row = new DockPanel();
        var sign = I(glyph, 15, muted);
        sign.Width = 24;
        sign.Margin = new Thickness(0, 0, 10, 0);
        Put(row, sign);
        if (side != "")
        {
            var more = T("", 12, muted);
            more.Text = side;
            more.MaxWidth = 280;
            more.Margin = new Thickness(16, 0, 4, 0);
            Put(row, more, Dock.Right);
        }
        row.Children.Add(T(text, 13));
        var b = Btn(row, click, "", double.NaN, height);
        b.HorizontalContentAlignment = H.Stretch;
        AutomationProperties.SetName(b, L(text));
        if (click == null)
        {
            b.IsEnabled = false;
            b.Opacity = .4;
        }
        return b;
    }
    /// A row that leads to another place.
    Button Way(string glyph, string text, string side, Action click)
    {
        var b = Item(glyph, text, side, click);
        var arrow = I("\uE76C", 10, muted);
        arrow.Margin = new Thickness(8, 0, 4, 0);
        DockPanel.SetDock(arrow, Dock.Right);
        ((DockPanel)b.Content).Children.Insert(0, arrow);
        return b;
    }
    /// A small button with a visible frame, for actions that stand next to each other.
    Button Small(string text, Action click, string glyph = "")
    {
        object content = text;
        if (glyph != "")
        {
            var row = Row();
            var sign = I(glyph, 13);
            sign.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(sign);
            row.Children.Add(T(text, 13));
            content = row;
        }
        var b = Btn(content, click, "", double.NaN, 34);
        b.Padding = new Thickness(13, 3, 13, 3);
        b.Margin = new Thickness(0, 4, 6, 4);
        b.Background = Soft;
        b.BorderBrush = line;
        AutomationProperties.SetName(b, L(text));
        return b;
    }
    /// A quiet icon at the end of a row.
    Button Mini(string glyph, string tip, Action click, bool selected = false)
    {
        var b = Btn(I(glyph, 13, selected ? accent : muted), click, tip, 32, 32);
        b.Padding = M(0);
        b.Margin = M(1);
        b.VerticalAlignment = V.Center;
        return b;
    }
    static Border Rule(Brush color)
    {
        return new Border { Height = 1, Background = color, Margin = new Thickness(8, 5, 8, 5) };
    }
    /// The first letter of a site, or its icon when the page is open.
    FrameworkElement Badge(string title, string url, ImageSource icon = null)
    {
        UIElement inside;
        if (icon != null)
            inside = new Image { Source = icon, Width = 16, Height = 16 };
        else
        {
            Uri u;
            var name = Uri.TryCreate(url, UriKind.Absolute, out u) && u.Host != "" ? u.Host : title;
            if (name.StartsWith("www."))
                name = name.Substring(4);
            var letter = T("", 13, accent);
            letter.Text = name == "" ? "S" : name.Substring(0, 1).ToUpper();
            letter.FontWeight = FontWeights.SemiBold;
            letter.HorizontalAlignment = H.Center;
            inside = letter;
        }
        return new Border { Width = 32,   Height = 32,
                            Child = inside, CornerRadius = new CornerRadius(9),
                            Background = Soft, Margin = new Thickness(0, 0, 12, 0),
                            VerticalAlignment = V.Center };
    }
    /// Title above, details below.
    FrameworkElement Lines(string first, string second)
    {
        var text = new StackPanel { VerticalAlignment = V.Center };
        var a = T("", 13);
        a.Text = first;
        var b = T("", 12, muted);
        b.Text = second;
        b.Margin = new Thickness(0, 2, 0, 0);
        text.Children.Add(a);
        text.Children.Add(b);
        return text;
    }
    void Empty(StackPanel p, string glyph, string text)
    {
        var box = new StackPanel { Margin = new Thickness(0, 54, 0, 54), HorizontalAlignment = H.Center };
        var sign = I(glyph, 34, muted);
        sign.Opacity = .6;
        box.Children.Add(sign);
        var t = T(text, 14, muted);
        t.Margin = new Thickness(0, 14, 0, 0);
        t.HorizontalAlignment = H.Center;
        box.Children.Add(t);
        p.Children.Add(box);
    }
    TextBlock Note(string text, Brush color = null)
    {
        var t = T(text, 12.5, color ?? muted);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(10, 4, 10, 8);
        return t;
    }
    FrameworkElement Toggle(bool on)
    {
        return new Border {
            Width = 38,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = on ? accent : Soft,
            BorderBrush = on ? accent : muted,
            BorderThickness = M(1),
            VerticalAlignment = V.Center,
            Child = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Margin = new Thickness(3, 0, 3, 0),
                                                        Fill = on ? Brushes.White : muted,
                                                        HorizontalAlignment = on ? H.Right : H.Left }
        };
    }
    void SwitchRow(StackPanel p, string name, bool value, Action click)
    {
        var r = new DockPanel();
        Put(r, Toggle(value), Dock.Right);
        var label = T(name, 13);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(1, 0, 16, 0);
        r.Children.Add(label);
        var b = Btn(r, click, "", double.NaN, double.NaN);
        b.HorizontalContentAlignment = H.Stretch;
        b.MinHeight = 38;
        AutomationProperties.SetName(b, L(name));
        AutomationProperties.SetItemStatus(b, value ? "on" : "off");
        p.Children.Add(b);
    }
    // ---- Flyouts. They float over the page, so a site stays visible below its own menu.
    Popup fly;
    Border flyBox;
    string flyout = "";
    int flyTab;
    string flyPage;
    static readonly string[] Flyouts = { "menu", "profiles", "site" };
    void Flyout(string name)
    {
        if (flyout == name)
            CloseFlyout();
        else
            ShowFlyout(name);
    }
    void ShowFlyout(string name)
    {
        CloseHints();
        if (full)
            SetFull(false);
        CloseFlyout();
        flyout = name;
        flyTab = s.current;
        flyPage = page;
        barText = null;
        UpdateBar();
        DrawFlyout();
    }
    void CloseFlyout(bool back = false)
    {
        if (flyout == "")
            return;
        flyout = "";
        fly.IsOpen = false;
        fly.Child = null;
        flyBox = null;
        if (back)
            FocusPage();
    }
    Button FlyoutButton
    {
        get {
            return flyout == "menu" ? menuButton : flyout == "profiles" ? profileButton
                                               : flyout == "site"       ? connection
                                               : flyout == "logins"     ? keyButton
                                               : flyout == "extensions" ? extensionButton
                                                                        : arrow;
        }
    }
    void DrawFlyout()
    {
        if (flyout == "")
            return;
        if (flyTab != s.current || flyPage != page || full || FlyoutButton == null ||
            flyout == "logins" && offered.Length == 0)
        {
            CloseFlyout();
            return;
        }
        bool again = flyBox != null;
        string focused = again ? FocusKey(flyBox) : null;
        double offset = again ? ((ScrollViewer)flyBox.Child).VerticalOffset : 0;
        var p = new StackPanel { Margin = M(6) };
        KeyboardNavigation.SetDirectionalNavigation(p, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(p, KeyboardNavigationMode.Cycle);
        if (flyout == "menu")
            MenuPage(p);
        else if (flyout == "profiles")
            ProfilesPage(p);
        else if (flyout == "site")
            SitePage(p);
        else if (flyout == "logins")
            LoginsFlyout(p);
        else if (flyout == "extensions")
            ExtensionsFlyout(p);
        else
            DownloadsFlyout(p);
        var view = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                      Focusable = false };
        var box = new Border { Child = view,
                               Width = flyout == "menu" ? 320 : flyout == "profiles" ? 310 : 370,
                               MaxHeight = Math.Max(240, ActualHeight - 110),
                               CornerRadius = new CornerRadius(14),
                               Background = B(light ? "#FFFCFCFF" : "#FF1C1D28"),
                               BorderBrush = line,
                               BorderThickness = M(1),
                               Focusable = true,
                               FocusVisualStyle = null };
        AutomationProperties.SetName(box, L(Titles.ContainsKey(flyout) ? Titles[flyout] : flyout));
        System.Windows.Documents.TextElement.SetFontFamily(box, FontFamily);
        box.PreviewKeyDown += (o, e) =>
        {
            if (!box.IsKeyboardFocused || e.Key != Key.Down && e.Key != Key.Up && e.Key != Key.Tab)
                return;
            var all = Buttons(box).Where(b => b.IsEnabled).ToArray();
            if (all.Length == 0)
                return;
            e.Handled = true;
            (e.Key == Key.Up ? all.Last() : all[0]).Focus();
        };
        // The shadow lies on a plate of its own, so the text is not drawn through an effect.
        var plate = new Grid();
        plate.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = box.Background,
                                        Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3,
                                                                        Direction = 270, Opacity = .45 } });
        plate.Children.Add(box);
        if (fly == null)
            fly = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Custom };
        // The window is the target: clicks in the menu must not reach the button it belongs to.
        fly.PlacementTarget = rootGrid;
        bool right = flyout != "site";
        fly.CustomPopupPlacementCallback = (popup, target, shift) =>
        {
            var button = FlyoutButton;
            var zoom = target.Width / Math.Max(1, rootGrid.ActualWidth);
            var at = button.TranslatePoint(new Point(right ? button.ActualWidth : 0, button.ActualHeight + 2), rootGrid);
            double x = at.X * zoom + (right ? Shade * zoom - popup.Width : -Shade * zoom);
            return new[] { new CustomPopupPlacement(new Point(x, at.Y * zoom), PopupPrimaryAxis.None) };
        };
        flyBox = box;
        // Padding, not a margin: the placement is computed from the size of the child without its margin.
        fly.Child = new Border { Child = plate, Padding = new Thickness(Shade, 4, Shade, Shade) };
        fly.IsOpen = true;
        if (offset > 0)
            view.ScrollToVerticalOffset(offset);
        if (!again || focused != null || fly.IsKeyboardFocusWithin)
            Later(() =>
                  {
                      if (flyBox == box && !FocusBack(box, focused))
                          box.Focus();
                  });
    }
    const double Shade = 16;
    void InstallFlyouts()
    {
        PreviewMouseDown += (o, e) =>
        {
            if (flyout == "")
                return;
            var at = e.OriginalSource as Visual;
            var button = FlyoutButton;
            // A press on its own button closes it through the click.
            if (at == null || !flyBox.IsAncestorOf(at) && !(button != null && button.IsAncestorOf(at)))
                CloseFlyout();
        };
        Deactivated += (o, e) => Later(() =>
                                       {
                                           if (!IsActive && (flyBox == null || !flyBox.IsKeyboardFocusWithin))
                                               CloseFlyout();
                                       });
        LocationChanged += (o, e) => CloseFlyout();
        SizeChanged += (o, e) => CloseFlyout();
    }
    static string FocusKey(DependencyObject box)
    {
        var focus = Keyboard.FocusedElement as Button;
        if (focus == null || !Buttons(box).Contains(focus))
            return null;
        return AutomationProperties.GetName(focus) + "|" + (focus.Content as string);
    }
    static bool FocusBack(DependencyObject box, string key)
    {
        var same = key == null ? null
                               : Buttons(box).FirstOrDefault(b => AutomationProperties.GetName(b) + "|" +
                                                                      (b.Content as string) == key);
        return same != null && same.Focus();
    }
}
