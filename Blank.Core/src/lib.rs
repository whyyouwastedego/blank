use rstar::{
    primitives::{GeomWithData, Rectangle},
    RTree, AABB,
};
use rusqlite::{params, Connection};
use serde::Deserialize;
use serde_json::{json, Value as V};
use std::{
    collections::{HashMap, HashSet},
    ffi::{c_char, CStr, CString},
    panic::{catch_unwind, AssertUnwindSafe},
    sync::{Arc, Mutex},
};
use uuid::Uuid;

type Res<T> = Result<T, Box<dyn std::error::Error>>;
type Items = Vec<Arc<V>>;
type Index = RTree<GeomWithData<Rectangle<[f64; 2]>, usize>>;
fn s<'a>(v: &'a V, k: &str) -> &'a str {
    v[k].as_str().unwrap_or("")
}
fn n(v: &V, k: &str) -> f64 {
    v[k].as_f64().unwrap_or_default()
}
fn rect(v: &V) -> AABB<[f64; 2]> {
    let (x, y, w, h) = (n(v, "x"), n(v, "y"), n(v, "w"), n(v, "h"));
    let (sin, cos) = n(v, "angle").to_radians().sin_cos();
    let (dx, dy) = (
        (cos * w).abs() + (sin * h).abs(),
        (sin * w).abs() + (cos * h).abs(),
    );
    AABB::from_corners(
        [x + (w - dx) / 2., y + (h - dy) / 2.],
        [x + (w + dx) / 2., y + (h + dy) / 2.],
    )
}
fn index(rows: &Items) -> Res<Index> {
    let mut map = HashMap::new();
    for v in rows {
        let id = s(v, "id");
        if id.trim().is_empty()
            || id.len() > 256
            || id == "@project"
            || id.chars().any(char::is_control)
            || matches!(s(v, "kind"), "" | "project")
            || map.insert(id, v).is_some()
        {
            return Err("Invalid item ID or kind".into());
        }
        for key in [
            "parent",
            "note",
            "a",
            "b",
            "group",
            "color",
            "stroke",
            "text",
            "body",
            "data",
            "route",
            "points",
            "resource",
            "startPort",
            "endPort",
            "arrow",
        ] {
            if v.get(key).is_some_and(|val| !val.is_string()) {
                return Err("Invalid item field".into());
            }
        }
        if v.get("locked").is_some_and(|val| !val.is_boolean()) {
            return Err("Invalid locked flag".into());
        }
        for key in ["x", "y", "w", "h", "angle", "font", "opacity"] {
            let range = match key {
                "w" | "h" => 0.0..=1e9,
                "font" => 0.0..=10000.0,
                "opacity" => 0.0..=1.0,
                _ => -1e12..=1e12,
            };
            if v.get(key)
                .is_some_and(|val| !val.is_number() || !range.contains(&n(v, key)))
            {
                return Err("Invalid geometry".into());
            }
        }
    }
    let mut entries = vec![];
    for (i, v) in rows.iter().enumerate() {
        let p = s(v, "parent");
        let kind = s(v, "kind");
        let mut parent = p;
        for depth in 0..=128 {
            if parent.is_empty() {
                break;
            }
            let node = map.get(parent).ok_or("Missing parent")?;
            if depth == 128
                || (depth > 0 || matches!(kind, "board" | "note" | "folder"))
                    && s(node, "kind") != "folder"
            {
                return Err("Invalid hierarchy".into());
            }
            parent = s(node, "parent");
        }
        if matches!(kind, "board" | "note" | "folder") {
            continue;
        }
        if p.is_empty() || s(map[p], "kind") != "board" {
            return Err("Object outside board".into());
        }
        if !s(v, "note").is_empty()
            && !map
                .get(s(v, "note"))
                .is_some_and(|a| s(a, "kind") == "note")
        {
            return Err("Invalid note link".into());
        }
        let bounds = if kind == "edge" {
            let endpoint = |k: &str| {
                map.get(s(v, k))
                    .filter(|a| s(a, "parent") == p && s(a, "kind") != "edge")
                    .map(|a| rect(a))
                    .ok_or("Invalid endpoint")
            };
            let (a, b) = (endpoint("a")?, endpoint("b")?);
            use rstar::Envelope;
            a.merged(&b)
        } else {
            rect(v)
        };
        entries.push(GeomWithData::new(
            Rectangle::from_corners(bounds.lower(), bounds.upper()),
            i,
        ));
    }
    Ok(RTree::bulk_load(entries))
}

