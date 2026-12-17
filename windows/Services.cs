using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Path=System.IO.Path;

partial class Shell
{
    static bool IsPanel(string k){return k=="Веб-панель" || k=="YouTube" || k=="Twitch";}
    static bool LocalPlayer(string k){return k=="Видеоплеер" || k=="Мини-плеер";}
    static bool Face(string k){return k=="FACEIT" || k=="Статистика игрока";}
    static bool LinkList(string k){return k=="Быстрые ссылки" || k=="Избранные команды" || k=="Избранные каналы";}
    static bool Feed(string k){return k.EndsWith("RSS") || k=="Турниры" || k.EndsWith("матчей") || k=="CS2 Match Center";}
    static bool Https(string url)
    {
        Uri u;
        return Uri.TryCreate(url,UriKind.Absolute,out u) && u.Scheme=="https" && u.UserInfo=="" && u.IsDefaultPort && !u.IsLoopback && u.HostNameType==UriHostNameType.Dns && u.Host.Contains(".") && !u.Host.EndsWith(".local");
    }
    static string Weather(string value)
    {
        var pair=value.Split(',');
        double a,b;
        if(pair.Length!=2 || !Double.TryParse(pair[0],NumberStyles.Float,CultureInfo.InvariantCulture,out a)
            || !Double.TryParse(pair[1],NumberStyles.Float,CultureInfo.InvariantCulture,out b) || !(Math.Abs(a)<=90 && Math.Abs(b)<=180))return "";
        return String.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0:F2}&longitude={1:F2}&current=temperature_2m,wind_speed_10m",a,b);
    }
    static bool ValidSource(string k,string value)
    {
        if(value.Length>6000)return false;
        if(k=="Погода")return Weather(value)!="";
        if(k=="YouTube")return Regex.IsMatch(value,@"^[a-zA-Z0-9_\-]{11}$");
        if(k=="Twitch")return Regex.IsMatch(value,@"^[a-zA-Z0-9_]{1,25}$");
        if(k=="Статистика игрока")return Regex.IsMatch(value,@"\A[a-zA-Z0-9_-]{1,64}(?:\|[a-z0-9_-]{1,48})?\z");
        if(k=="Игра Steam")return SteamId(value)!="";
        if(Face(k))return Regex.IsMatch(value,@"^[a-zA-Z0-9\-]{6,80}$");
        if(LinkList(k))return value.Split('\n').All(s=>s.Trim()=="" || Https(s.Trim()));
        if(LocalPlayer(k))return Regex.IsMatch(value,@"^[a-zA-Z]:[\\/].+\.(mp4|wmv|m4v|mov|mp3|wav|wma)$",RegexOptions.IgnoreCase);
        return Https(value);
    }
    string faceKey;
    partial void ConfigureService(string id,Part part)
    {
        string k=part.kind;
        if(k=="Курсы валют")inspector.Children.Insert(0,Official("https://www.ecb.europa.eu/stats/policy_and_exchange_rates/euro_reference_exchange_rates/html/index.en.html"));
        if(k!="Игра Steam" && !IsPanel(k) && !LocalPlayer(k) && !Face(k) && !Feed(k) && !LinkList(k) && k!="Погода")return;
        if(LinkList(k))inspector.Children.Insert(0,Small("Заголовок",()=>{
            var name=Ask("\uE70F","Заголовок",part.text);
            if(name!=null)Edit(()=>part.text=name.Trim());
        }));
        if(Face(k)){
            inspector.Children.Insert(0,Official(FacePortal));
            inspector.Children.Insert(0,Small("FACEIT API",FaceAccess));
        }else if(k=="Игра Steam")inspector.Children.Insert(0,Official("https://store.steampowered.com/"));
        else if(k=="Погода")inspector.Children.Insert(0,Official("https://open-meteo.com/"));
        else if(k=="YouTube")inspector.Children.Insert(0,Official("https://www.youtube.com/"));
        else if(k=="Twitch")inspector.Children.Insert(0,Official("https://www.twitch.tv/"));
        inspector.Children.Insert(0,Small("Источник данных",()=>{
            if(k=="Статистика игрока"){PlayerSource(part);return;}
            string value;
            if(LocalPlayer(k)){
                var picker=new Microsoft.Win32.OpenFileDialog { Filter="Media|*.mp4;*.wmv;*.m4v;*.mov;*.mp3;*.wav;*.wma" };
                if(picker.ShowDialog(this)!=true)return;
                value=picker.FileName;
            }else if(LinkList(k))value=Write("\uE71B",k,"Один адрес HTTPS на строку",part.source);
            else value=Ask("\uE71B",k,part.source,k=="Погода"?"Широта, долгота · 52.52,13.41":k=="YouTube"?"YouTube · ID":k=="Twitch"?"Twitch · Login":
                k=="Игра Steam"?"Ссылка на игру или App ID":k=="FACEIT"?"FACEIT · Match ID":Feed(k)?"RSS / Atom · HTTPS":"HTTPS");
            if(value==null)return;
            value=value.Trim();
            if(value!="" && !ValidSource(k,value)){Tell("Проверьте параметры");return;}
            Edit(()=>part.source=k=="Игра Steam"?SteamId(value):value);
        },"\uE71B"));
    }
    void LinkButton(StackPanel body,string title,string url)
    {
        var button=Small("",()=>New(url));
        button.Content=String.IsNullOrEmpty(title)?url:title;
        button.ToolTip=url;
        body.Children.Add(button);
    }
    partial void Service(Instance item)
    {
        var p=item.part;
        var body=item.body;
        string k=p.kind,src=p.source;
        if(k=="Закладки" || k=="История"){
            if(incog && k=="История"){body.Children.Add(T("Пауза"));return;}
            var links=k=="Закладки"?s.favorites:Read<Journal>("history",0,"","0","12").items;
            foreach(var l in links.Take(16))LinkButton(body,l.title,l.url);
            body.Children.Add(Small(k,()=>Open(k=="Закладки"?"favorites":"history")));
            return;
        }
        if(k=="Загрузки"){
            foreach(var f in s.completed.Take(10))body.Children.Add(T(Path.GetFileName(f.filename),13));
            body.Children.Add(Small(k,()=>Open("downloads")));return;
        }
        if(k!="Курсы валют" && (src=="" || !ValidSource(k,src))){
            body.Children.Add(Small("Источник данных",()=>BeginStudio(item.id)));return;
        }
        if(LinkList(k)){
            foreach(string line in src.Split('\n').Select(l=>l.Trim()).Where(Https).Take(40))LinkButton(body,line,line);
            return;
        }
        if(editing || s.mode==2 || Gaming){
            var label=T(editing?"После сохранения":"Пауза",13,muted);
            body.Children.Add(label);
            if(src!="" && !Https(src))body.Children.Add(T(LocalPlayer(k)?Path.GetFileName(src):src,12));
            return;
        }
        if(LocalPlayer(k)){
            var video=new MediaElement {LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Height=k=="Мини-плеер"?68:Math.Max(84,p.height-123)};
            video.MediaFailed+=(o,e)=>{if(!item.disposed)body.Children.Add(T("Источник недоступен"));};
            body.Children.Add(video);
            item.stop+=video.Close;
            bool playing=false;
            video.MediaEnded+=(o,e)=>{video.Stop();playing=false;};
            body.Children.Add(Small("Старт / пауза",()=>{
                if(playing)video.Pause();else{if(video.Source==null)video.Source=new Uri(src);video.Play();}playing=!playing;
            }));
            return;
        }
        if(IsPanel(k)){WebPanel(item);return;}
        if(Face(k) && String.IsNullOrEmpty(faceKey)){body.Children.Add(Small("FACEIT API",()=>BeginStudio(item.id)));return;}
        if(k=="Игра Steam" || k=="Статистика игрока"){item.Every(300,()=>RefreshGame(item));return;}
        string url=k=="Погода"?Weather(src):k=="Курсы валют"?"https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml":
            k=="FACEIT"?"https://open.faceit.com/data/v4/matches/"+src:src;
        item.Every(Feed(k)||Face(k)?300:900,()=>Fetch(item,url));
    }
    sealed class WidgetDocument
    {
        public DateTime until;
        public string text;
    }
    readonly Dictionary<string,WidgetDocument> serviceCache=new Dictionary<string,WidgetDocument>();
    static string DownloadDocument(HttpWebRequest request)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        request.AllowAutoRedirect=false;
        request.Timeout=request.ReadWriteTimeout=8000;
        request.AutomaticDecompression=DecompressionMethods.GZip;
        request.UserAgent="Slendy/1.0";
        using(var response=request.GetResponse())
        using(var stream=response.GetResponseStream())
        using(var data=new MemoryStream()){
            var buf=new byte[8192];
            int count;
            while((count=stream.Read(buf,0,buf.Length))>0){
                if(data.Length+count>524288)throw new IOException();
                data.Write(buf,0,count);
            }
            return Encoding.UTF8.GetString(data.ToArray()).TrimStart('\uFEFF');
        }
    }
    async void Fetch(Instance item,string url)
    {
        string k=item.part.kind;
        var body=item.body;
        try{
            WidgetDocument doc;
            if(!serviceCache.TryGetValue(url,out doc)||doc.until<=DateTime.UtcNow){
                if(body.Children.Count==0)body.Children.Add(T("…"));
                var req=(HttpWebRequest)WebRequest.Create(url);
                if(Face(k))req.Headers[HttpRequestHeader.Authorization]="Bearer "+faceKey;
                Action cancel=req.Abort;
                item.stop+=cancel;
                string result;
                try{result=await Task.Run(()=>DownloadDocument(req));}
                finally{item.stop-=cancel;}
                if(item.disposed)return;
                if(serviceCache.Count>=24)serviceCache.Clear();
                doc=serviceCache[url]=new WidgetDocument {text=result,until=DateTime.UtcNow.AddSeconds(Feed(k)||Face(k)?280:880)};
            }
            body.Children.Clear();
            if(k=="Погода" || Face(k)){
                var data=json.DeserializeObject(doc.text) as Dictionary<string,object>;
                if(k=="Погода"){
                    var current=(Dictionary<string,object>)data["current"];
                    body.Children.Add(T(current["temperature_2m"]+" °C",28));
                    body.Children.Add(T(current["wind_speed_10m"]+" km/h",15));
                    body.Children.Add(T(current["time"]+" UTC",12,muted));
                    LinkButton(body,"Open-Meteo","https://open-meteo.com/");
                }else if(k=="FACEIT"){
                    body.Children.Add(T(data["competition_name"].ToString(),15));
                    body.Children.Add(T(data["status"].ToString(),14));
                    var teams=(Dictionary<string,object>)data["teams"];
                    foreach(var team in teams.Values)body.Children.Add(T(((Dictionary<string,object>)team)["name"].ToString(),14));

                }
                return;
            }
            var xml=new XmlDocument {XmlResolver=null};
            using(var reader=XmlReader.Create(new StringReader(doc.text),new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=524288}))xml.Load(reader);
            if(k=="Курсы валют"){
                foreach(XmlNode n in xml.SelectNodes("//*[@currency and @rate]"))body.Children.Add(T("1 EUR    "+n.Attributes["rate"].Value+" "+n.Attributes["currency"].Value,14));
            }else{
                foreach(XmlNode n in xml.SelectNodes("//*[local-name()='item' or local-name()='entry']")){
                    var title=n.SelectSingleNode("*[local-name()='title']");
                    var link=n.SelectSingleNode("*[local-name()='link']");
                    if(link==null || title==null)continue;
                    string dest=link.Attributes["href"]==null?link.InnerText:link.Attributes["href"].Value;
                    if(Https(dest))LinkButton(body,title.InnerText,dest);
                    if(body.Children.Count==12)break;
                }
            }
            if(body.Children.Count==0)throw new FormatException();
        }catch(Exception){if(!item.disposed){body.Children.Clear();body.Children.Add(T("Источник недоступен",13,muted));}}
    }

    Task<CoreWebView2Environment> widgetRuntime;
    async void WebPanel(Instance item)
    {
        var p=item.part;
        var panel=item.body.Parent as ScrollViewer;
        if(panel!=null)panel.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
        bool embed=p.kind!="Веб-панель";
        var view=new WebView2 {Height=Math.Max(p.kind=="Twitch"?300:200,p.height-66),MinWidth=p.kind=="Twitch"?400:200};
        item.body.Children.Add(view);
        item.stop+=view.Dispose;
        try{
            if(widgetRuntime==null || widgetRuntime.IsFaulted)widgetRuntime=CoreWebView2Environment.CreateAsync(null,Path.Combine(root,"WidgetRuntime"),new CoreWebView2EnvironmentOptions{AreBrowserExtensionsEnabled=false});
            var env=await widgetRuntime;
            if(item.disposed)return;
            var options=env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled=true;
            options.ProfileName="Widget"+item.id;
            await view.EnsureCoreWebView2Async(env,options);
            if(item.disposed)return;
            var web=view.CoreWebView2;
            var settings=web.Settings;
            settings.AreHostObjectsAllowed=false;
            settings.IsWebMessageEnabled=false;
            settings.IsPasswordAutosaveEnabled=false;
            settings.IsGeneralAutofillEnabled=false;
            settings.AreDevToolsEnabled=false;
            settings.AreBrowserAcceleratorKeysEnabled=false;
            settings.AreDefaultContextMenusEnabled=false;
            settings.AreDefaultScriptDialogsEnabled=false;
            web.NewWindowRequested+=(o,e)=>e.Handled=true;
            web.PermissionRequested+=(o,e)=>e.State=CoreWebView2PermissionState.Deny;
            web.DownloadStarting+=(o,e)=>e.Cancel=true;
            web.LaunchingExternalUriScheme+=(o,e)=>e.Cancel=true;
            web.BasicAuthenticationRequested+=(o,e)=>e.Cancel=true;
            const string pageUrl="https://widgets.slendy.invalid/";
            string player=p.kind=="YouTube"?"https://www.youtube.com/embed/"+p.source:"https://player.twitch.tv/?channel="+p.source+"&parent=widgets.slendy.invalid&autoplay=false&muted=true";
            string dest=embed?pageUrl:p.source;
            web.NavigationStarting+=(o,e)=>e.Cancel=embed?e.Uri!=pageUrl:!Https(e.Uri)||new Uri(e.Uri).Host!=new Uri(dest).Host;
            web.FrameNavigationStarting+=(o,e)=>e.Cancel=e.Uri!="about:blank" && !Https(e.Uri);
            web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            web.WebResourceRequested+=(o,e)=>{
                string url=e.Request.Uri;
                if(url==pageUrl && embed && e.ResourceContext==CoreWebView2WebResourceContext.Document){
                    var html="<!doctype html><meta name='referrer' content='strict-origin-when-cross-origin'><style>body{margin:0;background:#111}iframe{border:0;width:100%;height:100vh}</style><iframe src='"+player+"' allow='encrypted-media; picture-in-picture'></iframe>";
                    e.Response=env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)),200,"OK","Content-Type: text/html; charset=utf-8");
                }else if(!Https(url) && !url.StartsWith("data:") && !url.StartsWith("blob:https:"))
                    e.Response=env.CreateWebResourceResponse(null,403,"Forbidden","");
            };
            web.NavigationCompleted+=(o,e)=>{
                if(!e.IsSuccess && !item.disposed && e.WebErrorStatus!=CoreWebView2WebErrorStatus.OperationCanceled)
                    view.ToolTip=L("Источник недоступен");
            };
            web.Navigate(dest);
        }catch(Exception){
            if(!item.disposed){item.body.Children.Clear();view.Dispose();item.stop=null;item.body.Children.Add(T("Источник недоступен"));}
        }
    }
}
