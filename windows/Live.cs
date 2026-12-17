using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;
using System.Windows.Threading;

partial class Shell
{
    Layout previewLayout;
    Action flushSlider;
    void PreviewBlur(UIElement image, double radius)
    {
        if (image == null) return;
        if (radius == 0 || Gaming || s.mode == 2) image.Effect = null;
        else
        {
            var blur = image.Effect as BlurEffect ?? new BlurEffect();
            blur.Radius = radius;
            image.Effect = blur;
        }
    }

    void BindPreview(Slider slider, TextBlock value, string key, bool layout)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        bool pending = false;
        int original = (int)slider.Value;
        Action draw = () =>
        {
            int n = (int)slider.Value;
            if (layout)
            {
                if (previewLayout == null) previewLayout = json.Deserialize<Layout>(json.Serialize(s.layout));
                typeof(Layout).GetField(key).SetValue(previewLayout, n);
                if(key=="icons")ScaleIcons(frame);
                else if(key=="scale"){Scaled(toolbarHost);Scaled(sideHost);if(targets.ContainsKey("top"))Scaled(targets["top"]);RefreshTabs();}
                else if(key=="radius")Application.Current.Resources["Round"]=new CornerRadius(n*6.0/14);
                else if(key=="tile" && welcome!=null){homeKey=null;Home();}
            }
            else
            {
                if (key == "brightness") s.brightness = n;
                else if (key == "blur") s.blur = n;
                else s.opacity = n;
                if (wallpaper == null && !s.preferences.minimal) Wallpaper();
                if (wallpaper != null) wallpaper.Opacity = s.brightness / 100.0 * (light ? .44 : 1);
                PreviewBlur(wallpaper, s.blur);
                if (panelBox != null && key == "opacity") panelBox.Opacity = .55 + n * .0045;
            }
        };
        Action finish = () =>
        {
            timer.Stop();
            if (!pending) return;
            pending = false;
            draw();
            int n = (int)slider.Value;
            if (n != original) Change(layout ? "layout" : key, n, layout ? key : "");
            original = n;
            previewLayout = null;
            flushSlider = null;
        };
        timer.Tick += (o,e) => { if (!slider.IsMouseCaptureWithin) finish(); };
        bool queued = false;
        slider.ValueChanged += (o,e) =>
        {
            if (flushSlider != null && flushSlider != finish) flushSlider();
            flushSlider = finish;
            pending = true;
            value.Text = ((int)slider.Value).ToString();
            if (!queued)
            {
                queued = true;
                Dispatcher.BeginInvoke(new Action(() => { queued = false; if (pending) draw(); }), DispatcherPriority.Render);
            }
            timer.Stop();
            timer.Start();
        };
        slider.LostMouseCapture += (o,e) => finish();
        slider.LostKeyboardFocus += (o,e) => finish();
        slider.Unloaded += (o,e) => finish();
    }
}
