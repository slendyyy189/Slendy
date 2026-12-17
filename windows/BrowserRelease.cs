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

    sealed class Asset {public string name {get;set;} public long size {get;set;}}
    sealed class Release
    {
        public Asset[] assets {get;set;}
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

    internal static string Arguments(string profile)
    {
        if(!Regex.IsMatch(profile,@"\A[\p{L}\p{Nd}]{1,32}\z"))throw new ArgumentException();
        return "/SILENT /NORESTART /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /SLENDYUPDATE="+profile;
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
        {
            string json=await client.DownloadStringTaskAsync(Api).ConfigureAwait(false);
            var version=NewerVersion(json,installed);
            if(version==null)return null;
            var assets=new JavaScriptSerializer().Deserialize<Release>(json).assets;
            if(assets==null || !Array.Exists(assets,a=>a.name==Installer && a.size>0) ||
               !Array.Exists(assets,a=>a.name=="SHA256SUMS.txt" && a.size>0))throw new InvalidDataException();
            return version;
        }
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
                var info=FileVersionInfo.GetVersionInfo(file);
                if(info.FileMajorPart!=version.Major || info.FileMinorPart!=version.Minor ||
                   info.FileBuildPart!=version.Build)throw new InvalidDataException();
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
    static bool manualRequested;
    static bool installing;

    bool CanRestartForUpdate()
    {
        if(windows.Count!=1 || window!=0 || downloading>0 || editing || !IsEnabled || OwnedWindows.Count!=0)
            return false;
        using(var current=Process.GetCurrentProcess())
        {
            foreach(var other in Process.GetProcessesByName(current.ProcessName))
                using(other)if(other.Id!=current.Id && other.SessionId==current.SessionId)return false;
        }
        return true;
    }

    bool OfferUpdate(Version version)
    {
        var info=new System.Windows.Controls.StackPanel();
        info.Children.Add(T("Slendy  " + typeof(Shell).Assembly.GetName().Version.ToString(3)+"  →  "+version,20));
        info.Children.Add(Note("После проверки файла Slendy сохранит сессию, установит обновление и откроется снова."));
        if(Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory,"unins*.exe").Length==0)
            info.Children.Add(Note("Будет установлена версия для Windows. Распакованная копия останется без изменений."));
        return Dialog("\uE895","Доступно обновление Slendy","GitHub · slendyyy189/Slendy",info,"Скачать сейчас","Позже");
    }

    async void CheckBrowserUpdate(bool interactive)
    {
        if(incog || installing)return;
        if(checkingUpdate){
            if(interactive){
                manualRequested=true;
                Notify(L("Проверка обновлений"),menuButton,2);
            }
            return;
        }
        checkingUpdate=true;
        manualRequested=interactive;
        string folder=null;
        bool accepted=false;
        try
        {
            if(interactive)Notify(L("Проверка обновлений"),menuButton,2);
            availableUpdate=await BrowserRelease.Check(typeof(Shell).Assembly.GetName().Version);
            if(!IsVisible)return;
            var version=availableUpdate;
            if(version==null){if(manualRequested)Tell("Установлена последняя версия Slendy");return;}
            if(!manualRequested && (!IsEnabled || editing || WindowState==System.Windows.WindowState.Minimized))return;
            CloseFlyout();
            if(!OfferUpdate(version))return;
            accepted=true;
            if(!CanRestartForUpdate()){Tell("Завершите загрузки и редактирование, закройте другие окна Slendy и повторите проверку.");return;}
            folder=Path.Combine(Path.GetTempPath(),"Slendy-update-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,BrowserRelease.Installer);
            Notify(L("Загрузка обновления")+" · "+version,menuButton,5);
            TaskbarItemInfo=new System.Windows.Shell.TaskbarItemInfo {
                ProgressState=System.Windows.Shell.TaskbarItemProgressState.Indeterminate
            };
            using(await BrowserRelease.Download(version,file))
            {
                if(!IsVisible)return;
                if(!CanRestartForUpdate()){Tell("Завершите загрузки и редактирование, закройте другие окна Slendy и повторите проверку.");return;}
                if(Raw(window,"flush",0,"","","").StartsWith("!"))throw new IOException();
                var setup=new ProcessStartInfo(file,BrowserRelease.Arguments(profile)){
                    UseShellExecute=true,WorkingDirectory=folder
                };
                using(var process=Process.Start(setup)){
                    if(process==null)throw new IOException();
                }
                folder=null;
                installing=true;
                Close();
            }
        }
        catch(Exception)
        {
            if((manualRequested || accepted) && IsVisible)Tell("Не удалось получить или проверить обновление Slendy");
        }
        finally
        {
            if(accepted && IsVisible)TaskbarItemInfo=null;
            checkingUpdate=false;
            if(folder!=null){
                try{File.Delete(Path.Combine(folder,BrowserRelease.Installer));Directory.Delete(folder);}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
    }
}
