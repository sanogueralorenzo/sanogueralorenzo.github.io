import { request } from "../../bridge.mjs";

function pullRequest(url) {
  return url?.match(/^https:\/\/github\.com\/([\w.-]+\/[\w.-]+)\/pull\/([1-9]\d*)(?:[/?#]|$)/);
}

export function githubNavigation(tabId, change) {
  if (!pullRequest(change.url)) return;
  for (const { js, world } of chrome.runtime.getManifest().content_scripts) {
    if (!js[0].startsWith("github/")) continue;
    void chrome.scripting.executeScript({ target: { tabId }, files: js, world })
      .catch(error => console.warn("Cannot attach Agent Bridge to GitHub PR", error));
  }
}

export function githubMessage(message, sender, respond) {
  if (message?.type !== "github-published" || !sender.tab || sender.frameId !== 0) return;
  const data = message.data;
  const match = pullRequest(sender.url);
  if (!match || match[1].toLowerCase() !== data?.repo || Number(match[2]) !== data.pull) return;
  void request("/github/published", data).then(respond, () => respond({ accepted: false }));
  return true;
}
