"use strict";
const $ = id => document.getElementById(id);
const make = (tag, className, text) => {
  const e = document.createElement(tag);
  if (className) e.className = className;
  if (text !== undefined) e.textContent = text;
  return e;
};

const MOST = 600;
const FIVE_MINUTES = 5 * 60 * 1000;
let state = null, chat = "", lines = [], more = false, events = null, sent = 0, busy = false, loading = 0, unseen = false;
// The last block that was drawn, and the first message that was new on opening.
let tail = null, newFrom = 0, look = "";
// Folders that were opened or closed here, whatever they are in the game.
const folded = new Map(JSON.parse(localStorage.folded || "[]"));
// What is typed goes with its chat.
const drafts = new Map(), chosen = new Map();

async function api(path, body) {
  const r = await fetch("/api/" + path, body === undefined ? {} : { method: "POST", body: JSON.stringify(body) });
  if (r.status === 401) { lock(); throw new Error("Passcode needed"); }
  const got = await r.json();
  if (!r.ok) throw new Error(got.error || "That didn't work");
  return got;
}

function lock(note = "") {
  if (events) events.close();
  events = null;
  state = null; chat = ""; lines = [];
  drafts.clear(); chosen.clear();
  $("said").replaceChildren(); $("tabs").replaceChildren();
  picker(false); names(false);
  $("text").value = "";
  document.title = "Murmur";
  $("app").hidden = true;
  $("door").hidden = false;
  $("door-note").textContent = note;
  $("code").focus();
}

async function start() {
  try {
    const now = await api("state");
    $("door").hidden = true;
    $("app").hidden = false;
    fonts();
    show(now);
    listen();
    await open(now.chats.some(c => c.id === chat) ? chat : now.chats[0]?.id || "");
  } catch (e) {
    if ($("door").hidden) { offline(true); setTimeout(start, 3000); }
  }
}

function listen() {
  if (events) events.close();
  const mine = events = new EventSource("/api/events");
  let was = false;
  mine.onopen = () => {
    offline(false);
    // Something may have been said in between.
    if (was) refresh();
    was = true;
  };
  mine.onerror = () => {
    offline(true);
    // It may also be that this browser was signed out.
    if (mine === events) api("state").then(() => { if (mine === events && mine.readyState === 2) listen(); }, () => {
      if (mine === events && mine.readyState === 2) setTimeout(() => mine === events && listen(), 3000);
    });
  };
  mine.addEventListener("state", e => show(JSON.parse(e.data)));
  mine.addEventListener("again", refresh);
  mine.addEventListener("said", e => {
    const m = JSON.parse(e.data);
    if (!m.in.includes(chat)) return;
    if (lines.length && m.n <= lines[lines.length - 1].n) return;
    const low = atEnd();
    lines.push(m);
    if (lines.length > MOST && low) { lines = lines.slice(-MOST); more = true; draw(); }
    else add(m, true);
    $("empty").hidden = true;
    if (low || m.mine) end(); else { unseen = true; $("down").hidden = false; }
    seen();
  });
}

async function refresh() {
  lines = [];
  try { show(await api("state")); await open(chat); } catch { }
}

const offline = is => { $("link").textContent = is ? "Not connected. Trying again…" : state && !state.me ? "Not logged in" : ""; };

// The letters of the game window are a large file, so only from this PC. Elsewhere it's what the device has.
let lettered = false;
function fonts() {
  if (lettered) return;
  lettered = true;
  const add = (name, file) => new FontFace(name, `url(/api/${file})`).load().then(f => document.fonts.add(f)).catch(() => { });
  add("Icons", "icons");
  if (["localhost", "127.0.0.1"].includes(location.hostname)) add("Murmur", "letters");
}

function show(now) {
  const before = look;
  state = now;
  look = JSON.stringify(now.look);
  if (look !== before) dress(now.look);
  offline(false);
  const all = now.chats.reduce((n, c) => n + (c.mixed ? 0 : c.unread), 0);
  document.title = (all ? `(${count(all)}) ` : "") + "Murmur";
  rail();
  if (chat && !here()) open(now.chats[0]?.id || "");
  else {
    ways();
    // The colours come with the messages.
    if (before && look !== before) refresh();
  }
}

