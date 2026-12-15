// Counts a page's open WebSocket, EventSource and WebRTC connections. Suspending a page closes its
// WebSockets for good (tests/web/Compat.cs), so a page that holds one is neither suspended nor unloaded.
// Shared with the web compatibility test, so the test checks the script Slendy really injects.
static class Connections
{
    /// Wraps the constructors in a Proxy: prototypes, constants and instanceof stay as they were.
    public static string Script(string name)
    {
        return @"(()=>{const conns=new Set();
 for(const n of ['WebSocket','EventSource','RTCPeerConnection']){const C=window[n];if(typeof C!=='function')continue;
 window[n]=new Proxy(C,{construct(t,a,nt){const o=Reflect.construct(t,a,nt);conns.add(new WeakRef(o));return o}})}
 Object.defineProperty(window,'" + name + @"',{value:()=>{let n=0;for(const r of conns){const o=r.deref();
 if(o&&(o.readyState!==undefined?o.readyState<2:!/closed|failed/.test(o.connectionState)))n++;else conns.delete(r)}return n}});
 })();";
    }
}
