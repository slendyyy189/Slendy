// Animated GIF wallpaper. Frames are decoded one at a time into a single canvas, never all at once,
// and only while the home page is on screen: a site, a panel, a minimized window or the Ultra Lite
// mode stop the timer, so the wallpaper costs nothing while browsing.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

sealed class GifPlayer : IDisposable
{
    public const long MaxBytes = 60L << 20;
    const int MaxSide = 2048;
    readonly FileStream stream;
    readonly GifBitmapDecoder decoder;
    readonly int width, height;
    readonly int[] pixels, saved;
    readonly WriteableBitmap canvas;
    readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
    readonly Func<bool> visible;
    int index = -1, disposal;
    Int32Rect last;
    public int Fps = 24;
    public ImageSource Source { get { return canvas; } }
    public int Frames { get { return decoder.Frames.Count; } }

    public GifPlayer(string file, Func<bool> visible)
    {
        if (new FileInfo(file).Length > MaxBytes)
            throw new InvalidDataException("too large");
        this.visible = visible;
        stream = File.OpenRead(file);
        try
        {
            decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            width = Read(decoder.Metadata, "/logscrdesc/Width", decoder.Frames[0].PixelWidth);
            height = Read(decoder.Metadata, "/logscrdesc/Height", decoder.Frames[0].PixelHeight);
            if (width < 1 || height < 1 || width > MaxSide || height > MaxSide)
                throw new InvalidDataException("unsupported size");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
        pixels = new int[width * height];
        saved = new int[width * height];
        canvas = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        Step();
        timer.Tick += (o, e) => Step();
    }
    static int Read(BitmapMetadata m, string query, int fallback)
    {
        try
        {
            var v = m == null ? null : m.GetQuery(query);
            return v == null ? fallback : Convert.ToInt32(v);
        }
        catch (Exception)
        {
            return fallback;
        }
    }
    /// Runs only while `visible` says the home page shows. Call again when it may show.
    public void Play(bool on)
    {
        if (on && decoder.Frames.Count > 1 && visible())
            timer.Start();
        else
            timer.Stop();
    }
    void Step()
    {
        if (timer.IsEnabled && !visible())
        {
            timer.Stop();
            return;
        }
        // Undo the previous frame as it asked.
        if (index >= 0 && disposal == 2)
            Fill(last, 0);
        else if (index >= 0 && disposal == 3)
            Copy(saved, pixels, last);
        index = (index + 1) % decoder.Frames.Count;
        if (index == 0)
            Array.Clear(pixels, 0, pixels.Length);
        var frame = decoder.Frames[index];
        var meta = frame.Metadata as BitmapMetadata;
        int left = Read(meta, "/imgdesc/Left", 0), top = Read(meta, "/imgdesc/Top", 0);
        int delay = Read(meta, "/grctlext/Delay", 10) * 10;
        disposal = Read(meta, "/grctlext/Disposal", 0);
        int w = Math.Min(frame.PixelWidth, width - left), h = Math.Min(frame.PixelHeight, height - top);
        last = new Int32Rect(left, top, Math.Max(0, w), Math.Max(0, h));
        if (w > 0 && h > 0)
        {
            if (disposal == 3)
                Copy(pixels, saved, last);
            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var part = new int[frame.PixelWidth * frame.PixelHeight];
            bgra.CopyPixels(part, frame.PixelWidth * 4, 0);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int c = part[y * frame.PixelWidth + x];
                    if ((c >> 24) != 0)
                        pixels[(top + y) * width + left + x] = c;
                }
        }
        canvas.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        // Browsers show delays under 20 ms as 100 ms; the frame rate cap applies on top.
        if (delay < 20)
            delay = 100;
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(delay, 1000.0 / Math.Max(1, Fps)));
    }
    void Fill(Int32Rect r, int color)
    {
        for (int y = r.Y; y < r.Y + r.Height; y++)
            for (int x = r.X; x < r.X + r.Width; x++)
                pixels[y * width + x] = color;
    }
    void Copy(int[] from, int[] to, Int32Rect r)
    {
        for (int y = r.Y; y < r.Y + r.Height; y++)
            Array.Copy(from, y * width + r.X, to, y * width + r.X, r.Width);
    }
    public void Dispose()
    {
        timer.Stop();
        stream.Dispose();
    }
}
