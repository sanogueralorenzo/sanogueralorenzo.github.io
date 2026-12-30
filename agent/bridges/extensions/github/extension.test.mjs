import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("./extension/observe.js", import.meta.url), "utf8");
const origin = "https://github.com";
const base = "/demo/app/pull/42";

test("GitHub observation reports only published inline comments, replies, and reviews", async () => {
  const events = [];
  let reply, status;
  const window = {
    fetch: async () => new Response(JSON.stringify(reply), {
      status, headers: { date: "Wed, 09 Dec 2026 17:00:00 GMT" },
    }),
    postMessage: message => events.push(JSON.parse(JSON.stringify(message.data))),
  };
  vm.runInNewContext(source, { window, location: { origin, href: origin + base + "/changes" }, URL, Request, Date });
  async function send(operation, method, input, response = {}, responseStatus = 200) {
    reply = response;
    status = responseStatus;
    const result = await window.fetch(`${base}/page_data/${operation}`, { method, body: JSON.stringify(input) });
    assert.deepEqual(await result.json(), response);
  }

  await send("create_review_comment", "POST", { text: "chat drafted", submitBatch: false });
  await send("create_review_comment", "POST", { text: "chat failed", submitBatch: true }, {}, 422);
  await send("create_review_comment", "POST", { text: "chat reply", submitBatch: true, inReplyTo: 7 }, { comment: { databaseId: 8 } });
  await send("create_timeline_comment", "POST", { text: "chat top level" });
  await send("submit_review", "PUT", { event: "comment" }, { redirectUrl: `${base}#pullrequestreview-9` });
  await send("submit_review", "PUT", { event: "comment" }, { redirectUrl: "/other/repo/pull/42#pullrequestreview-10" });

  assert.deepEqual(events, [
    { repo: "demo/app", pull: 42, kind: "inline", id: 8, text: "chat reply", since: "2026-12-09T16:59:50Z" },
    { repo: "demo/app", pull: 42, kind: "timeline", text: "chat top level", since: "2026-12-09T16:59:50Z" },
    { repo: "demo/app", pull: 42, kind: "review", id: 9 },
  ]);
});
