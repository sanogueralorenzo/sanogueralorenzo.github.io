import { request } from "../../bridge.mjs";

export function githubMessage(message, sender, respond) {
  if (message?.type !== "github-published" || !sender.tab || sender.frameId !== 0) return;
  const data = message.data;
  const match = sender.url?.match(/^https:\/\/github\.com\/([\w.-]+\/[\w.-]+)\/pull\/([1-9]\d*)(?:[/?#]|$)/);
  if (!match || match[1].toLowerCase() !== data?.repo || Number(match[2]) !== data.pull) return;
  void request("/github/published", data).then(respond, () => respond({ accepted: false }));
  return true;
}
