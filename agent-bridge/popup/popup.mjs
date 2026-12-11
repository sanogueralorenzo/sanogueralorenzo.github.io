async function check(integration, readyLabel, unavailableLabel) {
  const dot = document.getElementById(`${integration}-dot`);
  const message = { type: 'popup-status', integration };
  let result;
  try {
    result = await chrome.runtime.sendMessage(message);
    if (result === undefined) {
      await new Promise(resolve => setTimeout(resolve, 250));
      result = await chrome.runtime.sendMessage(message);
    }
  } catch {
    result = { detail: 'Extension disconnected. Reopen this popup.' };
  }
  const ready = result?.ready === true;
  dot.dataset.connected = String(ready);
  dot.setAttribute('aria-label', ready ? readyLabel : unavailableLabel);
  dot.title = result?.detail ?? 'Status unavailable.';
}

void check('slack', 'Slack connected', 'Slack disconnected');
void check('github', 'GitHub ready', 'GitHub unavailable');
