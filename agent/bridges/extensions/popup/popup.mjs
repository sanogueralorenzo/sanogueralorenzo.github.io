async function statusFor(integration) {
  try {
    return await chrome.runtime.sendMessage({ type: 'popup-status', integration });
  } catch {
    return { detail: 'Extension disconnected. Reopen this popup.' };
  }
}

async function check(integration, readyLabel, unavailableLabel) {
  const dot = document.getElementById(`${integration}-dot`);
  const result = await statusFor(integration);
  const ready = result?.ready === true;
  dot.dataset.connected = String(ready);
  dot.setAttribute('aria-label', ready ? readyLabel : unavailableLabel);
  dot.title = result?.detail ?? 'Status unavailable.';
}

void check('slack', 'Slack connected', 'Slack disconnected');
void check('github', 'GitHub ready', 'GitHub unavailable');

const turns = document.getElementById('turns');
const error = document.getElementById('error');
let last;
let pending = false;

function element(tag, text) {
  const node = document.createElement(tag);
  node.textContent = text;
  return node;
}

async function request(action) {
  const result = await chrome.runtime.sendMessage({ type: 'turns', action });
  if (result?.error) throw new Error(result.error);
  return result;
}

function button(label, session, control) {
  const node = element('button', label);
  node.onclick = async () => {
    if (pending) return;
    pending = true;
    error.hidden = true;
    turns.inert = true;
    try {
      await request({ session, control });
    } catch (e) {
      error.textContent = e.message;
      error.hidden = false;
    } finally {
      pending = false;
      turns.inert = false;
      void refresh();
    }
  };
  return node;
}

function render({ session, title, cwd, progress, approval, turn }) {
  const row = document.createElement('article');
  row.append(element('strong', title), element('small', session.split(':')[0] + ' · ' + cwd));
  if (progress) row.append(element('p', progress));
  if (approval) {
    row.append(element('strong', 'Approval requested'), element('pre', approval.text));
    for (const allow of [false, true]) {
      row.append(button(allow ? 'Allow once' : 'Deny', session, { approve: { id: approval.id, allow } }));
    }
  }
  if (turn) row.append(button('Stop', session, { stop: { turn } }));
  return row;
}

let version = 0;
async function refresh() {
  if (pending) return;
  const id = ++version;
  const active = await request().catch(() => []);
  if (pending || version !== id || !Array.isArray(active)) return;
  const snapshot = JSON.stringify(active);
  if (last === snapshot) return;
  last = snapshot;
  turns.replaceChildren(...active.map(render));
}

void refresh();
setInterval(refresh, 1500);
