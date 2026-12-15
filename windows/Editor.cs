// The owner shapes the browser: colors picked by eye, places and sizes of the window parts,
// the menu of the home page, the wallpaper gallery and the motion of the interface.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
using Path = System.IO.Path;

class Layout
{
    public int toolbar = 0, sidebar = 0, scale = 100, icons = 100, radius = 14, tile = 86;
    public bool motion = true, clock = true, logo = true, search = true, tiles = true;
    public string[] order = null;
}

partial class Shell
{
    Layout Shape
    {
        get {
            return s.layout ?? new Layout();
        }
    }
    /// Size of the whole interface.
    double Ui
    {
        get {
            return Shape.scale / 100.0;
        }
    }
    /// Motion is off in Ultra Lite and when the owner turns it off in Slendy. Animations run only while
    /// the owner uses the browser, so Gaming Mode does not need to stop them. The Windows setting
    /// "Animation effects" is shown on the Interface page, the switch in Slendy decides.
    bool Motion
    {
        get {
            return Shape.motion && s.mode != 2;
        }
    }
    void Scaled(FrameworkElement e)
    {
        e.LayoutTransform = Math.Abs(Ui - 1) < .001 ? Transform.Identity : new ScaleTransform(Ui, Ui);
    }

    // ---- Motion
    static readonly IEasingFunction Smooth = new CubicEase { EasingMode = EasingMode.EaseOut };
    /// Fades an element in and lifts it a little.
    void Rise(UIElement e, double from = 14, int ms = 230, int delay = 0)
    {
        if (!Motion)
            return;
        var move = new TranslateTransform(0, from);
        e.RenderTransform = move;
        e.Opacity = 0;
        var begin = TimeSpan.FromMilliseconds(delay);
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { BeginTime = begin, EasingFunction = Smooth };
        var lift = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(ms)) { BeginTime = begin, EasingFunction = Smooth };
        fade.Completed += (o, a) =>
        {
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = 1;
        };
        e.BeginAnimation(UIElement.OpacityProperty, fade);
        move.BeginAnimation(TranslateTransform.YProperty, lift);
    }
    /// Grows an element from a slightly smaller size, for menus and windows that open.
    void Pop(FrameworkElement e, int ms = 170)
    {
        if (!Motion)
            return;
        var grow = new ScaleTransform(.94, .94);
        e.RenderTransformOrigin = new Point(.5, 0);
        e.RenderTransform = grow;
        var time = TimeSpan.FromMilliseconds(ms);
        grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = Smooth });
        grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.94, 1, time) { EasingFunction = Smooth });
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time));
    }
    /// A button that grows a little under the mouse.
    void Lively(FrameworkElement e, double grow = 1.06)
    {
        var size = new ScaleTransform(1, 1);
        e.RenderTransformOrigin = new Point(.5, .5);
        e.RenderTransform = size;
        Action<double> to = n =>
        {
            if (!Motion)
                return;
            var a = new DoubleAnimation(n, TimeSpan.FromMilliseconds(150)) { EasingFunction = Smooth };
            size.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            size.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        };
        e.MouseEnter += (o, a) => to(grow);
        e.MouseLeave += (o, a) => to(1);
    }

    // ---- Colors picked by eye
    static void ToHsv(Color c, out double h, out double sat, out double val)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        if (h < 0)
            h += 360;
        sat = max == 0 ? 0 : d / max;
        val = max;
    }
    static Color FromHsv(double h, double sat, double val)
    {
        double c = val * sat, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = val - c;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
    static string Hex(Color c)
    {
        return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }
    static readonly string[] Swatches = { "#9278E8", "#5B8CFF", "#2EC4B6", "#3DDC97", "#B6F23A", "#FFC145",
                                          "#FF8A3D", "#FF4D5E", "#E84AA6", "#FFFFFF", "#8A8FA3", "#000000" };
    Popup picker;
    /// A palette under the mouse: saturation and brightness in the square, the hue in the strip below.
    /// Every finished movement is applied at once, so the owner sees the browser change.
    void PickColor(FrameworkElement near, string title, string start, Action<string> apply, Action reset)
    {
        if (picker != null)
            picker.IsOpen = false;
        Color now;
        try { now = (Color)ColorConverter.ConvertFromString(start); }
        catch (Exception) { now = ((SolidColorBrush)accent).Color; }
        double h, sat, val;
        ToHsv(now, out h, out sat, out val);
        const double W = 248, Hh = 150;
        var body = new StackPanel { Margin = M(14) };
        var head = T(title, 14);
        head.FontWeight = FontWeights.SemiBold;
        head.Margin = new Thickness(2, 0, 0, 10);
        body.Children.Add(head);
        var hueFill = new SolidColorBrush(FromHsv(h, 1, 1));
        var square = new Grid { Width = W, Height = Hh, ClipToBounds = true, Cursor = Cursors.Cross };
        square.Children.Add(new Border { Background = hueFill, CornerRadius = new CornerRadius(8) });
        square.Children.Add(new Border { CornerRadius = new CornerRadius(8),
                                         Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        square.Children.Add(new Border { CornerRadius = new CornerRadius(8),
                                         Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        var dot = new Ellipse { Width = 16, Height = 16, Stroke = Brushes.White, StrokeThickness = 2.5,
                                IsHitTestVisible = false, HorizontalAlignment = H.Left, VerticalAlignment = V.Top };
        square.Children.Add(dot);
        body.Children.Add(square);
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++)
            rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6.0));
        var strip = new Grid { Width = W, Height = 16, Margin = new Thickness(0, 12, 0, 0), Cursor = Cursors.Hand };
        strip.Children.Add(new Border { Background = rainbow, CornerRadius = new CornerRadius(8) });
        var knob = new Border { Width = 10, Height = 20, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.White,
                                BorderThickness = M(2.5), HorizontalAlignment = H.Left, Margin = new Thickness(0, -2, 0, -2),
                                IsHitTestVisible = false };
        strip.Children.Add(knob);
        body.Children.Add(strip);
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var preview = new Ellipse { Width = 30, Height = 30, Stroke = line, StrokeThickness = 1 };
        Put(bottom, preview);
        var code = T("", 12.5, muted);
        code.Margin = new Thickness(10, 0, 0, 0);
        Put(bottom, code);
        body.Children.Add(bottom);
        var presets = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), Width = W };
        body.Children.Add(presets);
        Action draw = () =>
        {
            var c = FromHsv(h, sat, val);
            hueFill.Color = FromHsv(h, 1, 1);
            dot.Margin = new Thickness(sat * W - 8, (1 - val) * Hh - 8, 0, 0);
            dot.Fill = new SolidColorBrush(c);
            knob.Margin = new Thickness(h / 360 * (W - 10), -2, 0, -2);
            preview.Fill = new SolidColorBrush(c);
            code.Text = Hex(c);
        };
        Action commit = () => apply(Hex(FromHsv(h, sat, val)));
        Action<FrameworkElement, Action<Point>> drag = (el, at) =>
        {
            el.MouseLeftButtonDown += (o, e) =>
            {
                el.CaptureMouse();
                at(e.GetPosition(el));
                draw();
                e.Handled = true;
            };
            el.MouseMove += (o, e) =>
            {
                if (!el.IsMouseCaptured)
                    return;
                at(e.GetPosition(el));
                draw();
            };
            el.MouseLeftButtonUp += (o, e) =>
            {
                if (!el.IsMouseCaptured)
                    return;
                el.ReleaseMouseCapture();
                commit();
            };
        };
        drag(square, pt =>
                     {
                         sat = Math.Max(0, Math.Min(1, pt.X / W));
                         val = Math.Max(0, Math.Min(1, 1 - pt.Y / Hh));
                     });
        drag(strip, pt => h = Math.Max(0, Math.Min(359.9, pt.X / W * 360)));
        foreach (var item in Swatches)
        {
            var hex = item;
            var swatch = new Ellipse { Width = 18, Height = 18, Fill = B(hex), Stroke = line, StrokeThickness = 1 };
            var b = Btn(swatch, () =>
                                {
                                    ToHsv((Color)ColorConverter.ConvertFromString(hex), out h, out sat, out val);
                                    draw();
                                    commit();
                                }, hex, 30, 30);
            b.Padding = M(0);
            b.Margin = M(0.5);
            presets.Children.Add(b);
        }
        var actions = Row();
        actions.Margin = new Thickness(0, 10, 0, 0);
        if (reset != null)
            actions.Children.Add(Small("Как в теме", () =>
                                                     {
                                                         picker.IsOpen = false;
                                                         reset();
                                                     }, ""));
        actions.Children.Add(Small("Готово", () => picker.IsOpen = false, ""));
        body.Children.Add(actions);
        draw();
        var card = Box(body, 16, Paint("surface", light ? "#FFFCFCFF" : "#FF1C1D28"));
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = .45 };
        card.Margin = M(12);
        Scaled(card);
        var corner = near.PointToScreen(new Point(0, near.ActualHeight));
        var source = PresentationSource.FromVisual(this);
        if (source != null && source.CompositionTarget != null)
            corner = source.CompositionTarget.TransformFromDevice.Transform(corner);
        picker = new Popup { Child = card, AllowsTransparency = true, StaysOpen = false,
                             Placement = PlacementMode.AbsolutePoint, HorizontalOffset = corner.X - 12,
                             VerticalOffset = corner.Y - 6, PopupAnimation = Motion ? PopupAnimation.Fade : PopupAnimation.None };
        picker.IsOpen = true;
        Pop(card);
    }
    /// A round sample of a color that opens the palette.
    Button ColorButton(string title, string value, string fallback, Action<string> apply, Action reset)
    {
        var shown = value != "" ? value : fallback;
        var inner = new Grid { Width = 26, Height = 26 };
        inner.Children.Add(new Ellipse { Fill = B(shown), Stroke = line, StrokeThickness = 1 });
        if (value == "")
            inner.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = muted, Opacity = .6 });
        Button b = null;
        b = Btn(inner, () => PickColor(b, L(title), shown, apply, reset), title, 40, 38);
        b.Padding = M(0);
        Lively(b, 1.12);
        return b;
    }

    // ---- The menu of the home page
    UIElement MenuLine(string glyph, string text, bool check = false)
    {
        var row = new DockPanel { MinWidth = 236 };
        var sign = I(glyph, 14, check ? accent : muted);
        sign.Width = 22;
        sign.Margin = new Thickness(0, 0, 10, 0);
        Put(row, sign);
        if (check)
        {
            var mark = I("", 12, accent);
            mark.Margin = new Thickness(14, 0, 0, 0);
            Put(row, mark, Dock.Right);
        }
        row.Children.Add(T(text, 13));
        return row;
    }
    bool homeMenuReady;
    void HomeMenuReady()
    {
        if (homeMenuReady)
            return;
        homeMenuReady = true;
        homeBase.Background = Brushes.Transparent;
        homeBase.ContextMenu = Placeholder;
        homeBase.ContextMenuOpening += (o, e) =>
        {
            e.Handled = true;
            for (var d = e.OriginalSource as DependencyObject; d != null && d != homeBase; d = VisualTreeHelper.GetParent(d))
                if (d is TextBox || d is Button)
                    return;
            DropMenu(homeBase, HomeMenu(), false);
        };
    }
    object[] HomeMenu()
    {
        var l = Shape;
        return new object[] {
            MenuLine("", "Изменить обои…"), (Action)(() => Show("wallpapers")),
            MenuLine("", "Выбрать своё изображение…"), (Action)ChooseWallpaper,
            MenuLine("", "Следующие обои"), (Action)NextWallpaper,
            null, null,
            MenuLine("", "Добавить на экспресс-панель"), (Action)(() => EditTile(s.tiles.Length)),
            MenuLine("", "Часы и дата", l.clock), (Action)(() => Act("layout", 0, "clock")),
            MenuLine("", "Логотип и девиз", l.logo), (Action)(() => Act("layout", 0, "logo")),
            MenuLine("", "Строка поиска", l.search), (Action)(() => Act("layout", 0, "search")),
            MenuLine("", "Экспресс-панель", l.tiles), (Action)(() => Act("layout", 0, "tiles")),
            null, null,
            MenuLine("", "Редактор интерфейса"), (Action)StartEditor,
            MenuLine("", "Оформление · Slendy Studio"), (Action)(() => { category = 0; Show("settings"); }),
            null, null,
            MenuLine("", "История"), (Action)(() => Show("history")),
            MenuLine("", "Закладки"), (Action)(() => Show("favorites")),
            MenuLine("", "Загрузки"), (Action)(() => Show("downloads")),
            MenuLine("", "Расширения"), (Action)(() => Show("extensions")),
            MenuLine("", "Настройки"), (Action)(() => { category = 0; Show("settings"); }),
        };
    }
    void ChooseWallpaper()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "PNG, JPEG, GIF, WebP|*.png;*.jpg;*.jpeg;*.gif;*.webp" };
        if (dlg.ShowDialog(this) == true && !dlg.FileName.StartsWith(@"\\"))
            KeepWallpaper(dlg.FileName);
    }

    // ---- The wallpaper gallery. Pictures drawn by the browser itself: nothing is downloaded.
    static readonly string[][] Gallery = {
        new[] { "mountain", "Горы" }, new[] { "night", "Сумерки" }, new[] { "gallery:aurora", "Северное сияние" },
        new[] { "gallery:sunset", "Закат" }, new[] { "gallery:ocean", "Океан" }, new[] { "gallery:forest", "Лес" },
        new[] { "gallery:neon", "Неон" }, new[] { "gallery:ember", "Угли" }, new[] { "gallery:mint", "Мята" },
        new[] { "gallery:mono", "Графит" }, new[] { "gradient", "Цвет акцента" }, new[] { "off", "Без фона" } };
    static Brush Glow(Color c, double x, double y, double r)
    {
        var g = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { Center = new Point(x, y),
                                                                              GradientOrigin = new Point(x, y),
                                                                              RadiusX = r, RadiusY = r * 1.3 };
        g.Freeze();
        return g;
    }
    static Brush GalleryBrush(string name)
    {
        Color a, b, c, d;
        switch (name)
        {
        case "gallery:aurora": a = Color.FromRgb(6, 14, 30); b = Color.FromRgb(31, 214, 160); c = Color.FromRgb(120, 70, 230); d = Color.FromRgb(20, 120, 200); break;
        case "gallery:sunset": a = Color.FromRgb(30, 10, 34); b = Color.FromRgb(255, 120, 60); c = Color.FromRgb(230, 60, 120); d = Color.FromRgb(255, 190, 90); break;
        case "gallery:ocean": a = Color.FromRgb(3, 16, 32); b = Color.FromRgb(20, 140, 200); c = Color.FromRgb(30, 210, 200); d = Color.FromRgb(10, 60, 140); break;
        case "gallery:forest": a = Color.FromRgb(6, 20, 14); b = Color.FromRgb(40, 140, 80); c = Color.FromRgb(150, 200, 80); d = Color.FromRgb(20, 90, 70); break;
        case "gallery:neon": a = Color.FromRgb(12, 6, 28); b = Color.FromRgb(255, 40, 170); c = Color.FromRgb(60, 90, 255); d = Color.FromRgb(140, 40, 255); break;
        case "gallery:ember": a = Color.FromRgb(20, 6, 6); b = Color.FromRgb(220, 50, 30); c = Color.FromRgb(255, 150, 40); d = Color.FromRgb(120, 20, 30); break;
        case "gallery:mint": a = Color.FromRgb(8, 24, 26); b = Color.FromRgb(90, 230, 190); c = Color.FromRgb(160, 255, 220); d = Color.FromRgb(40, 140, 150); break;
        default: a = Color.FromRgb(16, 16, 20); b = Color.FromRgb(90, 92, 110); c = Color.FromRgb(50, 52, 64); d = Color.FromRgb(140, 142, 160); break;
        }
        var group = new DrawingGroup();
        var all = new RectangleGeometry(new Rect(0, 0, 1, 1));
        group.Children.Add(new GeometryDrawing(new LinearGradientBrush(a, Color.FromRgb((byte)(a.R / 2 + d.R / 5), (byte)(a.G / 2 + d.G / 5), (byte)(a.B / 2 + d.B / 5)), 60), null, all));
        group.Children.Add(new GeometryDrawing(Glow(Color.FromArgb(170, b.R, b.G, b.B), .18, .25, .55), null, all));
        group.Children.Add(new GeometryDrawing(Glow(Color.FromArgb(150, c.R, c.G, c.B), .85, .3, .5), null, all));
        group.Children.Add(new GeometryDrawing(Glow(Color.FromArgb(120, d.R, d.G, d.B), .55, .95, .6), null, all));
        group.Children.Add(new GeometryDrawing(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(110, 0, 0, 0), 90), null, all));
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }
    void NextWallpaper()
    {
        int at = Array.FindIndex(Gallery, g => g[0] == s.wallpaper);
        var next = Gallery[(at + 1) % (Gallery.Length - 1)][0];
        Act("wall", 0, next);
    }
    void WallpapersPage(StackPanel p)
    {
        if (s.preferences.minimal)
        {
            p.Children.Add(Note("Обои сейчас выключены переключателем «Отключить обои для экономии памяти». " +
                                "Выбор картинки ниже включит их снова.", B("#F4A461")));
        }
        if (s.mode == 2 && Path.GetExtension(s.wallpaper ?? "").Equals(".gif", StringComparison.OrdinalIgnoreCase))
            p.Children.Add(Note("В режиме Ultra Lite GIF-обои стоят на первом кадре, чтобы не тратить процессор.", B("#F4A461")));
        Label(p, "Галерея");
        var wrap = new WrapPanel { Margin = new Thickness(6, 0, 6, 0) };
        int n = 0;
        foreach (var item in Gallery)
        {
            var g = item;
            var face = new Grid { Width = 150, Height = 92 };
            var picture = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true };
            if (g[0] == "mountain" || g[0] == "night")
            {
                var file = Path.Combine(assets, g[0] + ".png");
                try { picture.Background = new ImageBrush(Decode(file, 320)) { Stretch = Stretch.UniformToFill }; }
                catch (Exception) { picture.Background = panel; }
            }
            else if (g[0] == "gradient")
                picture.Background = new LinearGradientBrush(((SolidColorBrush)accent).Color, Colors.Black, 60);
            else if (g[0] == "off")
                picture.Background = panel;
            else
                picture.Background = GalleryBrush(g[0]);
            face.Children.Add(picture);
            var caption = new Border { VerticalAlignment = V.Bottom, CornerRadius = new CornerRadius(0, 0, 12, 12),
                                       Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                                       Padding = new Thickness(9, 4, 9, 5) };
            caption.Child = T(g[1], 12, Brushes.White);
            face.Children.Add(caption);
            bool chosen = s.wallpaper == g[0] && !s.preferences.minimal;
            var b = Btn(face, () => Act("wall", 0, g[0]), "Обои · " + g[1], 162, 104, chosen);
            b.Padding = M(4);
            b.Margin = M(4);
            AutomationProperties.SetItemStatus(b, chosen ? "selected" : "");
            Rise(b, 10, 260, 25 * n++);
            Lively(b, 1.04);
            wrap.Children.Add(b);
        }
        p.Children.Add(wrap);
        var own = Row();
        own.Margin = new Thickness(8, 8, 8, 0);
        own.Children.Add(Small("Своё изображение или GIF…", ChooseWallpaper, ""));
        p.Children.Add(own);
        if (Path.IsPathRooted(s.wallpaper ?? ""))
            p.Children.Add(Note(L("Сейчас: своё изображение") + " · " + Path.GetExtension(s.wallpaper).TrimStart('.').ToUpperInvariant()));
        Label(p, "Вид");
        SliderRow(p, "Яркость · %", "brightness", s.brightness, 100);
        SliderRow(p, "Размытие", "blur", s.blur, 60);
        SliderRow(p, "Прозрачность панелей · %", "opacity", s.opacity, 100);
    }

    // ---- The interface page of the settings
    void LayoutSlider(StackPanel p, string label, string key, int value, int min, int max)
    {
        var row = new DockPanel { Margin = new Thickness(10, 4, 9, 4) };
        var name = T(label, 13);
        name.Width = 210;
        Put(row, name);
        var v = T(value.ToString(), 13, muted);
        v.TextAlignment = TextAlignment.Right;
        v.Width = 40;
        Put(row, v, Dock.Right);
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Foreground = accent, Margin = M(5),
                                  IsSnapToTickEnabled = true, TickFrequency = key == "radius" ? 1 : 5,
                                  IsMoveToPointEnabled = true };
        AutomationProperties.SetName(slider, L(label));
        slider.ValueChanged += (o, e) => v.Text = ((int)slider.Value).ToString();
        Action apply = () =>
        {
            Act("layout", (int)slider.Value, key);
            if (editing)
                AfterLayout(PlaceEditor);
        };
        slider.PreviewMouseLeftButtonUp += (o, e) => Later(apply);
        slider.KeyUp += (o, e) =>
        {
            if (e.Key == Key.Left || e.Key == Key.Right)
                apply();
        };
        row.Children.Add(slider);
        p.Children.Add(row);
    }
    void LayoutPage(StackPanel p)
    {
        var l = Shape;
        var open = Small("Открыть редактор интерфейса", StartEditor, "");
        open.Background = new LinearGradientBrush(((SolidColorBrush)accent).Color, Color.FromArgb(0, 0, 0, 0), 0) { Opacity = .55 };
        p.Children.Add(open);
        p.Children.Add(Note("В редакторе части окна перетаскиваются мышью: адресная строка — вверх или вниз, " +
                            "боковая панель — влево или вправо."));
        Label(p, "Расположение");
        Options(p, new[] { "Адресная строка сверху", "Адресная строка снизу" }, l.toolbar, i => Act("layout", i, "toolbar"));
        Options(p, new[] { "Панель слева", "Панель справа" }, l.sidebar, i => Act("layout", i, "sidebar"));
        Options(p, new[] { "Полная", "Значки", "Скрыта", "Авто" }, s.side, i => Act("sidemode", i));
        Label(p, "Размеры");
        LayoutSlider(p, "Масштаб интерфейса · %", "scale", l.scale, 75, 150);
        LayoutSlider(p, "Размер значков · %", "icons", l.icons, 70, 160);
        LayoutSlider(p, "Скругление углов", "radius", l.radius, 0, 24);
        LayoutSlider(p, "Размер плиток", "tile", l.tile, 60, 140);
        Options(p, new[] { "Компактная", "Стандартная", "Просторная" }, s.density, i => Act("density", i));
        Label(p, "Главная страница");
        SwitchRow(p, "Часы и дата", l.clock, () => Act("layout", 0, "clock"));
        SwitchRow(p, "Логотип и девиз", l.logo, () => Act("layout", 0, "logo"));
        SwitchRow(p, "Строка поиска", l.search, () => Act("layout", 0, "search"));
        SwitchRow(p, "Экспресс-панель", l.tiles, () => Act("layout", 0, "tiles"));
        Label(p, "Движение");
        SwitchRow(p, "Анимации интерфейса", l.motion, () => Act("layout", 0, "motion"));
        p.Children.Add(Note("В Ultra Lite анимации не работают."));
        if (!SystemParameters.ClientAreaAnimation)
            p.Children.Add(Note("В Windows выключены эффекты анимации. Slendy слушается своего переключателя выше."));
        var reset = Row();
        reset.Margin = new Thickness(8, 10, 8, 0);
        reset.Children.Add(Small("Вернуть расположение по умолчанию", () =>
                                                                       {
                                                                           if (Yes("Вернуть расположение, размеры и порядок разделов по умолчанию?"))
                                                                               Act("layout", 0, "reset");
                                                                       }, ""));
        p.Children.Add(reset);
    }

    // ---- The interface editor: the parts of the window are dragged where they belong.
    bool editing, editorHooked;
    Grid editor;
    Border editorCard;
    void StartEditor()
    {
        editing = true;
        if (!editorHooked)
        {
            editorHooked = true;
            SizeChanged += (o, e) =>
            {
                if (editing)
                    AfterLayout(PlaceEditor);
            };
        }
        if (picker != null)
            picker.IsOpen = false;
        Show("");
        Render();
        AfterLayout(PlaceEditor);
    }
    /// Runs once the window has measured the parts again, so the frames match their new places.
    void AfterLayout(Action fn)
    {
        Dispatcher.BeginInvoke(fn, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }
    void StopEditor()
    {
        editing = false;
        if (editor != null)
            rootGrid.Children.Remove(editor);
        editor = null;
        editorCard = null;
        Render();
    }
    Rect Where(FrameworkElement e)
    {
        if (e == null || !e.IsVisible || e.ActualWidth == 0)
            return Rect.Empty;
        return e.TransformToAncestor(rootGrid).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
    }
    /// Drawn again after every change, because the parts moved.
    void PlaceEditor()
    {
        if (!editing)
            return;
        if (editor != null)
            rootGrid.Children.Remove(editor);
        editor = new Grid { Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) };
        Grid.SetRowSpan(editor, 99);
        Grid.SetColumnSpan(editor, 99);
        System.Windows.Controls.Panel.SetZIndex(editor, 50);
        var canvas = new Canvas();
        editor.Children.Add(canvas);
        Zone(canvas, Where(toolbarHost), "Адресная строка", "перетащите вверх или вниз", true);
        if (s.side != 2)
            Zone(canvas, Where(sideHost), "Боковая панель", "перетащите влево или вправо", false);
        editorCard = EditorCard();
        editor.Children.Add(editorCard);
        rootGrid.Children.Add(editor);
        Rise(editorCard, 24, 280);
    }
    Border EditorCard()
    {
        var l = Shape;
        var p = new StackPanel { Margin = new Thickness(18, 14, 18, 16), Width = 380 };
        var head = new DockPanel();
        Put(head, Mini("", "Закрыть редактор", StopEditor), Dock.Right);
        var title = T("Редактор интерфейса", 17);
        title.FontWeight = FontWeights.SemiBold;
        head.Children.Add(title);
        p.Children.Add(head);
        p.Children.Add(Note("Возьмите подсвеченную часть окна мышью и отпустите там, где она должна стоять."));
        LayoutSlider(p, "Масштаб · %", "scale", l.scale, 75, 150);
        LayoutSlider(p, "Значки · %", "icons", l.icons, 70, 160);
        LayoutSlider(p, "Скругление", "radius", l.radius, 0, 24);
        LayoutSlider(p, "Плитки", "tile", l.tile, 60, 140);
        var toggles = new WrapPanel { Margin = new Thickness(6, 6, 0, 0) };
        Action<string, string, bool> chip = (key, text, on) =>
        {
            var b = Small(text, () =>
                                {
                                    Act("layout", 0, key);
                                    AfterLayout(PlaceEditor);
                                }, on ? "" : "");
            if (on)
                b.BorderBrush = accent;
            toggles.Children.Add(b);
        };
        chip("clock", "Часы", l.clock);
        chip("logo", "Логотип", l.logo);
        chip("search", "Поиск", l.search);
        chip("tiles", "Плитки", l.tiles);
        chip("motion", "Анимации", l.motion);
        p.Children.Add(toggles);
        var end = Row();
        end.Margin = new Thickness(6, 10, 0, 0);
        end.Children.Add(Small("По умолчанию", () =>
                                               {
                                                   Act("layout", 0, "reset");
                                                   AfterLayout(PlaceEditor);
                                               }, ""));
        var done = Small("Готово", StopEditor, "");
        done.Background = accent;
        end.Children.Add(done);
        p.Children.Add(end);
        var card = Box(p, 18, Paint("surface", light ? "#FFFCFCFF" : "#FF1C1D28"));
        card.HorizontalAlignment = H.Center;
        card.VerticalAlignment = Shape.toolbar == 1 ? V.Top : V.Bottom;
        card.Margin = new Thickness(0, 80, 0, 80);
        card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = .5 };
        Scaled(card);
        return card;
    }
    /// A part of the window that can be taken. While it is carried, the places where it can stand light up.
    void Zone(Canvas canvas, Rect box, string name, string hint, bool vertical)
    {
        if (box.IsEmpty)
            return;
        var frameBox = new Border { Width = box.Width, Height = box.Height, CornerRadius = new CornerRadius(10),
                                    BorderBrush = accent, BorderThickness = M(2), Cursor = Cursors.SizeAll,
                                    Background = new SolidColorBrush(Color.FromArgb(40, 140, 120, 230)) };
        var chipText = new Border { CornerRadius = new CornerRadius(8), Background = accent, Padding = new Thickness(10, 4, 10, 5),
                                    HorizontalAlignment = H.Center, VerticalAlignment = V.Center };
        var lines = new StackPanel();
        var t1 = T(name, 12.5, Brushes.White);
        t1.FontWeight = FontWeights.SemiBold;
        lines.Children.Add(t1);
        if (box.Width > 150)
            lines.Children.Add(T(hint, 11.5, Brushes.White));
        chipText.Child = lines;
        if (!vertical && box.Width < 150)
            chipText.LayoutTransform = new RotateTransform(-90);
        frameBox.Child = chipText;
        AutomationProperties.SetName(frameBox, L(name));
        Canvas.SetLeft(frameBox, box.X);
        Canvas.SetTop(frameBox, box.Y);
        canvas.Children.Add(frameBox);
        // Pulse, so the owner sees what can be taken.
        if (Motion)
        {
            var pulse = new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(900)) { AutoReverse = true,
                                                                                       RepeatBehavior = RepeatBehavior.Forever };
            frameBox.BeginAnimation(UIElement.OpacityProperty, pulse);
        }
        double W = rootGrid.ActualWidth, Hh = rootGrid.ActualHeight;
        Rect first, second;
        if (vertical)
        {
            first = new Rect(0, HeaderHeight * Ui, W, box.Height);
            second = new Rect(0, Hh - box.Height, W, box.Height);
        }
        else
        {
            double top = HeaderHeight * Ui + 4;
            first = new Rect(0, top, box.Width, Hh - top);
            second = new Rect(W - box.Width, top, box.Width, Hh - top);
        }
        var targets = new[] { first, second }.Select(r =>
                                                    {
                                                        var b = new Border { Width = r.Width, Height = r.Height,
                                                                             CornerRadius = new CornerRadius(12),
                                                                             BorderBrush = accent, BorderThickness = M(2),
                                                                             Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                                                                             Visibility = Visibility.Collapsed,
                                                                             IsHitTestVisible = false };
                                                        Canvas.SetLeft(b, r.X);
                                                        Canvas.SetTop(b, r.Y);
                                                        canvas.Children.Insert(0, b);
                                                        return b;
                                                    }).ToArray();
        Point grabbed = new Point();
        bool carrying = false;
        Func<Point, int> pick = pt => vertical ? (pt.Y < Hh / 2 ? 0 : 1) : (pt.X < W / 2 ? 0 : 1);
        frameBox.MouseLeftButtonDown += (o, e) =>
        {
            carrying = true;
            grabbed = e.GetPosition(frameBox);
            frameBox.CaptureMouse();
            frameBox.BeginAnimation(UIElement.OpacityProperty, null);
            frameBox.Opacity = .9;
            foreach (var t in targets)
            {
                t.Visibility = Visibility.Visible;
                Rise(t, 0, 160);
            }
            e.Handled = true;
        };
        frameBox.MouseMove += (o, e) =>
        {
            if (!carrying)
                return;
            var pt = e.GetPosition(canvas);
            Canvas.SetLeft(frameBox, vertical ? box.X : pt.X - grabbed.X);
            Canvas.SetTop(frameBox, vertical ? pt.Y - grabbed.Y : box.Y);
            int at = pick(pt);
            for (int i = 0; i < 2; i++)
                targets[i].Background = new SolidColorBrush(i == at ? Color.FromArgb(90, 140, 120, 230)
                                                                     : Color.FromArgb(25, 255, 255, 255));
        };
        frameBox.MouseLeftButtonUp += (o, e) =>
        {
            if (!carrying)
                return;
            carrying = false;
            frameBox.ReleaseMouseCapture();
            int at = pick(e.GetPosition(canvas));
            Act("layout", at, vertical ? "toolbar" : "sidebar");
            AfterLayout(PlaceEditor);
        };
    }

    // ---- Pages of the settings window are rearranged by dragging them up or down.
    void Reorderable(StackPanel list, Button b, string key, List<string[]> ordered)
    {
        Point start = new Point();
        bool pressed = false, moving = false;
        var shift = new TranslateTransform();
        b.PreviewMouseLeftButtonDown += (o, e) =>
        {
            pressed = true;
            moving = false;
            start = e.GetPosition(list);
        };
        b.PreviewMouseMove += (o, e) =>
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed)
                return;
            var dy = e.GetPosition(list).Y - start.Y;
            if (!moving && Math.Abs(dy) < 6)
                return;
            if (!moving)
            {
                moving = true;
                b.CaptureMouse();
                b.RenderTransform = shift;
                System.Windows.Controls.Panel.SetZIndex(b, 10);
                b.Opacity = .85;
                b.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = .5 };
            }
            shift.Y = dy;
        };
        b.PreviewMouseLeftButtonUp += (o, e) =>
        {
            pressed = false;
            if (!moving)
                return;
            moving = false;
            e.Handled = true;
            b.ReleaseMouseCapture();
            double step = Math.Max(1, b.ActualHeight + b.Margin.Top + b.Margin.Bottom);
            int from = ordered.FindIndex(x => x[4] == key);
            int to = Math.Max(0, Math.Min(ordered.Count - 1, from + (int)Math.Round(shift.Y / step)));
            var keys = ordered.Select(x => x[4]).ToList();
            keys.RemoveAt(from);
            keys.Insert(to, key);
            var all = keys.Concat((Shape.order ?? new string[0]).Where(x => !keys.Contains(x)));
            if (to != from)
                Act("sections", 0, String.Join(",", all));
            else
            {
                shift.Y = 0;
                b.Opacity = 1;
                b.Effect = null;
            }
        };
    }

    // ---- A tab carried by the mouse
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int index, int value);
    TextBlock ghostHint;
    /// A see-through window with a picture of the tab and, when the page is open, a small picture of it.
    /// It lets the mouse through, so the drop still lands on what is under it.
    Window Carry(FrameworkElement tab, int id)
    {
        var shot = new System.Windows.Media.Imaging.RenderTargetBitmap(
            Math.Max(1, (int)tab.ActualWidth), Math.Max(1, (int)tab.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        shot.Render(tab);
        var stack = new StackPanel();
        var head = new Border { CornerRadius = new CornerRadius(11), Background = Paint("surface", light ? "#FFFCFCFF" : "#FF1C1D28"),
                                BorderBrush = accent, BorderThickness = M(1.5), Padding = M(2),
                                Child = new Image { Source = shot, Width = tab.ActualWidth, Height = tab.ActualHeight } };
        stack.Children.Add(head);
        var page = new Border { CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 6, 0, 0), Width = 260, Height = 0,
                                ClipToBounds = true, BorderBrush = line, BorderThickness = M(1),
                                Background = Paint("surface", light ? "#FFFCFCFF" : "#FF1C1D28") };
        stack.Children.Add(page);
        ghostHint = T("", 12, Brushes.White);
        var hint = new Border { CornerRadius = new CornerRadius(8), Background = accent, Padding = new Thickness(9, 3, 9, 4),
                                Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = H.Left, Child = ghostHint,
                                Visibility = Visibility.Collapsed };
        stack.Children.Add(hint);
        var shell = new Border { Child = stack, Padding = M(10), RenderTransformOrigin = new Point(0, 0),
                                 Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = .55 } };
        var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                             ShowInTaskbar = false, Topmost = true, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight,
                             Content = shell, Focusable = false, Opacity = .93, Tag = hint };
        w.SourceInitialized += (o, e) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            // WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80000 | 0x80 | 0x8000000);
        };
        MoveGhost(w);
        w.Show();
        if (Motion)
        {
            var tilt = new RotateTransform(-2.5);
            stack.RenderTransform = tilt;
            tilt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, -2.5, TimeSpan.FromMilliseconds(160)));
            Pop(shell, 160);
        }
        // The page itself, when it is open, so the owner sees which one goes to the new window.
        WebView2Thumb(id, page);
        return w;
    }
    async void WebView2Thumb(int id, Border into)
    {
        Microsoft.Web.WebView2.Wpf.WebView2 v;
        if (!views.TryGetValue(id, out v) || v.Alive() == null || !v.IsVisible)
            return;
        try
        {
            var stream = new MemoryStream();
            await v.Alive().CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Jpeg, stream);
            stream.Position = 0;
            var img = new System.Windows.Media.Imaging.BitmapImage();
            img.BeginInit();
            img.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 520;
            img.StreamSource = stream;
            img.EndInit();
            img.Freeze();
            into.Child = new Image { Source = img, Stretch = Stretch.UniformToFill };
            double height = 260.0 * img.PixelHeight / Math.Max(1, img.PixelWidth);
            if (Motion)
                into.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(0, height, TimeSpan.FromMilliseconds(220)) { EasingFunction = Smooth });
            else
                into.Height = height;
        }
        catch (Exception)
        {
            // Without a picture the tab alone is carried.
        }
    }
    void MoveGhost(Window w)
    {
        var mouse = System.Windows.Forms.Control.MousePosition;
        var at = new Point(mouse.X, mouse.Y);
        var source = PresentationSource.FromVisual(this);
        if (source != null && source.CompositionTarget != null)
            at = source.CompositionTarget.TransformFromDevice.Transform(at);
        w.Left = at.X + 8;
        w.Top = at.Y + 6;
        var here = PointFromScreen(new Point(mouse.X, mouse.Y));
        bool strip = here.X >= 0 && here.X <= ActualWidth && here.Y >= 0 && here.Y < (HeaderHeight + 30) * Ui;
        var hint = (Border)w.Tag;
        if (ghostHint != null)
            ghostHint.Text = L(strip ? "Отпустите, чтобы поставить здесь" : "Отпустите — откроется в отдельном окне");
        hint.Visibility = Visibility.Visible;
    }
}
