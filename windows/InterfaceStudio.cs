using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

partial class Design
{
    public int version = 1, step = 8, sideWidth, headerHeight, tabWidth = 216;
    public bool guides = true;
    public Dictionary<string, Part> parts = new Dictionary<string, Part>();
}
class Part
{
    public string kind = "", color = "", fill = "", dock = "", group = "", source = "", text = "";
    public double x = -1, y = -1;
    public int width, height, size = 100, alpha = 100, padding, margin, radius = 6, shadow, layer, rank, edge;
    public bool hidden, locked, hover = true, press = true;
}
partial class Shell
{
    Design design = new Design();
    string designKey, selectedPart = "workspace";
    bool editing, pinnedStudio = true;
    StackPanel inspector;
    ScrollViewer properties;
    Border studio, outline;
    readonly List<string> undo = new List<string>(), redo = new List<string>();
    readonly Dictionary<string, FrameworkElement> targets = new Dictionary<string, FrameworkElement>();
    static readonly DependencyProperty PartId = DependencyProperty.RegisterAttached("PartId",typeof(string),typeof(Shell));
    static string IdOf(DependencyObject node) { return (string)node.GetValue(PartId); }
    static string HitId(DependencyObject node)
    {
        while (node is Visual)
        {
            if (IdOf(node) != null) return IdOf(node);
            node = VisualTreeHelper.GetParent(node);
        }
        return "workspace";
    }
    void Register(string id, FrameworkElement element)
    {
        targets[id] = element;
        element.SetValue(PartId,id);
    }
    Part Spec(string key)
    {
        Part part;
        if (!design.parts.TryGetValue(key,out part)) design.parts[key] = part = new Part();
        return part;
    }
    void LoadDesign()
    {
        if (editing || designKey == Shape.custom) return;
        designKey = Shape.custom;
        chromeKey=homeKey=sideKey=null;
        design = ParseDesign(designKey);
    }
    Design ParseDesign(string raw)
    {
        if (String.IsNullOrEmpty(raw)) return new Design();
        try
        {
            var data = json.Deserialize<Design>(raw);
            if (ValidDesign(data)) return data;
        }
        catch (Exception) {}
        return new Design();
    }
    string Snapshot()
    {
        previewLayout.custom = json.Serialize(design);
        return json.Serialize(previewLayout);
    }
    void Record(string before)
    {
        if (before == Snapshot()) return;
        if (undo.Count >= 48) undo.RemoveAt(0);
        undo.Add(before);
        redo.Clear();
    }
    void Edit(Action mutate, bool refresh = true)
    {
        string old = Snapshot();
        mutate();
        Record(old);
        RefreshDesign();
        if (refresh) Inspect(selectedPart);
    }
    void Restore(string state)
    {
        previewLayout = json.Deserialize<Layout>(state);
        design = ParseDesign(previewLayout.custom);
        RefreshDesign();
        Inspect(selectedPart.Length==33 && !design.parts.ContainsKey(selectedPart)?"library":selectedPart);
    }
    void StepHistory(bool forward)
    {
        var from = forward ? redo : undo;
        if (from.Count == 0) return;
        (forward ? undo : redo).Add(Snapshot());
        var state = from.Last();
        from.RemoveAt(from.Count - 1);
        Restore(state);
    }
    void RefreshDesign()
    {
        chromeKey = homeKey = sideKey = null;
        targets.Clear();
        Render();
        DrawOutline(selectedPart);
    }
    void StartEditor() { BeginStudio("workspace"); }
    void BeginStudio(string id)
    {
        if (editing) { Inspect(id); return; }
        if (full) SetFull(false);
        if (flushSlider != null) flushSlider();
        CloseFlyout();
        CloseHints();
        if (picker != null) picker.IsOpen = false;
        page = "";
        previewLayout = json.Deserialize<Layout>(json.Serialize(s.layout));
        design = ParseDesign(previewLayout.custom);
        editing = true;
        undo.Clear();
        redo.Clear();
        var body = new DockPanel();
        var head = new StackPanel { Margin = M(10) };
        var top = new DockPanel();
        Put(top, Mini("\uE8BB","Выйти",StopEditor),Dock.Right);
        Put(top, Mini("\uE718","Закрепить",() => { pinnedStudio = !pinnedStudio; FitStudio(); }),Dock.Right);
        top.Children.Add(T("Interface Studio",19));
        head.Children.Add(top);
        var nav = new WrapPanel();
        nav.Children.Add(Mini("\uE777","Отменить действие",()=>StepHistory(false)));
        nav.Children.Add(Mini("\uE895","Повторить",()=>StepHistory(true)));
        nav.Children.Add(Small("Обзор",()=>Inspect("workspace")));
        nav.Children.Add(Small("Библиотека",()=>Inspect("library")));
        head.Children.Add(nav);
        Put(body,head,Dock.Top);
        var footer = new WrapPanel { Margin=M(8) };
        var save = Small("Сохранить",SaveStudio);
        save.Background = B("#895235");
        save.Foreground = Brushes.White;
        footer.Children.Add(save);
        footer.Children.Add(Small("Отмена",StopEditor));
        footer.Children.Add(Small("Сброс",()=>Edit(ResetDesign)));
        Put(body,footer,Dock.Bottom);
        inspector = new StackPanel { Margin = new Thickness(12,0,12,10) };
        properties = new ScrollViewer { Content=inspector, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        body.Children.Add(properties);
        studio = Box(body,8,Paint("surface",light ? "#FAFAFA" : "#232326"));
        studio.HorizontalAlignment=H.Right;
        studio.Margin=new Thickness(4,44,6,6);
        outline = new Border { HorizontalAlignment=H.Left,VerticalAlignment=V.Top,BorderBrush=accent,
            BorderThickness=M(1.5),IsHitTestVisible=false, Visibility=Visibility.Collapsed };
        rootGrid.Children.Add(outline);
        rootGrid.Children.Add(studio);
        FitStudio();
        RefreshDesign();
        Inspect(id);
        Rise(studio,10,190);
        studio.Focusable = true;
        studio.Focus();
    }
    void FitStudio()
    {
        if (!editing) return;
        studio.Width = Math.Min(370, Math.Max(290, ActualWidth * .4));
        frame.Margin = new Thickness(0,0,pinnedStudio && ActualWidth >= 940 ? studio.Width+10 : 0,0);
    }
    void ResetDesign()
    {
        previewLayout = json.Deserialize<Layout>(Call("defaultLayout"));
        design = new Design();
        selectedPart="workspace";
    }
    void SaveStudio()
    {
        if(!editing) return;
        if(!ValidDesign(design)){Tell("Проверьте параметры");return;}
        var response = Raw(window,"interface",0,Snapshot(),"","");
        if (response.StartsWith("!")) { Tell("Проверьте параметры"); return; }
        Change("state");
        foreach (var other in windows.Where(w=>w!=this && !w.editing)) { other.Change("state"); other.Render(); }
        StopEditor();
    }
    void StopEditor()
    {
        if (!editing) return;
        AbortMove();
        editing=false;
        if (picker!=null) picker.IsOpen=false;
        rootGrid.Children.Remove(outline);
        rootGrid.Children.Remove(studio);
        frame.Margin=M(0);
        previewLayout=null;
        designKey=null;
        undo.Clear();
        redo.Clear();
        inspector=null;
        properties=null;
        studio=outline=null;
        RefreshDesign();
    }
    void DrawOutline(string id)
    {
        FrameworkElement element;
        if (!editing) return;
        outline.Visibility=Visibility.Collapsed;
        if (!targets.TryGetValue(id,out element) || !element.IsVisible || !rootGrid.IsAncestorOf(element)) return;
        var rect=element.TransformToAncestor(rootGrid).TransformBounds(new Rect(element.RenderSize));
        outline.Margin=new Thickness(rect.X,rect.Y,0,0);
        outline.Width=rect.Width;
        outline.Height=rect.Height;
        outline.Visibility=Visibility.Visible;
    }
    string ComponentName(string id)
    {
        if (id=="workspace") return L("Интерфейс");
        if (id=="library") return L("Библиотека");
        if (id=="tools") return L("Панели");
        if (id=="rail") return L("Боковая панель");
        if (id=="top") return L("Верхняя панель");
        if (id=="tabs") return L("Вкладки");
        if (id=="newTab") return L("Новая вкладка");
        if (id=="resources") return L("Диспетчер ресурсов");
        if (design.parts.ContainsKey(id) && design.parts[id].kind!="") return L(design.parts[id].kind);
        if (commandButtons.ContainsKey(id)) return (string)commandButtons[id].ToolTip;
        if (Shape.widgets.Contains(id) || Shape.address.Contains(id)) return SlotName(id);
        return L("Интерфейс");
    }
    void Inspect(string id)
    {
        if(!editing) return;
        var previous=selectedPart;
        double offset=previous==id ? properties.VerticalOffset : 0;
        selectedPart=id;
        inspector.Children.Clear();
        Label(inspector,ComponentName(id));
        if(id=="library") Library();
        else if(id=="workspace") Overview();
        else PartSettings(id);
        properties.ScrollToVerticalOffset(offset);
        DrawOutline(id);
    }
    void Overview()
    {
        Range("Масштаб интерфейса · %",Shape.scale,75,150,v=>{ Shape.scale=v; Scaled(toolbarHost); Scaled(sideHost); Scaled(targets["top"]); });
        Range("Размер значков · %",Shape.icons,70,160,v=>{Shape.icons=v; ScaleIcons(frame);});
        Range("Скругление",Shape.radius,0,24,v=>{Shape.radius=v; Application.Current.Resources["Round"]=new CornerRadius(v*.43);});
        inspector.Children.Add(Small("Анимации",()=>Edit(()=>Shape.motion=!Shape.motion),Shape.motion?"\uE73E":"\uE711"));
        Range("Сетка",design.step,1,32,v=>design.step=v);
        inspector.Children.Add(Small("Направляющие",()=>Edit(()=>design.guides=!design.guides),design.guides?"\uE73E":"\uE711"));
        ExtraOverview();
        BackdropSettings();
        AddSlotEditor(inspector);
    }
    partial void ExtraOverview();
    partial void ExtraLibrary();
    partial void ExtraPart(string id, Part part);
    void Library()
    {
        ExtraLibrary();
        foreach (var key in Shape.widgets.Concat(Shape.commands).Concat(Shape.address).Concat(design.parts.Keys).Distinct())
        {
            var id=key;
            inspector.Children.Add(Small(ComponentName(id),()=>Inspect(id)));
        }
    }
    void ScaleIcons(DependencyObject parent)
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            var icon=child as TextBlock;
            if (icon!=null && icon.FontFamily==Symbols && icon.GetValue(BaseSize)!=null)
                icon.FontSize=(double)icon.GetValue(BaseSize)*Shape.icons/100.0;
            else if (!(child is Microsoft.Web.WebView2.Wpf.WebView2)) ScaleIcons(child);
        }
    }
    static readonly DependencyProperty BaseSize = DependencyProperty.RegisterAttached("BaseSize",typeof(object),typeof(Shell));
    void Range(string title,int value,int low,int high,Action<int> change)
    {
        var row=new DockPanel { Margin=new Thickness(0,5,0,5) };
        var caption=T(title,13);
        caption.Width=132;
        Put(row,caption);
        var number=T(value.ToString(),12,muted);
        number.Width=35;
        number.TextAlignment=TextAlignment.Right;
        Put(row,number,Dock.Right);
        var slider=new Slider {Minimum=low,Maximum=high,Value=value,Foreground=accent,IsMoveToPointEnabled=true,IsSnapToTickEnabled=true};
        AutomationProperties.SetName(slider,L(title));
        string start=null;
        bool queued=false;
        Action apply=()=>{ if (editing && slider.IsLoaded) change((int)slider.Value); };
        Action finish=()=>{if(start!=null && editing){apply();Record(start);start=null;}};
        slider.ValueChanged+=(o,e)=>{
            if(!editing || !slider.IsLoaded) return;
            if(start==null) start=Snapshot();
            number.Text=((int)slider.Value).ToString();
            if(!slider.IsMouseCaptureWithin) { finish();return; }
            if(queued) return;
            queued=true;
            Dispatcher.BeginInvoke(new Action(()=>{queued=false;if(start!=null) apply();}),DispatcherPriority.Render);
        };
        slider.LostMouseCapture+=(o,e)=>finish();
        slider.PreviewMouseLeftButtonUp+=(o,e)=>finish();
        row.Children.Add(slider);
        inspector.Children.Add(row);
    }
    bool OptionalPart(string id)
    {
        return id!="menu" && id!="address" && id!="connection" && id!="field" && id!="rail" &&
               id!="tabs" && id!="top" && id!="tools" && id!="workspace";
    }
    void PartSettings(string id)
    {
        var part=Spec(id);
        if(OptionalPart(id)) inspector.Children.Add(Small(part.hidden?"Показать":"Скрыть элемент",()=>Edit(()=>part.hidden=!part.hidden)));
        inspector.Children.Add(Small(part.locked?"Разблокировать":"Закрепить",()=>Edit(()=>part.locked=!part.locked)));
        FrameworkElement target;
        if(targets.TryGetValue(id,out target))
        {
            Range("Прозрачность",part.alpha,20,100,v=>{part.alpha=v;target.Opacity=v*.01;});
            if(id=="rail") Range("Ширина", (int)SideWidth,48,350,v=>{design.sideWidth=v;sideHost.Width=SideWidth;});
            if(id=="top") Range("Высота",(int)HeaderHeight,36,72,v=>{design.headerHeight=v;target.Height=v;});
            if(id=="tabs") Range("Ширина вкладок",design.tabWidth,100,340,v=>{design.tabWidth=v;RefreshTabs();});
            Range("Тень",part.shadow,0,24,v=>{part.shadow=v;ApplyShadow(target,part);});
            if(target is Button)
            {
                var button=(Button)target;
                Range("Отступ",part.margin,0,12,v=>{part.margin=v;button.Margin=M(v);});
                Range("Внутренний отступ",part.padding,0,10,v=>{part.padding=v;button.Padding=M(v);});
                Range("Размер значков · %",part.size,70,160,v=>{part.size=v;StyleIcon(button,part);});
                PaintButton("Цвет значка",part.color,hex=>{part.color=hex;StyleIcon(button,part);});
                PaintButton("Фон",part.fill,hex=>{part.fill=hex;button.Background=B(hex);});
            }
        }
        PlacementSettings(id,part);
        ExtraPart(id,part);
        inspector.Children.Add(Small("Сбросить элемент",()=>Edit(()=>{
            if(id=="rail") design.sideWidth=0;
            if(id=="top") design.headerHeight=0;
            if(id=="tabs") design.tabWidth=216;
            var defaults=part.kind==""?new Part():WidgetDefaults(part.kind);
            defaults.source=part.source;defaults.text=part.text;design.parts[id]=defaults;
        })));
    }
    void PaintButton(string title,string current,Action<string> apply)
    {
        Button b=null;
        b=Small(title,()=>{
            var start=Snapshot();
            PickColor(b,title,String.IsNullOrEmpty(current)?s.accent:current,hex=>{apply(hex);Record(start);start=Snapshot();},null,apply);
        });
        inspector.Children.Add(b);
    }
    void ApplyShadow(FrameworkElement element,Part part)
    {
        element.Effect=part.shadow==0 || !Motion ? null : new DropShadowEffect { BlurRadius=part.shadow, ShadowDepth=2,Opacity=.38 };
    }
    void StyleIcon(Button button,Part part)
    {
        var icon=button.Content as TextBlock;
        if(icon==null) return;
        if (icon.GetValue(BaseSize)!=null) icon.FontSize=(double)icon.GetValue(BaseSize)*Shape.icons*part.size/10000.0;
        if(!String.IsNullOrEmpty(part.color)) icon.Foreground=B(part.color);
    }
    void StylePart(string id, FrameworkElement element)
    {
        Register(id,element);
        Part part;
        if(!design.parts.TryGetValue(id,out part)) return;
        if(part.hidden && OptionalPart(id)) element.Visibility=Visibility.Collapsed;
        element.Opacity=part.alpha*.01;
        ApplyShadow(element,part);
        var button=element as Button;
        if(button==null)return;
        if(part.margin!=0)button.Margin=M(part.margin);
        if(part.padding!=0)button.Padding=M(part.padding);
        if(!String.IsNullOrEmpty(part.fill))button.Background=B(part.fill);
        StyleIcon(button,part);
    }
    void InstallStudio()
    {
        frame.PreviewMouseRightButtonUp+=(o,e)=>{
            string id=HitId(e.OriginalSource as DependencyObject);
            if(id=="workspace" || editing || e.OriginalSource is TextBox) return;
            e.Handled=true;
            Action open=()=>BeginStudio(id);
            var entries=new List<object>{"Настроить элемент",open,"Переместить элемент",open,"Изменить размер",open};
            if(OptionalPart(id))entries.AddRange(new object[]{"Скрыть элемент",(Action)(()=>{BeginStudio(id);Edit(()=>Spec(id).hidden=true);})});
            entries.AddRange(new object[]{"Настроить весь интерфейс",(Action)StartEditor});
            DropMenu(frame,entries.ToArray(),false);
        };
        frame.PreviewMouseLeftButtonDown+=(o,e)=>{
            if(!editing) return;
            e.Handled=true;
            string id=HitId(e.OriginalSource as DependencyObject);
            if(id!=selectedPart) Inspect(id);
            StartMove(id,e);
        };
        frame.PreviewMouseMove+=(o,e)=>{if(editing && !frame.IsMouseCaptured)DrawOutline(HitId(e.OriginalSource as DependencyObject));};
        frame.PreviewMouseMove+=(o,e)=>{if(editing && frame.IsMouseCaptured)DragPreview(e.GetPosition(rootGrid));};
        frame.PreviewMouseLeftButtonUp+=(o,e)=>{if(editing && dragId!=null){e.Handled=true;FinishMove(e.GetPosition(rootGrid));}};
        frame.LostMouseCapture+=(o,e)=>{if(dragId!=null)AbortMove();};
        board.SizeChanged+=(o,e)=>{foreach(var key in floating.Keys)Position(key);};
        SizeChanged+=(o,e)=>FitStudio();
    }
    partial void StartMove(string id,MouseButtonEventArgs e);
}
