import "./updates.mjs";
import { request } from "./bridge.mjs";
import { connectPort, slackStatus } from "./slack/extension/background.mjs";
import { githubMessage, githubNavigation } from "./github/extension/background.mjs";

chrome.runtime.onConnect.addListener(connectPort);
chrome.tabs.onUpdated.addListener(githubNavigation);
chrome.runtime.onMessage.addListener(githubMessage);
chrome.runtime.onMessage.addListener((message, sender, respond) => {
  if (message?.type !== "popup-status" || sender.tab ||
    sender.url !== chrome.runtime.getURL(chrome.runtime.getManifest().action.default_popup)) return;
  const { integration } = message;
  if (integration !== "slack" && integration !== "github") return;
  const status = integration === "slack" ? slackStatus() : request("/github/status");
  void status.then(respond, error => respond({ ready: false, detail: error.message }));
  return true;
});
