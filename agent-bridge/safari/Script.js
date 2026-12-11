const button = document.querySelector("button");
function show(enabled) {
  button.textContent = enabled ? "Open Safari Settings" : "Enable in Safari";
}
button.addEventListener("click", () => webkit.messageHandlers.controller.postMessage("open-preferences"));