function dress(l) {
  const root = document.documentElement;
  for (const [k, v] of Object.entries(l.colours)) root.style.setProperty("--" + k, v);
  root.style.setProperty("--blocks", l.blocks * 100 + "%");
  root.style.fontSize = Math.max(l.size, matchMedia("(pointer: coarse)").matches ? 16 : 10) + "px";
  root.style.colorScheme = l.light ? "light" : "dark";
  document.body.classList.toggle("rows", l.rows);
  document.body.classList.toggle("lined", l.lineUp);
  document.body.classList.toggle("still", !l.animate);
  document.querySelector("meta[name=theme-color]").content = l.colours.side;
}

function rail() {
  const tabs = [], more = [], groups = new Map();
  for (const c of state.chats) {
    if (c.more) { more.push(c); continue; }
    if (!c.folder) { tabs.push(tab(c)); continue; }
    let g = groups.get(c.folder);
    if (!g) {
      groups.set(c.folder, g = { chats: [], box: make("div") });
      tabs.push(g.box);
    }
    g.chats.push(c);
  }
  for (const f of state.folders) if (groups.has(f.id)) folder(groups.get(f.id).box, f, groups.get(f.id).chats);
  if (more.length) {
    const box = make("div");
    folder(box, { id: "", name: "More chats", icon: "\uf141", closed: true }, more);
    tabs.push(box);
  }
  keep($("tabs"), tabs);
}

// Without losing where the keyboard is.
function keep(box, now) {
  const at = document.activeElement, id = box.contains(at) ? at.dataset.id : undefined;
  box.replaceChildren(...now);
  if (id !== undefined) [...box.querySelectorAll(".tab")].find(b => b.dataset.id === id)?.focus({ preventScroll: true });
}

function folder(box, f, chats) {
  const closed = folded.has(f.id) ? folded.get(f.id) : f.closed, id = FOLDER + f.id, on = !!f.id && chat === id;
  box.className = "folder" + (closed ? "" : " open");
  const b = make("button", "tab");
  b.type = "button";
  b.dataset.id = id;
  b.title = f.name;
  b.setAttribute("aria-expanded", !closed);
  b.setAttribute("aria-label", f.name);
  const face = make("i", "fa" + (f.icon ? "" : " plain"), f.icon || "\uf07b");
  if (f.ink) face.style.color = f.ink;
  if (!f.icon && f.name) {
    const letter = make("span", "letter", [...f.name][0].toUpperCase());
    if (f.letterInk) letter.style.color = f.letterInk;
    face.append(letter);
  }
  b.append(face, make("span", "name", f.name));
  b.setAttribute("aria-current", on || (closed && chats.some(c => c.id === chat)));
  if (closed) {
    b.classList.toggle("flash", chats.some(c => c.flash));
    number(b, chats.reduce((n, c) => n + c.unread, 0));
  }
  // The first click shows all of it together, the next ones close and open it.
  b.onclick = () => {
    folded.set(f.id, f.id && !on ? false : !closed);
    localStorage.folded = JSON.stringify([...folded]);
    rail();
    if (f.id && !on) open(id);
  };
  box.append(b, ...(closed ? [] : chats.map(tab)));
}

function tab(c) {
  const b = make("button", "tab" + (c.flash && c.id !== chat ? " flash" : ""));
  b.type = "button";
  b.dataset.id = c.id;
  b.title = c.name;
  b.setAttribute("aria-label", c.name);
  b.setAttribute("aria-current", c.id === chat);
  if (c.paint) {
    const square = make("span", "square", c.name[0]);
    paint(square, c.paint, "mix");
    b.append(square);
  } else {
    const icon = make("i", "fa", c.icon);
    icon.style.color = c.ink;
    b.append(icon);
  }
  if (c.number) b.append(make("span", "number", c.number));
  if (c.online) b.append(make("span", `dot ${c.online}${c.old ? " old" : ""}`));
  const name = make("span", "name", c.name);
  if (!c.flash || c.id === chat) name.style.color = c.ink;
  b.append(name);
  if (c.waits) b.append(make("i", "fa waits", "\uf3e5"));
  if (c.id !== chat) number(b, c.unread);
  b.onclick = () => { open(c.id); if (narrow()) names(false); };
  return b;
}

const number = (b, n) => { if (n) b.append(make("b", "count", count(n))); };

function paint(e, p, mix) {
  e.style.setProperty("--from", p.ink);
  if (p.to) { e.classList.add(mix); e.style.setProperty("--to", p.to); if (p.moves) e.classList.add("moves"); }
  if (p.glow) { e.classList.add("glow"); e.style.setProperty("--glow", p.glow); }
}

