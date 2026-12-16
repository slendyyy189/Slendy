using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal static class BrowserRelease
{
    const string Api = "https://api.github.com/repos/slendyyy189/Slendy/releases/latest";
    const string Assets = "https://github.com/slendyyy189/Slendy/releases/download/";
    internal const string Installer = "Slendy-Setup.exe";

    sealed class Release
    {
        public string tag_name { get; set; }
        public bool? draft { get; set; }
        public bool? prerelease { get; set; }
    }

    internal static Version NewerVersion(string json, Version installed)
    {
        var release = new JavaScriptSerializer().Deserialize<Release>(json);
        if (release == null || release.draft != false || release.prerelease != false ||
            !Regex.IsMatch(release.tag_name ?? "", @"\Av[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new InvalidDataException();
        var version = Version.Parse(release.tag_name.Substring(1));
        return version > installed ? version : null;
    }

    static WebClient Client()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new WebClient();
        client.Headers[HttpRequestHeader.UserAgent] = "Slendy-Updater";
        return client;
    }

    internal static async Task<Version> Check(Version installed)
    {
        using (var client = Client())
            return NewerVersion(await client.DownloadStringTaskAsync(Api).ConfigureAwait(false), installed);
    }

    internal static void Verify(string manifest, Stream file)
    {
        var matches = Regex.Matches(manifest, @"(?m)^([a-fA-F0-9]{64})[ \t]+\*?Slendy-Setup\.exe\r?$");
        using (var sha = SHA256.Create())
        {
            if (matches.Count != 1 || !String.Equals(matches[0].Groups[1].Value,
                BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
        }
    }

    internal static async Task<FileStream> Download(Version version, string file)
    {
        string url = Assets + "v" + version + "/";
        using (var client = Client())
        {
            string manifest = await client.DownloadStringTaskAsync(url + "SHA256SUMS.txt").ConfigureAwait(false);
            await client.DownloadFileTaskAsync(url + Installer, file).ConfigureAwait(false);
            var input = File.OpenRead(file);
            try
            {
                Verify(manifest, input);
                return input;
            }
            catch
            {
                input.Dispose();
                throw;
            }
        }
    }
}

partial class Shell
{
    static Version availableUpdate;
    static bool checkingUpdate;
    static Task<Version> pendingRelease;

    async void CheckBrowserUpdate(bool interactive)
    {
        if (interactive && checkingUpdate) return;
        if (interactive) checkingUpdate = true;
        string folder = null;
        try
        {
            if (pendingRelease == null || pendingRelease.IsCompleted)
                pendingRelease = BrowserRelease.Check(typeof(Shell).Assembly.GetName().Version);
            availableUpdate = await pendingRelease;
            if (!interactive || !IsVisible) return;
            var version = availableUpdate;
            if (version == null) { Tell("Установлена последняя версия Slendy"); return; }
            if (!Yes(L("Скачать обновление Slendy?") + " (" + version + ")")) return;
            folder = Path.Combine(Path.GetTempPath(), "Slendy-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, BrowserRelease.Installer);
            using (await BrowserRelease.Download(version, file))
            {
                if (IsVisible && Yes(L("Запустить установщик Slendy?") + " (" + version + ")"))
                {
                    Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                    folder = null;
                }
            }
        }
        catch (Exception)
        {
            if (interactive && IsVisible) Tell("Не удалось получить или проверить обновление Slendy");
        }
        finally
        {
            if (interactive) checkingUpdate = false;
            if (folder != null)
            {
                try { File.Delete(Path.Combine(folder, BrowserRelease.Installer)); Directory.Delete(folder); }
                catch (IOException) {}
                catch (UnauthorizedAccessException) {}
            }
        }
    }
}
