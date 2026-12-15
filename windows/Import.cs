// Data of other browsers: bookmarks, history, icons, and passwords from a file that the user exports.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using H = System.Windows.HorizontalAlignment;
partial class Shell
{
    bool bringMarks = true, bringHistory = true, bringNames = true, bringing;
    string brought = "", broughtLogins = "";
    Source[] sources;
    Login[] offered = new Login[0];
    string offeredFor;
    Button keyButton;
    async void FindSources()
    {
        var found = await Aside("sources");
        sources = found.StartsWith("!") ? new Source[0] : json.Deserialize<Source[]>(found);
        if (page == "import")
            Render();
    }
    void ImportPage(StackPanel p)
    {
        if (incog)
        {
            p.Children.Add(Note("В приватном окне данные не переносятся."));
            return;
        }
        p.Children.Add(Note("Данные читаются на этом компьютере и никуда не отправляются. Старый браузер ничего не теряет."));
        Label(p, "Что перенести");
        SwitchRow(p, "Закладки", bringMarks, () =>
                                             {
                                                 bringMarks = !bringMarks;
                                                 Render();
                                             });
        SwitchRow(p, "История посещений", bringHistory, () =>
                                                        {
                                                            bringHistory = !bringHistory;
                                                            Render();
                                                        });
        SwitchRow(p, "Почты и логины из форм", bringNames, () =>
                                                           {
                                                               bringNames = !bringNames;
                                                               Render();
                                                           });
        Label(p, "Найденные браузеры");
        if (sources == null)
        {
            p.Children.Add(Note("Поиск…"));
            FindSources();
        }
        else if (sources.Length == 0)
            p.Children.Add(Note("Другие браузеры с данными не найдены."));
        else
            foreach (var item in sources)
            {
                var from = item;
                var row = new DockPanel { Margin = new Thickness(10, 4, 4, 4) };
                var go = Small(bringing ? "Подождите…" : "Перенести", () => Bring(from));
                AutomationProperties.SetName(go, L("Перенести") + " " + from.name);
                go.IsEnabled = !bringing && (bringMarks || bringHistory || bringNames);
                go.Opacity = go.IsEnabled ? 1 : .4;
                Put(row, go, Dock.Right);
                Put(row, Badge(from.name, ""));
                row.Children.Add(Lines(from.name, L("Закладок") + ": " + from.bookmarks));
                p.Children.Add(row);
            }
        if (brought != "")
            p.Children.Add(Note(brought, accent));
        Label(p, "Пароли и логины");
        p.Children.Add(Note("Браузеры шифруют пароли и отдают их только владельцу, поэтому нужен один шаг от вас:"));
        p.Children.Add(Note("1. Откройте в старом браузере менеджер паролей. В Opera GX введите в адресной строке " +
                            "opera://password-manager/passwords, в Chrome — chrome://settings/passwords."));
        p.Children.Add(Note("2. Найдите там «Экспортировать пароли» и сохраните файл CSV. Если список паролей пуст, выгружать нечего."));
        p.Children.Add(Note("3. Выберите этот файл здесь. Пароли будут храниться в зашифрованном виде."));
        var tools = new WrapPanel();
        tools.Children.Add(Small("Выбрать файл CSV", ImportLogins, "\uE8D7"));
        tools.Children.Add(Small("Сохранённые пароли", () => Show("logins")));
        p.Children.Add(tools);
        if (broughtLogins != "")
            p.Children.Add(Note(broughtLogins, accent));
        Label(p, "Другой способ");
        var other = new WrapPanel();
        other.Children.Add(Small("Импорт HTML", ImportLinks, "\uE8B5"));
        p.Children.Add(other);
        p.Children.Add(Note("Не переносятся входы на сайты (cookies), банковские карты, расширения и открытые вкладки. " +
                            "На сайты нужно войти заново."));
    }
    async void Bring(Source from)
    {
        bringing = true;
        brought = "";
        Render();
        int at = window;
        var parts = (bringMarks ? "b" : "") + (bringHistory ? "h" : "");
        var folder = IconFolder;
        var answer = await Task.Run(() => Raw(at, "migrate", 0, from.path, parts, folder));
        var store = root;
        var names = bringNames ? await Task.Run(() => Raw(0, "vaultNames", 0, store, from.path, "")) : "0";
        ForgetOffers();
        bringing = false;
        if (answer.StartsWith("!"))
            brought = from.name + " · " + L(answer.Substring(1));
        else
        {
            var n = json.Deserialize<int[]>(answer);
            brought = from.name + " · " + L("новых закладок") + ": " + n[0] + " · " + L("записей истории") + ": " + n[1];
            if (bringNames)
                brought += " · " + L("почт и логинов") + ": " + (names.StartsWith("!") ? "0" : names);
            if (n[2] == 1 || names.StartsWith("!"))
                brought += "\n" + L("Часть данных не прочитана: старый браузер открыт. Закройте его и нажмите «Перенести» ещё раз.");
        }
        icons.Clear();
        foreach (var w in windows.ToArray())
            if (w.IsLoaded)
            {
                w.Change("state");
                w.Render();
                w.FillBar();
            }
    }
    async void ImportLogins()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "CSV|*.csv" };
        if (d.ShowDialog(this) != true)
            return;
        var file = d.FileName;
        var folder = root;
        var answer = await Task.Run(() => Raw(0, "vaultImport", 0, folder, file, ""));
        if (answer.StartsWith("!"))
        {
            broughtLogins = L(answer.Substring(1));
            Render();
            return;
        }
        var n = json.Deserialize<int[]>(answer);
        broughtLogins = L("Новых паролей") + ": " + n[0] + " · " + L("обновлено") + ": " + n[1] + " · " + L("пропущено") +
                        ": " + n[2];
        ForgetOffers();
        Render();
        // The exported file holds every password as plain text.
        if (n[0] + n[1] > 0 && Yes("Пароли перенесены. Удалить файл CSV? В нём они записаны открытым текстом."))
            try
            {
                File.Delete(file);
            }
            catch (Exception ex)
            {
                Tell(ex.Message);
            }
    }
    static void ForgetOffers()
    {
        foreach (var w in windows)
            w.offeredFor = null;
    }
    void LoginsPage(StackPanel p)
    {
        if (incog)
        {
            p.Children.Add(Note("В приватном окне пароли недоступны."));
            return;
        }
        var answer = Raw(0, "vault", 0, root, "", "");
        if (answer.StartsWith("!"))
        {
            p.Children.Add(Note(answer.Substring(1)));
            return;
        }
        var all = json.Deserialize<Login[]>(answer);
        var list = new StackPanel();
        Action show = () =>
        {
            list.Children.Clear();
            var found = all.Where(l => (l.site + " " + l.user).IndexOf(panelQuery.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                            .OrderBy(l => SiteKey(l.site))
                            .ToArray();
            if (found.Length == 0)
                Empty(list, "\uE8D7", "Нет записей");
            foreach (var item in found.Take(300))
            {
                var l = item;
                var row = new DockPanel { Margin = new Thickness(10, 4, 0, 4) };
                Put(row,
                    Mini("\uE74D", "Удалить",
                         () =>
                         {
                             if (!Yes("Удалить запись?"))
                                 return;
                             Call("vaultForget", l.id, root);
                             ForgetOffers();
                             Render();
                         }),
                    Dock.Right);
                if (l.site != "")
                    Put(row, Mini("\uE8D7", "Скопировать пароль", () => CopyLogin(l, 2)), Dock.Right);
                Put(row, Mini("\uE77B", "Скопировать логин", () => CopyLogin(l, 1)), Dock.Right);
                Put(row, Badge(l.user, l.site, SiteIcon(l.site)));
                row.Children.Add(Lines(l.user == "" ? L("Без логина") : l.user, l.site == "" ? L("Без пароля · для любого сайта") : l.site));
                list.Children.Add(row);
            }
        };
        Filter(p, show);
        var tools = new WrapPanel();
        tools.Children.Add(Small("Выбрать файл CSV", ImportLogins, "\uE8B5"));
        tools.Children.Add(Small("Добавить почту или логин",
                                 () =>
                                 {
                                     var name = Ask("\uE77B", "Почта или логин", "", "Slendy предложит её на страницах входа", "Добавить");
                                     if (String.IsNullOrEmpty(name))
                                         return;
                                     Call("vaultName", 0, root, name);
                                     ForgetOffers();
                                     Render();
                                 },
                                 "\uE710"));
        if (all.Length > 0)
            tools.Children.Add(Small("Удалить все пароли",
                                     () =>
                                     {
                                         if (!Yes("Удалить все сохранённые в Slendy пароли? Вернуть их нельзя."))
                                             return;
                                         Call("vaultClear", 0, root);
                                         ForgetOffers();
                                         Render();
                                     },
                                     "\uE74D"));
        p.Children.Add(tools);
        if (broughtLogins != "")
            p.Children.Add(Note(broughtLogins, accent));
        p.Children.Add(Note("На странице входа в адресной строке появится ключ: нажмите его, чтобы подставить логин и пароль. " +
                            "Файл зашифрован Windows для вашей учётной записи."));
        show();
        p.Children.Add(list);
    }
    /// Part 1 is the name, part 2 the password. The password stays out of the clipboard history.
    async void CopyLogin(Login l, int part)
    {
        var record = Read<string[]>("vaultTake", l.id, root);
        if (record == null)
            return;
        var text = record[part];
        try
        {
            var data = new DataObject();
            data.SetText(text);
            if (part == 2)
            {
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
                data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
                data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
            }
            Clipboard.SetDataObject(data, true);
            Notify(L(part == 2 ? "Пароль скопирован на 45 секунд" : "Логин скопирован"), panelBox, 3);
            if (part != 2)
                return;
            await Task.Delay(45000);
            if (Clipboard.ContainsText() && Clipboard.GetText() == text)
                Clipboard.Clear();
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another program holds the clipboard.
        }
    }
    /// The key in the address field is visible only where a saved login fits.
    void UpdateKey()
    {
        var url = page == "" && !incog ? s.Active.url : "";
        if (url != offeredFor)
        {
            offeredFor = url;
            offered = url == "" ? new Login[0] : Read<Login[]>("vaultFor", 0, root, url) ?? new Login[0];
        }
        keyButton.Visibility = offered.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void LoginsFlyout(StackPanel p)
    {
        Label(p, "Подставить логин и пароль");
        foreach (var item in offered.Take(12))
        {
            var l = item;
            var row = new DockPanel();
            Put(row, Badge(l.user, l.site, SiteIcon(l.site)));
            row.Children.Add(Lines(l.user == "" ? L("Без логина") : l.user, l.site == "" ? L("Без пароля · для любого сайта") : l.site));
            var b = Btn(row, () => Fill(l.id), "", double.NaN, 50);
            b.HorizontalContentAlignment = H.Stretch;
            AutomationProperties.SetName(b, l.user + " " + l.site);
            p.Children.Add(b);
        }
        p.Children.Add(Rule(line));
        p.Children.Add(Way("\uE8D7", "Сохранённые пароли", "", () => Show("logins")));
    }
    /// Runs only after a click. Nothing is submitted, the page must still have the address that was offered.
    async void Fill(int id)
    {
        CloseFlyout(true);
        var core = Core;
        Uri u;
        if (core == null || !Uri.TryCreate(core.Source, UriKind.Absolute, out u))
            return;
        var fits = Read<Login[]>("vaultFor", 0, root, core.Source);
        var record = fits != null && fits.Any(l => l.id == id) ? Read<string[]>("vaultTake", id, root) : null;
        if (record == null)
            return;
        var script = new StringBuilder(FillScript).Append('(');
        Quote(script, u.GetLeftPart(UriPartial.Authority));
        script.Append(',');
        Quote(script, record[1]);
        script.Append(',');
        Quote(script, record[2]);
        try
        {
            var done = await core.ExecuteScriptAsync(script.Append(')').ToString());
            if (done == "0")
                Notify(L("Поля для входа не найдены"), address, 4);
        }
        catch (Exception)
        {
            // The page has gone.
        }
    }
    const string FillScript = @"((origin,user,pass)=>{
if(location.origin!==origin)return 0;
const shown=e=>!e.disabled&&!e.readOnly&&e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden';
const put=(e,v)=>{e.focus();
Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,v);
e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));return 1};
const all=[...document.querySelectorAll('input')].filter(shown);
const secret=all.find(e=>e.type==='password'&&e.autocomplete!=='new-password');
const text=all.filter(e=>['text','email','tel'].includes(e.type));
let name;
if(secret)name=text.filter(e=>e.compareDocumentPosition(secret)&4).pop();
else name=text.find(e=>/username|email/.test(e.autocomplete))||text.find(e=>e.type==='email')||
text.find(e=>/user|login|mail|identifier/i.test(e.name+' '+e.id));
let n=0;
if(name&&user)n+=put(name,user);
if(secret&&pass)n+=put(secret,pass);
return n})";
}
