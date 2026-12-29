import "./updates.mjs";
import { popupMessage } from "./popup/background.mjs";
import { connectPort } from "./slack/extension/background.mjs";
import { githubMessage } from "./github/extension/background.mjs";

chrome.runtime.onConnect.addListener(connectPort);
chrome.runtime.onMessage.addListener(githubMessage);
chrome.runtime.onMessage.addListener(popupMessage);
