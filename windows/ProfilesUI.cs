using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Controls;

partial class Design
{
    public int theme=-1;
}
partial class Shell
{
    static bool ColorValue(string value)
    {
        return value!=null && (value=="" || Regex.IsMatch(value,@"\A#[0-9a-fA-F]{6}\z"));
    }
    static bool Between(double n,double lo,double hi){return n>=lo && n<=hi;}
    bool ValidDesign(Design d)
    {
        if(d==null || d.version!=1 || d.parts==null || d.parts.Count>100 || !Between(d.theme,-1,2) ||
            !Between(d.step,1,32) || !Between(d.tabWidth,100,340) ||
            d.sideWidth!=0 && !Between(d.sideWidth,48,350) || d.headerHeight!=0 && !Between(d.headerHeight,36,72) ||
            !Between(d.zoom,100,250) || !Between(d.horizontal,0,100) || !Between(d.vertical,0,100) ||
            !Between(d.shade,0,100) || !Between(d.saturation,0,100) || !Between(d.lightness,0,150) ||
            !Between(d.blur,0,40) || !Between(d.opacity,0,100) || !Between(d.fit,0,3) ||
            !ColorValue(d.solid) || d.background==null || d.background.Length>1024 ||
            d.background!="" && !Gallery.Any(g=>g[0]==d.background) &&
            !Regex.IsMatch(d.background,@"^[A-Za-z]:[\\/][^:*?""<>|\x00-\x1f]+\.(png|jpe?g|bmp|gif|webp|mov|wmv|mp4|m4v)$",RegexOptions.IgnoreCase))return false;
        foreach(var pair in d.parts)
        {
            var p=pair.Value;
            if(p==null || p.kind==null || p.group==null || p.group.Length>256 || p.source==null || p.text==null ||
                !ColorValue(p.color) || !ColorValue(p.fill) || p.dock!="" && !zones.Contains(p.dock) ||
                !Between(p.width,0,16384) || !Between(p.height,0,16384) || !Between(p.font,65,155) || !Between(p.size,70,160) || !Between(p.alpha,20,100) ||
                !Between(p.x,-1,1) || !Between(p.y,-1,1) || !Between(p.padding,0,24) || !Between(p.margin,0,12) ||
                !Between(p.radius,0,24) || !Between(p.shadow,0,24) || !Between(p.edge,0,6) || !Between(p.layer,0,30))return false;
            if(p.dock!="" && (pair.Key=="address" || pair.Key=="rail" || pair.Key=="top" && p.dock!="south"))return false;
            if(p.kind==""){
                if(!Shape.commands.Concat(Shape.address).Concat(Shape.header).Concat(Shape.widgets)
                    .Concat(new[]{"top","tools","tabs","resources","newTab","workspace"}).Contains(pair.Key))return false;
            }else if(!Regex.IsMatch(pair.Key,@"\Aw[a-f0-9]{32}\z") || !catalog.Any(row=>row.Skip(1).Contains(p.kind)))return false;
        }
        return true;
    }
    static void Portable(Design d)
    {
        if(!Gallery.Any(g=>g[0]==d.background))d.background="";
        var names=new System.Collections.Generic.Dictionary<string,string>();
        foreach(var p in d.parts.Values){
            p.text="";
            if(p.kind!="Часы" || p.source!="UTC")p.source=p.kind=="Таймер"?Duration(p).ToString():"";
            if(p.group!=""){
                if(!names.ContainsKey(p.group))names[p.group]="G"+(names.Count+1);
                p.group=names[p.group];
            }
        }
    }
    string ProfileData(bool local)
    {
        var layout=json.Deserialize<Layout>(Snapshot());
        var d=json.Deserialize<Design>(layout.custom);
        if(!ValidDesign(d))throw new InvalidDataException();
        if(d.theme<0)d.theme=s.theme;
        if(d.background=="" && s.wallpaper!=null)d.background=s.preferences.minimal?"off":s.wallpaper;
        if(!local)Portable(d);
        layout.custom=json.Serialize(d);
        string raw=Raw(window,"validateLayout",0,json.Serialize(layout),"","");
        if(raw.StartsWith("!"))throw new InvalidDataException();
        return raw;
    }
    void ReadProfile(string text,bool local)
    {
        string raw=Raw(window,"validateLayout",0,text,"","");
        if(raw.StartsWith("!"))throw new InvalidDataException();
        var layout=json.Deserialize<Layout>(raw);
        var d=json.Deserialize<Design>(layout.custom);
        if(!ValidDesign(d))throw new InvalidDataException();
        if(!local)Portable(d);
        if(!WidgetsEnabled){
            foreach(var pair in design.parts.Where(p=>p.Value.kind!=""))d.parts[pair.Key]=pair.Value;
            if(d.parts.Count>100)throw new InvalidDataException();
        }
        Edit(()=>{previewLayout=layout;design=d;selectedPart="workspace";});
    }
    static void AtomicProfile(string file,string raw)
    {
        var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,raw,new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    string DesignsFolder {get{return Path.Combine(root,"Interfaces");}}
    void ProfileAction(Action action)
    {
        try{action();}catch(Exception){Tell("Не удалось прочитать или сохранить интерфейс");}
    }
    void LoadProfileFile(string file,bool local)
    {
        if(new FileInfo(file).Length>524288)throw new InvalidDataException();
        ReadProfile(File.ReadAllText(file),local);
    }
    partial void ExtraOverview()
    {
        var theme=new WrapPanel();
        foreach(var choice in new[]{"Тёмная","Светлая","Системная"} .Select((title,i)=>new{title,i}))
            theme.Children.Add(Small(choice.title,()=>Edit(()=>design.theme=choice.i),
                (design.theme<0?s.theme:design.theme)==choice.i?"\uE73E":""));
        inspector.Children.Add(theme);
        Label(inspector,"Профили интерфейса");
        var actions=new WrapPanel();
        actions.Children.Add(Small("Создать профиль",()=>ProfileAction(()=>{
            string name=Ask("\uE77B","Создать профиль");
            if(name==null)return;
            if(!Regex.IsMatch(name.Trim(),@"\A[\p{L}\d _-]{1,36}\z"))throw new FormatException();
            Directory.CreateDirectory(DesignsFolder);
            string file=Path.Combine(DesignsFolder,"ui-"+name.Trim()+".json");
            if(File.Exists(file) && !Yes("Заменить профиль?"))return;
            AtomicProfile(file,ProfileData(true));
            Inspect("workspace");
        })));
        actions.Children.Add(Small("Импорт",()=>ProfileAction(()=>{
            var picker=new Microsoft.Win32.OpenFileDialog{Filter="Slendy|*.json"};
            if(picker.ShowDialog(this)==true)LoadProfileFile(picker.FileName,false);
        })));
        actions.Children.Add(Small("Экспорт",()=>ProfileAction(()=>{
            var picker=new Microsoft.Win32.SaveFileDialog{Filter="Slendy|*.json",FileName="Slendy-UI.json"};
            if(picker.ShowDialog(this)==true)AtomicProfile(picker.FileName,ProfileData(false));
        })));
        inspector.Children.Add(actions);
        if(Directory.Exists(DesignsFolder))ProfileAction(()=>{
            foreach(var file in Directory.EnumerateFiles(DesignsFolder,"ui-*.json").OrderBy(s=>s))
                inspector.Children.Add(Small(Path.GetFileNameWithoutExtension(file).Substring(3),()=>ProfileAction(()=>LoadProfileFile(file,true)),"\uE8B7"));
        });
    }
}
