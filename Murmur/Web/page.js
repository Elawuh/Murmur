"use strict";
const $ = id => document.getElementById(id);
const make = (tag, className, text) => {
  const e = document.createElement(tag);
  if (className) e.className = className;
  if (text !== undefined) e.textContent = text;
  return e;
};

const MOST = 600;
let state = null, chat = "", lines = [], more = false, events = null, sent = 0, busy = false, loading = 0, unseen = false;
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
  $("said").replaceChildren(); $("chats").replaceChildren();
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
    else add(m, lines[lines.length - 2]);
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

function show(now) {
  state = now;
  for (const [k, v] of Object.entries(now.look)) document.documentElement.style.setProperty("--" + k, v);
  document.querySelector("meta[name=theme-color]").content = now.look.side;
  $("me").textContent = now.me;
  offline(false);
  const all = now.chats.reduce((n, c) => n + (c.mixed ? 0 : c.unread), 0);
  const others = now.chats.some(c => c.unread && c.id !== chat);
  $("menu-count").hidden = !others;
  $("menu-count").textContent = count(all);
  document.title = (all ? `(${count(all)}) ` : "") + "Murmur";

  const old = new Map([...$("chats").children].map(b => [b.dataset.id, b]));
  $("chats").replaceChildren(...now.chats.map(c => {
    let b = old.get(c.id);
    if (!b) {
      b = make("button", "chat");
      b.type = "button";
      b.dataset.id = c.id;
      b.append(make("i"), make("span"));
      b.onclick = () => { open(c.id); menu(false); };
    }
    b.children[0].style.color = c.ink;
    b.children[1].textContent = c.name;
    b.setAttribute("aria-current", c.id === chat);
    b.children[2]?.remove();
    if (c.unread && c.id !== chat) b.append(make("b", "", count(c.unread)));
    return b;
  }));
  if (chat && !now.chats.some(c => c.id === chat)) open(now.chats[0]?.id || "");
  else ways();
}

const count = n => n > 99 ? "99+" : String(n);
const here = () => state?.chats.find(c => c.id === chat);

function ways() {
  const c = here(), list = [...(state?.ways || [])];
  const want = chosen.get(chat) || c?.to || chosen.get("") || "say";
  // The person this tell is with, or whom a typed /tell was for.
  if (want.startsWith("tell:")) list.unshift({ id: want, name: want.slice(5).split("@")[0] });
  $("to").replaceChildren(...list.map(w => new Option(w.name, w.id)));
  $("to").value = list.some(w => w.id === want) ? want : list[0]?.id || "";
  colour();
  const can = !!state?.me && state.sends;
  $("text").disabled = $("to").disabled = !can;
  $("send").disabled = !can || busy;
  $("text").placeholder = !state?.me ? "Not logged in" : !state.sends ? "Reading only" : "Message";
}

const colour = () => {
  const id = $("to").value;
  $("to").style.color = state?.ways.find(w => w.id === id)?.ink || here()?.ink || "";
};

async function open(id) {
  if (id !== chat) {
    if (chat) drafts.set(chat, [$("text").value, sent]);
    chat = id;
    lines = [];
    [$("text").value, sent] = drafts.get(id) || ["", 0];
    say("");
    grow();
  }
  $("title").textContent = here()?.name || "";
  for (const b of $("chats").children) b.setAttribute("aria-current", b.dataset.id === chat);
  ways();
  if (!id) { lines = []; more = false; draw(); return; }
  const turn = ++loading;
  const got = await api("messages?chat=" + encodeURIComponent(id));
  if (turn !== loading) return;
  // And what came in while waiting for them.
  const newest = got.messages.at(-1)?.n || 0;
  lines = got.messages.concat(lines.filter(m => m.n > newest)); more = got.more;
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
  $("older").hidden = !more;
  $("empty").hidden = lines.length > 0;
  lines.forEach((m, i) => add(m, lines[i - 1]));
}

const day = t => new Date(t).toLocaleDateString(undefined, { weekday: "long", day: "numeric", month: "long" });

function add(m, before) {
  if (!before ? new Date(m.at).toDateString() !== new Date().toDateString() : new Date(before.at).toDateString() !== new Date(m.at).toDateString())
    $("said").append(make("li", "day", day(m.at)));
  const li = make("li", "line" + (m.by ? "" : " plain") + (m.mine && m.by ? " mine" : "") + (m.ping ? " ping" : ""));
  const p = make("p");
  if (m.tag && here()?.mixed) { const tag = make("span", "tag", m.tag); tag.style.color = m.ink; p.append(tag); }
  if (m.by && !m.mine) {
    const b = make("b", "", m.by);
    b.style.color = m.byInk;
    p.append(b);
    if (m.world) p.append(make("small", "", m.world));
  }
  if (!m.by) p.style.color = m.ink;
  // Runs its own way, whatever the name in front does.
  const said = make("bdi");
  words(said, m.text);
  p.append(said);
  const time = make("time", "", new Date(m.at).toLocaleTimeString([], { hour: state.clock24 ? "2-digit" : "numeric", minute: "2-digit", hourCycle: state.clock24 ? "h23" : "h12" }));
  time.dateTime = new Date(m.at).toISOString();
  li.append(p, time);
  $("said").append(li);
}

function words(p, text) {
  let from = 0;
  for (const m of text.matchAll(/https?:\/\/[^\s<>"'【】]+[^\s<>"'【】.,;:!?)\]]/g)) {
    p.append(text.slice(from, m.index));
    const a = make("a", "", m[0]);
    a.href = m[0]; a.target = "_blank"; a.rel = "noopener noreferrer";
    p.append(a);
    from = m.index + m[0].length;
  }
  p.append(text.slice(from));
}

const atEnd = () => { const v = $("view"); return v.scrollHeight - v.scrollTop - v.clientHeight < 60; };
const end = () => { $("view").scrollTop = $("view").scrollHeight; unseen = false; $("down").hidden = true; };
const say = note => { $("note").textContent = note; $("note").hidden = !note; };
const grow = () => { const t = $("text"); t.style.height = "auto"; t.style.height = t.scrollHeight + "px"; };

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

const menu = on => { document.body.classList.toggle("open", on); $("menu").setAttribute("aria-expanded", on); };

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
$("to").onchange = () => { chosen.set(chat, $("to").value); if (!here()?.to) chosen.set("", $("to").value); sent = 0; colour(); };
$("older").onclick = older;
$("down").onclick = () => { end(); seen(); };
$("view").onscroll = () => { if (unseen && atEnd()) { unseen = false; $("down").hidden = true; seen(); } };
$("menu").onclick = () => menu(!document.body.classList.contains("open"));
$("shade").onclick = () => menu(false);
$("out").onclick = async () => { try { await api("out", {}); } catch { } lock(); };
document.addEventListener("keydown", e => { if (e.key === "Escape") menu(false); });
document.addEventListener("visibilitychange", () => { if (!document.hidden && state) seen(); });
start();
