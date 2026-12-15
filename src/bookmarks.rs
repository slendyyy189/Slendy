//! Netscape bookmark exchange. Only import links; never load the document in a renderer.
use crate::{model::Link, navigation::safe};
use std::collections::HashSet;
fn escape(text: &str) -> String {
    text.replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
        .replace('"', "&quot;")
        .replace('\'', "&#39;")
        .replace(['\n', '\r'], " ")
}
fn unescape(text: &str) -> String {
    text.replace("&lt;", "<")
        .replace("&gt;", ">")
        .replace("&quot;", "\"")
        .replace("&#39;", "'")
        .replace("&apos;", "'")
        .replace("&amp;", "&")
}
pub fn export(links: &[Link]) -> String {
    let mut out=String::from("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>Slendy</TITLE>\n<H1>Slendy</H1>\n<DL><p>\n");
    let mut open = Vec::<&str>::new();
    for l in links {
        if safe(&l.url).is_none() {
            continue;
        }
        let path = l
            .stamp
            .split('/')
            .filter(|x| !x.is_empty())
            .take(10)
            .collect::<Vec<_>>();
        let same = open.iter().zip(&path).take_while(|(a, b)| a == b).count();
        for _ in same..open.len() {
            out.push_str("</DL><p>\n")
        }
        open.truncate(same);
        for &part in &path[same..] {
            out.push_str(&format!("<DT><H3>{}</H3>\n<DL><p>\n", escape(part)));
            open.push(part)
        }
        out.push_str(&format!(
            "<DT><A HREF=\"{}\">{}</A>\n",
            escape(&l.url),
            escape(&l.title)
        ));
    }
    for _ in 0..=open.len() {
        out.push_str("</DL><p>\n")
    }
    out
}
fn label<'a>(line: &'a str, lower: &str, end: &str) -> Option<&'a str> {
    let i = line.find('>')? + 1;
    let j = lower.find(end)?;
    line.get(i..j)
}
fn href(line: &str, lower: &str) -> Option<String> {
    let end = line.find('>')?;
    let attrs = lower.get(..end)?;
    let i = attrs.find(" href=")? + 6;
    let text = line.get(i..end)?.trim_start();
    let quote = text.chars().next()?;
    if !matches!(quote, '"' | '\'') {
        return None;
    }
    let raw = text.get(1..)?.split_once(quote)?.0;
    if raw.len() > 8192 {
        return None;
    }
    safe(&unescape(raw)).map(Into::into)
}
pub fn import(html: &str, links: &mut Vec<Link>) -> Result<usize, &'static str> {
    if html.len() > 4 * 1024 * 1024 {
        return Err("HTML > 4 MiB");
    }
    let mut known = links.iter().map(|l| l.url.clone()).collect::<HashSet<_>>();
    let mut path = Vec::new();
    let mut accepted = Vec::new();
    for line in html.lines() {
        let lower = line.to_ascii_lowercase();
        if let Some(i) = lower.find("<h3") {
            if let Some(name) = label(&line[i..], &lower[i..], "</h3>") {
                if path.len() >= 10 {
                    return Err("Folder nesting > 10");
                }
                path.push(
                    unescape(name)
                        .replace('/', "∕")
                        .chars()
                        .take(80)
                        .collect::<String>(),
                );
            }
        } else if lower.contains("</dl>") {
            path.pop();
        } else if let Some(i) = lower.find("<a ") {
            let (line, lower) = (&line[i..], &lower[i..]);
            if let (Some(url), Some(title)) = (href(line, lower), label(line, lower, "</a>")) {
                if known.insert(url.clone()) {
                    accepted.push(Link {
                        title: unescape(title).chars().take(200).collect(),
                        url,
                        stamp: path.join("/"),
                        ..Link::default()
                    });
                    if accepted.len() + links.len() > 2500 {
                        return Err("Limit 2500");
                    }
                }
            }
        }
    }
    let count = accepted.len();
    links.extend(accepted);
    Ok(count)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn roundtrip() {
        let mut links = vec![Link {
            url: "https://example.org/?q=a&b=x".into(),
            title: "A & <B> '".into(),
            stamp: "Docs/Notes".into(),
            ..Link::default()
        }];
        let html = export(&links);
        assert!(!html.contains("<B>"));
        assert_eq!(import(&html, &mut links), Ok(0));
        let mut other = vec![];
        assert_eq!(import(&html, &mut other), Ok(1));
        assert_eq!(links[0].stamp, other[0].stamp);
        assert_eq!(links[0].title, other[0].title);
        assert_eq!(links[0].url, other[0].url);
    }
    #[test]
    fn reject_active_content() {
        let input="<DT><A HREF=\"javascript:alert(1)\">Test</A>\n<DT><A HREF=\"file:///c:/\">Disk</A>\n<DT><A HREF='https://rust-lang.org'>Rust</A>";
        let mut links = vec![];
        assert_eq!(import(input, &mut links), Ok(1));
        assert_eq!(links[0].title, "Rust");
    }
}