// Byte pairs only narrow the candidate list. Verify Unicode substrings exactly.
struct Search {
    docs: Vec<[String; 2]>,
    postings: HashMap<[u8; 2], Vec<usize>>,
}
impl Search {
    fn new(rows: &Items) -> Self {
        let mut postings: HashMap<_, Vec<usize>> = HashMap::new();
        let docs = rows
            .iter()
            .enumerate()
            .map(|(i, row)| {
                let doc = [s(row, "text").to_lowercase(), s(row, "body").to_lowercase()];
                for field in &doc {
                    for pair in field.as_bytes().windows(2) {
                        let list = postings.entry([pair[0], pair[1]]).or_default();
                        if list.last() != Some(&i) {
                            list.push(i)
                        }
                    }
                }
                doc
            })
            .collect();
        Self { docs, postings }
    }
    fn find(&self, rows: &Items, q: &str) -> V {
        let q = q.to_lowercase();
        let mut hits = vec![];
        let mut check = |i: usize| {
            if self.docs[i].iter().any(|f| f.contains(&q)) {
                hits.push(json!({"id":s(&rows[i],"id")}));
            }
        };
        if let Some(list) = q
            .as_bytes()
            .windows(2)
            .map(|p| {
                self.postings
                    .get(&[p[0], p[1]])
                    .map_or(&[][..], Vec::as_slice)
            })
            .min_by_key(|v| v.len())
        {
            for &i in list {
                check(i)
            }
        } else {
            for i in 0..rows.len() {
                check(i)
            }
        }
        json!({"items":hits})
    }
}

// Rank by distance from the project. Barycentric sweeps group related nodes
// within each rank. Each rank owns a disjoint strip of grid columns.
fn layout(nodes: &mut [V], edges: &[[&str; 2]]) {
    let ids: HashMap<_, _> = nodes
        .iter()
        .enumerate()
        .map(|(i, n)| (s(n, "id"), i))
        .collect();
    let count = nodes.len();
    let mut adj = vec![vec![]; count];
    for &[a, b] in edges {
        let (i, j) = (ids[a], ids[b]);
        adj[i].push(j);
        adj[j].push(i);
    }
    let mut ranks = vec![vec![0usize]];
    let mut seen = vec![false; count];
    seen[0] = true;
    loop {
        let mut next = vec![];
        for &i in ranks.last().unwrap() {
            for &j in &adj[i] {
                if !std::mem::replace(&mut seen[j], true) {
                    next.push(j)
                }
            }
        }
        if next.is_empty() {
            break;
        }
        ranks.push(next);
    }
    let mut pos = vec![0.0; count];
    let mut score = pos.clone();
    for pass in 0..6 {
        for k in 0..ranks.len() {
            let idx = if pass % 2 == 0 {
                k
            } else {
                ranks.len() - 1 - k
            };
            let rank = &mut ranks[idx];
            for &i in rank.iter() {
                score[i] = adj[i].iter().map(|&j| pos[j]).sum::<f64>() / adj[i].len().max(1) as f64;
            }
            rank.sort_by(|&a, &b| score[a].total_cmp(&score[b]));
            for (j, &i) in rank.iter().enumerate() {
                pos[i] = (j as f64 + 0.5) / rank.len() as f64 - 0.5;
            }
        }
    }
    let height = ((count as f64 * 2.).sqrt().ceil() as usize).max(8);
    let mut x = 0;
    for rank in ranks {
        let width = rank.len().div_ceil(height);
        let rows = rank.len().div_ceil(width);
        for (j, i) in rank.into_iter().enumerate() {
            nodes[i]["x"] = json!(x + (j % width) * 230);
            nodes[i]["y"] = json!((2 * (j / width) as i64 + 1 - rows as i64) * 70);
        }
        x += width * 230 + 65;
    }
}

