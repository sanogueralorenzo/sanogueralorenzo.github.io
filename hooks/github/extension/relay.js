window.addEventListener("message", event => {
  if (event.source !== window || event.origin !== location.origin || event.data?.source !== "browser-hooks-github") return;
  void chrome.runtime.sendMessage({ type: "github-published", data: event.data.data }).catch(() => {});
});
