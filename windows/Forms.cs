// Questions, short forms and settings with a text, in the look of the browser.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
partial class Shell
{
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    /// A card over the dimmed browser window. Without `no` there is one button only.
    bool Dialog(string glyph, string title, string hint, FrameworkElement body, string yes, string no,
                Action shown = null, Action<Window> prepare = null)
    {
        CloseFlyout();
        CloseHints();
        var win = new Window { Owner = this,
                               Title = L(title),
                               WindowStyle = WindowStyle.None,
                               AllowsTransparency = true,
                               Background = Brushes.Transparent,
                               Foreground = fg,
                               FontFamily = FontFamily,
                               UseLayoutRounding = true,
                               ShowInTaskbar = false,
                               ShowActivated = true,
                               ResizeMode = ResizeMode.NoResize,
                               WindowStartupLocation = WindowStartupLocation.Manual };
        var p = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };
        var head = new DockPanel();
        var sign = I(glyph, 17, accent);
        Put(head, new Border { Child = sign, Width = 40, Height = 40, CornerRadius = new CornerRadius(12),
                               Background = Soft, VerticalAlignment = V.Top,
                               Margin = new Thickness(0, 0, 14, 0) });
        var words = new StackPanel { VerticalAlignment = V.Center };
        var label = T(title, 16);
        label.FontWeight = FontWeights.SemiBold;
        label.TextWrapping = TextWrapping.Wrap;
        words.Children.Add(label);
        if (hint != "")
        {
            var more = T(hint, 13, muted);
            more.TextWrapping = TextWrapping.Wrap;
            more.Margin = new Thickness(0, 5, 0, 0);
            words.Children.Add(more);
        }
        head.Children.Add(words);
        p.Children.Add(head);
        if (body != null)
        {
            body.Margin = new Thickness(0, 16, 0, 0);
            p.Children.Add(body);
        }
        var row = Row();
        row.HorizontalAlignment = H.Right;
        row.Margin = new Thickness(0, 20, 0, 0);
        if (no != null)
        {
            var cancel = Small(no, () => win.DialogResult = false);
            cancel.IsCancel = true;
            cancel.MinWidth = 104;
            cancel.Height = 36;
            row.Children.Add(cancel);
        }
        var ok = Small(yes, () => win.DialogResult = true);
        ok.IsDefault = true;
        ok.IsCancel = no == null;
        ok.MinWidth = 104;
        ok.Height = 36;
        ok.Margin = new Thickness(2, 4, 0, 4);
        Highlight(ok, true);
        row.Children.Add(ok);
        p.Children.Add(row);
        var card = new Border { Child = p, CornerRadius = new CornerRadius(18), BorderBrush = line,
                                BorderThickness = M(1), Background = B(light ? "#FFFAF9F6" : "#FF242426"),
                                Width = Math.Min(480, Math.Max(300, ActualWidth - 40)), VerticalAlignment = V.Center,
                                HorizontalAlignment = H.Center };
        var cover = new Grid();
        cover.Children.Add(new Border { Background = B("#8C07070D") });
        cover.Children.Add(card);
        // A press beside a plain question means "no". Typed text is not given up so easily.
        if (body == null)
            cover.MouseLeftButtonDown += (o, e) =>
            {
                if (!card.IsMouseOver)
                    win.DialogResult = no == null;
            };
        win.Content = cover;
        Action place = () =>
        {
            var from = rootGrid.PointToScreen(new Point(0, 0));
            var to = rootGrid.PointToScreen(new Point(rootGrid.ActualWidth, rootGrid.ActualHeight));
            SetWindowPos(new System.Windows.Interop.WindowInteropHelper(win).Handle, IntPtr.Zero, (int)from.X,
                         (int)from.Y, (int)(to.X - from.X), (int)(to.Y - from.Y), 0x14);
        };
        win.SourceInitialized += (o, e) => place();
        win.Loaded += (o, e) =>
        {
            place();
            if (shown != null)
                shown();
            else
                ok.Focus();
        };
        if (prepare != null)
            prepare(win);
        return win.ShowDialog() == true;
    }
    /// Pairs of a caption and a value. Null when the user changed their mind.
    string[] Form(string glyph, string title, string hint, string yes, params string[] pairs)
    {
        var body = new StackPanel();
        var fields = new List<TextBox>();
        for (int i = 0; i < pairs.Length; i += 2)
        {
            var f = Field(pairs[i + 1]);
            AutomationProperties.SetName(f, L(pairs[i] == "" ? title : pairs[i]));
            if (pairs[i] != "")
            {
                var name = T(pairs[i], 12.5, muted);
                name.Margin = new Thickness(2, i == 0 ? 0 : 12, 0, 5);
                body.Children.Add(name);
            }
            body.Children.Add(Frame(f));
            fields.Add(f);
        }
        bool done = Dialog(glyph, title, hint, body, yes, "Отмена", () =>
                                                                    {
                                                                        fields[0].Focus();
                                                                        fields[0].SelectAll();
                                                                    });
        return done ? fields.Select(f => f.Text.Trim()).ToArray() : null;
    }
    string Ask(string glyph, string title, string original = "", string hint = "", string yes = "Сохранить")
    {
        var answer = Form(glyph, title, hint, yes, "", original);
        return answer == null ? null : answer[0];
    }
    string Write(string glyph, string title, string hint, string original)
    {
        var f = Field(original);
        AutomationProperties.SetName(f, L(title));
        f.AcceptsReturn = true;
        f.TextWrapping = TextWrapping.Wrap;
        f.VerticalContentAlignment = V.Top;
        f.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        f.Height = 240;
        bool done = Dialog(glyph, title, hint, Frame(f), "Сохранить", "Отмена", () =>
                                                                                {
                                                                                    f.Focus();
                                                                                    f.CaretIndex = f.Text.Length;
                                                                                });
        return done ? f.Text.Trim() : null;
    }
    bool Yes(string title)
    {
        return Dialog("\uE9CE", title, "", null, "Да", "Нет");
    }
    void Tell(string text)
    {
        if (IsLoaded && IsVisible)
            Dialog("\uE946", text, "", null, "OK", null);
        else
            MessageBox.Show(L(text), "Slendy");
    }
    /// The chord is pressed, not written. Null when nothing was chosen.
    string AskChord(string command)
    {
        string chosen = s.keys[command];
        var plate = new Border { Height = 64, CornerRadius = new CornerRadius(12), Background = Soft, BorderBrush = accent,
                                 BorderThickness = M(1) };
        Action draw = () =>
        {
            var chord = chosen == "" ? (FrameworkElement)T("Нажмите клавиши", 14, muted) : Chord(chosen);
            chord.HorizontalAlignment = H.Center;
            chord.VerticalAlignment = V.Center;
            plate.Child = chord;
        };
        draw();
        bool done = Dialog("\uE765", KeyText(command), "Нажмите новое сочетание клавиш.", plate, "Сохранить", "Отмена", null,
                           win => win.PreviewKeyDown += (o, e) =>
                           {
                               var k = e.Key == Key.System ? e.SystemKey : e.Key;
                               var mods = Keyboard.Modifiers;
                               if (mods == ModifierKeys.None && !(k >= Key.F1 && k <= Key.F12))
                                   return;
                               e.Handled = true;
                               if (k >= Key.LeftShift && k <= Key.RightAlt || k == Key.LWin || k == Key.RWin)
                                   return;
                               var chord = Call("chord", 0, k.ToString(), KeyFlags(mods));
                               if (chord == "")
                                   return;
                               chosen = chord;
                               draw();
                           });
        return done && chosen != s.keys[command] ? chosen : null;
    }
    static string KeyFlags(ModifierKeys mods)
    {
        return (mods.HasFlag(ModifierKeys.Control) ? "c" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "s" : "") +
               (mods.HasFlag(ModifierKeys.Alt) ? "a" : "");
    }
    /// A text field with a visible frame that shows the focus.
    Border Frame(TextBox f, string example = "")
    {
        var area = new Grid();
        if (example != "")
        {
            var ghost = T(example, 14, muted);
            ghost.Opacity = .6;
            ghost.Margin = new Thickness(8, 0, 8, 0);
            ghost.IsHitTestVisible = false;
            ghost.Visibility = f.Text == "" ? Visibility.Visible : Visibility.Hidden;
            f.TextChanged += (o, e) => ghost.Visibility = f.Text == "" ? Visibility.Visible : Visibility.Hidden;
            area.Children.Add(ghost);
        }
        f.FontSize = 14;
        area.Children.Add(f);
        var box = Box(area, 11, Soft);
        box.MinHeight = 38;
        box.Padding = new Thickness(4, 1, 4, 1);
        f.GotKeyboardFocus += (o, e) => box.BorderBrush = accent;
        f.LostKeyboardFocus += (o, e) => box.BorderBrush = line;
        return box;
    }
    // ---- Settings with a text. They stand open on the page, no window covers it.
    Dictionary<string, string> drafts = new Dictionary<string, string>();
    Dictionary<string, TextBox> editors = new Dictionary<string, TextBox>();
    string failure;
    /// Empty when the command was accepted, otherwise what is wrong with the value.
    string Try(string op, string value)
    {
        failure = "";
        Change(op, 0, value);
        var problem = failure;
        failure = null;
        return problem;
    }
    void EditRow(StackPanel p, string key, string title, string hint, string value, string example, string action,
                 Func<string, string> save)
    {
        string draft;
        if (!drafts.TryGetValue(key, out draft))
            draft = value;
        var row = new StackPanel { Margin = new Thickness(11, 6, 10, 10) };
        row.Children.Add(T(title, 13));
        if (hint != "")
        {
            var more = T(hint, 12, muted);
            more.TextWrapping = TextWrapping.Wrap;
            more.Margin = new Thickness(0, 3, 0, 0);
            row.Children.Add(more);
        }
        var f = Field(draft);
        AutomationProperties.SetName(f, L(title));
        editors[key] = f;
        var wrong = T("", 12, B("#F4A461"));
        wrong.TextWrapping = TextWrapping.Wrap;
        wrong.Margin = new Thickness(2, 5, 0, 0);
        wrong.Visibility = Visibility.Collapsed;
        Button go = null;
        Action ready = () =>
        {
            go.IsEnabled = f.Text.Trim() != value;
            go.Opacity = go.IsEnabled ? 1 : .4;
        };
        Action apply = () =>
        {
            var text = f.Text.Trim();
            if (text == value)
                return;
            var problem = save(text);
            if (problem == "")
            {
                drafts.Remove(key);
                Render();
                return;
            }
            wrong.Text = L(problem);
            wrong.Visibility = Visibility.Visible;
            f.Focus();
        };
        go = Small(action, apply);
        go.Height = 38;
        go.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetName(go, L(action) + " · " + L(title));
        var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        Put(line, go, Dock.Right);
        line.Children.Add(Frame(f, example));
        row.Children.Add(line);
        row.Children.Add(wrong);
        ready();
        f.TextChanged += (o, e) =>
        {
            drafts[key] = f.Text;
            wrong.Visibility = Visibility.Collapsed;
            ready();
        };
        f.KeyDown += (o, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            apply();
        };
        p.Children.Add(row);
    }
}