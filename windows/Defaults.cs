// Slendy among the browsers of Windows. The default itself is chosen by the owner in the Windows settings:
// Windows protects this choice from programs, and Slendy does not try to get around that.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
static class Defaults
{
    const string Client = @"Software\Clients\StartMenuInternet\Slendy", Classes = @"Software\Classes\",
                 Url = "SlendyURL", File = "SlendyHTML";
    static readonly string[] Types = { ".htm", ".html", ".shtml", ".xht", ".xhtml", ".svg", ".webp", ".pdf" };
    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int what, int flags, IntPtr a, IntPtr b);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(int flags, int what, string of, string extra, StringBuilder to, ref int size);
    static void Set(string key, string name, string value)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(key))
        {
            k.SetValue(name, value);
        }
    }
    public static void Register(string exe)
    {
        string open = "\"" + exe + "\" \"%1\"", icon = exe + ",0";
        foreach (var id in new[] { Url, File })
        {
            Set(Classes + id, "", id == Url ? "Slendy" : "Slendy Document");
            Set(Classes + id + @"\DefaultIcon", "", icon);
            Set(Classes + id + @"\shell\open\command", "", open);
        }
        Set(Classes + Url, "URL Protocol", "");
        Set(Client, "", "Slendy");
        Set(Client + @"\DefaultIcon", "", icon);
        Set(Client + @"\shell\open\command", "", "\"" + exe + "\"");
        Set(Client + @"\Capabilities", "ApplicationName", "Slendy");
        Set(Client + @"\Capabilities", "ApplicationDescription", "Slendy");
        Set(Client + @"\Capabilities", "ApplicationIcon", icon);
        Set(Client + @"\Capabilities\StartMenu", "StartMenuInternet", "Slendy");
        foreach (var scheme in new[] { "http", "https" })
            Set(Client + @"\Capabilities\URLAssociations", scheme, Url);
        foreach (var type in Types)
        {
            Set(Client + @"\Capabilities\FileAssociations", type, File);
            Set(Classes + type + @"\OpenWithProgids", File, "");
        }
        Set(@"Software\RegisteredApplications", "Slendy", Client + @"\Capabilities");
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }
    /// Removes the records of this copy only. Another copy of Slendy may have registered itself later.
    public static void Unregister(string exe)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Classes + Url + @"\shell\open\command"))
        {
            var command = k == null ? null : k.GetValue("") as string;
            if (command == null || !command.StartsWith("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase))
                return;
        }
        foreach (var key in new[] { Classes + Url, Classes + File, Client })
            Registry.CurrentUser.DeleteSubKeyTree(key, false);
        foreach (var type in Types)
            using (var k = Registry.CurrentUser.OpenSubKey(Classes + type + @"\OpenWithProgids", true))
            {
                if (k != null)
                    k.DeleteValue(File, false);
            }
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
        {
            if (k != null)
                k.DeleteValue("Slendy", false);
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }
    /// Whether Windows opens this kind of link or file with Slendy now.
    public static bool Ours(string kind)
    {
        int size = 260;
        var id = new StringBuilder(size);
        return AssocQueryString(0, 20, kind, null, id, ref size) == 0 && new[] { Url, File }.Contains(id.ToString());
    }
}
partial class Shell
{
    string defaultsSeen = "";
    static string DefaultsState()
    {
        return String.Concat(new[] { "http", "https", ".html", ".pdf" }.Select(x => Defaults.Ours(x) ? "1" : "0"));
    }
    void DefaultBrowser(StackPanel p)
    {
        var state = defaultsSeen = DefaultsState();
        bool links = state.StartsWith("11"), all = state == "1111";
        Label(p, "Браузер по умолчанию");
        var row = new DockPanel { Margin = new Thickness(11, 2, 10, 4) };
        var sign = I(links ? "\uE73E" : "\uE774", 16, links ? accent : muted);
        sign.Margin = new Thickness(0, 0, 12, 0);
        Put(row, sign);
        var now = T(all     ? "Ссылки, HTML и PDF открывает Slendy."
                    : links ? "Ссылки открывает Slendy, часть файлов — другая программа."
                            : "Сейчас ссылки открывает другой браузер.",
                    13);
        now.TextWrapping = TextWrapping.Wrap;
        row.Children.Add(now);
        p.Children.Add(row);
        var go = Small(all ? "Изменить" : "Сделать Slendy браузером по умолчанию", MakeDefault);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        go.Margin = new Thickness(10, 4, 10, 4);
        if (!all)
            Highlight(go, true);
        p.Children.Add(go);        if (!all)
            p.Children.Add(Note("Откроются параметры Windows на странице Slendy. Нажмите там «По умолчанию»: этот выбор " +
                                "Windows доверяет только вам. Если PDF откроет другая программа, выберите Slendy рядом с .pdf."));
    }
    void MakeDefault()
    {
        try
        {
            Defaults.Register(exe);
            // The page of one application exists since Windows 11. Older versions open the common list.
            Start("ms-settings:defaultapps?registeredAppUser=Slendy");
        }
        catch (Exception ex)
        {
            Tell(ex.Message);
        }
    }
    /// The owner comes back from the Windows settings.
    void CheckDefaults()
    {
        if (page == "browsing" && defaultsSeen != "" && defaultsSeen != DefaultsState())
            Render();
    }
    void OpenFile()
    {
        var d = new OpenFileDialog { Filter = "HTML, PDF, SVG, PNG, JPEG, TXT|*.html;*.htm;*.shtml;*.xhtml;*.xht;*.mht;*.mhtml;" +
                                              "*.pdf;*.svg;*.png;*.jpg;*.jpeg;*.gif;*.webp;*.txt" };
        if (d.ShowDialog(this) != true)
            return;
        if (s.Active.url == "")
            Go(d.FileName);
        else
            New(d.FileName);
    }
}