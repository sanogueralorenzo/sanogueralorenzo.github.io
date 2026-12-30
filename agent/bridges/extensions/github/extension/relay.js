(() => {
  window.__agentBridgeGitHubRelay?.abort();
  const controller = window.__agentBridgeGitHubRelay = new AbortController();
  const { signal } = controller;
  window.addEventListener("message", event => {
    if (!chrome.runtime?.id) return controller.abort();
    if (event.source !== window || event.origin !== location.origin || event.data?.source !== "agent-bridge-github-observer") return;
    const { data } = event.data;
    void chrome.runtime.sendMessage({ type: "github-published", data }).then(() => {
      if (data?.kind === "review" && Number.isSafeInteger(data.id)) {
        window.dispatchEvent(new Event(`agent-bridge-github-review-${data.id}`));
      }
    }).catch(() => {});
  }, { signal });

  window.addEventListener("click", event => {
    if (!chrome.runtime?.id || !event.isTrusted || event.button !== 0 || !location.pathname.includes("/pull/")) return;
    const link = event.target.closest?.('blockquote a[href^="#agent-bridge-session-"]');
    const session = link?.getAttribute("href").match(/^#agent-bridge-session-(codex|claude)-([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})$/i);
    if (!session) return;
    const [, provider, id] = session;
    event.preventDefault();
    event.stopPropagation();
    location.assign(provider.toLowerCase() === "codex" ? `codex://threads/${id}` : `claude://resume?session=${id}`);
  }, { capture: true, signal });
})();
