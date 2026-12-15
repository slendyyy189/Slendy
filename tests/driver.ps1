# Helpers for the interface tests. The window is read through UI Automation, pages through the
# DevTools port of the test copy. Neither moves the mouse of the person at the computer.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Web.Extensions, System.Drawing, System.Windows.Forms
if (-not ('SlendyTest.Page' -as [type])) {
    Add-Type -ReferencedAssemblies System.Web.Extensions, System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Net.WebSockets;
using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Web.Script.Serialization;
namespace SlendyTest {
public class Page : IDisposable {
  ClientWebSocket socket = new ClientWebSocket(); int id;
  JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 100000000 };
  public Page(string url) { socket.ConnectAsync(new Uri(url), new CancellationTokenSource(5000).Token).Wait(); }
  public Dictionary<string, object> Send(string method, string args) {
    int mine = ++id;
    var bytes = Encoding.UTF8.GetBytes("{\"id\":" + mine + ",\"method\":\"" + method + "\",\"params\":" + args + "}");
    var limit = new CancellationTokenSource(8000).Token;
    socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, limit).Wait();
    while (true) {
      var text = new StringBuilder(); var buffer = new byte[65536]; WebSocketReceiveResult r;
      do { var t = socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit); t.Wait(); r = t.Result;
        text.Append(Encoding.UTF8.GetString(buffer, 0, r.Count)); } while (!r.EndOfMessage);
      var d = json.Deserialize<Dictionary<string, object>>(text.ToString());
      if (d.ContainsKey("id") && (int)d["id"] == mine) return d;
    }
  }
  public object Eval(string code, bool gesture) {
    var d = Send("Runtime.evaluate", "{\"returnByValue\":true,\"awaitPromise\":true,\"userGesture\":" +
      (gesture ? "true" : "false") + ",\"expression\":" + json.Serialize(code) + "}");
    var r = (Dictionary<string, object>)((Dictionary<string, object>)d["result"])["result"];
    return r.ContainsKey("value") ? r["value"] : null;
  }
  // Modifiers: 1 Alt, 2 Ctrl, 8 Shift.
  public void Click(string selector, string button, int modifiers) {
    var at = ((string)Eval("(()=>{const r=document.querySelector('" + selector +
      "').getBoundingClientRect();return Math.round(r.x+r.width/2)+','+Math.round(r.y+r.height/2)})()", false)).Split(',');
    foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
      Send("Input.dispatchMouseEvent", "{\"type\":\"" + type + "\",\"x\":" + at[0] + ",\"y\":" + at[1] +
        ",\"button\":\"" + (type == "mouseMoved" ? "none" : button) + "\",\"clickCount\":1,\"modifiers\":" + modifiers + "}");
  }
  public void Dispose() { socket.Dispose(); }
}
public static class Native {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int l, t, r, b; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int flags);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, int flags);
  // Behind the right edge of the desktop, without activation, so the person at the computer is not disturbed.
  public static void Aside(IntPtr h, int x) { SetWindowPos(h, (IntPtr)1, x, 60, 0, 0, 0x11); }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr process);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
  [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] keys);
  [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);
  public static void Type(IntPtr h, string text) { foreach (var c in text) PostMessage(h, 0x102, (IntPtr)c, (IntPtr)1); }
  // A chord for one window. The state is changed for its thread only, the real keyboard is not touched.
  public static void Press(IntPtr h, int key, bool ctrl, bool shift) {
    SendMessage(h, 7, IntPtr.Zero, IntPtr.Zero);
    uint me = GetCurrentThreadId(), other = GetWindowThreadProcessId(h, IntPtr.Zero);
    AttachThreadInput(me, other, true);
    var old = new byte[256]; GetKeyboardState(old);
    var now = new byte[256]; if (ctrl) now[0x11] = now[0xA2] = 0x80; if (shift) now[0x10] = now[0xA0] = 0x80;
    SetKeyboardState(now);
    SendMessage(h, 0x100, (IntPtr)key, (IntPtr)1);
    SetKeyboardState(old);
    AttachThreadInput(me, other, false);
  }
  delegate bool Each(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each each, IntPtr l);
  [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  public static IntPtr Site(IntPtr h) { var r = IntPtr.Zero; EnumChildWindows(h, (c, l) => {
      var s = new StringBuilder(99); GetClassName(c, s, 99);
      if (s.ToString() == "Chrome_RenderWidgetHostHWND" && IsWindowVisible(c)) r = c; return true; }, IntPtr.Zero); return r; }
  // Side buttons: 1 back, 2 forward. title: the caption area of the window.
  public static void Side(IntPtr h, int button, bool title) {
    var at = (IntPtr)((66 << 16) | 700);
    PostMessage(h, title ? 0xAB : 0x20B, (IntPtr)((button << 16) | (title ? 2 : button == 1 ? 0x20 : 0x40)), at);
    Thread.Sleep(60);
    PostMessage(h, title ? 0xAC : 0x20C, (IntPtr)((button << 16) | (title ? 2 : 0)), at); }
  public static void AppCommand(IntPtr h, int command) { PostMessage(h, 0x319, h, (IntPtr)((command | 0x8000) << 16)); }
  [StructLayout(LayoutKind.Sequential)] struct P { public int x, y; }
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(P p);
  public static uint OwnerAt(int x, int y) { uint id; var p = new P { x = x, y = y };
    GetWindowThreadProcessId(WindowFromPoint(p), out id); return id; }
  // A left click as Windows delivers it. Client pixels of the site.
  public static void Tap(IntPtr h, int x, int y) { var at = (IntPtr)((y << 16) | x);
    PostMessage(h, 0x200, IntPtr.Zero, at); PostMessage(h, 0x201, (IntPtr)1, at); Thread.Sleep(60); PostMessage(h, 0x202, IntPtr.Zero, at); }
  public static int[] Box(IntPtr h) { R r; GetWindowRect(h, out r); return new[] { r.l, r.t, r.r, r.b }; }
  public static void Shot(IntPtr h, string file) {
    R r; GetWindowRect(h, out r);
    using (var b = new Bitmap(r.r - r.l, r.b - r.t)) { using (var g = Graphics.FromImage(b)) {
      var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(file); }
  }
}}
'@
}
[void][SlendyTest.Native]::SetProcessDPIAware()
$Uia = [Windows.Automation.AutomationElement]
$Deep = [Windows.Automation.TreeScope]::Descendants
$Near = [Windows.Automation.TreeScope]::Children
function New-Rule($property, $value) { New-Object Windows.Automation.PropertyCondition($property, $value) }
function Wait-For([scriptblock]$test, [double]$seconds = 8) {
    $end = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        try { $r = & $test; if ($r) { return $r } } catch { }
        Start-Sleep -Milliseconds 80
    } while ([DateTime]::UtcNow -lt $end)
    $null
}
# Every test window opens on a secondary monitor, the primary one stays untouched.
$other = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary } | Sort-Object { $_.Bounds.Left } | Select-Object -First 1
if ($other) { $env:SLENDY_TEST_ORIGIN = "$($other.WorkingArea.Left + 40),$($other.WorkingArea.Top + 40)" }
function Start-Slendy([string]$exe, [string]$profile, [string[]]$more = @()) {
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=$Port --disable-features=CalculateNativeWinOcclusion"
    $p = Start-Process $exe (@("--profile=$profile") + $more) -PassThru
    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = $null
    $p
}
function Hide-Window($window) {
    # Windows already open on a secondary monitor (SLENDY_TEST_ORIGIN). Without one they go beside the screen.
    if ($env:SLENDY_TEST_ORIGIN) { return }
    $h = [IntPtr]$window.Current.NativeWindowHandle
    $box = [SlendyTest.Native]::Box($h)
    $all = [Windows.Forms.SystemInformation]::VirtualScreen
    [SlendyTest.Native]::Aside($h, $all.Right - 4)
}
function Get-Windows($process) {
    @($Uia::RootElement.FindAll($Near, (New-Rule $Uia::ProcessIdProperty $process.Id)) | Where-Object { $_.Current.Name -like 'Slendy*' })
}
# The chrome of the window only. Web content has its own tree that has to stay out of the search.
function Get-Buttons($window) {
    $button = New-Rule $Uia::ControlTypeProperty ([Windows.Automation.ControlType]::Button)
    $wpf = New-Rule $Uia::FrameworkIdProperty 'WPF'
    @($window.FindAll($Deep, (New-Object Windows.Automation.AndCondition($button, $wpf))))
}
function Find-Button($window, [string]$name) {
    Get-Buttons $window | Where-Object { $_.Current.Name -eq $name -or $_.Current.Name -like "$name · *" } | Select-Object -First 1
}
function Push-Button($window, [string]$name) {
    $b = Wait-For { Find-Button $window $name } 5
    if (!$b) { throw "No button: $name" }
    # A new tab clears the address, so the test waits for it before it writes there.
    $tabs = if ($name -eq 'Новая вкладка') { @(Get-Tabs $window).Count } else { -1 }
    $b.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 120
    if ($tabs -ge 0) { [void](Wait-For { @(Get-Tabs $window).Count -gt $tabs } 5) }
}
function Get-Tabs($window) {
    Get-Buttons $window | Where-Object { $_.Current.Name.Contains("`n") -and $_.Current.AutomationId -eq '' -and $_.Current.ItemStatus -in '', 'selected' -and $_.Current.BoundingRectangle.Top -lt ($window.Current.BoundingRectangle.Top + 60 * $Scale) } |
        ForEach-Object { $n = $_.Current.Name.Split("`n"); [pscustomobject]@{ title = $n[0]; url = $n[1]; selected = $_.Current.ItemStatus -eq 'selected'; element = $_ } }
}
function Open-Url($window, [string]$url) {
    $edit = Wait-For { $window.FindFirst($Deep, (New-Rule $Uia::NameProperty 'Адресная строка')) }
    $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($url)
    Push-Button $window 'Перейти'
}
function Find-Edit($window, [string]$name) {
    $edit = New-Rule $Uia::ControlTypeProperty ([Windows.Automation.ControlType]::Edit)
    $window.FindFirst($Deep, (New-Object Windows.Automation.AndCondition($edit, (New-Rule $Uia::NameProperty $name))))
}
function Get-Address($window) {
    $window.FindFirst($Deep, (New-Rule $Uia::NameProperty 'Адресная строка')).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
}
function Get-Targets { @((Invoke-RestMethod "http://127.0.0.1:$Port/json" -TimeoutSec 3) | Where-Object { $_.type -eq 'page' }) }
function Open-Page([string]$part) {
    $t = Wait-For { Get-Targets | Where-Object { $_.url -like "*$part" } | Select-Object -First 1 }
    if (!$t) { throw "No page: $part" }
    $p = New-Object SlendyTest.Page($t.webSocketDebuggerUrl)
    if (!(Wait-For { $p.Eval('document.readyState=="complete"&&document.title!=""', $false) })) { throw "Page did not load: $part" }
    $p
}
function Close-Slendy($process) {
    foreach ($w in Get-Windows $process) { $w.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() }
    [void]$process.WaitForExit(8000)
}
