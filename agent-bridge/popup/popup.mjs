const slack = document.getElementById('slack-dot');
const github = document.getElementById('github-dot');
const port = chrome.runtime.connect({ name: 'popup' });

function status(dot, ready, label, detail) {
  dot.dataset.connected = String(ready);
  dot.setAttribute('aria-label', label);
  dot.title = detail;
}

port.onMessage.addListener(message => {
  if (message.type === 'status') {
    status(slack, message.connected, message.connected ? 'Slack connected' : 'Slack disconnected', message.detail);
  }
});

let checkingGithub = false;
async function refreshGithub() {
  if (checkingGithub) return;
  checkingGithub = true;
  try {
    const result = await chrome.runtime.sendMessage({ type: 'github-status' });
    const ready = result?.ready === true;
    status(github, ready, ready ? 'GitHub ready' : 'GitHub unavailable', result?.detail ?? 'GitHub status unavailable.');
  } catch {
    status(github, false, 'GitHub unavailable', 'Extension disconnected. Reopen this popup.');
  } finally {
    checkingGithub = false;
  }
}

const refresh = setInterval(refreshGithub, 15_000);
void refreshGithub();
port.onDisconnect.addListener(() => {
  status(slack, false, 'Slack disconnected', 'Extension disconnected. Reopen this popup.');
});
window.addEventListener('pagehide', () => {
  clearInterval(refresh);
  port.disconnect();
}, { once: true });
