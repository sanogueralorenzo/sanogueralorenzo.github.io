window.addEventListener("message", event => {
  if (event.source !== window || event.origin !== location.origin || event.data?.source !== "browser-hooks-github") return;
  void chrome.runtime.sendMessage({ type: "github-published", data: event.data.data }).catch(() => {});
});

window.addEventListener("click", event => {
  if (!event.isTrusted || event.button !== 0) return;
  const link = event.target.closest?.('blockquote a[href^="#browser-hooks-session-"]');
  const session = link?.getAttribute("href").match(/^#browser-hooks-session-(codex|claude)-([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})$/i);
  if (!session) return;
  const [, provider, id] = session;
  event.preventDefault();
  event.stopPropagation();
  location.assign(provider.toLowerCase() === "codex" ? `codex://threads/${id}` : `claude://resume?session=${id}`);
}, true);
