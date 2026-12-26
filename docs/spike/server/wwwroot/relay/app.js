"use strict";

const $ = (id) => document.getElementById(id);
const log = $("log");
const input = $("input");
const statusDot = $("status");
const sendBtn = $("send");
const interruptBtn = $("interrupt");

let socket = null;
let retryDelay = 500;
let working = false;
let claudeRunning = false;

// ---------- Config & Game View ----------

async function loadConfig() {
  const res = await fetch("/relay/config", { cache: "no-store" });
  const config = await res.json();

  $("gameFrame").src = config.gameViewPath;

  const actions = $("actions");
  actions.replaceChildren();
  for (const action of config.unityActions) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.textContent = action;
    btn.addEventListener("click", () => send({ type: "unity", action }));
    actions.append(btn);
  }
}

$("reloadGame").addEventListener("click", () => {
  const frame = $("gameFrame");
  frame.src = frame.src;
});

const layouts = ["split", "game", "chat"];
$("layout").addEventListener("click", () => {
  const current = document.body.dataset.layout;
  document.body.dataset.layout = layouts[(layouts.indexOf(current) + 1) % layouts.length];
  try { localStorage.setItem("layout", document.body.dataset.layout); } catch { /* storage unavailable */ }
});
try {
  const saved = localStorage.getItem("layout");
  if (layouts.includes(saved)) document.body.dataset.layout = saved;
} catch { /* storage unavailable */ }

// ---------- Socket ----------

function connect() {
  const scheme = location.protocol === "https:" ? "wss" : "ws";
  socket = new WebSocket(`${scheme}://${location.host}/relay/ws`);

  socket.addEventListener("open", () => {
    retryDelay = 500;
    log.replaceChildren(); // the server replays recent history
    setWorking(false);
    updateStatus();
  });

  socket.addEventListener("message", (e) => {
    let msg;
    try { msg = JSON.parse(e.data); } catch { return; }
    const stick = isNearBottom();
    handle(msg);
    if (stick) log.scrollTop = log.scrollHeight;
  });

  socket.addEventListener("close", () => {
    updateStatus();
    setTimeout(connect, retryDelay);
    retryDelay = Math.min(retryDelay * 2, 8000);
  });
}

function send(obj) {
  if (socket?.readyState !== WebSocket.OPEN) {
    note("Not connected.", "err");
    return false;
  }
  socket.send(JSON.stringify(obj));
  return true;
}

document.addEventListener("visibilitychange", () => {
  // Phones freeze background tabs; reconnect right away when we come back.
  if (document.visibilityState === "visible" && socket?.readyState === WebSocket.CLOSED) {
    retryDelay = 500;
    connect();
  }
});

// ---------- Events ----------

function handle(msg) {
  switch (msg.type) {
    case "user":
      bubble("user", msg.text);
      setWorking(true);
      break;
    case "claude":
      handleClaude(msg.event);
      break;
    case "unity":
      note(`${msg.action}: ${msg.ok ? "ok" : "failed"}${msg.ok ? "" : "\n" + msg.output}`, msg.ok ? "ok" : "err");
      break;
    case "status":
      claudeRunning = msg.running;
      if (!msg.running) setWorking(false);
      updateStatus();
      break;
    case "log":
      note(msg.text);
      break;
  }
}

function handleClaude(ev) {
  switch (ev.type) {
    case "system":
      if (ev.subtype === "init") meta(`session ${short(ev.session_id)} · ${ev.model ?? ""}`);
      break;

    case "assistant":
      for (const block of ev.message?.content ?? []) {
        if (block.type === "text" && block.text.trim()) bubble("assistant", block.text);
        else if (block.type === "tool_use") toolUse(block);
      }
      break;

    case "user":
      for (const block of Array.isArray(ev.message?.content) ? ev.message.content : []) {
        if (block.type === "tool_result") toolResult(block);
      }
      break;

    case "result": {
      setWorking(false);
      const parts = [];
      if (ev.is_error) parts.push("error");
      if (ev.duration_ms != null) parts.push(`${(ev.duration_ms / 1000).toFixed(1)}s`);
      if (ev.num_turns != null) parts.push(`${ev.num_turns} turns`);
      meta(parts.join(" · ") || "done");
      break;
    }
  }
}

// ---------- Rendering ----------

