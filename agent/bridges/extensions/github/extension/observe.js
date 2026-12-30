(() => {
  window.agentBridgeGitHub?.dispose();
  const fetchRequest = window.fetch;
  let active = true;
  const route = /^\/([\w.-]+\/[\w.-]+)\/pull\/([1-9]\d*)\/page_data\/(create_timeline_comment|create_review_comment|submit_review)$/;
  const reviewAnchor = /^#pullrequestreview-([1-9]\d*)$/;

  function reviewId(result, repo, pull) {
    if (typeof result?.redirectUrl !== "string") return;
    const url = new URL(result.redirectUrl, location.origin);
    if (url.origin === location.origin && url.pathname.toLowerCase() === `/${repo}/pull/${pull}`) {
      return Number(url.hash.match(reviewAnchor)?.[1]);
    }
  }

  function commentId(result) {
    const candidates = [result?.comment, result?.reviewComment, result?.timelineComment];
    for (const comment of candidates) {
      const id = Number(comment?.databaseId || comment?.id);
      if (Number.isSafeInteger(id) && id > 0) return id;
    }
  }

  async function publication(response, { payload, repo, pull, operation, sentAt }) {
    if (!active || !response.ok || !Number.isSafeInteger(pull)) return;
    const result = await response.clone().json();
    if (!result || result.error || result.errors?.length) return;
    if (operation === "submit_review") {
      const id = reviewId(result, repo, pull);
      if (!Number.isSafeInteger(id) || id <= 0) return;
      return { repo, pull, kind: "review", id };
    }
    const body = await payload;
    if (typeof body?.text !== "string" || body.text.length > 12000) return;
    const inline = operation === "create_review_comment";
    if (inline && body.submitBatch !== true) return;
    const serverTime = Date.parse(response.headers.get("date"));
    const since = new Date((Number.isFinite(serverTime) ? serverTime : sentAt) - 10_000)
      .toISOString().replace(/\.\d{3}Z$/, "Z");
    return { repo, pull, kind: inline ? "inline" : "timeline", id: commentId(result), text: body.text, since };
  }

  function bodyOf(input, init) {
    try {
      if (typeof init?.body === "string") return JSON.parse(init.body);
      if (input instanceof Request) return input.clone().json().catch(() => null);
    } catch {}
  }

  function capture(input, init) {
    if (!active || !location.href.includes("/pull/")) return;
    try {
      const url = new URL(input?.url || input, location.href);
      const match = url.origin === location.origin && url.pathname.match(route);
      if (!match) return;
      const [, repo, pull, operation] = match;
      const review = operation === "submit_review";
      const method = (init?.method || input?.method || "GET").toUpperCase();
      if (method !== (review ? "PUT" : "POST")) return;
      return {
        repo: repo.toLowerCase(), pull: Number(pull), operation,
        payload: review ? undefined : bodyOf(input, init), sentAt: Date.now(),
      };
    } catch {}
  }

  async function publish(response, request) {
    const data = await publication(response, request);
    if (!active || !data) return;
    window.postMessage({ source: "agent-bridge-github-observer", data }, location.origin);
    if (data.kind !== "review") return;
    await new Promise(resolve => {
      const event = `agent-bridge-github-review-${data.id}`;
      const timer = window.setTimeout(finish, 1500);
      function finish() {
        window.clearTimeout(timer);
        window.removeEventListener(event, finish);
        resolve();
      }
      window.addEventListener(event, finish);
    });
  }

  function observe(input, init) {
    const request = capture(input, init);
    const pending = Reflect.apply(fetchRequest, this, arguments);
    if (!request) return pending;
    return pending.then(async response => {
      const delivery = publish(response, request).catch(() => {});
      if (request.operation === "submit_review") await delivery;
      return response;
    });
  }
  window.fetch = observe;
  window.agentBridgeGitHub = {
    dispose() {
      active = false;
      if (window.fetch === observe) window.fetch = fetchRequest;
    },
  };
})();
