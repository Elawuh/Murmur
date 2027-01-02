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
// What is set here is only for this browser. Without an answer it's as in the game.
const own = JSON.parse(localStorage.own || "{}");
const keepOwn = () => { localStorage.own = JSON.stringify(own); };
const inRows = () => own.rows ?? state.look.rows;
// While looking for something, the messages are what was found.
let hunt = null;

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
  picker(false); names(false); sheet(""); menu(null); unoffer(); endHunt();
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
    let m = JSON.parse(e.data);
    if (inRows() !== state.look.rows && m.other) m = { ...m.other, in: m.in, alert: m.alert };
    notify(m);
    ring(m);
    if (hunt || !m.in.includes(chat)) return;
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
  endHunt();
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
  root.style.fontSize = (own.size || Math.max(l.size, matchMedia("(pointer: coarse)").matches ? 16 : 10)) + "px";
  root.style.colorScheme = l.light ? "light" : "dark";
  document.body.classList.toggle("rows", inRows());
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
function keep(box, now, what = ".tab") {
  const at = document.activeElement, id = box.contains(at) ? at.dataset.id : undefined;
  box.replaceChildren(...now);
  if (id !== undefined) [...box.querySelectorAll(what)].find(b => b.dataset.id === id)?.focus({ preventScroll: true });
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
  endHunt();
  unoffer();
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
  const got = await api(`messages?chat=${encodeURIComponent(id)}&rows=${+inRows()}`);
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
  if (hunt) return search(true);
  const turn = ++loading, first = lines[0];
  if (!first) return;
  $("older").disabled = true;
  try {
    const got = await api(`messages?chat=${encodeURIComponent(chat)}&before=${first.n}&rows=${+inRows()}`);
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
  if (document.hidden || hunt || !atEnd() || !here()) return;
  clearTimeout(telling);
  telling = setTimeout(() => api("read", { chat }).catch(() => { }), 300);
}

function draw() {
  $("said").replaceChildren();
  tail = null;
  $("older").hidden = !more;
  $("empty").hidden = lines.length > 0 || hunt?.busy;
  $("empty").textContent = hunt ? hunt.note : "Nothing here yet";
  $("older").textContent = hunt ? "Show more" : "Show earlier messages";
  for (const m of lines) add(m);
}

const day = t => {
  const d = new Date(t), year = d.getFullYear() === new Date().getFullYear() ? undefined : "numeric";
  return d.toLocaleDateString("en-GB", { weekday: "long", day: "numeric", month: "long", year });
};
const time = t => {
  const d = new Date(t), h = d.getHours(), m = String(d.getMinutes()).padStart(2, "0");
  return state.look.clock24 ? `${String(h).padStart(2, "0")}:${m}` : `${h % 12 || 12}:${m}`;
};

function add(m, now) {
  const { collapse } = state.look, rows = inRows(), was = tail?.last;
  const other = !was ? new Date(m.at).toDateString() !== new Date().toDateString() : new Date(was.at).toDateString() !== new Date(m.at).toDateString();
  const isNew = !hunt && m.n === newFrom;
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
  let above = m.of && !hunt && $("said").querySelector(`p[data-n="${m.of}"]`);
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
  const head = make("span", "head"), tag = hunt || here()?.mixed ? m.mixedTag : m.tag;
  if (tag) { const t = make("span", "tag", tag); t.style.color = m.tagInk; head.append(t); }
  if (m.head) runs(head, m.head, m.paint, !m.mine && m.who);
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

const MARKS = { translated: "\uf1ab", silent: "\uf070", friend: "\uf500", company: "\uf024", player: "\uf0c1", lightless: "\uf0c1", both: "\uf0c1", finder: "\uf0eb" };
const picture = (kind, what, className, alt) => {
  const i = make("img", className);
  i.src = `/api/picture?${kind}=${encodeURIComponent(what)}`;
  i.alt = alt;
  i.loading = "lazy";
  return i;
};
const letters = file => String.fromCodePoint(...file.split("-").map(c => parseInt(c, 16)));

function runs(to, list, art, who) {
  for (let i = 0; i < list.length; i++) {
    const r = list[i];
    if (r.emoji) to.append(picture("emoji", r.emoji, "emoji", letters(r.emoji)));
    else if (r.icon) { const p = picture("icon", r.icon, "icon", ""); p.onerror = () => p.remove(); to.append(p); }
    else if (r.mark === "world") { const p = picture("icon", 88, "icon", ""); p.onerror = () => p.remove(); to.append(p); }
    else if (r.mark?.startsWith("status")) to.append(picture("status", r.mark.slice(6), "doing after", ""));
    else if (r.mark) { const k = make("i", "fa mark " + r.mark, MARKS[r.mark]); k.dataset.icon = MARKS[r.mark]; if (r.mark === "translated") k.title = "Translated by Babel"; if (r.mark === "silent") k.title = "Hidden emote"; to.append(k); }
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
      if (who && r.named && r.text.trim()) { e.dataset.who = who; e.role = "button"; e.tabIndex = 0; }
      to.append(e);
    }
  }
}

const atEnd = () => { const v = $("view"); return v.scrollHeight - v.scrollTop - v.clientHeight < 60; };
const end = () => { $("view").scrollTop = $("view").scrollHeight; unseen = false; $("down").hidden = true; };
const say = note => { $("note").textContent = note; $("note").hidden = !note; };
const grow = () => { const t = $("text"); unoffer(); t.style.height = "auto"; t.style.height = t.scrollHeight + "px"; typed(); };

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
  busy = true; $("send").disabled = true; say(""); unoffer();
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

// Browsers only have these on a safe address: this PC itself, or one with https.
const canNotify = () => isSecureContext && "Notification" in window && "serviceWorker" in navigator;
const notifies = () => canNotify() && Notification.permission === "granted" && !!own.bell;
const inFront = () => !document.hidden && document.hasFocus();

async function bell(on) {
  const note = text => { $("own-note").textContent = text; $("own-note").hidden = !text; };
  note("");
  if (on && await Notification.requestPermission() !== "granted") {
    on = false;
    note("Blocked for this page in your browser's settings.");
  }
  own.bell = on;
  keepOwn();
  $("own-bell").checked = notifies();
}

// Two soft notes. Browsers allow sound only after something was clicked.
let audio = null, rang = 0;
function wake() {
  if (!own.sound) return;
  audio ??= new AudioContext();
  if (audio.state !== "running") audio.resume();
}

function chime() {
  if (!audio) return;
  [[659, 0], [988, .11]].forEach(([pitch, after]) => {
    const tone = audio.createOscillator(), loud = audio.createGain(), at = audio.currentTime + after;
    tone.frequency.value = pitch;
    loud.gain.setValueAtTime(0, at);
    loud.gain.linearRampToValueAtTime(.16, at + .015);
    loud.gain.exponentialRampToValueAtTime(.001, at + .4);
    tone.connect(loud).connect(audio.destination);
    tone.start(at);
    tone.stop(at + .42);
  });
}

// Not for what is being read already.
function ring(m) {
  if (!m.alert || !own.sound || (inFront() && !hunt && m.chat === chat && atEnd()) || Date.now() - rang < 1000) return;
  rang = Date.now();
  chime();
}

// Only while the page isn't in front.
async function notify(m) {
  if (!m.alert || !notifies() || inFront()) return;
  const words = list => (list || []).map(r => r.emoji ? letters(r.emoji) : r.text || "").join("").trim();
  const from = state?.chats.find(c => c.id === m.chat), who = words(m.head).replace(/:$/, "");
  const title = !from || from.id.startsWith("tell:") ? from?.name || who || "Murmur" : who ? `${who} (${from.name})` : from.name;
  try {
    const worker = await navigator.serviceWorker.ready;
    await worker.showNotification(title, { body: words(m.body), icon: "/page.png", tag: m.chat, renotify: true, data: from ? m.chat : m.in[0] });
  } catch { }
}

// What can be done with someone, where they were clicked.
function menu(who, x = 0, y = 0) {
  const box = $("menu");
  box.hidden = !who;
  if (!who) return;
  const [name, world] = who.split("@"), first = name.split(" ")[0];
  const item = (text, act) => { const b = make("button", "", text); b.type = "button"; b.role = "menuitem"; b.onclick = () => { menu(null); act(); }; return b; };
  box.replaceChildren(...[
    world && state?.sends && item("Message " + first, () => tell(who)),
    item("Find their messages", () => startHunt(who)),
    item("Copy name", () => copy(world ? who : name)),
  ].filter(Boolean));
  box.style.left = Math.max(8, Math.min(x, innerWidth - box.offsetWidth - 8)) + "px";
  box.style.top = Math.max(8, y + box.offsetHeight + 8 > innerHeight ? y - box.offsetHeight : y) + "px";
  box.firstChild.focus({ preventScroll: true });
}

async function tell(who) {
  const id = "tell:" + who;
  sheet("");
  if (state.chats.some(c => c.id === id)) await open(id);
  else {
    if (hunt) await open(chat);
    chosen.set(chat, id);
    sent = 0;
    ways();
  }
  $("text").focus();
}

// Browsers only have the clipboard on a safe address, and this older way everywhere.
async function copy(text) {
  try { await navigator.clipboard.writeText(text); return; } catch { }
  const t = make("textarea");
  t.value = text;
  t.style.position = "fixed";
  document.body.append(t);
  t.select();
  document.execCommand("copy");
  t.remove();
}

// Suggestions for what is before the cursor.
let offers = { start: 0, items: [] }, picked = -1, offering = 0, offerSoon = 0;
function unoffer() {
  offering++;
  clearTimeout(offerSoon);
  offers = { start: 0, items: [] };
  $("offers").hidden = true;
}

const typedSoFar = () => $("text").value.slice(0, $("text").selectionStart);
function offer(asked = false) {
  unoffer();
  const head = typedSoFar(), turn = offering;
  if (!head.trim() || (own.suggest === false && !asked)) return;
  offerSoon = setTimeout(async () => {
    try {
      const got = await api("suggest", { head, asked });
      if (turn !== offering || typedSoFar() !== head) return;
      if (!got.items.length || (!asked && got.items.length === 1 && got.items[0].insert.trim() === head.slice(got.start))) return;
      offers = got;
      $("offers").replaceChildren(...got.items.map((o, i) => {
        const b = make("button");
        b.type = "button";
        b.role = "option";
        b.tabIndex = -1;
        if (o.emoji) b.append(picture("emoji", o.emoji, "", ""));
        b.append(o.label);
        if (o.detail) b.append(make("span", "", o.detail));
        b.onclick = () => take(i);
        return b;
      }));
      $("offers").hidden = false;
      $("offers").scrollTop = 0;
      pick(asked ? 0 : -1);
    } catch { }
  }, asked ? 0 : 80);
}

function pick(i) {
  picked = i;
  [...$("offers").children].forEach((b, n) => { b.setAttribute("aria-selected", n === i); if (n === i) b.scrollIntoView({ block: "nearest" }); });
}

function take(i) {
  const t = $("text"), one = offers.items[i], at = t.selectionStart;
  if (!one) return;
  const words = one.insert.endsWith(" ") && t.value[at] === " " ? one.insert.slice(0, -1) : one.insert;
  t.setRangeText(words, offers.start, at, "end");
  grow();
  t.focus();
  // What can come next, as for /tell.
  if (t.value.startsWith("/")) offer();
}

// Looking through everything that was saved.
function startHunt(who = "") {
  sheet(""); menu(null); unoffer();
  hunt = { who, turn: 0, note: who ? "" : "Every chat, as far back as it was saved", busy: false };
  loading++;
  lines = []; more = false;
  document.body.classList.add("hunting");
  $("hunt").hidden = false;
  $("seek").textContent = "\uf00d";
  $("seek").title = "Close";
  $("seek").setAttribute("aria-expanded", true);
  $("words").value = "";
  $("words").placeholder = who ? "From " + who.split("@")[0] : "Search saved chat";
  $("down").hidden = true;
  draw();
  if (who) search();
  if (!who || !narrow()) $("words").focus();
}

function endHunt() {
  if (!hunt) return;
  hunt = null;
  lines = [];
  clearTimeout(huntSoon);
  document.body.classList.remove("hunting");
  $("hunt").hidden = true;
  $("seek").textContent = "\uf002";
  $("seek").title = "Search";
  $("seek").setAttribute("aria-expanded", false);
}

let huntSoon = 0;
async function search(further = false) {
  clearTimeout(huntSoon);
  const mine = hunt, turn = ++mine.turn, words = $("words").value.trim();
  if (!words && !mine.who) { lines = []; more = false; mine.busy = false; mine.note = "Every chat, as far back as it was saved"; draw(); return; }
  mine.busy = true;
  if (!further) { lines = []; more = false; draw(); }
  $("older").disabled = true;
  try {
    const got = await api("search", { words, who: mine.who, skip: further ? lines.length : 0, rows: inRows() });
    if (hunt !== mine || turn !== mine.turn || got.stale) return;
    const v = $("view"), from = v.scrollHeight - v.scrollTop;
    lines = got.messages.concat(lines); more = got.more;
    mine.busy = false;
    mine.note = got.saves ? "Nothing found" : "Chat isn't being saved. It can be turned on in Murmur's settings in the game.";
    draw();
    if (further) v.scrollTop = v.scrollHeight - from; else end();
  } catch (e) {
    if (hunt !== mine || turn !== mine.turn) return;
    mine.busy = false; mine.note = e.message;
    if (!further) draw();
  } finally { $("older").disabled = false; }
}

// One of the two at the side, or none.
let looking = 0;
function sheet(id) {
  clearTimeout(looking);
  for (const s of ["people", "own"]) $(s).hidden = s !== id;
  if (id === "people") { $("crowd").replaceChildren(); crowd("ask=1"); }
  if (id && narrow()) names(false);
}

// Why is "ask=" with 1 for all or the one that was unfolded, and "now=1" for the button.
const unfolded = () => own.open || ["friends"];
async function crowd(why) {
  clearTimeout(looking);
  const mine = ++asking;
  try {
    const got = await api("people?open=" + unfolded().join(",") + (own.offline ? "&offline=1" : "") + (why ? "&" + why : ""));
    if ($("people").hidden || mine !== asking) return;
    // Not under a finger that is about to press one.
    if ($("menu").hidden) keep($("crowd"), [
      ...group("Around you", got.around, "Nobody around"),
      make("h3", "", "Online"),
      ...got.groups.flatMap(fold),
    ], ".one");
    waits = got.groups.some(g => g.count === undefined || g.busy);
  } catch { }
  if (!$("people").hidden && mine === asking) looking = setTimeout(() => document.hidden ? again() : crowd(), why || waits ? 1000 : 5000);
}
let asking = 0, waits = false;
const again = () => { looking = setTimeout(() => document.hidden ? again() : crowd(), 1000); };

function fold(g) {
  const open = unfolded().includes(g.id), b = make("button", "one fold");
  b.type = "button";
  b.dataset.id = "fold:" + g.id;
  b.setAttribute("aria-expanded", open);
  b.append(make("i", "fa", open ? "\uf078" : "\uf054"), make("span", "who", g.name));
  if (g.count !== undefined) b.append(make("span", "many", g.count));
  if (g.busy) b.append(make("span", "busy"));
  b.onclick = () => {
    own.open = open ? unfolded().filter(id => id !== g.id) : [...unfolded(), g.id];
    keepOwn();
    crowd(open ? "" : "ask=" + g.id);
  };
  return [b,
    ...(g.note ? [make("p", "quiet inset", g.note)] : []),
    ...(g.people || []).map(p => person(p, g.id))];
}

function group(title, list, none) {
  return [make("h3", "", list.length ? `${title} · ${list.length}` : title),
    ...(list.length ? list.map(p => person(p, title)) : [make("p", "quiet", none)])];
}

function person(p, title) {
  const b = make("button", "one"), name = make("span", "who", p.name);
  b.type = "button";
  b.dataset.who = p.who;
  b.dataset.id = title + p.who;
  if (p.online) { b.classList.add("member", p.online); b.append(make("span", "dot " + p.online)); }
  name.style.color = p.paint.to ? "" : p.paint.ink;
  paint(name, p.paint, "art");
  if (!p.paint.to && p.paint.glow) name.classList.add("text-glow");
  b.append(name);
  for (const k of p.marks || []) { const i = make("i", "fa mark " + k, MARKS[k]); i.dataset.icon = MARKS[k]; b.append(i); }
  for (const s of p.doing || []) { const d = picture("status", s.id, "doing", s.name); d.title = s.name; b.append(d); }
  const last = [p.world, p.far].filter(Boolean).join(" · ");
  if (last) b.append(make("span", "end", last));
  if (p.place) { const at = make("span", "end place", p.place); at.title = p.place; b.append(at); }
  return b;
}

function setUp() {
  for (let n = 12; n <= 28; n += 2) $("own-size").append(new Option(n + " px", n));
  $("own-size").value = own.size || "";
  $("own-rows").value = own.rows === undefined ? "" : +own.rows;
  $("own-sound").checked = !!own.sound;
  $("own-bell").checked = notifies();
  $("own-suggest").checked = own.suggest !== false;
  if (!canNotify()) {
    $("own-bell").disabled = true;
    $("own-note").textContent = "Browsers only allow notifications on the PC the game runs on.";
    $("own-note").hidden = false;
  }
  const redo = () => { keepOwn(); dress(state.look); refresh(); };
  $("own-size").onchange = () => { own.size = +$("own-size").value || undefined; redo(); };
  $("own-rows").onchange = () => { const v = $("own-rows").value; own.rows = v === "" ? undefined : v === "1"; redo(); };
  $("own-suggest").onchange = () => { own.suggest = $("own-suggest").checked; keepOwn(); };
  $("own-sound").onchange = () => { own.sound = $("own-sound").checked; keepOwn(); if (own.sound) { wake(); chime(); } };
  $("own-bell").onchange = () => bell($("own-bell").checked);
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
$("text").oninput = e => { grow(); if (!e.isComposing) offer(); };
$("text").onkeydown = e => {
  if (e.isComposing) return;
  const all = offers.items.length;
  if (all && (e.key === "ArrowDown" || e.key === "ArrowUp")) { e.preventDefault(); pick(e.key === "ArrowDown" ? (picked + 1) % all : (Math.max(picked, 0) - 1 + all) % all); return; }
  if (all && (e.key === "Tab" || (e.key === "Enter" && !e.shiftKey && picked >= 0))) { e.preventDefault(); take(Math.max(picked, 0)); return; }
  if (e.key === "Tab" && !e.shiftKey && typedSoFar().trim()) { e.preventDefault(); offer(true); return; }
  if (e.key === "Enter" && !e.shiftKey && !e.isComposing) { e.preventDefault(); send(); }
};
$("offers").onpointerdown = e => { if (e.pointerType === "mouse") e.preventDefault(); };
$("seek").onclick = () => hunt ? open(chat) : startHunt();
$("hunt").onsubmit = e => { e.preventDefault(); search(); if (narrow()) $("words").blur(); };
$("words").oninput = () => { clearTimeout(huntSoon); huntSoon = setTimeout(() => hunt && search(), 350); };
$("who").onclick = () => sheet($("people").hidden ? "people" : "");
$("set").onclick = () => sheet($("own").hidden ? "own" : "");
$("again").onclick = () => crowd("now=1");
const showsOffline = () => {
  const b = $("offline");
  b.textContent = own.offline ? "\uf06e" : "\uf070";
  b.title = own.offline ? "Hide offline" : "Show offline";
  b.classList.toggle("on", !!own.offline);
};
$("offline").onclick = () => { own.offline = !own.offline; keepOwn(); showsOffline(); crowd(); };
showsOffline();
document.querySelectorAll(".shut").forEach(b => b.onclick = () => sheet(""));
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
document.addEventListener("click", e => {
  const one = e.target.closest?.("[data-who]");
  if (one && !getSelection().toString()) menu(one.dataset.who, e.clientX, e.clientY);
});
document.addEventListener("pointerup", wake);
document.addEventListener("keydown", e => {
  wake();
  if (e.key === "Enter" && e.target.matches?.("span[data-who]")) { const at = e.target.getBoundingClientRect(); e.preventDefault(); menu(e.target.dataset.who, at.left, at.bottom); return; }
  if (e.key !== "Escape") return;
  if (!$("menu").hidden) menu(null);
  else if (!$("offers").hidden) unoffer();
  else if (!$("people").hidden || !$("own").hidden) sheet("");
  else if (hunt) open(chat);
  else if (!$("picker").hidden) { picker(false); $("text").focus(); } else if (narrow()) names(false);
});
document.addEventListener("pointerdown", e => {
  if (!$("menu").hidden && !e.target.closest("#menu")) menu(null);
  if (!$("offers").hidden && !e.target.closest("#offers, #text")) unoffer();
  if (!$("picker").hidden && !e.target.closest("#picker, #smile")) picker(false);
});
document.addEventListener("visibilitychange", () => { if (!document.hidden && state) seen(); });
if (canNotify()) {
  navigator.serviceWorker.register("/worker.js").catch(() => { });
  navigator.serviceWorker.onmessage = e => { if (state && typeof e.data?.open === "string") open(e.data.open); };
}
setUp();
start();
