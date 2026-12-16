// Data exchanged with SlendyCore.dll and the native boundary.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

#pragma warning disable 0649
class Tab
{
    public int id, space, scroll;
    public bool pin, keep, mute, discard;
    public string title, url, group;
}
class Trail
{
    public string[] back = new string[0], ahead = new string[0];
}
class Group
{
    public string color;
    public bool folded;
}
class Link
{
    public string title, url, stamp;
    public long at;
    public int visits;
}
class Journal
{
    public int total;
    public Link[] items;
}
class Hit
{
    public string kind, title, url;
    public int id;
}
class Answer
{
    public string fill;
    public Hit[] hits;
}
class Source
{
    public string name, path;
    public int bookmarks;
}
class Login
{
    public int id;
    public string site, user;
}
class Completed
{
    public string filename, when;
    public long bytes;
}
class Preferences
{
    public bool lazy, adjacent, foreground, wheel, bar, home_button, suggestions, online, autofill, swipes, gestures,
        ask_download, keep_last, minimal, unload, gpu_window, extensions, fresh, lists, https_first;
    public string homepage, downloads;
}
class State
{
    // Sections below are null when the last command could not change them.
    public Dictionary<string, string> keys;
    public Completed[] completed;
    public Preferences preferences;
    public string[] rules, exceptions, awake;
    public Dictionary<string, string> palette;
    public Layout layout;
    public Link[] tiles, favorites;
    public string notes;

    public int next, current, space, mode, side, density, theme, blur, opacity, brightness, protection, budget,
        retention, closed;
    public string accent, engine, wallpaper, games, lang, bounds;
    public bool vertical, gaming, nohistory;
    public Tab[] tabs;
    public Dictionary<string, Group> groups;
    public string[] spaces;
    public int[] timers;
    Tab active;
    public Tab Active
    {
        get {
            return active ?? (active = tabs.First(x => x.id == current));
        }
    }
    public Tab Find(int id)
    {
        foreach (var t in tabs)
            if (t.id == id)
                return t;
        return null;
    }
    public void Inherit(State old)
    {
        if (preferences != null || old == null)
            return;
        keys = old.keys;
        completed = old.completed;
        preferences = old.preferences;
        rules = old.rules;
        exceptions = old.exceptions;
        awake = old.awake;
        palette = old.palette;
        layout = old.layout;
        tiles = old.tiles;
        favorites = old.favorites;
        notes = old.notes;
    }
}
partial class Shell
{
    [DllImport("SlendyCore.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr dispatch(byte[] p, UIntPtr len, out UIntPtr size);
    [DllImport("SlendyCore.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern void release(IntPtr p, UIntPtr len);
    [DllImport("SlendyCore.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int verdict(byte[] url, UIntPtr n, byte[] page, UIntPtr m, int context);

    /// Safe on any thread. An error starts with '!'.
    static string Raw(int window, string op, int id, string a, string b, string c)
    {
        var text = new StringBuilder("[");
        foreach (var part in new[] { op, id.ToString(), a, b, c, window.ToString() })
        {
            if (text.Length > 1)
                text.Append(',');
            Quote(text, part ?? "");
        }
        var bytes = Encoding.UTF8.GetBytes(text.Append(']').ToString());
        UIntPtr size;
        var p = dispatch(bytes, (UIntPtr)bytes.Length, out size);
        if (p == IntPtr.Zero)
            return "!Core";
        try
        {
            var result = new byte[(int)size];
            Marshal.Copy(p, result, 0, result.Length);
            return Encoding.UTF8.GetString(result);
        }
        finally
        {
            release(p, size);
        }
    }
    static void Quote(StringBuilder to, string s)
    {
        to.Append('"');
        foreach (var ch in s)
        {
            if (ch == '"' || ch == '\\')
                to.Append('\\').Append(ch);
            else if (ch < ' ' || char.IsSurrogate(ch))
                to.Append("\\u").Append(((int)ch).ToString("x4"));
            else
                to.Append(ch);
        }
        to.Append('"');
    }
    JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32000000 };
    string Call(string op, int id = 0, string a = "", string b = "", string c = "")
    {
        var v = Raw(window, op, id, a, b, c);
        if (!v.StartsWith("!"))
            return v;
        if (failure != null)
            failure = v.Substring(1);
        else if ((op == "resolve" || op == "new" || op == "source" || op == "visit" || op == "popup") && address != null)
        {
            if (op == "resolve" || op == "new")
                AddressError(v.Substring(1));
        }
        else
            Tell(v.Substring(1));
        return "";
    }
    T Read<T>(string op, int id = 0, string a = "", string b = "", string c = "")
        where T : class
    {
        var v = Raw(window, op, id, a, b, c);
        return v.StartsWith("!") ? null : json.Deserialize<T>(v);
    }
    /// Work that may take long stays away from the interface thread.
    Task<string> Aside(string op, string a = "", int id = 0)
    {
        int from = window;
        return Task.Run(() => Raw(from, op, id, a, "", ""));
    }
    static byte[] Utf(string s)
    {
        return Encoding.UTF8.GetBytes(s ?? "");
    }
}
/// One process per profile. A second start hands its links over and leaves.
static class Courier
{
    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int process);
    static string Name(string profile)
    {
        return "Slendy-" + WindowsIdentity.GetCurrent().User.Value + "-" + profile.ToUpperInvariant();
    }
    public static bool Send(string profile, string[] links)
    {
        try
        {
            AllowSetForegroundWindow(-1);
            using (var pipe = new NamedPipeClientStream(".", Name(profile), PipeDirection.Out))
            {
                pipe.Connect(2500);
                var data = Encoding.UTF8.GetBytes(String.Join("\n", links.Take(20)));
                pipe.Write(data, 0, Math.Min(data.Length, 65536));
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
    public static async void Listen(string profile, Action<string[]> receive)
    {
        var rights = new PipeSecurity();
        rights.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl,
                                                AccessControlType.Allow));
        while (true)
        {
            try
            {
                using (var pipe = new NamedPipeServerStream(Name(profile), PipeDirection.In, 1,
                                                            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096,
                                                            0, rights))
                {
                    await Task.Factory.FromAsync(pipe.BeginWaitForConnection, pipe.EndWaitForConnection, null);
                    var buffer = new byte[65536];
                    int used = 0, n;
                    while (used < buffer.Length &&
                           (n = await pipe.ReadAsync(buffer, used, buffer.Length - used)) > 0)
                        used += n;
                    receive(Encoding.UTF8.GetString(buffer, 0, used)
                                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
                }
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
        }
    }
}
