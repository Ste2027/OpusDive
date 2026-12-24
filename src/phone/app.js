"use strict";
// The app on the phone. Its key is made here and cannot be read out, not even by this page; every request is signed with it.
const it = (navigator.language || "it").toLowerCase().startsWith("it");
const T = (a, b) => it ? a : b;
const $ = id => document.getElementById(id);
document.documentElement.lang = it ? "it" : "en";

// ---- the key
const store = mode => new Promise((ok, no) => {
  const r = indexedDB.open("opusdive", 1);
  r.onupgradeneeded = () => r.result.createObjectStore("me");
  r.onerror = () => no(r.error);
  r.onsuccess = () => ok(r.result.transaction("me", mode).objectStore("me"));
});
const wait = r => new Promise((ok, no) => { r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error); });
const read = async k => wait((await store("readonly")).get(k));
const keep = async (k, v) => wait((await store("readwrite")).put(v, k));
const b64 = buf => btoa(String.fromCharCode(...new Uint8Array(buf)));
const hex = buf => [...new Uint8Array(buf)].map(x => x.toString(16).padStart(2, "0")).join("").toUpperCase();
const bytes = s => new TextEncoder().encode(s);
let me = null;

async function call(method, path, body) {
  const data = body === undefined ? new Uint8Array() : bytes(JSON.stringify(body));
  const time = String(Date.now()), nonce = hex(crypto.getRandomValues(new Uint8Array(12)));
  const text = [method, path, time, nonce, hex(await crypto.subtle.digest("SHA-256", data))].join("\n");
  const sign = b64(await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, me.keys.privateKey, bytes(text)));
  const r = await fetch(path, { method, body: method === "POST" ? data : undefined, cache: "no-store", headers: { "X-Phone": me.id, "X-Time": time, "X-Nonce": nonce, "X-Sign": sign } });
  if (r.status === 401) throw new Error("out");
  return r;
}

// ---- joining
async function join(code) {
  const keys = await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, false, ["sign", "verify"]);
  const pub = new Uint8Array(await crypto.subtle.exportKey("spki", keys.publicKey));
  const all = new Uint8Array(bytes(code).length + pub.length);
  all.set(bytes(code)); all.set(pub, bytes(code).length);
  const sum = new DataView(await crypto.subtle.digest("SHA-256", all));
  const digits = String(sum.getUint32(0, true) % 10000).padStart(4, "0");
  page(T("Collega", "Join"), [note(T("Sul PC compare una domanda. Premi Consenti solo se mostra le stesse quattro cifre.", "The PC shows a question. Press Allow only if it shows the same four digits.")), el("div", { className: "digits", textContent: digits })]);
  const name = /iPhone/.test(navigator.userAgent) ? "iPhone" : /iPad/.test(navigator.userAgent) ? "iPad" : /Android/.test(navigator.userAgent) ? "Android" : "Browser";
  const r = await fetch("/pair", { method: "POST", body: JSON.stringify({ code, key: b64(pub), name }) });
  if (!r.ok) return lost(T("Non collegato. Il codice vale cinque minuti e una volta sola: di' di nuovo «collega il telefono» al PC.", "Not joined. The code lasts five minutes and works once: say \"connect my phone\" to the PC again."));
  me = { id: (await r.json()).id, keys };
  await keep("me", me);
  start();
}

// ---- building pages
function el(tag, props = {}, ...kids) { const e = Object.assign(document.createElement(tag), props); e.append(...kids); return e; }
const note = text => el("p", { className: "note", textContent: text });
const wide = (text, act, main) => el("button", { className: main ? "wide main" : "wide", textContent: text, onclick: act });
let trail = null;
function page(title, kids, back) {
  $("head").textContent = title;
  $("back").hidden = !(trail = back || null);
  $("main").replaceChildren(...kids);
  $("main").scrollTop = 0;
  if (back) $("main").focus({ preventScroll: true });
}
$("back").textContent = "‹";
$("back").setAttribute("aria-label", T("Indietro", "Back"));
$("back").onclick = () => trail && trail();

