//! Slendy research probe: load a page, run its scripts with Boa (blitz-vibey-script),
//! lay it out and write a PNG. Prints timings and JS errors.
//! cargo run --release --example js_probe -- <url> <out.png>

use anyrender::{AntiAliasing, PaintScene as _, render_to_buffer};
use anyrender_vello_cpu::VelloCpuImageRenderer;
use blitz_dom::{Document as _, DocumentConfig, util::Color};
use blitz_net::Provider;
use blitz_paint::paint_scene;
use blitz_traits::shell::{ColorScheme, Viewport};
use blitz_vibey_script::{FetchError, ScriptDocument, ScriptFetcher};
use peniko::Fill;
use peniko::kurbo::Rect;
use std::collections::HashMap;
use std::sync::Arc;
use std::time::{Duration, Instant};
use url::Url;

const UA: &str = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";

struct Prefetched(HashMap<Url, String>);
impl ScriptFetcher for Prefetched {
    fn fetch(&self, url: &Url) -> Result<String, FetchError> {
        if let Some(s) = self.0.get(url) {
            return Ok(s.clone());
        }
        blitz_vibey_script::DefaultScriptFetcher.fetch(url)
    }
}

#[tokio::main]
async fn main() {
    let start = Instant::now();
    let url = Url::parse(&std::env::args().nth(1).expect("url")).expect("valid url");
    let out = std::env::args().nth(2).unwrap_or_else(|| "probe.png".into());
    let client = reqwest::Client::builder().user_agent(UA).build().unwrap();
    let html = if url.scheme() == "file" {
        std::fs::read_to_string(url.to_file_path().unwrap()).unwrap()
    } else {
        client.get(url.clone()).send().await.unwrap().text().await.unwrap()
    };
    let fetched = start.elapsed();
    let (w, h) = (1280u32, 900u32);
    let net = Arc::new(Provider::new(None));
    let doc = ScriptDocument::from_markup(
        &html,
        DocumentConfig {
            base_url: Some(url.to_string()),
            net_provider: Some(Arc::clone(&net) as _),
            viewport: Some(Viewport::new(w, h, 1.0, ColorScheme::Light)),
            ..Default::default()
        },
    );
    let mut scripts = HashMap::new();
    let urls = doc.external_script_urls();
    for u in &urls {
        if u.scheme() == "http" || u.scheme() == "https" {
            if let Ok(r) = client.get(u.clone()).send().await {
                if let Ok(t) = r.text().await {
                    scripts.insert(u.clone(), t);
                }
            }
        }
    }
    let script_bytes: usize = scripts.values().map(|s| s.len()).sum();
    let mut doc = doc.with_fetcher(Prefetched(scripts));
    let js = Instant::now();
    doc.execute_scripts();
    let js_time = js.elapsed();
    // Let timers and network settle for up to 3 seconds.
    let settle = Instant::now();
    while settle.elapsed() < Duration::from_secs(3) {
        doc.poll(None);
        doc.inner_mut().resolve_at_time_origin();
        if net.is_empty() && doc.next_deadline().is_none() {
            break;
        }
        std::thread::sleep(Duration::from_millis(20));
    }
    doc.inner_mut().resolve_at_time_origin();
    let errors = doc.take_js_errors();
    let messages = doc.take_messages();
    let buffer = render_to_buffer::<VelloCpuImageRenderer, _>(
        |scene| {
            scene.fill(Fill::NonZero, Default::default(), Color::WHITE, Default::default(), &Rect::new(0.0, 0.0, w as f64, h as f64), AntiAliasing::Enabled);
            paint_scene(scene, &mut doc.inner_mut(), 1.0, w, h, 0, 0);
        },
        w,
        h,
    );
    let file = std::fs::File::create(&out).unwrap();
    let mut enc = png::Encoder::new(file, w, h);
    enc.set_color(png::ColorType::Rgba);
    enc.set_depth(png::BitDepth::Eight);
    let mut wr = enc.write_header().unwrap();
    wr.write_image_data(&buffer).unwrap();
    wr.finish().unwrap();
    println!(
        "url={url} html_kb={} scripts={} script_kb={} fetch_ms={} js_ms={} total_ms={} js_errors={} console={}",
        html.len() / 1024,
        urls.len(),
        script_bytes / 1024,
        fetched.as_millis(),
        js_time.as_millis(),
        start.elapsed().as_millis(),
        errors.len(),
        messages.len()
    );
    for e in errors.iter().take(4) {
        println!("  error: {}", e.chars().take(160).collect::<String>());
    }
}
