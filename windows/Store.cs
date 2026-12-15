// Extensions from the Chrome Web Store. WebView2 has no installer for store packages, so Slendy
// takes the package from Google's update service, the core checks its signatures as Chromium does
// (src/crx.rs), the owner sees the name and the permissions and agrees, then the unpacked folder is
// given to WebView2 like any other extension.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

partial class Shell
{
    Button storeButton;
    bool storeBusy;
    /// The button stands in the address field on an extension page of the store.
    void UpdateStore()
    {
        if (storeButton == null)
            return;
        var id = page == "" && !incog && s.Active.url != "" ? Call("storePage", 0, s.Active.url) : "";
        storeButton.Tag = id;
        storeButton.Visibility = id != "" ? Visibility.Visible : Visibility.Collapsed;
    }
    Button StoreButton()
    {
        storeButton = Small("Установить в Slendy", () =>
                                                   {
                                                       var id = storeButton.Tag as string;
                                                       if (!String.IsNullOrEmpty(id))
                                                           InstallFromStore(id);
                                                   }, "");
        storeButton.Background = accent;
        storeButton.Margin = new Thickness(4, 2, 4, 2);
        storeButton.Visibility = Visibility.Collapsed;
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(storeButton, true);
        return storeButton;
    }
    static readonly System.Text.RegularExpressions.Regex StoreId =
        new System.Text.RegularExpressions.Regex("(?:id%3D|id=|/)([a-p]{32})(?:[^a-p]|$)");
    /// A package of the store that the page itself tried to download: WebView2 cannot install it
    /// and would stop the download with an error, so Slendy installs it instead.
    bool TakeStoreDownload(string source, CoreWebView2DownloadStartingEventArgs e)
    {
        var file = e.ResultFilePath ?? "";
        var uri = e.DownloadOperation.Uri ?? "";
        bool package = file.EndsWith(".crx", StringComparison.OrdinalIgnoreCase) ||
                       (e.DownloadOperation.MimeType ?? "").Contains("x-chrome-extension") ||
                       uri.Contains("/service/update2/crx") || uri.Contains("googleusercontent.com/crx/");
        if (!package || incog)
            return false;
        // The id of the package itself: from the request or the name of the file, else the store page.
        var m = StoreId.Match(uri.ToLowerInvariant());
        if (!m.Success)
            m = StoreId.Match("/" + Path.GetFileName(file).ToLowerInvariant());
        var id = m.Success ? m.Groups[1].Value : Call("storePage", 0, source);
        if (id == "")
            return false;
        e.Cancel = true;
        e.Handled = true;
        Later(() => InstallFromStore(id));
        return true;
    }
    async void InstallFromStore(string id)
    {
        if (storeBusy)
            return;
        if (incog)
        {
            Tell("В приватном окне расширения не устанавливаются.");
            return;
        }
        if (!s.preferences.extensions)
        {
            if (!Yes("Расширения выключены. Включить их? Они заработают после перезапуска Slendy, затем нажмите «Установить в Slendy» ещё раз."))
                return;
            Act("pref", 0, "extensions");
            return;
        }
        var web = ExtensionHost();
        if (web == null)
        {
            Tell("Расширения заработают после перезапуска Slendy.");
            return;
        }
        storeBusy = true;
        string file = null, folder = null;
        try
        {
            var address = Call("storeAddress", 0, id, web.Environment.BrowserVersionString);
            if (address == "")
                return;
            Notify(L("Скачиваю расширение из Chrome Web Store…"), storeButton, 4);
            var temp = Path.Combine(root, "Extensions");
            Directory.CreateDirectory(temp);
            file = Path.Combine(temp, ".download-" + id + ".crx");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new WebClient())
            {
                // The core refuses larger packages anyway; this stops the download early.
                client.DownloadProgressChanged += (o, e) =>
                {
                    if (e.BytesReceived > 200L << 20)
                        client.CancelAsync();
                };
                await client.DownloadFileTaskAsync(new Uri(address), file);
            }
            int from = window;
            string downloaded = file, profile = root;
            var result = await Task.Run(() => Raw(from, "storeInstall", 0, downloaded, profile, id));
            if (result.StartsWith("!"))
            {
                Tell(L("Расширение не установлено, пакет не прошёл проверку") + ": " + result.Substring(1));
                return;
            }
            folder = result;
            var info = ReadExtension(folder);
            if (info == null)
            {
                Tell(L("Это не расширение Chromium") + ": " + failure);
                return;
            }
            // The same extension again: an update, or nothing to do.
            var installed = (await web.Profile.GetBrowserExtensionsAsync()).FirstOrDefault(x => x.Id == id);
            var folders = ExtensionFolders();
            string oldFolder;
            folders.TryGetValue(id, out oldFolder);
            var old = oldFolder != null ? ReadExtension(oldFolder) : null;
            if (installed != null && old != null && old.version == info.version)
            {
                Notify(info.name + " · " + L("уже последняя версия"), storeButton, 4);
                return;
            }
            string sites = info.hosts.Length == 0 ? L("нет")
                           : info.hosts.Any(h => h == "<all_urls>" || h.StartsWith("*://*/"))
                               ? L("все сайты")
                               : String.Join(", ", info.hosts.Take(4)) + (info.hosts.Length > 4 ? " …" : "");
            var question = info.name + " " + info.version + "\n" + L("Chrome Web Store, подпись проверена") + "\n\n" +
                           L("Доступ к сайтам") + ": " + sites + "\n" + L("Разрешения") + ": " +
                           (info.permissions.Length == 0 ? L("нет") : String.Join(", ", info.permissions)) + "\n\n" +
                           L(installed != null ? "Обновить расширение?" : "Расширение сможет читать и менять эти страницы. Добавить его?");
            if (!Yes(question))
                return;
            if (installed != null)
            {
                await installed.RemoveAsync();
                if (oldFolder != null)
                    Call("extensionForget", 0, root, oldFolder);
            }
            var ext = await web.Profile.AddBrowserExtensionAsync(folder);
            Call("extensionRemember", 0, folder, ext.Id);
            folder = null;
            Notify(L("Расширение установлено") + " · " + info.name, extensionButton, 5);
        }
        catch (Exception ex)
        {
            Tell(L("Расширение не установлено") + ": " + ex.Message);
        }
        finally
        {
            // A folder that was not given to the engine is removed again.
            if (folder != null)
                Call("extensionForget", 0, root, folder);
            if (file != null)
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                }
            storeBusy = false;
            Render();
        }
    }
}