struct Project {
    db: Connection,
    rows: Items,
    tree: Index,
    search: Search,
    state: String,
    rev: i64,
    undo: Vec<Items>,
    redo: Vec<Items>,
}
impl Project {
    fn open(path: &str) -> Res<Self> {
        let db = Connection::open(path)?;
        db.execute_batch("PRAGMA trusted_schema=OFF; PRAGMA synchronous=FULL;")?;
        let version: i64 = db.query_row("PRAGMA user_version", [], |r| r.get(0))?;
        if version == 0
            && db.query_row("SELECT count(*) FROM sqlite_schema", [], |r| {
                r.get::<_, i64>(0)
            })? == 0
        {
            let first = json!([{"kind":"board","id":Uuid::new_v4().to_string(),"text":"Доска 1"}]);
            let tx = db.unchecked_transaction()?;
            tx.execute_batch("CREATE TABLE blank(id INTEGER PRIMARY KEY, items TEXT NOT NULL, state TEXT NOT NULL, rev INTEGER NOT NULL); PRAGMA user_version=1;")?;
            tx.execute("INSERT INTO blank VALUES(1,?1,'',0)", [first.to_string()])?;
            tx.commit()?;
        } else if version != 1 {
            return Err("Unsupported project format".into());
        }
        if db.query_row("PRAGMA quick_check", [], |r| r.get::<_, String>(0))? != "ok" {
            return Err("Damaged database".into());
        }
        if db.query_row(
            "SELECT count(*) FROM sqlite_schema WHERE type IN ('trigger','view')",
            [],
            |r| r.get::<_, i64>(0),
        )? != 0
            || db.query_row("SELECT count(*) FROM blank", [], |r| r.get::<_, i64>(0))? != 1
        {
            return Err("Invalid project schema".into());
        }
        let (raw, state, rev) =
            db.query_row("SELECT items,state,rev FROM blank WHERE id=1", [], |r| {
                Ok((r.get::<_, String>(0)?, r.get(1)?, r.get(2)?))
            })?;
        if !(0..i64::MAX).contains(&rev) {
            return Err("Invalid revision".into());
        }
        let mut reader = serde_json::Deserializer::from_str(&raw);
        let rows = Items::deserialize(&mut reader)?;
        reader.end()?;
        let tree = index(&rows)?;
        Ok(Self {
            db,
            search: Search::new(&rows),
            rows,
            tree,
            state,
            rev,
            undo: vec![],
            redo: vec![],
        })
    }
    fn edited(&self, c: &V) -> Res<Items> {
        let mut del: HashSet<&str> = c["del"]
            .as_array()
            .into_iter()
            .flatten()
            .filter_map(V::as_str)
            .collect();
        let mut rows = self.rows.clone();
        let mut ids: HashMap<String, usize> = rows
            .iter()
            .enumerate()
            .map(|(i, v)| (s(v, "id").into(), i))
            .collect();
        for v in c["put"].as_array().into_iter().flatten() {
            let pos = *ids.entry(s(v, "id").into()).or_insert(rows.len());
            if pos == rows.len() {
                rows.push(Arc::new(v.clone()))
            } else {
                rows[pos] = Arc::new(v.clone())
            }
        }
        del.remove("");
        loop {
            let before = del.len();
            for v in &rows {
                if del.contains(s(v, "parent"))
                    || s(v, "kind") == "edge"
                        && (del.contains(s(v, "a")) || del.contains(s(v, "b")))
                {
                    del.insert(s(v, "id"));
                }
            }
            if before == del.len() {
                break;
            }
        }
        let mut next = vec![];
        for v in &rows {
            if del.contains(s(v, "id")) {
                continue;
            }
            let mut item = v.clone();
            if del.contains(s(v, "note")) {
                Arc::make_mut(&mut item)["note"] = json!("");
            }
            next.push(item)
        }
        if let Some(layer) = c["layer"].as_str() {
            let ids: std::collections::HashSet<_> = c["ids"]
                .as_array()
                .into_iter()
                .flatten()
                .filter_map(V::as_str)
                .collect();
            next.sort_by_key(|row| ids.contains(s(row, "id")) == (layer == "front"));
        }
        Ok(next)
    }
    fn graph(&self) -> V {
        let mut nodes = vec![json!({"id":"@project","kind":"project","text":"Проект"})];
        let mut edges = vec![];
        let notes: HashMap<_, _> = self
            .rows
            .iter()
            .filter(|r| s(r, "kind") == "note")
            .map(|r| (s(r, "text"), s(r, "id")))
            .collect();
        for v in &self.rows {
            let id = s(v, "id");
            let kind = s(v, "kind");
            if kind == "edge" {
                edges.push([s(v, "a"), s(v, "b")]);
                continue;
            }
            let node = V::Object(
                v.as_object()
                    .unwrap()
                    .iter()
                    .filter(|(k, _)| k.as_str() != "data")
                    .map(|(k, v)| (k.clone(), v.clone()))
                    .collect(),
            );
            nodes.push(node);
            let parent = s(v, "parent");
            edges.push([
                id,
                if parent.is_empty() {
                    "@project"
                } else {
                    parent
                },
            ]);
            if !s(v, "note").is_empty() && !matches!(kind, "board" | "folder" | "note") {
                edges.push([id, s(v, "note")]);
            }
            if kind == "note" {
                for part in s(v, "body").split("[[").skip(1) {
                    if let Some((name, _)) = part.split_once("]]") {
                        if let Some(target) = notes.get(name.trim()) {
                            edges.push([id, *target]);
                        }
                    }
                }
            }
        }
        layout(&mut nodes, &edges);
        json!({"items":nodes,"edges":edges})
    }
    fn call(&mut self, c: V) -> Res<V> {
        let op = s(&c, "op");
        match op {
            "graph" => return Ok(self.graph()),
            "search" => return Ok(self.search.find(&self.rows, s(&c, "q"))),
            "query" | "visible" => {
                let mut hits: Vec<_> = self
                    .tree
                    .locate_in_envelope_intersecting(&rect(&c))
                    .map(|h| h.data)
                    .filter(|&i| s(&self.rows[i], "parent") == s(&c, "parent"))
                    .collect();
                hits.sort_unstable();
                if op == "visible" {
                    return Ok(
                        json!({"items":hits.iter().map(|&i|json!({"id":s(&self.rows[i],"id")})).collect::<Vec<_>>()}),
                    );
                }
                return Ok(json!({"items":hits.iter().map(|&i|&self.rows[i]).collect::<Vec<_>>()}));
            }
            "state" => {
                let value = s(&c, "value");
                if self.db.execute(
                    "UPDATE blank SET state=?1 WHERE id=1 AND rev=?2",
                    params![value, self.rev],
                )? != 1
                {
                    return Err("Project changed externally".into());
                }
                self.state = value.into();
                return Ok(json!({"items":[]}));
            }
            "list" => (),
            "undo" if self.undo.is_empty() => (),
            "redo" if self.redo.is_empty() => (),
            "edit" | "undo" | "redo" => {
                let next = match op {
                    "edit" => self.edited(&c)?,
                    "undo" => self.undo.last().unwrap().clone(),
                    _ => self.redo.last().unwrap().clone(),
                };
                let tree = index(&next)?;
                let search = Search::new(&next);
                let tx = self.db.transaction()?;
                if tx.execute(
                    "UPDATE blank SET items=?1, rev=rev+1 WHERE id=1 AND rev=?2",
                    params![serde_json::to_string(&next)?, self.rev],
                )? != 1
                {
                    return Err("Project changed externally".into());
                }
                tx.commit()?;
                self.rev += 1;
                self.tree = tree;
                self.search = search;
                let prev = std::mem::replace(&mut self.rows, next);
                if op == "undo" {
                    self.undo.pop();
                    self.redo.push(prev)
                } else {
                    if op == "redo" {
                        self.redo.pop();
                    } else {
                        self.redo.clear()
                    }
                    self.undo.push(prev);
                    if self.undo.len() > 80 {
                        self.undo.remove(0);
                    }
                }
            }
            _ => return Err("Unknown command".into()),
        }
        Ok(json!({"items":self.rows,"state":self.state}))
    }
}