const SVG = {
  music: "M9 18V5l11-2v13M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0zm11-2a3 3 0 1 1-6 0 3 3 0 0 1 6 0z",
  game: "M7 8h10a5 5 0 0 1 4.8 6.3l-.6 2.2a2.6 2.6 0 0 1-4.5 1L15 15H9l-1.700 2.500a2.600 2.600 0 0 1-4.500-1l-.6-2.200A5 5 0 0 1 7 8zM8 10.500v3M6.500 12h3M16 12h.01",
  cube: "M12 3l8 4.500v9L12 21l-8-4.500v-9zM12 12l8-4.500M12 12v9M12 12L4 7.500",
  steps: "M4 6h2M4 12h2M4 18h2M10 6h10M10 12h10M10 18h10",
  bell: "M6 16V11a6 6 0 1 1 12 0v5l2 2H4zM10 21h4",
  search: "M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14zM16 16l5 5",
};
// The programs' own icons, as they are on the PC; until one is here, and where there is none, the drawing stays.
const icons = new Map();
function tile(icon, name, sub, act, app) {
  const box = document.createElementNS("http://www.w3.org/2000/svg", "svg"), p = document.createElementNS("http://www.w3.org/2000/svg", "path");
  box.setAttribute("viewBox", "0 0 24 24"); box.setAttribute("aria-hidden", "true"); p.setAttribute("d", SVG[icon]); box.append(p);
  const show = url => { if (url) box.replaceWith(el("img", { src: url, alt: "" })); };
  const b = el("button", { className: "tile", onclick: act }, box, el("span", {}, el("b", { textContent: name }), el("small", { textContent: sub })));
  if (app && !icons.has(app)) icons.set(app, call("GET", "/icon/" + app).then(async r => r.ok ? URL.createObjectURL(await r.blob()) : null).catch(() => { icons.delete(app); return null; }));
  if (app) icons.get(app).then(show);
  return b;
}

