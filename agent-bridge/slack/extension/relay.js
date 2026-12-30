/* Isolated world: Slack credentials never enter the extension. */
(() => {
  window.__agentBridgeSlackRelay?.();
  window.__agentBridgeSlackRelay = dispose;
  let port, retry, stopped = false, status = null, attempts = 0;
  const active = new Set();
  function send(type, data) {
    if (!stopped) window.postMessage({ source: "agent-bridge-slack-relay", type, ...data }, window.location.origin);
  }
  function connect() {
    if (stopped || port) return;
    try {
      const current = port = chrome.runtime.connect({ name: "slack" });
      current.onMessage.addListener(data => {
        if (port !== current) return;
        attempts = 0;
        if (data.type === "settings") send("configure", { settings: data.settings });
        if (data.type === "response" && active.delete(data.id)) send("response", data);
      });
      current.onDisconnect.addListener(() => {
        if (port !== current) return;
        port = null;
        if (!chrome.runtime?.id) return dispose();
        for (const id of active) send("response", { id, ok: false, error: "Extension disconnected. Reconnecting automatically…" });
        active.clear();
        send("configure", { settings: { keywords: [], projects: [], error: "Extension disconnected. Reconnecting automatically…" } });
        if (!stopped) retry = setTimeout(connect, Math.min(30000, 1000 * 2 ** Math.min(attempts++, 5)));
      });
      if (status) current.postMessage({ type: "status", status });
    } catch {
      dispose();
    }
  }
  function message(event) {
    if (!chrome.runtime?.id) return dispose();
    if (event.source !== window || event.origin !== window.location.origin || event.data?.source !== "agent-bridge-slack-listener") return;
    const data = event.data;
    if (data.type === "ready") { if (port) port.postMessage({ type: "ready" }); else connect(); }
    if (data.type === "status") { status = data.status; port?.postMessage({ type: "status", status }); }
    if (data.type === "request" && typeof data.id === "string" && data.id.length <= 100 && !active.has(data.id)
      && ["run", "wait", "recover", "history", "claim", "delivered", "cleaned"].includes(data.action)) {
      if (active.size >= 128) {
        send("response", { id: data.id, ok: false, error: "Too many pending Slack requests." });
        return;
      }
      if (!port) { send("response", { id: data.id, ok: false, error: "Extension disconnected. Reconnecting automatically…" }); return; }
      active.add(data.id);
      port.postMessage({ type: "request", id: data.id, action: data.action, payload: data.payload });
    }
    if (data.type === "cancel" && active.delete(data.id)) port?.postMessage({ type: "cancel", id: data.id });
  }
  function disconnect() {
    clearTimeout(retry);
    const current = port;
    port = null;
    status = null;
    active.clear();
    if (chrome.runtime?.id) current?.disconnect();
  }
  function hide(event) {
    if (event.persisted) disconnect();
    else dispose();
  }
  function restore(event) {
    if (event.persisted) connect();
  }
  function dispose() {
    stopped = true;
    window.removeEventListener("message", message);
    window.removeEventListener("pagehide", hide);
    window.removeEventListener("pageshow", restore);
    disconnect();
  }
  window.addEventListener("message", message);
  window.addEventListener("pagehide", hide);
  window.addEventListener("pageshow", restore);
  connect();
})();
