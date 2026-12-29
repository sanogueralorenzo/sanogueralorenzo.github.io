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
