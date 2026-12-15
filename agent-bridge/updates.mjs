const manifest = chrome.runtime.getManifest();
const alarm = "check-extension-build";

async function checkBuild() {
  try {
    const response = await fetch(chrome.runtime.getURL("manifest.json"), { cache: "no-store" });
    const installed = await response.json();
    if (installed.version_name && installed.version_name !== manifest.version_name) {
      chrome.runtime.reload();
    }
  } catch (error) {
    console.warn("Cannot check the installed Agent Bridge build", error);
  }
}

async function attachTabs() {
  for (const { matches, js, world } of manifest.content_scripts) {
    const tabs = await chrome.tabs.query({ url: matches, discarded: false });
    await Promise.allSettled(tabs.map(({ id }) => chrome.scripting.executeScript({
      target: { tabId: id }, files: js, world,
    })));
  }
}

function schedule() {
  chrome.alarms.create(alarm, { periodInMinutes: 0.5 });
  void checkBuild();
}

chrome.runtime.onStartup.addListener(schedule);
chrome.runtime.onInstalled.addListener(() => {
  schedule();
  void attachTabs();
});
chrome.alarms.onAlarm.addListener(({ name }) => {
  if (name === alarm) void checkBuild();
});