pub struct Handle(Mutex<Result<Project, String>>);
unsafe fn utf8<'a>(p: *const c_char) -> Res<&'a str> {
    if p.is_null() {
        return Err("Null string".into());
    }
    Ok(CStr::from_ptr(p).to_str()?)
}
// Callers own returned handles and strings. Close exactly once after calls finish.
#[no_mangle]
pub unsafe extern "C" fn blank_open(path: *const c_char) -> *mut Handle {
    catch_unwind(|| {
        Box::into_raw(Box::new(Handle(Mutex::new(
            utf8(path)
                .and_then(Project::open)
                .map_err(|e| e.to_string()),
        ))))
    })
    .unwrap_or(std::ptr::null_mut())
}
#[no_mangle]
pub unsafe extern "C" fn blank_call(h: *mut Handle, input: *const c_char) -> *mut c_char {
    catch_unwind(AssertUnwindSafe(|| {
        let run = || -> Res<V> {
            let mut lock = h
                .as_ref()
                .ok_or("Invalid handle")?
                .0
                .lock()
                .map_err(|_| "Core failure")?;
            let project = lock.as_mut().map_err(|e| e.clone())?;
            project.call(serde_json::from_str(utf8(input)?)?)
        };
        CString::new(
            run()
                .unwrap_or_else(|e| json!({"error":e.to_string()}))
                .to_string(),
        )
        .unwrap()
        .into_raw()
    }))
    .unwrap_or(std::ptr::null_mut())
}
#[no_mangle]
pub unsafe extern "C" fn blank_close(h: *mut Handle) {
    if !h.is_null() {
        let _ = catch_unwind(AssertUnwindSafe(|| drop(Box::from_raw(h))));
    }
}
#[no_mangle]
pub unsafe extern "C" fn blank_free(p: *mut c_char) {
    if !p.is_null() {
        let _ = catch_unwind(|| drop(CString::from_raw(p)));
    }
}

