//! Deterministic local HTTP page used only by the UI and performance tests.
use std::{
    io::{Read, Write},
    net::{TcpListener, TcpStream},
    time::Duration,
};
fn respond(mut stream: TcpStream) {
    let _ = stream.set_read_timeout(Some(Duration::from_secs(3)));
    let mut buf = [0; 8192];
    let n = stream.read(&mut buf).unwrap_or_default();
    let req = String::from_utf8_lossy(&buf[..n]);
    let path = req.split_whitespace().nth(1).unwrap_or("/");
    let (mime, body) = if path == "/probe.js" {
        ("application/javascript","document.title='Probe loaded';document.querySelector('h1').textContent='Probe loaded';".to_owned())
    } else if path == "/check" {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>Probe blocked</title><h1>Probe blocked</h1><script src="/probe.js"></script>"#.to_owned())
    } else if path == "/links" {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>Link test</title><style>body{margin:0}a{display:block;width:500px;height:120px;line-height:120px;background:#d9ceff}</style><a href="/2">Middle click me</a><a id="blank" href="/3" target="_blank">New tab</a>"#.to_string())
    } else if path == "/popup" {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>Popup test</title><button style="width:300px;height:90px" onclick="window.open('/opened')">Open</button><script>addEventListener('message',e=>{if(e.data=='hello'){document.title='Answer received';e.source.postMessage('close','*')}})</script>"#.to_owned())
    } else if path == "/opened" {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>Opened</title><h1>Opened</h1><script>addEventListener('message',()=>setTimeout(()=>close(),600));if(opener)opener.postMessage('hello','*')</script>"#.to_owned())
    } else if path == "/full" {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>Full screen test</title><button style="width:300px;height:90px" onclick="document.documentElement.requestFullscreen()">Full screen</button>"#.to_owned())
    } else if path.starts_with("/spa") {
        ("text/html",r#"<!doctype html><meta charset=utf-8><title>App</title><button style="width:300px;height:90px" onclick="history.pushState({},'','/spa/inner');document.title='Inner'">Go inside</button>"#.to_owned())
    } else if path == "/long" {
        ("text/html",format!("<!doctype html><meta charset=utf-8><title>Long page</title><input style='width:300px;height:40px' placeholder='Draft'>{}",(1..=200).map(|n|format!("<p>Line {n}, findable word{}</p>",if n%50==0{" needle"}else{""})).collect::<String>()))
    } else if path == "/download" {
        ("application/octet-stream\r\nContent-Disposition: attachment; filename=\"Slendy-test.txt\"","Slendy download test\r\n".into())
    } else {
        let page = path.trim_matches('/').parse::<u32>().unwrap_or_default();
        ("text/html",format!("<!doctype html><meta charset=utf-8><title>Slendy test {page}</title><style>body{{font:20px system-ui;margin:10vh;background:#eeeaff;color:#211944}}</style><h1>Slendy test {page}</h1><p>Local benchmark page</p><a href='/download'>Download test</a><input placeholder='Form test'>"))
    };
    let _=write!(stream,"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nConnection: close\r\nContent-Length: {}\r\nCache-Control: no-store\r\n\r\n{body}",body.len());
}
fn main() {
    let listener = TcpListener::bind("127.0.0.1:39871").expect("Port 39871 is already in use");
    for s in listener.incoming().flatten() {
        std::thread::spawn(|| respond(s));
    }
}
