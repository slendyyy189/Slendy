// Icons of sites: one small file per site in the profile, so tabs, bookmarks and history show them at once.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Path = System.IO.Path;
partial class Shell
{
    /// One profile per process, so all windows share the pictures. A null tells that there is no file.
    static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    Border barHost;
    string IconFolder
    {
        get {
            return Path.Combine(root, "Icons");
        }
    }
    /// The same name as in migrate.rs.
    static string SiteKey(string url)
    {
        Uri u;
        if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https")
            return "";
        var host = u.IdnHost.ToLowerInvariant();
        if (host.StartsWith("www."))
            host = host.Substring(4);
        if (!u.IsDefaultPort)
            host += "_" + u.Port;
        return new string(
            host.Select(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '.' || c == '-' || c == '_' ? c : '_')
                .ToArray());
    }
    static ImageSource Picture(byte[] data)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = new MemoryStream(data);
        img.DecodePixelWidth = 32;
        img.EndInit();
        img.Freeze();
        return img;
    }
    ImageSource SiteIcon(string url)
    {
        var key = SiteKey(url);
        ImageSource img;
        if (key == "" || icons.TryGetValue(key, out img))
            return key == "" ? null : icons[key];
        img = null;
        if (!incog)
            try
            {
                var path = Path.Combine(IconFolder, key + ".png");
                if (File.Exists(path))
                    img = Picture(File.ReadAllBytes(path));
            }
            catch (Exception)
            {
                // A damaged picture is the same as none, the next visit replaces it.
            }
        if (icons.Count > 1500)
            icons.Clear();
        return icons[key] = img;
    }
    ImageSource TabIcon(Tab t)
    {
        ImageSource img;
        return favicons.TryGetValue(t.id, out img) ? img : SiteIcon(t.url);
    }
    async void TakeIcon(int id, WebView2 v, CoreWebView2 core)
    {
        try
        {
            var from = core.Source;
            if (core.FaviconUri == "")
            {
                if (favicons.Remove(id))
                    Soon();
                return;
            }
            byte[] data;
            using (var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png))
            {
                if (stream == null)
                    return;
                // The decoder needs a stream it can seek in, the one of the engine is not.
                var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                data = copy.ToArray();
            }
            var key = SiteKey(from);
            if (data.Length == 0 || !Live(id, v) || key == "" || key != SiteKey(core.Source))
                return;
            var img = Picture(data);
            favicons[id] = img;
            icons[key] = img;
            foreach (var w in windows)
                if (w.barHost != null && w.s.favorites.Any(l => SiteKey(l.url) == key))
                    w.FillBar();
            Soon();
            if (incog)
                return;
            var folder = IconFolder;
            await Task.Run(() =>
                           {
                               var path = Path.Combine(folder, key + ".png");
                               if (File.Exists(path) && new FileInfo(path).Length == data.Length)
                                   return;
                               Directory.CreateDirectory(folder);
                               File.WriteAllBytes(path, data);
                           });
        }
        catch (Exception)
        {
            // An icon is decoration: the globe stays.
        }
    }
    /// Files of forgotten sites go away, bookmarks without a picture get one that the engine already has.
    async void TidyIcons(int wait = 0)
    {
        if (incog)
            return;
        await Task.Delay(wait);
        var folder = IconFolder;
        var engine = Path.Combine(root, "Web", "EBWebView", "Default");
        var found = await Task.Run(() => Raw(0, "icons", 0, folder, engine, ""));
        if (found != "0" && !found.StartsWith("!"))
            ReloadIcons();
    }
    static void ReloadIcons()
    {
        icons.Clear();
        foreach (var w in windows.ToArray())
            if (w.IsLoaded)
            {
                w.FillBar();
                w.Soon();
            }
    }
    /// 16 pixels: the icon of a site or a quiet globe.
    UIElement Sign(string url)
    {
        var img = SiteIcon(url);
        return img != null ? new Image { Source = img, Width = 16, Height = 16 } : (UIElement)I("\uE774", 14, muted);
    }
    object Caption(UIElement sign, string text, double width)
    {
        var row = Row();
        ((FrameworkElement)sign).Margin = new Thickness(0, 0, text == "" ? 0 : 7, 0);
        row.Children.Add(sign);
        var name = T("", 12);
        name.Text = text;
        name.MaxWidth = width;
        row.Children.Add(name);
        return row;
    }
    FrameworkElement FavoritesBar()
    {
        var view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
                                      HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, Height = 32,
                                      Margin = new Thickness(10, 0, 10, 4) };
        view.PreviewMouseWheel += (o, e) =>
        {
            view.ScrollToHorizontalOffset(view.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        barHost = new Border { Child = view };
        FillBar();
        return barHost;
    }
    /// Bookmarks without a folder, then one button for every folder.
    void FillBar()
    {
        if (barHost == null)
            return;
        var row = Row();
        foreach (var item in s.favorites.Where(l => l.stamp == "").Take(60))
        {
            var l = item;
            var b = Btn(Caption(Sign(l.url), l.title == "" ? l.url : l.title, 150), () => Go(l.url),
                        (l.title == "" ? "" : l.title + "\n") + l.url, double.NaN, 28);
            b.Padding = new Thickness(8, 1, 8, 1);
            LinkMouse(b, l);
            Menu(b, "Открыть в фоне", (Action)(() => OpenLink(l.url, l.title, false, s.current)), "Новая вкладка",
                 (Action)(() => New(l.url)), "Открыть в новом окне", (Action)(() => NewWindow(l.url)), null, null,
                 "Удалить", (Action)(() =>
                                     {
                                         if (Yes("Удалить запись?"))
                                             Act("unstar", 0, l.url);
                                     }));
            row.Children.Add(b);
        }
        foreach (var group in s.favorites.Where(l => l.stamp != "").GroupBy(l => l.stamp.Split('/')[0]).Take(30))
        {
            var name = group.Key;
            var links = group.ToArray();
            Button b = null;
            b = Btn(Caption(I("\uE8B7", 14, accent), L(name), 150), () => DropMenu(b, FolderMenu(links), true), L(name),
                    double.NaN, 28);
            b.Padding = new Thickness(8, 1, 8, 1);
            row.Children.Add(b);
        }
        if (s.favorites.Length == 0)
        {
            var hint = Btn(Caption(I("\uE8B5", 14, accent), L("Перенести закладки из другого браузера"), 400),
                           () => Show("import"), "Перенос данных", double.NaN, 28);
            hint.Padding = new Thickness(8, 1, 8, 1);
            row.Children.Add(hint);
        }
        ((ScrollViewer)barHost.Child).Content = row;
    }
    object[] FolderMenu(Link[] links)
    {
        var items = new List<object>();
        foreach (var item in links.Take(30))
        {
            var l = item;
            int deep = l.stamp.IndexOf('/');
            var name = (deep < 0 ? "" : l.stamp.Substring(deep + 1) + " / ") + (l.title == "" ? l.url : l.title);
            items.Add(Caption(Sign(l.url), name, 320));
            items.Add((Action)(() => OpenLink(l.url, l.title, true, s.current)));
        }
        items.Add(null);
        items.Add(null);
        items.Add("Все закладки");
        items.Add((Action)(() => Show("favorites")));
        return items.ToArray();
    }
}
