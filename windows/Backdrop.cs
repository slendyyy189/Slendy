using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Path = System.IO.Path;

partial class Design
{
    public string background = "", solid = "";
    public int zoom=100, horizontal=50, vertical=50, shade, saturation=100, lightness=100, blur, opacity=100, fit=2;
}
partial class Shell
{
    MediaElement movie;
    Image monochrome;
    Border shading;
    bool IsVideo(string file)
    {
        return new[]{".mp4",".wmv",".m4v",".mov"}.Contains(Path.GetExtension(file).ToLowerInvariant());
    }
    void StopMovie()
    {
        if(movie==null)return;
        movie.Close();
        homeBase.Children.Remove(movie);
        movie=null;
    }
    void SyncMovie()
    {
        if(movie==null)return;
        if(HomeShows && !Gaming && !editing) movie.Play();
        else movie.Pause();
    }
    void BackgroundSource(string file)
    {
        if(movie!=null && (!IsVideo(file) || movie.Source.LocalPath!=file || Gaming || s.mode==2))StopMovie();
        if(!IsVideo(file))return;
        StopGif();
        homeBase.Children.Remove(wallpaper);
        wallpaper=null;
        if(movie==null && s.mode!=2 && !Gaming && Path.IsPathRooted(file) && !file.StartsWith(@"\\") && File.Exists(file))
        {
            var player=new MediaElement { Source=new Uri(file), LoadedBehavior=MediaState.Manual, UnloadedBehavior=MediaState.Close,
                Volume=0, IsMuted=true, IsHitTestVisible=false };
            movie=player;
            player.MediaEnded+=(o,e)=>{if(movie==player){player.Position=TimeSpan.Zero;SyncMovie();}};
            player.MediaFailed+=(o,e)=>{if(movie==player){StopMovie();Notify(L("Ошибка воспроизведения"),home,4);}};
            homeBase.Children.Insert(0,player);
            if(editing)player.Pause();
            SyncMovie();
        }
    }
    void TintWall()
    {
        var media=(FrameworkElement)movie ?? wallpaper;
        if(media==null)
        {
            if(monochrome!=null)homeBase.Children.Remove(monochrome);
            if(shading!=null)homeBase.Children.Remove(shading);
            monochrome=null;
            shading=null;
            return;
        }
        var stretch=new[]{Stretch.None,Stretch.Uniform,Stretch.UniformToFill,Stretch.Fill}[design.fit];
        if(movie!=null)movie.Stretch=stretch;
        else wallpaper.Stretch=stretch;
        media.Opacity=(s.brightness*.01)*(design.opacity*.01)*(light ? .44 : 1);
        media.RenderTransformOrigin=new Point(design.horizontal*.01,design.vertical*.01);
        var scale=media.RenderTransform as ScaleTransform;
        if(scale==null || scale.IsFrozen)media.RenderTransform=scale=new ScaleTransform();
        scale.ScaleX=scale.ScaleY=design.zoom*.01;
        PreviewBlur(media,design.blur>0?design.blur:s.blur);
        var source=wallpaper==null?null:wallpaper.Source as BitmapSource;
        if(design.saturation<100 && source!=null && gif==null && s.mode!=2 && !Gaming)
        {
            if(monochrome==null || monochrome.Tag!=source)
            {
                if(monochrome!=null) homeBase.Children.Remove(monochrome);
                monochrome=new Image {Source=new FormatConvertedBitmap(source,PixelFormats.Gray8,null,0),Tag=source,IsHitTestVisible=false};
                homeBase.Children.Insert(1,monochrome);
            }
            monochrome.Stretch=stretch;
            monochrome.RenderTransformOrigin=media.RenderTransformOrigin;
            monochrome.RenderTransform=media.RenderTransform;
            monochrome.Opacity=(100-design.saturation)*.01*media.Opacity;
            monochrome.Effect=media.Effect;
        }
        else if(monochrome!=null){homeBase.Children.Remove(monochrome);monochrome=null;}
        if(design.lightness==100 && design.shade==0){
            if(shading!=null)homeBase.Children.Remove(shading);
            shading=null;
            return;
        }
        if(shading==null)shading=new Border {IsHitTestVisible=false};
        if(shading.Parent!=null)homeBase.Children.Remove(shading);
        shading.Background=design.lightness>100?Brushes.White:Brushes.Black;
        shading.Opacity=Math.Min(1,Math.Abs(design.lightness-100)*.01+design.shade*.01);
        if(shading.Opacity>0)homeBase.Children.Insert(monochrome==null?1:2,shading);
    }
    void BackdropSettings()
    {
        Label(inspector,"Обои");
        inspector.Children.Add(Small("Изображение или видео",()=>{
            var dlg=new Microsoft.Win32.OpenFileDialog { Filter="Media|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.mp4;*.wmv;*.m4v;*.mov" };
            if(dlg.ShowDialog(this)==true && !dlg.FileName.StartsWith(@"\\"))
                ChooseBackground(dlg.FileName);
        }));
        var options=new WrapPanel();
        foreach(var item in Gallery.Where(g=>g[0]!="gradient")) options.Children.Add(Small(item[1],()=>ChooseBackground(item[0])));
        options.Children.Add(Small("Градиент",()=>ChooseBackground("gradient")));
        options.Children.Add(Small("По умолчанию",()=>ChooseBackground("")));
        inspector.Children.Add(options);
        PaintButton("Однотонный фон",design.solid,c=>{design.solid=c;design.background="off";Wallpaper();});
        Range("Масштаб · %",design.zoom,100,250,v=>{design.zoom=v;TintWall();});
        Range("X · %",design.horizontal,0,100,v=>{design.horizontal=v;TintWall();});
        Range("Y · %",design.vertical,0,100,v=>{design.vertical=v;TintWall();});
        Range("Яркость · %",design.lightness,0,150,v=>{design.lightness=v;design.shade=0;TintWall();});
        Range("Затемнение",design.shade,0,100,v=>{design.shade=v;design.lightness=100;TintWall();});
        Range("Прозрачность",design.opacity,0,100,v=>{design.opacity=v;TintWall();});
        Range("Насыщенность",design.saturation,0,100,v=>{design.saturation=v;TintWall();});
        Range("Размытие",design.blur,0,40,v=>{design.blur=v;TintWall();});
        inspector.Children.Add(Small(L("Заполнение")+" · "+new[]{"1:1",L("Вписать"),L("Заполнить"),L("Растянуть")}[design.fit],
            ()=>Edit(()=>design.fit=(design.fit+1)%4)));
    }
    void ChooseBackground(string path)
    {
        Edit(()=>{design.solid="";design.background=path;});
    }
}
