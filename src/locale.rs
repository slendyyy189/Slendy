//! Source strings are also Russian fallbacks. Keep site content out of the catalog.
use std::collections::BTreeMap;
pub fn catalog(code: &str) -> String {
    let lang = match code {
        "en" => 1,
        "de" => 2,
        _ => return "{}".into(),
    };
    let mut pairs = BTreeMap::new();
    for row in include_str!("translations.tsv").lines() {
        let cols: Vec<_> = row.split('|').collect();
        if cols.len() == 3 {
            pairs.insert(cols[0], cols[lang]);
        }
    }
    serde_json::to_string(&pairs).unwrap_or_default()
}
#[test]
fn translations_have_matching_keys() {
    let mut keys = std::collections::HashSet::new();
    for row in include_str!("translations.tsv").lines() {
        let cols: Vec<_> = row.split('|').collect();
        assert_eq!(cols.len(), 3);
        assert!(cols.iter().all(|s| !s.trim().is_empty()));
        assert!(keys.insert(cols[0]));
    }
    assert!(catalog("de").contains("Einstellungen"));
    assert!(catalog("en").contains("History"));
}