const count = n => n > 99 ? "99" : String(n);
const here = () => state?.chats.find(c => c.id === chat) || together(chat);

const FOLDER = "folder:";
function together(id) {
  const f = state?.folders.find(f => FOLDER + f.id === id), inside = f ? state.chats.filter(c => c.folder === f.id) : [];
  if (!inside.length) return undefined;
  // Among all tells, to whoever was last.
  return { id, name: f.name || "Folder", ink: f.ink, mixed: true, unread: inside.reduce((n, c) => n + c.unread, 0), to: f.id === "tells" ? inside[0].to : undefined };
}
const narrow = () => matchMedia("(max-width: 760px)").matches;

function ways() {
  const c = here(), list = [...(state?.ways || [])];
  const want = chosen.get(chat) || c?.to || chosen.get("") || "say";
  // The person this tell is with, or whom a typed /tell was for.
  if (want.startsWith("tell:")) {
    const name = want.slice(5).split("@")[0], first = name.split(" ")[0];
    list.unshift({ id: want, name, label: first, ink: state.look.colours.tell, hint: "Message " + first });
  }
  $("to").replaceChildren(...list.map(w => new Option(w.name, w.id)));
  $("to").value = list.some(w => w.id === want) ? want : list[0]?.id || "";
  const way = list.find(w => w.id === $("to").value), can = !!state?.me && state.sends;
  $("way").textContent = way?.label || "";
  $("pill").hidden = !way;
  $("pill").style.setProperty("--way", way?.ink || "");
  $("text").disabled = $("to").disabled = $("smile").disabled = !can;
  $("text").placeholder = !state?.me ? "Not logged in" : !state.sends ? "Reading only" : way?.hint || "";
  typed();
}

const typed = () => {
  $("send").hidden = !$("text").value.trim();
  $("send").disabled = !state?.me || !state.sends || busy;
};

let fresh = 0;
async function open(id) {
  if (id !== chat) {
    if (chat) drafts.set(chat, [$("text").value, sent]);
    chat = id;
    lines = [];
    [$("text").value, sent] = drafts.get(id) || ["", 0];
    newFrom = 0;
    fresh = here()?.unread || 0;
    say("");
    picker(false);
    grow();
    rail();
  }
  $("title").textContent = here()?.name || "";
  $("title").style.color = here()?.ink || "";
  ways();
  if (!id) { lines = []; more = false; draw(); return; }
  const turn = ++loading;
  const got = await api("messages?chat=" + encodeURIComponent(id));
  if (turn !== loading) return;
  // And what came in while waiting for them.
  const newest = got.messages.at(-1)?.n || 0;
  lines = got.messages.concat(lines.filter(m => m.n > newest)); more = got.more;
  if (fresh && fresh < lines.length) newFrom = lines[lines.length - fresh].n;
  fresh = 0;
  draw();
  end();
  seen();
}

async function older() {
  const turn = ++loading, first = lines[0];
  if (!first) return;
  $("older").disabled = true;
  try {
    const got = await api(`messages?chat=${encodeURIComponent(chat)}&before=${first.n}`);
    if (turn !== loading) return;
    const v = $("view"), from = v.scrollHeight - v.scrollTop;
    lines = got.messages.concat(lines); more = got.more;
    draw();
    v.scrollTop = v.scrollHeight - from;
  } catch (e) { say(e.message); }
  finally { $("older").disabled = false; }
}

let telling = 0;
function seen() {
  if (document.hidden || !atEnd() || !here()) return;
  clearTimeout(telling);
  telling = setTimeout(() => api("read", { chat }).catch(() => { }), 300);
}

function draw() {
  $("said").replaceChildren();
  tail = null;
  $("older").hidden = !more;
  $("empty").hidden = lines.length > 0;
  for (const m of lines) add(m);
}

const day = t => new Date(t).toLocaleDateString("en-GB", { weekday: "long", day: "numeric", month: "long" });
const time = t => {
  const d = new Date(t), h = d.getHours(), m = String(d.getMinutes()).padStart(2, "0");
  return state.look.clock24 ? `${String(h).padStart(2, "0")}:${m}` : `${h % 12 || 12}:${m}`;
};

