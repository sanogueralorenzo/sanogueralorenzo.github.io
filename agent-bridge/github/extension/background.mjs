import { request } from "../../bridge.mjs";

export function githubMessage(message, sender, respond) {
  if (message?.type === "github-status") {
    if (sender.tab || sender.url !== chrome.runtime.getURL(chrome.runtime.getManifest().action.default_popup)) return;
    void request("/github/status").then(respond, error => respond({ ready: false, detail: error.message }));
    return true;
  }
  if (message?.type !== "github-published" || !sender.tab || sender.frameId !== 0) return;
  const data = message.data;
  let url;
  try { url = new URL(sender.url); } catch { return; }
  const match = url.pathname.match(/^\/([\w.-]+\/[\w.-]+)\/pull\/([1-9]\d*)(?:\/|$)/);
  if (url.origin !== "https://github.com" || !match || match[1].toLowerCase() !== data?.repo || Number(match[2]) !== data.pull) return;
  void request("/github/published", data).then(respond, () => respond({ accepted: false }));
  return true;
}