// ---- pages
let tiles = { games: [], routines: [], later: [] };
function home() {
  page(tiles.pc || "OpusDive", [el("div", { className: "grid" },
    tile("music", "Spotify", T("Cosa vuoi ascoltare?", "What do you want to hear?"), music, "spotify"),
    tile("game", "Steam", T(`${tiles.games.length} giochi`, `${tiles.games.length} games`), steam, "steam"),
    tile("cube", "Minecraft", T("Cosa vuoi fare?", "What do you want to do?"), minecraft, "minecraft"),
    tile("steps", T("Routine", "Routines"), T(`${tiles.routines.length} salvate`, `${tiles.routines.length} saved`), routines),
    tile("bell", T("Promemoria", "Reminders"), T(`${tiles.later.length} in arrivo`, `${tiles.later.length} coming up`), later),
    tile("search", T("Ricerca", "Search"), T("In sottofondo", "In the background"), search)),
    ...(push === false ? [wide(T("Attiva le notifiche", "Turn notifications on"), notify, true)] : push === true ? [el("button", { className: "plain", textContent: T("Spegni le notifiche", "Turn notifications off"), onclick: notify })] : [])]);
}
// Notifications: null when this browser has none (an iPhone has them only from the home screen).
let push = null;
const can = "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
async function checkPush() {
  if (!can) return;
  await navigator.serviceWorker.register("/sw.js");
  push = !!(await (await navigator.serviceWorker.ready).pushManager.getSubscription()) && (await (await call("GET", "/push")).json()).on;
  if (!trail) home();
}
async function notify() {
  try {
    const ready = await navigator.serviceWorker.ready, old = await ready.pushManager.getSubscription();
    if (push) { await old?.unsubscribe(); await call("POST", "/push", {}); push = false; home(); return show("OK", T("Notifiche spente.", "Notifications are off.")); }
    if (await Notification.requestPermission() !== "granted") return show(T("Non fatto", "Not done"), T("Il telefono non lo permette: cambialo nelle impostazioni del browser.", "The phone does not allow it: change that in the browser's settings."));
    await old?.unsubscribe();
    const raw = (await (await call("GET", "/push")).json()).key.replace(/-/g, "+").replace(/_/g, "/");
    const s = await ready.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: Uint8Array.from(atob(raw), c => c.charCodeAt(0)) });
    const url64 = k => b64(s.getKey(k)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
    const j = await (await call("POST", "/push", { endpoint: s.endpoint, key: url64("p256dh"), auth: url64("auth") })).json();
    push = j.ok; hold = Date.now() + 4000; home(); show(j.ok ? "OK" : T("Non fatto", "Not done"), j.text);
  } catch (e) { e.message === "out" ? trouble(e) : show(T("Non fatto", "Not done"), T("Le notifiche non si attivano: ", "Notifications do not turn on: ") + e.message); }
}
function question(title, text, hint, act, more = []) {
  const box = el("input", { className: "wide", placeholder: hint, maxLength: 200, autocomplete: "off", enterKeyHint: "go" });
  box.setAttribute("aria-label", text);
  const go = () => box.value.trim() && act(box.value.trim());
  box.onkeydown = e => { if (e.key === "Enter") go(); };
  page(title, [el("h2", { textContent: text }), box, wide(T("Vai", "Go"), go, true), ...more], home);
}
function music() {
  const b = (text, key) => el("button", { textContent: text, onclick: () => send({ media: key }) });
  const song = note("…");
  question("Spotify", T("Cosa vuoi ascoltare?", "What do you want to hear?"), T("Artista, brano o playlist", "Artist, song or playlist"),
    x => say(T(`Apri Spotify e riproduci ${x}`, `Open Spotify and play ${x}`)),
    [el("h2", { textContent: T("Adesso", "Now") }), song,
      el("div", { className: "row" }, b(T("Prima", "Back"), "prev"), b(T("Pausa", "Pause"), "pause"), b(T("Riprendi", "Play"), "play"), b(T("Dopo", "Next"), "next")),
      el("div", { className: "row" }, b(T("Più piano", "Quieter"), "quieter"), b(T("Più forte", "Louder"), "louder"))]);
  call("GET", "/song").then(r => r.json()).then(j => { song.textContent = j.text; }).catch(() => { song.textContent = ""; });
}
const covers = new Map();
// A few pictures at a time: the PC drops what comes on top.
let loading = 0; const waiting = [];
const calmly = job => new Promise((ok, no) => { waiting.push(() => job().then(ok, no).finally(() => { loading--; more(); })); more(); });
function more() { while (loading < 6 && waiting.length) { loading++; waiting.shift()(); } }
function steam() {
  const grid = el("div", { className: "games" }, ...tiles.games.map(g => {
    const b = el("button", { className: "game", onclick: () => send({ game: g.id }) }, el("span", { textContent: g.name }));
    b.setAttribute("aria-label", g.name);
    const show = url => { if (url) b.replaceChildren(el("img", { src: url, alt: "" })); };
    if (covers.has(g.id)) show(covers.get(g.id));
    else calmly(() => call("GET", "/cover/" + g.id)).then(async r => { const url = r.ok ? URL.createObjectURL(await r.blob()) : null; covers.set(g.id, url); show(url); }).catch(() => { });
    return b;
  }));
  page("Steam", [tiles.games.length ? note(T("Tocca un gioco per avviarlo sul PC.", "Tap a game to start it on the PC.")) : note(T("Nessun gioco di Steam installato su questo PC.", "No Steam game is installed on this PC.")), grid], home);
}
function minecraft() {
  const go = x => say(T(`Gioca a Minecraft: ${x}`, `Play Minecraft: ${x}`));
  question("Minecraft", T("Cosa vuoi fare su Minecraft?", "What do you want to do in Minecraft?"), T("Per esempio: batti il gioco", "For example: beat the game"), go,
    [el("h2", { textContent: T("Oppure", "Or") }), ...[T("Raccogli legna e costruisci un banco da lavoro", "Collect wood and craft a crafting table"), T("Fai un piccone di pietra", "Make a stone pickaxe"), T("Batti il gioco", "Beat the game")].map(x => wide(x, () => go(x)))]);
}
function routines() {
  page(T("Routine", "Routines"), tiles.routines.length ? tiles.routines.map(r => wide(r, () => send({ routine: r })))
    : [note(T("Non ci sono routine. Sul PC, dopo una richiesta riuscita, di' «salva questo come lavoro»: comparirà qui.", "There are no routines yet. At the PC, after a request that worked, say \"save this as work\": it will show up here."))], home);
}
function later() {
  const when = t => new Date(t).toLocaleString(undefined, { weekday: "short", hour: "2-digit", minute: "2-digit" });
  question(T("Promemoria", "Reminders"), T("Ricordami", "Remind me"), T("tra 20 minuti della pizza", "in 20 minutes of the pizza"), x => say(T(`Ricordami ${x}`, `Remind me ${x}`)),
    [el("h2", { textContent: T("In arrivo", "Coming up") }), ...(tiles.later.length ? tiles.later.map(l => note(`${when(l.at)}  ${l.what || "timer"}`)) : [note(T("Niente in arrivo.", "Nothing coming up."))])]);
}
function search() {
  question(T("Ricerca", "Search"), T("Cosa devo cercare?", "What should I look for?"), T("il miglior mouse sotto i 50 euro", "the best mouse under 50 euros"), x => say(T(`Cercami in sottofondo ${x}`, `Search in the background ${x}`)));
}

