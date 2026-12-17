using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Shell
{
    const string FaceApi="https://open.faceit.com/data/v4/";
    const string FacePortal="https://developers.faceit.com/";
    static string WidgetName(string kind)
    {
        return kind=="Статистика игрока"?"Статистика FACEIT":kind=="FACEIT"?"Матч FACEIT":kind;
    }
    static string SteamId(string source)
    {
        var match=Regex.Match(source,@"\A(?:https://store\.steampowered\.com/app/)?([1-9][0-9]{0,9})(?:[/?#].*)?\z",RegexOptions.IgnoreCase);
        uint n;
        return match.Success && uint.TryParse(match.Groups[1].Value,out n)?n.ToString():"";
    }
    Button Official(string url,Action before=null)
    {
        var link=Small(new Uri(url).Host,()=>{
            if(before!=null)before();
            Later(()=>NewWindow(url));
        },"\uE8A7");
        link.ToolTip=url;
        link.Foreground=accent;
        return link;
    }
    void FaceAccess()
    {
        var field=new PasswordBox {MaxLength=180,Padding=M(7)};
        var body=new StackPanel();
        body.Children.Add(T("Получить ключ",13));
        body.Children.Add(Official(FacePortal,()=>Window.GetWindow(field).DialogResult=false));
        body.Children.Add(field);
        if(Dialog("\uE72E","FACEIT API","Ключ действует в этом окне до закрытия",body,"Подключить","Отмена",()=>field.Focus())){
            faceKey=field.Password.Trim();
            serviceCache.Clear();
            RefreshDesign();
        }
        field.Clear();
    }
    void PlayerSource(Part p)
    {
        var parts=p.source.Split('|');
        var result=Form("\uE77B","Статистика FACEIT","","Сохранить",
            "Ник или ID игрока",parts[0],"Код игры FACEIT",parts.Length==2?parts[1]:"cs2");
        if(result==null)return;
        var source=result[0]==""?"":result[0]+"|"+result[1].ToLowerInvariant();
        if(source!="" && !ValidSource(p.kind,source)){Tell("Проверьте параметры");return;}
        Edit(()=>p.source=source);
    }
    async Task<string> GameData(Instance item,string url)
    {
        if(item.disposed)throw new OperationCanceledException();
        WidgetDocument doc;
        if(serviceCache.TryGetValue(url,out doc) && doc.until>DateTime.UtcNow)return doc.text;
        var req=(HttpWebRequest)WebRequest.Create(url);
        if(url.StartsWith(FaceApi,StringComparison.Ordinal))req.Headers[HttpRequestHeader.Authorization]="Bearer "+faceKey;
        Action cancel=req.Abort;
        item.stop+=cancel;
        try{
            var raw=await Task.Run(()=>DownloadDocument(req));
            if(item.disposed)throw new OperationCanceledException();
            if(serviceCache.Count>=24)serviceCache.Clear();
            serviceCache[url]=new WidgetDocument{text=raw,until=DateTime.UtcNow.AddSeconds(285)};
            return raw;
        }finally{item.stop-=cancel;}
    }
    void StatRow(StackPanel body,string name,string value)
    {
        var row=new DockPanel {Margin=M(3)};
        Put(row,T(value,15),Dock.Right);
        row.Children.Add(T(name,13,muted));
        body.Children.Add(row);
    }
    void MatchSummary(StackPanel body,string raw)
    {
        var stats=json.Deserialize<Dictionary<string,string>>(Raw(window,"recentMatches",0,raw,"",""));
        StatRow(body,"Последние матчи",stats["matches"]);
        StatRow(body,"W / L",stats["results"]??"—");
        StatRow(body,"K/D",stats["kd"]??"—");
        StatRow(body,"AVG Kills",stats["avg"]??"—");
    }
    void GameChoices(Instance item, IEnumerable<string> games,string selected)
    {
        var ids=games.Where(g=>Regex.IsMatch(g,@"\A[a-z0-9_-]{1,48}\z")).OrderBy(g=>g).ToList();
        if(ids.Count==0 || ids.Count==1 && ids[0]==selected)return;
        var choose=Small(selected.ToUpperInvariant()+"  ▾",()=>{
            var entries=new List<object>();
            foreach(string game in ids){
                entries.Add(game.ToUpperInvariant());
                entries.Add((Action)(()=>{
                    if(item.disposed || editing)return;
                    item.part.source=item.part.source.Split('|')[0]+"|"+game;
                    SaveContent();
                    homeKey=null;
                    Render();
                }));
            }
            DropMenu(item.body,entries.ToArray(),true);
        });
        item.body.Children.Add(choose);
    }
    async Task PlayerStats(Instance item)
    {
        var parts=item.part.source.Split('|');
        string game=parts.Length==1?"cs2":parts[1];
        Guid guid;
        string path=Guid.TryParse(parts[0],out guid)?"/"+guid:"?nickname="+Uri.EscapeDataString(parts[0]);
        var profile=json.Deserialize<Dictionary<string,object>>(await GameData(item,FaceApi+"players"+path));
        var games=(Dictionary<string,object>)profile["games"];
        if(!games.ContainsKey(game)){item.body.Children.Clear();item.body.Children.Add(T("Проверьте игрока и игру"));GameChoices(item,games.Keys,game);return;}
        var rating=(Dictionary<string,object>)games[game];
        string id=Guid.Parse((string)profile["player_id"]).ToString();
        var body=item.body;
        body.Children.Clear();
        LinkButton(body,profile["nickname"]+" · "+game.ToUpperInvariant(),"https://www.faceit.com/en/players/"+Uri.EscapeDataString((string)profile["nickname"]));
        GameChoices(item,games.Keys,game);
        object elo;
        StatRow(body,"ELO",rating.TryGetValue("faceit_elo",out elo) && elo!=null?elo.ToString():"—");
        try{
            var matches=await GameData(item,FaceApi+"players/"+id+"/games/"+game+"/stats?limit=20");
            if(!item.disposed)MatchSummary(body,matches);
        }catch(Exception){if(!item.disposed)body.Children.Add(T("Данные матчей недоступны",13,muted));}
    }
    async Task SteamGame(Instance item)
    {
        string id=SteamId(item.part.source);
        var body=item.body;
        var request="https://api.steampowered.com/";
        var online=GameData(item,request+"ISteamUserStats/GetNumberOfCurrentPlayers/v1/?appid="+id);
        var news=GameData(item,request+"ISteamNews/GetNewsForApp/v2/?appid="+id+"&count=4&maxlength=100");
        try{await Task.WhenAll(online,news);}catch(Exception){if(item.disposed)return;}
        if(item.disposed)return;
        body.Children.Clear();
        LinkButton(body,"Steam · "+id,"https://store.steampowered.com/app/"+id+"/");
        if(online.Status==TaskStatus.RanToCompletion){
            var stats=json.Deserialize<Dictionary<string,Dictionary<string,int>>>(online.Result)["response"];
            if(stats.ContainsKey("player_count"))StatRow(body,"Сейчас в игре",stats["player_count"].ToString("N0"));
        }
        if(news.Status==TaskStatus.RanToCompletion){
            var app=(Dictionary<string,object>)((Dictionary<string,object>)json.DeserializeObject(news.Result))["appnews"];
            foreach(Dictionary<string,object> story in (object[])app["newsitems"]){
                var url=(string)story["url"];
                if(Https(url))LinkButton(body,(string)story["title"],url);
            }
        }
        if(body.Children.Count==1)body.Children.Add(T("Источник недоступен"));
    }
    async void RefreshGame(Instance item)
    {
        if(item.body.Children.Count==0)item.body.Children.Add(T("…"));
        try{
            if(item.part.kind=="Игра Steam")await SteamGame(item);
            else await PlayerStats(item);
        }catch(Exception ex){
            if(item.disposed)return;
            var failure=ex as WebException;
            var response=failure==null?null:failure.Response as HttpWebResponse;
            int code=response==null?0:(int)response.StatusCode;
            if(response!=null)response.Dispose();
            item.body.Children.Clear();
            item.body.Children.Add(T(code==401 || code==403?"Проверьте ключ FACEIT":code==404?
                "Проверьте игрока и игру":code==429?"Слишком много запросов":"Источник недоступен",13));
            item.body.Children.Add(Small("Источник данных",()=>BeginStudio(item.id)));
        }
    }
}
