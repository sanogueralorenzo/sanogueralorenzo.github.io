(() => {
  window.__agentBridgeGitHubRelay?.abort();
  const controller = window.__agentBridgeGitHubRelay = new AbortController();
  const { signal } = controller;
  window.addEventListener("message", event => {
    if (!chrome.runtime?.id || event.source !== window || event.origin !== location.origin || event.data?.source !== "agent-bridge-github-observer") return;
    void chrome.runtime.sendMessage({ type: "github-published", data: event.data.data }).catch(() => {});
  }, { signal });
})();