function bubble(role, text) {
  const div = document.createElement("div");
  div.className = `msg ${role}`;
  if (role === "assistant") renderMarkdownLite(div, text);
  else div.textContent = text;
  log.append(div);
}

function toolUse(block) {
  const details = document.createElement("details");
  details.className = "tool";
  const summary = document.createElement("summary");
  const name = document.createElement("span");
  name.className = "name";
  name.textContent = `⚙ ${block.name}`;
  summary.append(name, document.createTextNode(" " + describeInput(block.input)));
  const pre = document.createElement("pre");
  pre.textContent = JSON.stringify(block.input, null, 2);
  details.append(summary, pre);
  log.append(details);
}

function toolResult(block) {
  const text = Array.isArray(block.content)
    ? block.content.filter((c) => c.type === "text").map((c) => c.text).join("\n")
    : String(block.content ?? "");
  if (!text.trim()) return;

  const details = document.createElement("details");
  details.className = "tool";
  const summary = document.createElement("summary");
  summary.textContent = block.is_error ? "↳ error" : `↳ result (${text.split("\n").length} lines)`;
  const pre = document.createElement("pre");
  pre.textContent = text.length > 4000 ? text.slice(0, 4000) + "\n…" : text;
  details.append(summary, pre);
  log.append(details);
}

function describeInput(input) {
  if (!input) return "";
  const value = input.command ?? input.file_path ?? input.pattern ?? input.description ?? input.url ?? "";
  const s = String(value).replace(/\s+/g, " ");
  return s.length > 70 ? s.slice(0, 70) + "…" : s;
}

function note(text, kind = "") {
  const div = document.createElement("div");
  div.className = `note ${kind}`;
  div.textContent = text;
  log.append(div);
}

function meta(text) {
  const div = document.createElement("div");
  div.className = "meta";
  div.textContent = text;
  log.append(div);
}

// Code fences and inline code only; everything goes through textContent, never innerHTML.
function renderMarkdownLite(el, text) {
  const parts = text.split(/```[^\n]*\n?/);
  parts.forEach((part, i) => {
    if (i % 2 === 1) {
      const pre = document.createElement("pre");
      const code = document.createElement("code");
      code.textContent = part.replace(/\n$/, "");
      pre.append(code);
      el.append(pre);
      return;
    }
    part.split(/(`[^`\n]+`)/).forEach((seg) => {
      if (seg.startsWith("`") && seg.endsWith("`") && seg.length > 2) {
        const code = document.createElement("code");
        code.textContent = seg.slice(1, -1);
        el.append(code);
      } else if (seg) {
        el.append(document.createTextNode(seg));
      }
    });
  });
}

function short(id) { return id ? String(id).slice(0, 8) : ""; }

function isNearBottom() {
  return log.scrollHeight - log.scrollTop - log.clientHeight < 80;
}

// ---------- State ----------

function setWorking(value) {
  working = value;
  sendBtn.hidden = value;
  interruptBtn.hidden = !value;
  updateStatus();
}

function updateStatus() {
  const open = socket?.readyState === WebSocket.OPEN;
  statusDot.className = "dot" + (open ? (working ? " working" : " connected") : "");
  statusDot.title = !open ? "Disconnected" : working ? "Claude is working" : claudeRunning ? "Idle (session open)" : "Idle";
}

// ---------- Composer ----------

$("composer").addEventListener("submit", (e) => {
  e.preventDefault();
  const text = input.value.trim();
  if (!text) return;
  if (send({ type: "chat", text })) {
    input.value = "";
    autosize();
  }
});

input.addEventListener("keydown", (e) => {
  // Enter sends on hardware keyboards; Shift+Enter for a new line.
  if (e.key === "Enter" && !e.shiftKey && !e.isComposing) {
    e.preventDefault();
    $("composer").requestSubmit();
  }
});

function autosize() {
  input.style.height = "auto";
  input.style.height = Math.min(input.scrollHeight, 140) + "px";
}
input.addEventListener("input", autosize);

interruptBtn.addEventListener("click", () => send({ type: "interrupt" }));

// ---------- Boot ----------

if ("serviceWorker" in navigator) {
  navigator.serviceWorker.register("sw.js").catch(() => { /* optional */ });
}

loadConfig().catch(() => note("Could not load config.", "err"));
connect();
