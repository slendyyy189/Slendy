// Web compatibility regression check. Runs WebView2 the way Slendy does, in a window that is never
// shown, so it takes no focus and needs no mouse. A local server feeds WebSocket, Server-Sent Events,
// fetch, a Service Worker and IndexedDB; the page reports what still works after each step.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

static class Compat
{
    static int port = 39890;
    static int sockets;
    static int failed;
    static string extension;
    const string Page = @"<!doctype html><meta charset=utf-8><title>compat</title><script>
const r={wsOpen:false,ws:0,wsClosed:false,sse:0,fetch:0,timer:0,idb:false,sw:false,errors:[]};
onerror=e=>r.errors.push(String(e.message||e));
const ws=new WebSocket('ws://'+location.host+'/ws');ws.onopen=()=>r.wsOpen=true;ws.onmessage=()=>r.ws++;ws.onclose=()=>r.wsClosed=true;
const es=new EventSource('/sse');es.onmessage=()=>r.sse++;
setInterval(()=>{r.timer++;fetch('/ping',{cache:'no-store'}).then(x=>{if(x.ok)r.fetch++}).catch(e=>r.errors.push('fetch '+e))},1000);
const q=indexedDB.open('compat',1);q.onupgradeneeded=()=>q.result.createObjectStore('s');
q.onsuccess=()=>{const t=q.result.transaction('s','readwrite');t.objectStore('s').put('v','k');
 t.oncomplete=()=>{q.result.transaction('s').objectStore('s').get('k').onsuccess=e=>r.idb=e.target.result==='v'}};
navigator.serviceWorker.register('/sw.js').then(()=>navigator.serviceWorker.ready)
 .then(()=>new Promise(f=>setTimeout(f,300))).then(()=>fetch('/sw-echo')).then(x=>x.text()).then(t=>r.sw=t==='from-sw')
 .catch(e=>r.errors.push('sw '+e));
window.report=()=>r;
</script>";
    const string Worker = "self.addEventListener('install',()=>self.skipWaiting());" +
                          "self.addEventListener('activate',e=>e.waitUntil(clients.claim()));" +
                          "self.addEventListener('fetch',e=>{if(e.request.url.endsWith('/sw-echo'))e.respondWith(new Response('from-sw'))});";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0)
            extension = args[0];
        var listener = new HttpListener();
        listener.Prefixes.Add("http://localhost:" + port + "/");
        listener.Start();
        Task.Run(() => Serve(listener));
        var form = new Form { ShowInTaskbar = false, Width = 800, Height = 600 };
        var handle = form.Handle; // creates the window without showing it
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var data = Path.Combine(Path.GetTempPath(), "slendy-compat-" + Guid.NewGuid().ToString("N"));
        Run(handle, data).ContinueWith(t =>
        {
            if (t.Exception != null)
            {
                Console.WriteLine("ERROR " + t.Exception.InnerException);
                failed++;
            }
            Application.ExitThread();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        Application.Run();
        listener.Stop();
        Thread.Sleep(1500);
        foreach (var d in new[] { data, data + "-ext" })
            try { Directory.Delete(d, true); } catch (Exception) { }
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }

    static async Task Run(IntPtr parent, string data)
    {
        var env = await CoreWebView2Environment.CreateAsync(null, data);
        Console.WriteLine("engine " + env.BrowserVersionString);
        await Case(env, parent, "visible", false, async c => { await Task.Delay(1); });
        await Case(env, parent, "hidden 30 s", false, async c =>
        {
            c.IsVisible = false;
            await Task.Delay(30000);
            c.IsVisible = true;
        });
        await Case(env, parent, "low memory target 30 s", false, async c =>
        {
            c.IsVisible = false;
            c.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await Task.Delay(30000);
            c.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            c.IsVisible = true;
        });
        await Case(env, parent, "suspended 30 s, WebSocket lost", false, async c =>
        {
            c.IsVisible = false;
            c.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            bool ok = await c.CoreWebView2.TrySuspendAsync();
            Console.WriteLine("  suspended: " + ok);
            await Task.Delay(30000);
            c.CoreWebView2.Resume();
            c.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            c.IsVisible = true;
        });
        await Case(env, parent, "request filter on every request", true, async c => { await Task.Delay(1); });
        // The connection counter Slendy injects must see the WebSocket and the EventSource and break nothing.
        await Case(env, parent, "connection counter", false, async c =>
        {
            var n = await c.CoreWebView2.ExecuteScriptAsync(
                "[_live(), new WebSocket('ws://'+location.host+'/ws') instanceof WebSocket, WebSocket.OPEN, " +
                "typeof EventSource.prototype.close]");
            Console.WriteLine("  counter, instanceof, OPEN, prototype: " + n);
            if (n != "[2,true,1,\"function\"]")
                throw new Exception("connection counter returned " + n);
        }, Connections.Script("_live"));
        if (extension != null)
            foreach (var folder in extension.Split(';'))
                await Extension(parent, data, folder);
    }

    /// What an unpacked extension can do in WebView2: content script, declarativeNetRequest,
    /// background storage and its own pages opened in an ordinary tab.
    static async Task Extension(IntPtr parent, string data, string folder)
    {
        var options = new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true };
        var env = await CoreWebView2Environment.CreateAsync(null, data + "-ext", options);
        var c = await env.CreateCoreWebView2ControllerAsync(parent);
        var web = c.CoreWebView2;
        CoreWebView2BrowserExtension ext;
        try
        {
            ext = await web.Profile.AddBrowserExtensionAsync(folder);
        }
        catch (Exception e)
        {
            Report("extension install " + Path.GetFileName(folder), false, e.Message);
            c.Close();
            return;
        }
        Console.WriteLine("extension " + ext.Name + " id " + ext.Id + " enabled " + ext.IsEnabled);
        var done = new TaskCompletionSource<bool>();
        EventHandler<CoreWebView2NavigationCompletedEventArgs> h = (o, e) => done.TrySetResult(e.IsSuccess);
        web.NavigationCompleted += h;
        web.Navigate("http://localhost:" + port + "/plain");
        await done.Task;
        await Task.Delay(1500);
        var content = await web.ExecuteScriptAsync("document.documentElement.dataset.slendyExtension||''");
        // ExecuteScriptAsync returns a promise as {}, so the result is read from the title.
        await web.ExecuteScriptAsync("(async()=>{try{const r=await fetch('/blocked-by-extension');document.title='passed '+r.status}catch(e){document.title='blocked'}})()");
        await Task.Delay(1500);
        var blocked = web.DocumentTitle;
        done = new TaskCompletionSource<bool>();
        web.Navigate("chrome-extension://" + ext.Id + "/options.html");
        await Task.WhenAny(done.Task, Task.Delay(5000));
        await Task.Delay(1500);
        var page = web.DocumentTitle;
        Report("extension content script", content == "\"content\"", content);
        Report("extension declarativeNetRequest", blocked == "blocked", blocked);
        Report("extension page in a tab, storage", page == "options storage", page + " " + web.Source);
        await ext.EnableAsync(false);
        done = new TaskCompletionSource<bool>();
        web.Navigate("http://localhost:" + port + "/plain");
        await done.Task;
        await Task.Delay(1000);
        content = await web.ExecuteScriptAsync("document.documentElement.dataset.slendyExtension||''");
        Report("disabled extension stays out", content == "\"\"", content);
        await ext.RemoveAsync();
        c.Close();
    }
    static void Report(string name, bool ok, string detail)
    {
        Console.WriteLine(string.Format("{0,-34} {1}  {2}", name, ok ? "PASS" : "FAIL", detail));
        if (!ok)
            failed++;
    }

    static async Task Case(CoreWebView2Environment env, IntPtr parent, string name, bool filter,
                           Func<CoreWebView2Controller, Task> step, string inject = null)
    {
        var c = await env.CreateCoreWebView2ControllerAsync(parent);
        if (inject != null)
            await c.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(inject);
        c.Bounds = new System.Drawing.Rectangle(0, 0, 800, 600);
        var web = c.CoreWebView2;
        int intercepted = 0;
        if (filter)
        {
            // What Slendy does once filter lists are loaded.
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                                              CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (o, e) => intercepted++;
        }
        int before = sockets;
        var done = new TaskCompletionSource<bool>();
        web.NavigationCompleted += (o, e) => done.TrySetResult(e.IsSuccess);
        web.Navigate("http://localhost:" + port + "/");
        await done.Task;
        await Task.Delay(6000);
        var a = Parse(await web.ExecuteScriptAsync("JSON.stringify(report())"));
        await step(c);
        await Task.Delay(6000);
        var b = Parse(await web.ExecuteScriptAsync("JSON.stringify(report())"));
        var problems = new List<string>();
        if (!(bool)b["wsOpen"] || (bool)b["wsClosed"]) problems.Add("WebSocket closed");
        if ((int)b["ws"] <= (int)a["ws"]) problems.Add("no WebSocket messages after the step");
        if ((int)b["sse"] <= (int)a["sse"]) problems.Add("no Server-Sent Events after the step");
        if ((int)b["fetch"] <= (int)a["fetch"]) problems.Add("no fetch after the step");
        if (!(bool)b["idb"]) problems.Add("IndexedDB");
        if (!(bool)b["sw"]) problems.Add("Service Worker");
        var errs = (System.Collections.ArrayList)b["errors"];
        if (errs.Count > 0) problems.Add("errors: " + string.Join(" | ", errs.ToArray()));
        // A known engine fact: suspending closes WebSockets. Slendy therefore never suspends such pages;
        // if a later engine keeps them open, this line says so and the guard may be revisited.
        string note = null;
        if (name.EndsWith("WebSocket lost"))
        {
            bool lost = problems.Count == 2 && problems[0] == "WebSocket closed";
            note = lost ? "  expected: the engine still closes WebSockets of suspended pages"
                        : "  NOTE: the engine no longer closes WebSockets on suspend";
            if (lost)
                problems.Clear();
        }
        Console.WriteLine(string.Format("{0,-34} {1}  ws {2}->{3}  sse {4}->{5}  fetch {6}->{7}  sockets opened {8}{9}",
            name, problems.Count == 0 ? "PASS" : "FAIL", a["ws"], b["ws"], a["sse"], b["sse"], a["fetch"], b["fetch"],
            sockets - before, filter ? "  intercepted " + intercepted : ""));
        if (note != null)
            Console.WriteLine(note);
        foreach (var p in problems)
            Console.WriteLine("  - " + p);
        if (problems.Count > 0)
            failed++;
        c.Close();
    }

    static Dictionary<string, object> Parse(string quoted)
    {
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        return js.Deserialize<Dictionary<string, object>>(js.Deserialize<string>(quoted));
    }

    static async Task Serve(HttpListener l)
    {
        while (l.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await l.GetContextAsync(); } catch (Exception) { return; }
            var _ = Task.Run(() => Answer(ctx));
        }
    }

    static async Task Answer(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url.AbsolutePath;
            if (path == "/ws" && ctx.Request.IsWebSocketRequest)
            {
                Interlocked.Increment(ref sockets);
                var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
                var msg = new ArraySegment<byte>(Encoding.UTF8.GetBytes("tick"));
                while (ws.State == WebSocketState.Open)
                {
                    await ws.SendAsync(msg, WebSocketMessageType.Text, true, CancellationToken.None);
                    await Task.Delay(500);
                }
                return;
            }
            if (path == "/sse")
            {
                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.SendChunked = true;
                var o = ctx.Response.OutputStream;
                var b = Encoding.UTF8.GetBytes("data: x\n\n");
                while (true)
                {
                    await o.WriteAsync(b, 0, b.Length);
                    await o.FlushAsync();
                    await Task.Delay(500);
                }
            }
            string body = path == "/" ? Page : path == "/sw.js" ? Worker : path == "/plain" ? "<!doctype html><title>plain</title>" : "ok";
            ctx.Response.ContentType = path == "/sw.js" ? "text/javascript" : path == "/" || path == "/plain" ? "text/html; charset=utf-8" : "text/plain";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            var bytes = Encoding.UTF8.GetBytes(body);
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
            ctx.Response.Close();
        }
        catch (Exception)
        {
            try { ctx.Response.Abort(); } catch (Exception) { }
        }
    }
}