function add(m, now) {
  const { rows, collapse } = state.look, was = tail?.last;
  const other = !was ? new Date(m.at).toDateString() !== new Date().toDateString() : new Date(was.at).toDateString() !== new Date(m.at).toDateString();
  const isNew = m.n === newFrom;
  const same = was && !other && !isNew && was.kind === m.kind && was.who === m.who && was.chat === m.chat;
  if (same && collapse && !m.once && JSON.stringify(was.body) === JSON.stringify(m.body)) {
    if (!tail.times) tail.line.append(tail.times = make("span", "times"));
    tail.times.textContent = "  ×" + ++tail.count;
    tail.last = m;
    return;
  }

  const line = make("p", m.big ? "big" : "");
  const said = make("bdi", "body");
  runs(said, m.body);
  line.dataset.n = m.n;
  let above = m.of && $("said").querySelector(`p[data-n="${m.of}"]`);
  if (above) {
    while (above.nextElementSibling?.dataset.of) above = above.nextElementSibling;
    line.dataset.of = m.of;
    line.append(said);
    above.after(line);
    if (now) line.classList.add("fresh");
    return;
  }

  if (same && !rows && m.who && !m.flat && !was.mine === !m.mine && m.at - was.at < FIVE_MINUTES) {
    line.append(said);
    tail.block.append(line);
    Object.assign(tail, { last: m, line: said, times: null, count: 1 });
    if (now) line.classList.add("fresh");
    return;
  }

  if (other) $("said").append(make("li", "day", day(m.at)));
  if (isNew) $("said").append(make("li", "new", "New"));
  const li = make("li", "m" + (m.flat ? " flat" : "") + (m.right ? " right" : "") + (m.ping ? " ping" : "") + (now ? " fresh" : ""));
  const block = make("div", "block");
  block.style.setProperty("--back", m.back);
  block.style.color = m.ink;
  const head = make("span", "head"), tag = here()?.mixed ? m.mixedTag : m.tag;
  if (tag) { const t = make("span", "tag", tag); t.style.color = m.tagInk; head.append(t); }
  if (m.head) runs(head, m.head, m.paint);
  if (head.firstChild) line.append(head);
  line.append(said);
  block.append(line);
  li.append(block);
  // Not the same one again and again.
  const t = time(m.at);
  if (t !== tail?.time || other) li.append(make("time", "", t));
  $("said").append(li);
  tail = { last: m, block, line: said, times: null, count: 1, time: t };
}

const MARKS = { translated: "\uf1ab", friend: "\uf500", company: "\uf024", player: "\uf0c1", lightless: "\uf0c1", both: "\uf0c1" };
const picture = (kind, what, className, alt) => {
  const i = make("img", className);
  i.src = `/api/picture?${kind}=${encodeURIComponent(what)}`;
  i.alt = alt;
  i.loading = "lazy";
  return i;
};
const letters = file => String.fromCodePoint(...file.split("-").map(c => parseInt(c, 16)));

function runs(to, list, art) {
  for (let i = 0; i < list.length; i++) {
    const r = list[i];
    if (r.emoji) to.append(picture("emoji", r.emoji, "emoji", letters(r.emoji)));
    else if (r.icon) { const p = picture("icon", r.icon, "icon", ""); p.onerror = () => p.remove(); to.append(p); }
    else if (r.mark === "world") { const p = picture("icon", 88, "icon", ""); p.onerror = () => p.remove(); to.append(p); }
    else if (r.mark) { const k = make("i", "fa mark " + r.mark, MARKS[r.mark]); k.dataset.icon = MARKS[r.mark]; if (r.mark === "translated") k.title = "Translated by Babel"; to.append(k); }
    else if (r.plugin !== undefined) {
      const p = picture("plugin", r.plugin, "face", ""), name = list.slice(i + 1).find(n => n.text?.trim());
      // Its first letter, as in the game, for one without a picture.
      p.onerror = () => { const l = make("span", "face", name?.text.trim()[0].toUpperCase() || ""); l.style.color = name?.ink || ""; p.replaceWith(l); };
      to.append(p);
    } else {
      const e = make(r.url ? "a" : "span", "", r.text);
      if (r.url) { e.href = r.url; e.target = "_blank"; e.rel = "noopener noreferrer"; }
      if (r.ink) e.style.color = r.ink;
      if (art && r.named && r.text.trim()) {
        if (art.to || art.glow) {
          e.style.color = art.to ? "" : art.ink;
          paint(e, art, "art");
          if (!art.to) e.classList.add("text-glow");
        }
        art = null;
      }
      to.append(e);
    }
  }
}