#[test]
fn history_and_index() -> Res<()> {
    let mut p = Project::open(":memory:")?;
    let board = p.rows[0]["id"].clone();
    p.call(json!({"op":"edit","put":[{"kind":"rect","id":"x","parent":board,"w":10,"h":20}]}))?;
    let q = json!({"op":"query","parent":board,"x":2,"y":3,"w":1,"h":1});
    assert_eq!(p.call(q.clone())?["items"][0]["id"], "x");
    assert!(p
        .call(json!({"op":"edit","put":[{"kind":"edge","id":"e","parent":board}]}))
        .is_err());
    p.call(json!({"op":"edit","del":[board]}))?;
    assert!(p.rows.is_empty());
    p.call(json!({"op":"undo"}))?;
    assert_eq!(p.call(q)?["items"][0]["id"], "x");
    p.call(json!({"op":"redo"}))?;
    assert!(p.rows.is_empty());
    Ok(())
}

#[test]
fn search_tracks_history() -> Res<()> {
    let mut p = Project::open(":memory:")?;
    let q = json!({"op":"search","q":"мЫсЛЬ"});
    p.call(json!({"op":"edit","put":[{"id":"n","kind":"note","text":"ABC","body":"Мысль!"}]}))?;
    assert_eq!(p.call(q.clone())?["items"], json!([{"id":"n"}]));
    assert_eq!(
        p.call(json!({"op":"search","q":"b"}))?["items"],
        json!([{"id":"n"}])
    );
    p.call(json!({"op":"undo"}))?;
    assert_eq!(p.call(q.clone())?["items"], json!([]));
    p.call(json!({"op":"redo"}))?;
    assert_eq!(p.call(q)?["items"], json!([{"id":"n"}]));
    Ok(())
}

#[test]
fn graph_spacing_and_links() -> Res<()> {
    let mut p = Project::open(":memory:")?;
    let id = p.rows[0]["id"].clone();
    let mut put: Vec<V> = (0..500)
        .map(|i| json!({"kind":"rect","id":i.to_string(),"parent":id}))
        .collect();
    put.push(json!({"kind":"edge","id":"e","a":"1","b":"10","parent":id}));
    put.push(json!({"kind":"note","id":"n","text":"Test","body":"[[Doc]]"}));
    put.push(json!({"kind":"note","id":"m","text":"Doc"}));
    p.call(json!({"op":"edit","put":put}))?;
    let graph = p.graph();
    assert_eq!(graph, p.graph());
    let edges = graph["edges"].as_array().unwrap();
    for pair in [
        json!([id, "@project"]),
        json!(["1", "10"]),
        json!(["n", "m"]),
    ] {
        assert!(edges.contains(&pair))
    }
    let nodes = graph["items"].as_array().unwrap();
    assert_eq!(nodes.len(), 504);
    for (i, a) in nodes.iter().enumerate() {
        for b in &nodes[..i] {
            assert!((n(a, "x") - n(b, "x")).abs() >= 180. || (n(a, "y") - n(b, "y")).abs() >= 105.);
        }
    }
    Ok(())
}

#[test]
fn rejected_data_does_not_persist() -> Res<()> {
    let mut p = Project::open(":memory:")?;
    for item in [
        json!({"kind":"board","id":"@project"}),
        json!({"kind":"note","id":"note","text":{}}),
        json!({"kind":"folder","id":"folder","parent":"folder"}),
        json!({"kind":"rect","id":"obj","w":-4,"parent":p.rows[0]["id"]}),
    ] {
        assert!(p.call(json!({"op":"edit","put":[item]})).is_err());
    }
    assert_eq!(p.rev, 0);
    assert!(p.undo.is_empty());
    Ok(())
}
