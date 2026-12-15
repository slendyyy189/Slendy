//! Checks Slendy Shield with real filter lists: memory of the compiled engine, a few known ad and
//! tracker requests that must be blocked, and requests of real-time web apps that must pass.
//! Usage: cargo run --release --example shield -- <folder with easylist.txt ...>
use slendy::filters;
fn private_mb() -> u64 {
    let pid = std::process::id().to_string();
    let list: Vec<u64> = serde_json::from_str(&slendy::resources::memory(&pid)).unwrap();
    list[0]
}
fn main() {
    let dir = std::env::args().nth(1).expect("folder with lists");
    let before = private_mb();
    let started = std::time::Instant::now();
    filters::configure(1, &[], &[]);
    let files = filters::load(&dir, std::env::args().any(|a| a == "--strict")).unwrap();
    println!(
        "lists {files}, load {} ms, engine private memory about {} MB",
        started.elapsed().as_millis(),
        private_mb().saturating_sub(before)
    );
    let blocked = [
        (
            "https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js",
            "https://news.example/",
            6,
        ),
        (
            "https://securepubads.g.doubleclick.net/tag/js/gpt.js",
            "https://news.example/",
            6,
        ),
        (
            "https://www.google-analytics.com/analytics.js",
            "https://news.example/",
            6,
        ),
        (
            "https://static.ads-twitter.com/uwt.js",
            "https://news.example/",
            6,
        ),
        (
            "https://mc.yandex.ru/metrika/tag.js",
            "https://news.example/",
            6,
        ),
        (
            "https://an.yandex.ru/system/context.js",
            "https://news.example/",
            6,
        ),
    ];
    let allowed = [
        (
            "https://www.faceit.com/api/users/v1/sessions/me",
            "https://www.faceit.com/ru/home",
            7,
        ),
        (
            "https://api.faceit.com/friend-requests/v1/users/x/friends",
            "https://www.faceit.com/ru/home",
            7,
        ),
        (
            "wss://edge.faceit.com/v1/ws",
            "https://www.faceit.com/ru/home",
            11,
        ),
        (
            "https://www.faceit.com/api/presence/v1/users",
            "https://www.faceit.com/ru/home",
            7,
        ),
        (
            "https://steamcommunity.com/chat/",
            "https://steamcommunity.com/",
            1,
        ),
        (
            "wss://gateway.discord.gg/?v=10&encoding=json",
            "https://discord.com/channels/@me",
            11,
        ),
        (
            "https://www.youtube.com/youtubei/v1/player",
            "https://www.youtube.com/watch?v=x",
            7,
        ),
        (
            "https://rr1---sn-x.googlevideo.com/videoplayback?id=1",
            "https://www.youtube.com/watch?v=x",
            9,
        ),
        ("wss://irc-ws.chat.twitch.tv/", "https://www.twitch.tv/", 11),
        ("https://gql.twitch.tv/gql", "https://www.twitch.tv/", 7),
        (
            "https://web.telegram.org/k/",
            "https://web.telegram.org/",
            0,
        ),
        ("https://api.github.com/graphql", "https://github.com/", 7),
        (
            "https://chatgpt.com/backend-api/conversation",
            "https://chatgpt.com/",
            7,
        ),
        (
            "https://claude.ai/api/organizations",
            "https://claude.ai/",
            7,
        ),
    ];
    let mut bad = 0;
    for (url, page, kind) in blocked {
        let b = filters::verdict(url, page, kind);
        println!("{} must block  {url}", if b { "ok  " } else { "MISS" });
        bad += usize::from(!b);
    }
    for (url, page, kind) in allowed {
        let b = filters::verdict(url, page, kind);
        println!("{} must pass   {url}", if b { "BLOCKED" } else { "ok  " });
        bad += usize::from(b);
    }
    let css = filters::generic("https://news.example/", "ADBox adsbygoogle-box content", "");
    let hidden = css.lines().count();
    println!("generic rules for .ADBox .adsbygoogle-box .content: {hidden}");
    bad += usize::from(hidden != 2);
    std::process::exit(bad as i32);
}
