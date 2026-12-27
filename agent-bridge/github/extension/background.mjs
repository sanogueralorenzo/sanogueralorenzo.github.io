import { request } from "../../bridge.mjs";

function publication(data) {
  if (!Number.isSafeInteger(data?.pull) || data.pull <= 0) return false;
  const identified = Number.isSafeInteger(data.id) && data.id > 0;
  if (data.kind === "review") return identified;
  return (data.kind === "timeline" || data.kind === "inline") && (identified || data.id === undefined)
    && typeof data.text === "string" && data.text.length <= 12000
    && typeof data.since === "string" && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/.test(data.since);
}

export function githubMessage(message, sender, respond) {
  if (message?.type !== "github-published" || !sender.tab || sender.frameId !== 0) return;
  const data = message.data;
  const match = sender.url?.match(/^https:\/\/github\.com\/([\w.-]+\/[\w.-]+)\/pull\/([1-9]\d*)(?:[/?#]|$)/);
  if (!match || !publication(data) || match[1].toLowerCase() !== data?.repo || Number(match[2]) !== data.pull) return;
  void request("/github/published", data).then(value => respond({ accepted: value?.accepted === true }), () => respond({ accepted: false }));
  return true;
}
