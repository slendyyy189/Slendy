using System;
using System.IO;
using System.Windows.Input;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
class Probe {
 [STAThread] static void Main(){
 var profile="QAStudio"+Guid.NewGuid().ToString("N").Substring(0,8);
 var replay=Environment.GetEnvironmentVariable("QA_REOPEN");
 if(!String.IsNullOrEmpty(replay) && System.Text.RegularExpressions.Regex.IsMatch(replay,"^QAStudio[a-f0-9]{8}$"))profile=replay;
 var a=new Application();
 a.Resources=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(typeof(Shell).Assembly.GetManifestResourceStream("style.xaml"));
 a.DispatcherUnhandledException+=(o,e)=>{Console.WriteLine(e.Exception);Environment.Exit(1);};
 a.Run(Shell.ProbeWindow(profile));}
}
partial class Shell {
 static string qa=Environment.GetEnvironmentVariable("QA_FOLDER");
 public static Shell ProbeWindow(string profile){
 string dir=Path.Combine(ProfilesFolder,profile);Directory.CreateDirectory(dir);
 var app=new Shell(profile,false,dir,0);
 app.Loaded+=async (o,e)=>{await Task.Delay(420);try{await app.CheckStudio(int.Parse(Environment.GetEnvironmentVariable("STUDIO_STAGE")));Console.WriteLine("OK "+profile);}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}finally{app.Close();}};
 return app;
 }
 static IEnumerable<T> Desc<T>(DependencyObject obj) where T:DependencyObject{
 if(obj is T) yield return (T)obj;
 for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)foreach(var node in Desc<T>(VisualTreeHelper.GetChild(obj,i)))yield return node;
 }
 static void Check(bool test,string name){if(!test)throw new Exception(name); Console.WriteLine(name);}
 void Shot(string file){
 var img=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
 img.Render(rootGrid);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));using(var stream=File.Create(Path.Combine(qa,file+".png")))encoder.Save(stream);}
 async Task CheckStudio(int phase){
 if(phase==99){if(!WidgetsEnabled)Check(design.parts.Values.Any(p=>p.text=="hidden-test") && instances.Count==0,"hidden data retained after restart");Check(Spec("menu").dock=="north" && docks["north"].IsAncestorOf(menuButton),"restart retained dock");return;}
 Show("layout");await Task.Delay(320);panelView.ScrollToVerticalOffset(92);UpdateLayout();
 var slider=Desc<Slider>(panelBox).First(x=>x.Maximum==160);
 var old=panelView.VerticalOffset;
 slider.Value=135;await Task.Delay(120);
 Console.WriteLine("preview="+Shape.icons+" offset="+old+"->"+panelView.VerticalOffset);
 Check(Shape.icons==135 && slider.IsLoaded && panelView.VerticalOffset==old,"live slider and scroll");
 await Task.Delay(420);Check(slider.IsLoaded && panelView.VerticalOffset==old,"same control after commit");
 StartEditor();await Task.Delay(300);Check(studio.IsVisible,"opened Studio");
 Inspect("search");await Task.Delay(130);
 var widthSearch=Desc<Slider>(inspector).First(v=>v.Maximum==1400);
 var heightSearch=Desc<Slider>(inspector).First(v=>v.Maximum==180);
 widthSearch.Value=435;heightSearch.Value=74;await Task.Delay(110);
 Check(targets["search"].ActualWidth==435 && targets["search"].ActualHeight==74,"inline search dimensions");
 Inspect("tiles");await Task.Delay(130);
 var overall=Desc<Slider>(inspector).First(v=>v.Maximum==140);
 var font=Desc<Slider>(inspector).First(v=>v.Maximum==155);
 var originalTiles=targets["tiles"];
 overall.Value=60;await Task.Delay(110);font.Value=120;await Task.Delay(110);
 Check(originalTiles==targets["tiles"] && Desc<TextBlock>(originalTiles).Any(t=>Math.Abs(t.FontSize-15.6)<.01),"font updates immediately after minimum tile size");
 SaveStudio();await Task.Delay(160);
 Check(targets["search"].ActualWidth==435 && targets["search"].ActualHeight==74 && Shape.tile==60 && Spec("tiles").font==120,"saved dimensions");
 StartEditor();Edit(ResetDesign);
 Inspect("top");var height=Desc<Slider>(inspector).First(v=>v.Maximum==72);
 await Task.Delay(150);height.CaptureMouse();height.Value=60;await Task.Delay(120);Check(targets["top"].ActualHeight==60 && height.IsLoaded && height.IsMouseCaptureWithin,"live during capture");height.ReleaseMouseCapture();
 StepHistory(false);Check(design.headerHeight==0,"undo");StepHistory(true);Check(design.headerHeight==60,"redo");
 StopEditor();Check(design.headerHeight==0,"cancel");
 BeginStudio("menu");await Task.Delay(150);
 foreach(string key in new[]{"menu","history"}){
   Inspect(key);await Task.Delay(95);
   var hover=BoundsOf(docks["north"]);
   var drop=new Point(hover.Left+200,hover.Top+8);
   Check(targets[key].IsVisible,"visible "+key);
   if(key=="history")Check(sideHost.IsAncestorOf(targets[key]),"history starts in rail");
   StartMove(key,new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left));
   DragPreview(drop);FinishMove(drop);await Task.Delay(130);
 }
 Check(docks["north"].IsAncestorOf(menuButton) && docks["north"].IsAncestorOf(commandButtons["history"]),"two commands docked");
 PlaceFree("logo",new Rect(260,300,180,180));await Task.Delay(140);
 Check(floating["logo"].ActualWidth==180,"free placement");
 Width=960;await Task.Delay(250);Check(BoundsOf(floating["logo"]).Right<=BoundsOf(board).Right+1,"resize");
 SaveStudio();await Task.Delay(240);
 menuButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(140);
 Check(flyout=="menu","menu after save");CloseFlyout();
 BeginStudio("workspace");Edit(ResetDesign);SaveStudio();
 Check(design.parts.Count==0,"reset");Width=1400;
 StartEditor();ChooseBackground(Path.Combine(assets,"polar.jpg"));await Task.Delay(400);
 Check(wallpaper!=null && wallpaper.Source!=null && wallpaper.Tag.ToString().Contains("polar.jpg"),"local wallpaper");
 design.saturation=35;design.blur=8;TintWall();Check(monochrome!=null && wallpaper.Effect!=null,"image effects");
 s.mode=2;TintWall();Check(monochrome==null && wallpaper.Effect==null,"ultra lite");s.mode=1;StopEditor();
 if(!WidgetsEnabled){
   var prompt=Dispatcher.BeginInvoke(new Action(()=>{
     var dialog=OwnedWindows.OfType<Window>().First();
     var buttons=Desc<Button>(dialog).ToList();
     var later=buttons.FirstOrDefault(b=>Convert.ToString(b.Content)==L("Позже"));
     if(later==null){dialog.DialogResult=false;return;}
     Check(buttons.Any(b=>Convert.ToString(b.Content)==L("Скачать сейчас")),"update actions");
     later.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   }),DispatcherPriority.ApplicationIdle);
   Check(!OfferUpdate(new Version("0.6.4")),"postpone update");
   await prompt.Task;
   StartEditor();
   string oldWidget="w"+Guid.NewGuid().ToString("N");
   Edit(()=>design.parts[oldWidget]=new Part{kind="Заметки",text="hidden-test",width=240,height=110,x=.2,y=.3});
   Inspect("library");await Task.Delay(150);
   Check(!floating.ContainsKey(oldWidget) && instances.Count==0 && !Desc<TextBox>(inspector).Any() &&
         !Desc<Button>(inspector).Any(b=>AutomationProperties.GetName(b)==L("Заметки")),"widget library and saved widgets paused");
   Check(targets.ContainsKey("search") && targets.ContainsKey("tiles"),"home controls retained");
   Edit(ResetDesign);Check(Spec(oldWidget).text=="hidden-test","reset retains paused data");
   var layoutFile=ProfileData(true);ReadProfile(layoutFile,false);
   Check(Spec(oldWidget).text=="hidden-test","portable import retains paused data");
 }else{
 StartEditor();Inspect("library");
 string w1=AddInstance("Заметки"),w2=AddInstance("Заметки");
 Edit(()=>Spec(w1).text="one");
 PlaceFree(w2,new Rect(222,222,210,118));await Task.Delay(130);
 Console.WriteLine("instances {0} px {1} width {2} board {3}",instances.Count,floating[w2].ActualWidth,Spec(w2).width,board.IsVisible);Check(instances.Count==2 && Spec(w2).text=="" && floating[w2].ActualWidth==210,"independent widgets and resize");
 Edit(()=>{foreach(var kind in catalog[0].Skip(1))design.parts["w"+Guid.NewGuid().ToString("N")]=WidgetDefaults(kind);});
 SaveStudio();await Task.Delay(280);Check(instances.Count==13 && Spec(w1).text=="one","saved local catalog");
 var previousItems=instances.ToArray();board.Visibility=Visibility.Collapsed;await Task.Delay(100);
 Check(instances.Count==0 && previousItems.All(i=>i.disposed),"inactive widgets disposed");board.Visibility=Visibility.Visible;
 StartEditor();Edit(ResetDesign);SaveStudio();Check(instances.Count==0,"widgets removed");
 StartEditor();
 string met=AddInstance("Погода");string yt=AddInstance("YouTube");
 Edit(()=>{Spec(met).source="52.52,13.41";Spec(yt).source="M7lc1UVf-VE";});
 SaveStudio();await Task.Delay(4800);
 var weatherText=String.Join(" ",Desc<TextBlock>(floating[met]).Select(t=>t.Text));
 Console.WriteLine(weatherText);
 var videoView=instances.First(i=>i.id==yt).body.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().FirstOrDefault();
 Check(videoView!=null && videoView.CoreWebView2!=null,"WebView2 initialized");
 var core=videoView.CoreWebView2;
 var frameUrl=await core.ExecuteScriptAsync("document.querySelector('iframe')?.src");
 Console.WriteLine(frameUrl);
 Check(frameUrl.Contains("youtube.com/embed/") && !core.Settings.AreHostObjectsAllowed && !core.Settings.IsWebMessageEnabled && core.Profile.IsInPrivateModeEnabled,"embed private & bridge off");
 Check(weatherText.Contains("°C"),"Open-Meteo live");
 Check(!ValidSource("Веб-панель","file:///local") && !ValidSource("YouTube","javascript:") && !ValidSource("Погода","400,500"),"reject invalid sources");
 Check(!core.Settings.IsGeneralAutofillEnabled && !core.Settings.IsPasswordAutosaveEnabled && !core.Settings.AreDevToolsEnabled,"panel restrictions");
 string playerResult="";
 core.FrameCreated+=(sender,eventArgs)=>{
  eventArgs.Frame.NavigationCompleted+=(frameOwner,nav)=>playerResult=nav.IsSuccess?"loaded":nav.WebErrorStatus.ToString();
 };
 core.Reload();
 for(int n=0;n<40 && playerResult=="";n++)await Task.Delay(150);
 Console.WriteLine("YouTube child navigation "+playerResult);
 Check(playerResult=="loaded","YouTube frame loaded");
 StartEditor();Edit(ResetDesign);
 string live=AddInstance("Twitch"), feed=AddInstance("Новости RSS"), rates=AddInstance("Курсы валют");
 Edit(()=>{Spec(live).source="twitch";Spec(feed).source="https://feeds.bbci.co.uk/news/world/rss.xml";});
 SaveStudio();await Task.Delay(4000);
 var twitch=instances.First(i=>i.id==live).body.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().First().CoreWebView2;
 string twitchUrl=await twitch.ExecuteScriptAsync("document.querySelector('iframe')?.src");
 Check(twitchUrl.Contains("player.twitch.tv/") && twitchUrl.Contains("parent=widgets.slendy.invalid"),"Twitch player and parent");
 Check(instances.First(i=>i.id==feed).body.Children.OfType<Button>().Any(),"live RSS");
 Check(instances.First(i=>i.id==rates).body.Children.OfType<TextBlock>().Any(l=>l.Text.Contains("USD")),"live ECB rates");
 s.mode=2;homeKey=null;Render();await Task.Delay(200);
 Check(!instances.Any(i=>i.body.Children.OfType<Microsoft.Web.WebView2.Wpf.WebView2>().Any()),"Ultra Lite releases web panels");
 s.mode=1;
 StartEditor();Edit(ResetDesign);SaveStudio();
 StartEditor();
 var statsId=AddInstance("Статистика игрока");
 Check(Desc<Button>(inspector).Any(b=>(string)b.ToolTip==FacePortal),"official API link");
 var oldWindows=windows.ToArray();
 bool clicked=false;
 var portalClick=Dispatcher.BeginInvoke(new Action(()=>{
   var dialog=OwnedWindows.OfType<Window>().First();
   var link=Desc<Button>(dialog).FirstOrDefault(b=>(string)b.ToolTip==FacePortal);
   if(link==null){dialog.DialogResult=false;return;}
   clicked=true;link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }),DispatcherPriority.ApplicationIdle);
 FaceAccess();await portalClick.Task;await Task.Delay(750);
 var portal=windows.FirstOrDefault(w=>!oldWindows.Contains(w));
 Check(clicked && portal!=null && portal.s.Active.url.StartsWith(FacePortal) && editing,"key dialog opens official portal without losing draft");
 portal.Close();
 var sampleChoice=new Instance();
 GameChoices(sampleChoice,new[]{"cs2","another_game"},"cs2");
 Check(sampleChoice.body.Children.Count==1,"multiple games share selector");
 var example=new StackPanel();
 MatchSummary(example,"{\"items\":[{\"stats\":{\"Kills\":\"20\",\"Deaths\":\"10\",\"Result\":\"1\"}}]}");
 Check(Desc<TextBlock>(example).Any(t=>t.Text=="2.00"),"K/D renderer fixture");
 Check(ValidSource("Статистика игрока","nick|cs2") && !ValidSource("Статистика игрока","x|../"),"game selection validation");
 Edit(ResetDesign);
 var steamId=AddInstance("Игра Steam");
 Edit(()=>Spec(steamId).source=SteamId("https://store.steampowered.com/app/570/Dota_2/"));
 SaveStudio();await Task.Delay(3500);
 var steamBody=instances.First(i=>i.id==steamId).body;
 Console.WriteLine(String.Join(" ",Desc<TextBlock>(steamBody).Select(t=>t.Text)));
 Check(steamBody.Children.OfType<Button>().Count()>1 && Desc<TextBlock>(steamBody).Any(t=>t.Text==L("Сейчас в игре")),"live Steam news and player count");
 StartEditor();Edit(ResetDesign);
 var digital=AddInstance("Часы");
 Edit(()=>Spec(digital).hidden=true);
 Check(instances.Count==0 && !floating.ContainsKey(digital),"hidden clock suspended");
 StepHistory(false);Check(instances.Count==1,"restore clock");
 Edit(ResetDesign);
 Check(s.keys["interface"]=="Ctrl+Shift+F2","shortcut registered");
 var card=AddInstance("Заметки");Edit(()=>{Spec(card).text="private_note";Spec(card).group="private_group";Spec(card).source="private_source";design.theme=1;design.background=Path.Combine(assets,"polar.jpg");});
 var named=ProfileData(true);var exported=ProfileData(false);
 Check(!exported.Contains("private_") && !exported.Contains("polar.jpg") && named.Contains("private_note"),"export omits private fields");
 Directory.CreateDirectory(DesignsFolder);
 var stored=Path.Combine(DesignsFolder,"ui-Work.json");
 AtomicProfile(stored,named);AtomicProfile(stored,named);
 Edit(ResetDesign);LoadProfileFile(stored,true);Check(Spec(card).text=="private_note" && light,"local profile");
 ReadProfile(exported,false);Check(Spec(card).text=="" && design.background=="","portable import");
 bool caught=false;try{ReadProfile("{}",false);}catch(InvalidDataException){caught=true;}Check(caught,"bad layout rejected");
 Check(ParseDesign("{\"fit\":19}").fit==2,"corrupt appearance fallback");
 StepHistory(false);StepHistory(false);Check(!design.parts.ContainsKey(card),"multiple undo");
 StepHistory(true);Check(design.parts.ContainsKey(card),"redo profile");
 foreach(var lang in new[]{"en","de","ru"}){s.lang=lang;LoadTranslations();Inspect("library");Check(L("Погода")==(lang=="en"?"Weather":lang=="de"?"Wetter":"Погода"),"catalog "+lang);}
 }
 Edit(ResetDesign);SetDock("menu","north",0);SaveStudio();
 await Task.Delay(1300);
 ContextMenu menu=null;
 EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler((sender,e)=>menu=(ContextMenu)sender));
 menuButton.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.PreviewMouseUpEvent});
 await Task.Delay(180);
 Check(menu!=null && menu.IsOpen,"right click popup");
 menu.IsOpen=false;((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
 await Task.Delay(320);Check(editing && selectedPart=="menu","right click edit");
 Inspect("workspace");await Task.Delay(250);Shot("studio-overview");
 foreach(string group in new[]{"commands","header","address","sections","menu","widgets"}){editorGroup=group;Inspect("workspace");}
 Inspect("library");await Task.Delay(240);Shot("studio-catalog");
 Inspect("logo");await Task.Delay(170);
 var logoRect=BoundsOf(targets["logo"]);
 StartMove("logo",new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left));
 dragOrigin=new Point(logoRect.X+20,logoRect.Y+20);resizing=false;
 var watch=System.Diagnostics.Stopwatch.StartNew();
 var gaps=new List<double>();
 var pos=dragOrigin;
 double lastFrame=0;
 for(int f=1;f<=55;f++){
  pos=new Point(dragOrigin.X+f*2,dragOrigin.Y+f);
  DragPreview(pos);
  await Dispatcher.Yield(DispatcherPriority.Background);
  await Task.Delay(16);
  var now=watch.Elapsed.TotalMilliseconds;gaps.Add(now-lastFrame);lastFrame=now;
 }
 Check(ghost!=null,"drag preview");FinishMove(pos);await Task.Delay(220);
 Check(floating.ContainsKey("logo"),"drag committed");
 Console.WriteLine("55 steps ms median/p95/max {0:0.0}/{1:0.0}/{2:0.0}",gaps.OrderBy(x=>x).ElementAt(27),gaps.OrderBy(x=>x).ElementAt(52),gaps.Max());
 Width=798;await Task.Delay(270);Check(address.ActualWidth>40 && menuButton.IsVisible,"narrow window");Width=1400;
 StopEditor();
 int tabCount=s.tabs.Length;
 var local=Path.Combine(root,"qa-page.html");
 File.WriteAllText(local,"<title>StudioQA</title><a download='qa-file.txt' href='data:text/plain,SlendyTest'>file</a>");
 New(new Uri(local).AbsoluteUri);
 for(int n=0;n<40 && (Core==null || Core.DocumentTitle!="StudioQA");n++)await Task.Delay(160);
 Check(Core!=null && Core.DocumentTitle=="StudioQA" && s.tabs.Length==tabCount+1,"tab and navigation");
 var output=Path.Combine(root,"qa-file.txt");
 s.preferences.ask_download=false;
 Core.DownloadStarting+=(source,e)=>{e.ResultFilePath=output;e.Handled=true;};
 await Core.ExecuteScriptAsync("document.querySelector('a').click()");
 for(int n=0;n<35 && !File.Exists(output);n++)await Task.Delay(170);
 await Task.Delay(280);
 Check(File.Exists(output) && File.ReadAllText(output)=="SlendyTest","download");
 CloseTab(s.current);await Task.Delay(300);Check(s.tabs.Length==tabCount,"tab closed");
 }
}
