using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;

partial class Shell
{
    readonly Canvas board = new Canvas { ClipToBounds=true };
    readonly Dictionary<string,FrameworkElement> docks = new Dictionary<string,FrameworkElement>();
    readonly Dictionary<string,Button> extras = new Dictionary<string,Button>();
    readonly Dictionary<string,Border> floating = new Dictionary<string,Border>();
    string dragId;
    Point dragOrigin;
    Rect dragBounds;
    Border ghost;
    bool resizing;
    readonly string[] zones = { "north","south","west","east","extra" };
    readonly string[] zoneTitles = { "Сверху","Снизу","Слева","Справа","Доп. панель" };
    bool CanFloat(string id) { return Shape.widgets.Contains(id) || (design.parts.ContainsKey(id) && design.parts[id].kind!=""); }
    bool Detached(string id) { return design.parts.ContainsKey(id) && !String.IsNullOrEmpty(design.parts[id].dock); }
    bool MovableCommand(string id) { return commandButtons.ContainsKey(id) || id=="resources" || id=="newTab"; }
    partial void AddWidgets();
    partial void SuspendWidgets();
    void ClearBoard()
    {
        SuspendWidgets();
        homeBase.Children.Remove(board);
        foreach(var id in floating.Keys)targets.Remove(id);
        floating.Clear();
        board.Children.Clear();
    }
    void BuildDocks()
    {
        extras.Clear();
        docks.Clear();
        extras["resources"]=TopIcon("\uE9D9","Диспетчер ресурсов",()=>Open("resources"));
        extras["newTab"]=TopIcon("\uE710","Новая вкладка · Ctrl+T",()=>New());
        foreach (var item in extras) if (Detached(item.Key)) StylePart(item.Key,item.Value);
        foreach (var zone in zones)
        {
            var ids=design.parts.Where(p=>p.Value.dock==zone && MovableCommand(p.Key)).OrderBy(p=>p.Value.rank).Select(p=>p.Key).ToList();
            if (ids.Count==0 && !editing) continue;
            bool vertical=zone=="west" || zone=="east";
            var group=new StackPanel { Orientation=vertical?Orientation.Vertical:Orientation.Horizontal,Background=Soft };
            foreach(string id in ids)
            {
                var button=extras.ContainsKey(id)?extras[id]:commandButtons[id];
                if(button.Parent!=null)continue;
                group.Children.Add(button);
            }
            if(editing)
            {
                var hint=T(zoneTitles[Array.IndexOf(zones,zone)],11,muted);
                hint.Margin=M(6);
                if(vertical)hint.LayoutTransform=new RotateTransform(-90);
                group.Children.Add(hint);
            }
            var host=new ScrollViewer {Content=group, VerticalScrollBarVisibility=vertical?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility=vertical?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto,Focusable=false };
            if(vertical)host.Width=46;
            else host.MaxHeight=52;
            docks[zone]=host;
            Put(frame,host,zone=="west"?Dock.Left:zone=="east"?Dock.Right:zone=="south"?Dock.Bottom:Dock.Top);
        }
    }
    void SetDock(string id,string zone,int index)
    {
        Edit(()=>{
            var part=Spec(id);
            var order=design.parts.Where(p=>p.Value.dock==zone && p.Key!=id).OrderBy(p=>p.Value.rank).Select(p=>p.Value).ToList();
            order.Insert(Math.Min(index,order.Count),part);
            part.dock=zone;
            for(int i=0;i<order.Count;i++)order[i].rank=i;
        });
    }
    void Float(string id,FrameworkElement content)
    {
        var part=Spec(id);
        var holder=new Border { Child=(id=="logo" || id=="clock" || id=="tiles")?(UIElement)new Viewbox{Child=content}:content,Background=Brushes.Transparent,ClipToBounds=true };
        if (part.fill!="")holder.Background=B(part.fill);
        holder.CornerRadius=new CornerRadius(part.radius);
        holder.Padding=M(part.padding);
        holder.BorderThickness=M(part.edge);
        holder.BorderBrush=line;
        holder.Opacity=part.alpha*.01;
        ApplyShadow(holder,part);
        content.Margin=M(0);
        content.HorizontalAlignment=H.Stretch;
        content.VerticalAlignment=V.Stretch;
        if(content is Border) {content.Width=double.NaN;content.Height=double.NaN;}
        floating[id]=holder;
        Register(id,holder);ApplyWords(id,holder);
        board.Children.Add(holder);
        Position(id);
        if(Motion && part.kind!="" && !editing)holder.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,holder.Opacity,TimeSpan.FromMilliseconds(185)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop,EasingFunction=Smooth});
    }
    void Position(string id)
    {
        Border holder;
        if(!floating.TryGetValue(id,out holder))return;
        var part=Spec(id);
        holder.Width=Math.Min(board.ActualWidth,Math.Max(50,part.width));
        holder.Height=Math.Min(board.ActualHeight,Math.Max(32,part.height));
        Canvas.SetLeft(holder,Math.Max(0,board.ActualWidth-holder.Width)*Math.Max(0,Math.Min(1,part.x)));
        Canvas.SetTop(holder,Math.Max(0,board.ActualHeight-holder.Height)*Math.Max(0,Math.Min(1,part.y)));
        System.Windows.Controls.Panel.SetZIndex(holder,part.layer);
    }
    static double Unit(double value,double limit) {return Math.Max(0,Math.Min(1,value/Math.Max(1,limit)));}
    Rect BoundsOf(FrameworkElement element)
    {
        return element.TransformToAncestor(rootGrid).TransformBounds(new Rect(element.RenderSize));
    }
    void PlaceFree(string id, Rect rect)
    {
        var surface=BoundsOf(board);
        Edit(()=>{
            var part=Spec(id);
            double x=Unit(rect.X-surface.X,surface.Width-rect.Width);
            double y=Unit(rect.Y-surface.Y,surface.Height-rect.Height);
            if(part.x>=0 && part.group!="")foreach(var other in design.parts.Values.Where(v=>v!=part && v.group==part.group && !v.locked && v.x>=0))
            {
                other.x=Unit(other.x+x-part.x,1);
                other.y=Unit(other.y+y-part.y,1);
            }
            part.x=x;
            part.y=y;
            part.width=(int)Math.Max(50,rect.Width);
            part.height=(int)Math.Max(32,rect.Height);
        });
    }
    partial void StartMove(string id,MouseButtonEventArgs e)
    {
        FrameworkElement element;
        if(id=="workspace" || !targets.TryGetValue(id,out element) || !element.IsVisible || Spec(id).locked)return;
        dragOrigin=e.GetPosition(rootGrid);
        dragBounds=BoundsOf(element);
        resizing=CanFloat(id) && (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)||
                 (dragBounds.Right-dragOrigin.X<18 && dragBounds.Bottom-dragOrigin.Y<18));
        dragId=id;
        frame.CaptureMouse();
    }
    double Snap(double point,double max)
    {
        if(design.step>1)point=Math.Round(point/design.step)*design.step;
        if(design.guides)foreach(double edge in new[]{0,max*.5,max})if(Math.Abs(point-edge)<10)return edge;
        return Math.Max(0,Math.Min(max,point));
    }
    Rect Proposed(Point point)
    {
        var delta=point-dragOrigin;
        var area=BoundsOf(board);
        var r=dragBounds;
        if(resizing)
        {
            r.Width=Math.Max(54,r.Width+delta.X);
            r.Height=Math.Max(36,r.Height+delta.Y);
        }
        else r.Offset(delta);
        if(CanFloat(dragId))
        {
            r.Width=Math.Min(area.Width,r.Width);
            r.Height=Math.Min(area.Height,r.Height);
            r.X=area.X+Snap(r.X-area.X,area.Width-r.Width);
            r.Y=area.Y+Snap(r.Y-area.Y,area.Height-r.Height);
        }
        return r;
    }
    void DragPreview(Point point)
    {
        if(dragId==null || (point-dragOrigin).Length<4 && ghost==null)return;
        if(ghost==null)
        {
            ghost=new Border {HorizontalAlignment=H.Left,VerticalAlignment=V.Top,IsHitTestVisible=false,
                Background=new VisualBrush(targets[dragId]),BorderBrush=accent,BorderThickness=M(2),Opacity=.84};
            rootGrid.Children.Add(ghost);
            ghost.RenderTransform=new TranslateTransform();
        }
        var r=Proposed(point);
        ghost.Width=r.Width;
        ghost.Height=r.Height;
        var translate=(TranslateTransform)ghost.RenderTransform;
        translate.X=r.X;translate.Y=r.Y;
        foreach(var dock in docks.Values) dock.Opacity=BoundsOf(dock).Contains(point)?1:.65;
        if(CanFloat(dragId))
        {
            var area=BoundsOf(board);
            outline.Visibility=Visibility.Visible;
            outline.Margin=new Thickness(area.X,r.Top,0,0);
            outline.Width=area.Width;
            outline.Height=r.Height;
            outline.Opacity=design.guides ? .5 : 0;
        }
    }
    void AbortMove()
    {
        if(ghost!=null)rootGrid.Children.Remove(ghost);
        ghost=null;
        dragId=null;
        foreach(var dock in docks.Values)dock.Opacity=1;
        if(outline!=null)outline.Opacity=1;
        if(frame.IsMouseCaptured)frame.ReleaseMouseCapture();
    }
    void FinishMove(Point point)
    {
        var id=dragId;
        if(id==null)return;
        bool moved=ghost!=null;
        Rect result=Proposed(point);
        AbortMove();
        if(!moved)return;
        if(CanFloat(id)){PlaceFree(id,result);return;}
        if(id=="address" || id=="tools"){Edit(()=>Shape.toolbar=point.Y<ActualHeight/2?0:1);return;}
        if(id=="rail"){Edit(()=>Shape.sidebar=point.X<frame.ActualWidth/2?0:1);return;}
        if(id=="tabs" || id=="top"){Edit(()=>Spec("top").dock=point.Y<ActualHeight/2?"":"south");return;}
        if(!MovableCommand(id))return;
        foreach(var dock in docks)
        {
            if(!BoundsOf(dock.Value).Contains(point))continue;
            bool vertical=dock.Key=="east" || dock.Key=="west";
            int index=design.parts.Count(p=>p.Key!=id && p.Value.dock==dock.Key && targets.ContainsKey(p.Key)
                && targets[p.Key].IsVisible && (vertical?BoundsOf(targets[p.Key]).Top<point.Y:BoundsOf(targets[p.Key]).Left<point.X));
            SetDock(id,dock.Key,index);
            return;
        }
        if(!commandButtons.ContainsKey(id))return;
        var ids=Shape.commands.Where(key=>key!=id).ToList();
        bool side=s.side!=2 && BoundsOf(sideHost).Contains(point);
        if(!side && !BoundsOf(toolbarHost).Contains(point))return;
        var candidates=side?ids.Skip(ids.IndexOf("rail")+1):ids.Take(ids.IndexOf("rail"));
        var next=candidates.FirstOrDefault(key=>targets.ContainsKey(key)&&targets[key].IsVisible && !Detached(key) &&
            (side?BoundsOf(targets[key]).Bottom>point.Y:BoundsOf(targets[key]).Right>point.X));
        ids.Insert(next==null?(side?ids.Count:ids.IndexOf("rail")):ids.IndexOf(next),id);
        Edit(()=>{Spec(id).dock="";Shape.commands=ids.ToArray();});
    }
    partial void Nudge(Key key, ModifierKeys mods)
    {
        if(!CanFloat(selectedPart) || !targets.ContainsKey(selectedPart) || Spec(selectedPart).locked)return;
        int n=mods.HasFlag(ModifierKeys.Shift)?10:1;
        var rect=BoundsOf(targets[selectedPart]);
        switch(key)
        {
            case Key.Left:rect.X-=n;break;
            case Key.Right:rect.X+=n;break;
            case Key.Up:rect.Y-=n;break;
            case Key.Down:rect.Y+=n;break;
            default:return;
        }
        PlaceFree(selectedPart,rect);
    }
    void PlacementSettings(string id,Part part)
    {
        if(part.locked)return;
        if(MovableCommand(id))
        {
            var choices=new WrapPanel();
            foreach(string zone in zones) choices.Children.Add(Small(zoneTitles[Array.IndexOf(zones,zone)],()=>SetDock(id,zone,999)));
            inspector.Children.Add(choices);
        }
        if(!CanFloat(id) || !targets.ContainsKey(id))return;
        if(!floating.ContainsKey(id))
        {
            inspector.Children.Add(Small("Свободное размещение",()=>PlaceFree(id,BoundsOf(targets[id]))));
            return;
        }
        if(part.kind=="")inspector.Children.Add(Small("По умолчанию",()=>Edit(()=>{part.x=part.y=-1;part.width=part.height=0;})));
        Range("Ширина",part.width,64,1400,v=>{part.width=v;Position(id);});
        Range("Высота",part.height,32,800,v=>{part.height=v;Position(id);});
        Range("X · %",(int)(part.x*100),0,100,v=>{part.x=v*.01;Position(id);});
        Range("Y · %",(int)(part.y*100),0,100,v=>{part.y=v*.01;Position(id);});
        Range("Слой",part.layer,0,30,v=>{part.layer=v;Position(id);});
        var box=floating[id];
        Range("Скругление",part.radius,0,24,v=>{part.radius=v;box.CornerRadius=new CornerRadius(v);});
        Range("Рамка",part.edge,0,6,v=>{part.edge=v;box.BorderThickness=M(v);});
        Range("Отступ",part.padding,0,24,v=>{part.padding=v;box.Padding=M(v);});
        PaintButton("Фон",part.fill,hex=>{part.fill=hex;box.Background=B(hex);});
        inspector.Children.Add(Small("Группа",()=>{var name=Ask("\uE81E","Группа",part.group);if(name!=null) Edit(()=>part.group=name);}));
    }
}
