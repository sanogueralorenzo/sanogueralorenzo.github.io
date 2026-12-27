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

  async function published(response, payload, repo, pull, operation, sentAt) {
    if (!active || !response.ok || !Number.isSafeInteger(pull)) return;
    const result = await response.clone().json();
    if (!result || result.error || result.errors?.length) return;
    let data = { repo, pull };
    if (operation === "submit_review") {
      const id = reviewId(result, repo, pull);
      if (!Number.isSafeInteger(id) || id <= 0) return;
      data = { ...data, kind: "review", id };
    } else {
      const body = await payload;
      if (typeof body?.text !== "string" || body.text.length > 12000) return;
      const inline = operation === "create_review_comment";
      if (inline && body.submitBatch !== true) return;
      const serverTime = Date.parse(response.headers.get("date"));
      const since = new Date((Number.isFinite(serverTime) ? serverTime : sentAt) - 10_000)
        .toISOString().replace(/\.\d{3}Z$/, "Z");
      data = { ...data, kind: inline ? "inline" : "timeline", id: commentId(result), text: body.text, since };
    }
    if (active) window.postMessage({ source: "agent-bridge-github-observer", data }, location.origin);
  }

  function bodyOf(input, init) {
    try {
      if (typeof init?.body === "string") return JSON.parse(init.body);
      if (input instanceof Request) return input.clone().json().catch(() => null);
    } catch {}
  }

  function observe(input, init) {
    if (!active || !location.href.includes("/pull/")) return Reflect.apply(fetchRequest, this, arguments);
    let match, payload, sentAt;
    try {
      const url = new URL(input?.url || input, location.href);
      match = url.origin === location.origin && url.pathname.match(route);
      if (match) {
        const method = (init?.method || input?.method || "GET").toUpperCase();
        if (method !== (match[3] === "submit_review" ? "PUT" : "POST")) match = null;
        else {
          if (match[3] !== "submit_review") payload = bodyOf(input, init);
          sentAt = Date.now();
        }
      }
    } catch {}
    const pending = Reflect.apply(fetchRequest, this, arguments);
    if (match) {
      const [, repo, pull, operation] = match;
      void pending.then(response =>
        published(response, payload, repo.toLowerCase(), Number(pull), operation, sentAt)
      ).catch(() => {});
    }
    return pending;
  }
  window.fetch = observe;
  window.agentBridgeGitHub = {
    dispose() {
      active = false;
      if (window.fetch === observe) window.fetch = fetchRequest;
    },
  };
})();
