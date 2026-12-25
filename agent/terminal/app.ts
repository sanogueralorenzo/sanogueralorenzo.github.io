import { randomUUID } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { isKeyRelease, isKeyRepeat, matchesKey, ProcessTerminal, TuiAltScreen } from "@earendil-works/pi-tui";
import { dataDir } from "../src/config.ts";
import type { Exchange } from "../src/conversation.ts";
import { call, stream } from "../src/local.ts";
import { bold, clean, compact, dim, quotePreview, terminalView, yellow } from "./view.ts";

const active = (item: Exchange) => ["working", "queued", "routing"].includes(item.status);

export function runTerminal() {
  const tui = new TuiAltScreen(new ProcessTerminal(), true, undefined, { mouse: true, wheelScrollLines: 3 });
  const { top, footer, transcript, scroll, editor } = terminalView(tui, () => focus());
  const feed = new Map<string, Exchange>();
  const abort = new AbortController();
  const path = join(dataDir, "draft.txt");
  let selected = "", target = "", error = "", pending = false, online = false;
  let retry: { text: string; key: string; request: string; steer: boolean } | undefined;
  let timer: NodeJS.Timeout | undefined;

  function save() {
    clearTimeout(timer);
    try { writeFileSync(path, editor.getExpandedText(), { mode: 0o600 }); }
    catch { error = "Couldn’t save draft"; }
  }

  function draw() {
    const items = [...feed.values()];
    const count = items.filter(active).length;
    top.lines = ["  " + bold("Agent") + (count ? dim("  " + count + " active") : "")];
    transcript.blocks = items.flatMap(item => [
      { id: item.id, header: bold(item.origin || "You"), quote: item.quote, user: true, text: item.text,
        focused: selected === item.id, select: () => focus(item.id) },
      { id: item.id + "-answer", text: item.answer, markdown: true, select: () => focus(item.id),
        detail: item.status === "ready" ? "" : item.waiting || item.status },
    ]);
    if (!items.length) transcript.blocks.push({ text: "What can I do for you?" });
    footer.lines = [];
    if (!online) footer.lines.push(yellow("Connecting to Agent…"));
    if (error) footer.lines.push(yellow(compact(error)));
    const row = feed.get(selected);
    const quote = feed.get(target);
    if (quote) footer.lines.push(quotePreview(quote.answer || quote.text));
    const help = !row ? "Enter sends · Tab selects a request" :
      row.status === "approval" ? "Y allows · N declines" : active(row) ? "Enter steers · S stops" :
      row.status === "interrupted" ? "Enter continues" :
      row.status === "failed" ? "Enter retries" : "Enter replies · Y approves · G suggests a reply";
    footer.lines.push(dim(help + (selected || target ? " · Esc clears" : "")));
    tui.requestRender();
  }

  function focus(id = "") {
    selected = id;
    tui.setFocus(id ? null : editor);
    const position = transcript.positions.get(id);
    if (position !== undefined) scroll.scrollTo(position);
    draw();
  }

  async function act(operation: () => Promise<void>) {
    if (pending || !online) return;
    pending = true;
    error = "";
    try { await operation(); }
    catch (e) { error = (e as Error).message; }
    finally { pending = false; draw(); }
  }

  function send(text = editor.getExpandedText().trim(), key = target) {
    if (!text) return;
    void act(async () => {
      const item = feed.get(key);
      if (!retry || retry.text !== text || retry.key !== key)
        retry = { text, key, request: randomUUID(), steer: !!item && active(item) };
      await call({ action: "send", ...retry });
      retry = undefined;
      target = "";
      editor.setText("");
      save();
      focus();
      scroll.scrollToEnd();
    });
  }

  function quit() {
    if (abort.signal.aborted) return;
    abort.abort();
    save();
    tui.stop();
    process.stdout.write("", () => process.exit());
  }

  const consume = { consume: true } as const;
  tui.addInputListener(input => {
    if (isKeyRelease(input)) return;
    const key = (name: string) => matchesKey(input, name as Parameters<typeof matchesKey>[1]);
    if (key("ctrl+c")) {
      if (tui.hasActiveSelection()) void tui.copyActiveSelectionToClipboard();
      else quit();
      return consume;
    }
    if (pending) return consume;
    if (key("escape")) {
      target = "";
      error = "";
      focus();
      return consume;
    }
    if (key("tab") || key("shift+tab")) {
      const stops = ["", ...[...feed.keys()].reverse()];
      focus(stops[(stops.indexOf(selected) + stops.length + (key("tab") ? 1 : -1)) % stops.length]);
      return consume;
    }
    const row = feed.get(selected);
    const enter = key("enter") && input !== "\n" && !key("shift+enter") && !key("ctrl+j");
    if (enter && !row) {
      if (!isKeyRepeat(input)) send();
      return consume;
    }
    if (!row || isKeyRepeat(input)) return;
    const control = row.status === "approval" ? (key("y") ? "allow" : key("n") ? "decline" : "") : active(row) && key("s") ? "stop" : enter && row.status === "interrupted" ? "resume" :
      enter && row.status === "failed" ? "retry" : key("g") && row.status === "ready" ? "suggest" : "";
    if (control) {
      void act(async () => {
        const result = await call({ action: control, key: row.id });
        if (control === "suggest" && result.text && !editor.getExpandedText()) {
          target = row.id;
          editor.setText(clean(result.text));
        }
        focus();
      });
    } else if (row.status === "ready" && key("y") && !editor.getExpandedText()) send("Yes, go ahead.", row.id);
    else if (enter && ["ready", "queued", "working"].includes(row.status)) {
      target = row.id;
      focus();
    }
    return consume;
  });

  try { editor.setText(clean(readFileSync(path, "utf8"))); } catch {}
  editor.onChange = () => { clearTimeout(timer); timer = setTimeout(save, 180); };
  process.once("SIGINT", quit);
  process.once("SIGTERM", quit);
  tui.start();
  focus();

  void (async () => {
    while (!abort.signal.aborted) {
      try {
        for await (const change of stream({ action: "watch" }, abort.signal)) {
          online = true;
          const wasActive = feed.has(target) && active(feed.get(target)!);
          if (change.reset) feed.clear();
          for (const id of change.removed) feed.delete(id);
          for (const item of change.items) feed.set(item.id, item);
          if (wasActive && (!feed.has(target) || !active(feed.get(target)!))) {
            target = "";
            error = "Task ended. Review your draft before sending.";
          }
          draw();
        }
      } catch {}
      if (abort.signal.aborted) return;
      online = false;
      draw();
      await delay(1000);
    }
  })();
}
