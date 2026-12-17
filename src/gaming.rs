use serde_json::{json, Value};

fn count(row: &Value, name: &str) -> Option<u32> {
    let v = &row["stats"][name];
    v.as_str()
        .and_then(|s| s.parse().ok())
        .or_else(|| u32::try_from(v.as_u64()?).ok())
}

// Each metric uses only matches with the required fields. Zero deaths has no finite K/D.
pub fn recent(raw: &str) -> Result<String, String> {
    let data: Value = serde_json::from_str(raw).map_err(|_| "Invalid matches")?;
    let rows = data["items"].as_array().ok_or("Missing matches")?;
    let mut kills = 0u64;
    let mut games = 0;
    let mut paired = 0u64;
    let mut deaths = 0u64;
    let mut wins = 0;
    let mut losses = 0;
    for row in rows.iter().take(20) {
        if let Some(k) = count(row, "Kills") {
            kills += u64::from(k);
            games += 1;
            if let Some(d) = count(row, "Deaths") {
                paired += u64::from(k);
                deaths += u64::from(d);
            }
        }
        match count(row, "Result") {
            Some(1) => wins += 1,
            Some(0) => losses += 1,
            _ => {}
        }
    }
    Ok(json!({
        "matches": rows.len().min(20),
        "avg": (games > 0).then(|| format!("{:.1}",kills as f64 / f64::from(games))),
        "kd": (deaths > 0).then(|| format!("{:.2}",paired as f64 / deaths as f64)),
        "results": (wins + losses > 0).then(|| format!("{wins} W   {losses} L"))
    })
    .to_string())
}

#[test]
fn aggregate_only_reported_fields() {
    let result=recent(r#"{"items":[{"stats":{"Kills":"21","Deaths":"7","Result":"1"}},{"stats":{"Kills":9,"Deaths":13,"Result":0}},{"stats":{}}]}"#).unwrap();
    let data: Value = serde_json::from_str(&result).unwrap();
    assert_eq!(data["avg"], "15.0");
    assert_eq!(data["kd"], "1.50");
    assert_eq!(data["results"], "1 W   1 L");
    let empty: Value = serde_json::from_str(
        &recent(r#"{"items":[{"stats":{"Kills":"8","Deaths":"0"}}]}"#).unwrap(),
    )
    .unwrap();
    assert!(empty["kd"].is_null() && empty["results"].is_null());
    assert!(recent("{}").is_err());
}