const atEnd = () => { const v = $("view"); return v.scrollHeight - v.scrollTop - v.clientHeight < 60; };
const end = () => { $("view").scrollTop = $("view").scrollHeight; unseen = false; $("down").hidden = true; };
const say = note => { $("note").textContent = note; $("note").hidden = !note; };
const grow = () => { const t = $("text"); t.style.height = "auto"; t.style.height = t.scrollHeight + "px"; typed(); };

let faces = null;
async function picker(on) {
  $("picker").hidden = !on;
  $("smile").setAttribute("aria-expanded", on);
  if (!on) return;
  if (!faces) {
    try { faces = await api("emoji"); } catch (e) { say(e.message); return; }
    find();
  }
  if (!narrow()) $("find").focus();
}

function find() {
  const words = $("find").value.trim().toLowerCase().split(/\s+/).filter(Boolean);
  let group = "";
  const all = [];
  for (const f of faces) {
    if (!words.every(w => f.w.toLowerCase().includes(w))) continue;
    if (!words.length && f.g !== group) all.push(make("h3", "", group = f.g));
    const b = make("button");
    b.type = "button";
    b.title = `:${f.n}:`;
    b.append(picture("emoji", f.f, "", f.n));
    b.onclick = () => put(letters(f.f));
    all.push(b);
  }
  $("faces").replaceChildren(...all);
  $("faces").scrollTop = 0;
}

function put(text) {
  const t = $("text");
  t.setRangeText(text, t.selectionStart, t.selectionEnd, "end");
  grow();
  if (!narrow()) { picker(false); t.focus(); }
}

async function send() {
  const text = $("text").value, at = chat;
  if (!text.trim() || busy) return;
  busy = true; $("send").disabled = true; say("");
  try {
    const got = await api("send", { to: $("to").value, text, sent });
    if (got.error) { if (at === chat) say(got.error); return; }
    if (got.to !== $("to").value) chosen.set(at, got.to);
    if (at !== chat) { drafts.set(at, [got.rest, got.sent]); return; }
    // Unless more was typed in the meantime.
    if ($("text").value === text) { $("text").value = got.rest; sent = got.sent; }
    if (got.rest) say("Send again for the next part");
    grow(); end();
  } catch (e) { if (at === chat) say(e.message); }
  finally { busy = false; ways(); $("text").focus(); }
}

const names = on => {
  document.body.classList.toggle("names", on);
  $("names").setAttribute("aria-expanded", on);
  $("names").title = on ? "Hide names" : "Show names";
};

$("door").onsubmit = async e => {
  e.preventDefault();
  $("door-note").textContent = "";
  try {
    const r = await fetch("/api/in", { method: "POST", body: JSON.stringify({ code: $("code").value }) });
    const got = await r.json();
    if (!r.ok) { $("door-note").textContent = got.error; return; }
    $("code").value = "";
    start();
  } catch { $("door-note").textContent = "The game doesn't answer"; }
};
$("write").onsubmit = e => { e.preventDefault(); send(); };
$("text").oninput = grow;
$("text").onkeydown = e => { if (e.key === "Enter" && !e.shiftKey && !e.isComposing) { e.preventDefault(); send(); } };
$("to").onchange = () => { chosen.set(chat, $("to").value); if (!here()?.to) chosen.set("", $("to").value); sent = 0; ways(); };
$("older").onclick = older;
$("down").onclick = () => { end(); seen(); };
$("view").onscroll = () => { if (unseen && atEnd()) { unseen = false; $("down").hidden = true; seen(); } };
$("names").onclick = () => names(!document.body.classList.contains("names"));
$("shade").onclick = () => names(false);
$("smile").onclick = () => picker($("picker").hidden);
$("find").oninput = () => faces && find();
$("find").onkeydown = e => { if (e.key === "Enter") { e.preventDefault(); const b = $("faces").querySelector("button"); if (!b) return; b.click(); picker(false); $("text").focus(); } };
$("out").onclick = async () => { try { await api("out", {}); } catch { } lock(); };
document.addEventListener("keydown", e => { if (e.key !== "Escape") return; if (!$("picker").hidden) { picker(false); $("text").focus(); } else if (narrow()) names(false); });
document.addEventListener("pointerdown", e => { if (!$("picker").hidden && !e.target.closest("#picker, #smile")) picker(false); });
document.addEventListener("visibilitychange", () => { if (!document.hidden && state) seen(); });
start();
