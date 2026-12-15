// Checks the GIF wallpaper player without a window: frames advance, the canvas shows each frame,
// the timer stops when the home page is not visible, and memory stays bounded for a large GIF.
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class GifCheck
{
    static int failed;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine(string.Format("{0,-40} {1}  {2}", name, ok ? "PASS" : "FAIL", detail));
        if (!ok) failed++;
    }
    static string Make(int w, int h, int frames)
    {
        var enc = new GifBitmapEncoder();
        for (int i = 0; i < frames; i++)
        {
            var px = new byte[w * h * 4];
            for (int j = 0; j < px.Length; j += 4) { px[j] = (byte)(i * 60); px[j + 1] = (byte)(255 - i * 60); px[j + 2] = 40; px[j + 3] = 255; }
            enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)));
        }
        var file = Path.Combine(Path.GetTempPath(), "slendy-gif-" + w + "x" + h + "-" + frames + ".gif");
        using (var f = File.Create(file)) enc.Save(f);
        return file;
    }
    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (o, e) => { t.Stop(); frame.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(frame);
    }
    static int Pixel(ImageSource s)
    {
        var px = new int[1];
        ((BitmapSource)s).CopyPixels(new Int32Rect(0, 0, 1, 1), px, 4, 0);
        return px[0];
    }
    [STAThread]
    static int Main()
    {
        var small = Make(64, 64, 4);
        bool show = true;
        var p = new GifPlayer(small, () => show);
        Check("frames read", p.Frames == 4, p.Frames + " frames");
        int first = Pixel(p.Source);
        p.Play(true);
        Pump(400);
        int later = Pixel(p.Source);
        Check("animation advances", first != later, first.ToString("X8") + " -> " + later.ToString("X8"));
        show = false;
        Pump(300);
        int stopped = Pixel(p.Source);
        Pump(500);
        Check("stops when the home page is hidden", stopped == Pixel(p.Source), "");
        p.Dispose();
        File.Delete(small);
        var big = Make(1920, 1080, 30);
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Pump(500);
        long before = Process.GetCurrentProcess().PrivateMemorySize64;
        var sw = Stopwatch.StartNew();
        show = true;
        var q = new GifPlayer(big, () => show);
        q.Play(true);
        Pump(3000);
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        long after = Process.GetCurrentProcess().PrivateMemorySize64;
        long mb = (after - before) >> 20;
        Check("1920x1080, 30 frames: memory bounded", mb >= 0 && mb < 80, mb + " MB private, file " + (new FileInfo(big).Length >> 10) + " KB");
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        Pump(3000);
        var used = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 3000 / Environment.ProcessorCount * 100;
        Console.WriteLine(string.Format("  CPU while playing 1920x1080: {0:0.0}% of all cores", used));
        show = false;
        Pump(400);
        cpu = Process.GetCurrentProcess().TotalProcessorTime;
        Pump(2000);
        used = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / 2000 / Environment.ProcessorCount * 100;
        Check("no CPU while hidden", used < 0.5, string.Format("{0:0.00}%", used));
        q.Dispose();
        File.Delete(big);
        var broken = Path.Combine(Path.GetTempPath(), "slendy-broken.gif");
        File.WriteAllBytes(broken, new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 2, 3 });
        bool threw = false;
        try { new GifPlayer(broken, () => true).Dispose(); } catch (Exception) { threw = true; }
        Check("damaged file is refused", threw, "");
        File.Delete(broken);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }
}