// ---- doing
let hold = 0;
function show(title, step, asks) {
  $("now").hidden = false;
  $("now").classList.toggle("asks", !!asks);
  $("now-title").textContent = title;
  $("now-step").textContent = step;
}
async function send(body) {
  try {
    const j = await (await call("POST", "/do", body)).json();
    hold = Date.now() + 2500;
    show(j.ok ? "OK" : T("Non fatto", "Not done"), j.text || "");
    setTimeout(look, 700);
  } catch (e) { trouble(e); }
}
const say = text => send({ say: text });
$("ask").onsubmit = e => { e.preventDefault(); const x = $("say").value.trim(); if (x) { say(x); $("say").value = ""; $("say").blur(); } };
$("stop").textContent = T("Ferma", "Stop");
$("stop").onclick = async () => { try { await call("POST", "/stop", {}); look(); } catch (e) { trouble(e); } };
$("send").textContent = T("Invia", "Send");
$("say").placeholder = T("Chiedi al PC…", "Ask the PC…");
$("say").setAttribute("aria-label", T("Chiedi al PC", "Ask the PC"));

let count = -1;
async function look() {
  try {
    const s = await (await call("GET", "/state")).json();
    $("link").className = "on";
    $("link").textContent = s.locked ? T("PC bloccato", "PC locked") : T("Collegato", "Connected");
    $("stop").hidden = !s.busy;
    if (s.busy) show(s.title, s.asks ? T("Aspetta un sì sul PC.", "It waits for a yes at the PC.") : s.step, s.asks);
    else if (count >= 0 && s.count !== count) { show(s.ok ? T("Fatto", "Done") : T("Non riuscito", "Failed"), s.last); hold = Date.now() + 60000; load(); }
    else if (Date.now() > hold) $("now").hidden = true;
    count = s.count;
  } catch (e) { trouble(e); }
}
function trouble(e) {
  if (e.message === "out") return lost(T("Questo telefono non è più collegato. Di' «collega il telefono» al PC.", "This phone is no longer joined. Say \"connect my phone\" to the PC."));
  $("link").className = "off";
  $("link").textContent = T("PC non raggiungibile", "PC not reachable");
}
function lost(text) { clearInterval(timer); $("ask").hidden = $("now").hidden = true; $("link").textContent = ""; page("OpusDive", [note(text)]); }
async function load() { try { tiles = await (await call("GET", "/tiles")).json(); if (!trail) home(); } catch (e) { trouble(e); } }

let timer = 0;
async function start() {
  $("ask").hidden = false;
  home();
  await look();
  await load();
  checkPush().catch(() => { });
  clearInterval(timer);
  timer = setInterval(() => { if (!document.hidden) look(); }, 1500);
}
document.addEventListener("visibilitychange", () => { if (!document.hidden && me) look(); });

(async () => {
  if (!window.crypto || !crypto.subtle) return lost(T("Serve un collegamento sicuro (https).", "A secure connection (https) is needed."));
  // The code comes after the #, which a browser never sends to a server.
  const code = new URLSearchParams(location.hash.slice(1)).get("join");
  history.replaceState(null, "", "/");
  me = await read("me").catch(() => null);
  // An iPhone keeps the app on the home screen apart from Safari, and only there it has notifications: so the code moves there first.
  if (code && /iPhone|iPad/.test(navigator.userAgent) && !navigator.standalone) {
    const copy = wide(T("1. Copia il codice", "1. Copy the code"), async () => { await navigator.clipboard.writeText(code); copy.textContent = T("Codice copiato", "Code copied"); }, true);
    return page("OpusDive", [copy, note(T("2. Tocca Condividi, poi «Aggiungi alla schermata Home».", "2. Tap Share, then \"Add to Home Screen\".")), note(T("3. Apri OpusDive dalla schermata Home e incolla il codice.", "3. Open OpusDive from the home screen and paste the code.")),
      el("button", { className: "plain", textContent: T("Usa Safari, senza notifiche", "Use Safari, without notifications"), onclick: () => join(code).catch(() => lost(T("Il PC non risponde.", "The PC does not answer."))) })]);
  }
  if (code) return join(code).catch(() => lost(T("Il PC non risponde.", "The PC does not answer.")));
  if (me) return start();
  lost("");
  // An iPhone keeps the app on the home screen apart from Safari: there the code is pasted.
  const box = el("input", { className: "wide", placeholder: T("Codice", "Code"), autocomplete: "off", autocapitalize: "characters" });
  box.setAttribute("aria-label", T("Codice", "Code"));
  page("OpusDive", [note(T("Di' «collega il telefono» al PC, poi inquadra il codice o incollalo qui.", "Say \"connect my phone\" to the PC, then scan the code or paste it here.")), box,
    wide(T("Collega", "Join"), () => { const m = /[0-9A-F]{32}/i.exec(box.value); if (m) join(m[0].toUpperCase()).catch(() => lost(T("Il PC non risponde.", "The PC does not answer."))); }, true)]);
})();
