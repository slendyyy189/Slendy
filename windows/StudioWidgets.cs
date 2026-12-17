using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Shell
{
    // Retain serialized parts while the optional widget library is paused.
    static bool WidgetsEnabled { get { return false; } }
    static readonly string[][] catalog = {
        new[]{"Системные","Часы","Дата","Календарь","Таймер","Секундомер","Заметки","Список задач","CPU","RAM","Сеть","Быстрые настройки"},
        new[]{"Интернет","Погода","Новости RSS","Быстрые ссылки","Закладки","История","Загрузки","Курсы валют","Веб-панель"},
        new[]{"Мультимедиа","Видеоплеер","Мини-плеер","YouTube","Twitch","Избранные каналы"},
        new[]{"Gaming","Статистика игрока","Игра Steam","FACEIT","Расписание матчей","Результаты матчей","Турниры","Избранные команды","CS2 Match Center","Киберспорт RSS"}
    };
    sealed class Instance : IDisposable
    {
        public string id;
        public Part part;
        public StackPanel body = new StackPanel();
        public bool disposed;
        public Action stop;
        public void Dispose()
        {
            disposed=true;
            if(stop!=null)stop();
            stop=null;
            body.Children.Clear();
        }
        public void Every(int seconds,Action refresh)
        {
            var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(seconds)};
            timer.Tick+=(o,e)=>{if(!disposed)refresh();};
            stop+=timer.Stop;
            refresh();
            timer.Start();
        }
    }
    readonly List<Instance> instances=new List<Instance>();
    readonly Dictionary<string,Action> builders=new Dictionary<string,Action>();
    readonly Dictionary<string,System.Diagnostics.Stopwatch> watches=new Dictionary<string,System.Diagnostics.Stopwatch>();
    bool widgetsOn;
    partial void SuspendWidgets()
    {
        foreach(var item in instances)item.Dispose();
        instances.Clear();
        widgetsOn=false;
        builders.Clear();
    }
    void SyncWidgets()
    {
        bool on=builders.Count!=0 && WindowState!=WindowState.Minimized && board.IsVisible && page=="";
        if(widgetsOn==on)return;
        widgetsOn=on;
        if(!on)
        {
            foreach(var item in instances)item.Dispose();
            instances.Clear();
        }
        else foreach(var build in builders.Values.ToArray())build();
    }
    partial void AddWidgets()
    {
        if(!WidgetsEnabled)return;
        if(!editing)foreach(var key in watches.Keys.Where(id=>!design.parts.ContainsKey(id)).ToArray())watches.Remove(key);
        foreach(var pair in design.parts.Where(p=>p.Value.kind!="" && !p.Value.hidden).ToList())
        {
            var id=pair.Key;
            var part=pair.Value;
            var wrap=new DockPanel {LastChildFill=true,ClipToBounds=true};
            var title=T(WidgetName(part.kind),13,part.color==""?muted:B(part.color));
            if(LinkList(part.kind) && part.text!="")title.Text=part.text;
            title.Margin=new Thickness(4,1,1,5);
            if(part.label)Put(wrap,title,Dock.Top);
            var view=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            wrap.Children.Add(view);
            Float(id,wrap);
            if(part.fill=="") floating[id].Background=panel;
            builders[id]=()=>{
                var item=new Instance{id=id,part=part};
                instances.Add(item);
                view.Content=item.body;
                BuildWidget(item);ApplyWords(id,wrap);
            };
        }
        SyncWidgets();
    }
    Part WidgetDefaults(string kind)
    {
        int count=design.parts.Values.Count(p=>p.kind!="");
        return new Part {kind=kind,width=IsPanel(kind)?480:284,height=IsPanel(kind)?388:kind=="Статистика игрока" || kind=="Игра Steam"?320:kind=="Часы" || kind=="Дата"?104:260,
            padding=10,radius=12,edge=1,x=(count%2==0?.02:.98),y=.04+(count/2%4)*.26,layer=Math.Min(count+1,30)};
    }
    string AddInstance(string kind)
    {
        if(!WidgetsEnabled)return "";
        if(design.parts.Count>=90){Tell("Слишком много компонентов");return "";}
        string id="w"+Guid.NewGuid().ToString("N");
        Edit(()=>design.parts[id]=WidgetDefaults(kind),false);
        Inspect(id);
        return id;
    }
    partial void ExtraLibrary()
    {
        var search=Field();
        search.ToolTip=L("Поиск виджетов");
        var holder=new Grid();
        var prompt=T("Поиск виджетов",13,muted);
        prompt.Margin=new Thickness(10,6,5,6);
        prompt.IsHitTestVisible=false;
        holder.Children.Add(prompt);
        holder.Children.Add(search);
        search.TextChanged+=(o,e)=>prompt.Visibility=search.Text==""?Visibility.Visible:Visibility.Hidden;
        inspector.Children.Add(Box(holder,6,Soft));
        var list=new StackPanel();
        inspector.Children.Add(list);
        Action filter=()=>{
            list.Children.Clear();
            foreach(var category in catalog)
            {
                var entries=category.Skip(1).Where(k=>L(WidgetName(k)).IndexOf(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
                if(entries.Length==0)continue;
                Label(list,category[0]);
                var row=new WrapPanel();
                foreach(string kind in entries)row.Children.Add(Small(WidgetName(kind),()=>AddInstance(kind),"\uE710"));
                list.Children.Add(row);
            }
        };
        search.TextChanged+=(o,e)=>filter();
        filter();
        Label(inspector,"На странице");
    }
    partial void ConfigureService(string id,Part part);
    partial void Service(Instance item);
    partial void ExtraPart(string id,Part part)
    {
        if(part.kind=="")return;
        if(part.kind=="Заметки" || part.kind=="Список задач")
            inspector.Children.Insert(0,Small("Изменить текст",()=>EditNote(part)));
        if(part.kind=="Таймер")Range("Минуты",Duration(part),1,180,n=>{
            part.source=n.ToString();
            var timer=instances.FirstOrDefault(instance=>instance.id==id);
            if(timer!=null && timer.body.Children.Count>0)((TextBlock)timer.body.Children[0]).Text=TimeSpan.FromMinutes(n).ToString();
        });
        if(part.kind=="Часы") inspector.Children.Insert(0,Small("UTC",()=>Edit(()=>part.source=part.source=="UTC"?"":"UTC"),part.source=="UTC"?"\uE73E":"\uE711"));
        ConfigureService(id,part);
        inspector.Children.Add(Small("Показывать название",()=>Edit(()=>part.label=!part.label),part.label?"\uE73E":"\uE711"));
        PaintButton("Цвет текста",part.color,hex=>{
            part.color=hex;
            if(floating.ContainsKey(id))SetInk(floating[id],B(hex));
        });
        inspector.Children.Add(Small("Удалить виджет",()=>{Edit(()=>design.parts.Remove(id),false);Inspect("library");}));
    }
    void SetInk(DependencyObject node,Brush ink)
    {
        if(node is TextBlock)((TextBlock)node).Foreground=ink;
        else for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)SetInk(VisualTreeHelper.GetChild(node,i),ink);
    }
    void EditNote(Part part)
    {
        var value=Write("\uE70F",part.kind,"",part.text);
        if(value==null)return;
        if(value.Length>6000){Tell("Слишком длинный текст");return;}
        if(editing)Edit(()=>part.text=value);
        else {part.text=value;SaveContent();homeKey=null;Render();}
    }
    void SaveContent()
    {
        var next=json.Serialize(design);
        var layout=json.Deserialize<Layout>(json.Serialize(s.layout));
        layout.custom=next;
        if(Raw(window,"interface",0,json.Serialize(layout),"","").StartsWith("!")){Tell("Проверьте параметры");return;}
        designKey=next;
        Change("state");
        foreach(var other in windows.Where(w=>w!=this && !w.editing)){other.Change("state");other.homeKey=null;other.Render();}
    }
    static int Duration(Part part)
    {
        int n;
        return int.TryParse(part.source,out n)?Math.Min(180,Math.Max(1,n)):5;
    }
    void BuildWidget(Instance item)
    {
        var part=item.part;
        var body=item.body;
        string k=part.kind;
        var face=T("",k=="Дата"?18:26,part.color==""?null:B(part.color));
        face.TextWrapping=TextWrapping.Wrap;
        var culture=CultureInfo.GetCultureInfo(locale=="ru"?"ru-RU":locale=="de"?"de-DE":"en-US");
        bool quiet=editing || Gaming || s.mode==2;
        switch(k)
        {
            case "Часы":case "Дата":
                body.Children.Add(face);
                Action tick=()=>face.Text=(part.source=="UTC"?DateTime.UtcNow:DateTime.Now).ToString(k=="Дата"?"D":quiet?"HH:mm":"HH:mm:ss",culture);
                if(editing)tick();else item.Every(quiet||k=="Дата"?30:1,tick);
                break;
            case "Календарь":body.Children.Add(new System.Windows.Controls.Calendar {Language=System.Windows.Markup.XmlLanguage.GetLanguage(culture.Name),SelectedDate=DateTime.Today});break;
            case "Заметки":case "Список задач":
                body.Children.Add(Small("Изменить текст",()=>EditNote(part)));
                if(k=="Заметки"){face.FontSize=14;face.Text=part.text;body.Children.Add(face);break;}
                var tasks=part.text.Split('\n');
                for(int n=0;n<tasks.Length;n++){
                    int index=n;
                    string task=tasks[n].Trim();
                    if(task=="")continue;
                    bool done=task.StartsWith("[x] ");
                    if(done)task=task.Substring(4);
                    var check=new CheckBox {Content=task,IsChecked=done,Foreground=face.Foreground,Margin=M(4)};
                    check.Click+=(o,e)=>{tasks[index]=(check.IsChecked==true?"[x] ":"")+task;part.text=String.Join("\n",tasks);SaveContent();};
                    body.Children.Add(check);
                }
                break;
            case "Таймер":case "Секундомер":
                System.Diagnostics.Stopwatch watch;
                if(editing)watch=new System.Diagnostics.Stopwatch();
                else if(!watches.TryGetValue(item.id,out watch))watches[item.id]=watch=new System.Diagnostics.Stopwatch();
                var clock=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(250)};
                item.stop+=clock.Stop;
                Action display=()=>{
                    var elapsed=k=="Таймер"?TimeSpan.FromMinutes(Duration(part))-watch.Elapsed:watch.Elapsed;
                    if(elapsed.TotalSeconds<=0 && watch.IsRunning && k=="Таймер"){watch.Reset();clock.Stop();Tell("Таймер");elapsed=TimeSpan.Zero;}
                    face.Text=elapsed.ToString(@"hh\:mm\:ss");
                };
                clock.Tick+=(o,e)=>display();
                if(watch.IsRunning)clock.Start();
                display();
                body.Children.Add(face);
                body.Children.Add(Small("Старт / пауза",()=>{if(watch.IsRunning){watch.Stop();clock.Stop();}else{watch.Start();clock.Start();}}));
                body.Children.Add(Small("Сброс",()=>{watch.Reset();clock.Stop();display();}));
                break;
            case "CPU":case "RAM":case "Сеть":
                body.Children.Add(face);
                var sample=new SystemSample();
                Action update=()=>face.Text=sample.Read(k);
                if(quiet && k!="RAM")face.Text=L("Пауза");else if(quiet)update();else item.Every(3,update);
                break;
            case "Быстрые настройки":
                body.Children.Add(Small("Настройки",()=>Open("settings")));
                body.Children.Add(Small("Диспетчер ресурсов",()=>Open("resources")));
                body.Children.Add(Small("Интерфейс",StartEditor));
                break;
            default:Dispatcher.BeginInvoke(new Action(()=>{if(!item.disposed)Service(item);}),DispatcherPriority.Background);break;
        }
    }
    sealed class SystemSample
    {
        [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx([In,Out] uint[] memory);
        long total,idle,bytes;
        DateTime last;
        public string Read(string k)
        {
            try
            {
                if(k=="RAM"){var mem=new uint[16];mem[0]=64;return GlobalMemoryStatusEx(mem)?mem[1]+" %":"—";}
                if(k=="CPU"){
                    long a,b,c;
                    if(!GetSystemTimes(out a,out b,out c))return "—";
                    long delta=b+c-total;
                    string result=total==0||delta<=0?"…":Math.Round(100.0*(1-(a-idle)/(double)delta))+" %";
                    total=b+c;idle=a;return result;
                }
                long current=0;
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                    var data=nic.GetIPStatistics(); current+=data.BytesReceived+data.BytesSent;
                }
                var now=DateTime.UtcNow;
                string rate=last==default(DateTime)?"…":Math.Round(Math.Max(0,current-bytes)/1024/Math.Max(.1,(now-last).TotalSeconds),1)+" KiB/s";
                last=now;bytes=current;return rate;
            }
            catch(Exception){return "—";}
        }
    }
}
