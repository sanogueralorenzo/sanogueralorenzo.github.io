import WebKit

@MainActor
final class SessionView: NSObject, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate {
    let browser: WKWebView
    private let host: SessionHost
    private var pending: String?

    init(host: SessionHost) {
        self.host = host
        let config = WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        let script = "if(location.origin==='\(host.url.absoluteString)')window.agentToken='\(host.token)'"
        config.userContentController.addUserScript(WKUserScript(source: script, injectionTime: .atDocumentStart, forMainFrameOnly: true))
        browser = WKWebView(frame: .zero, configuration: config)
        super.init()
        browser.navigationDelegate = self
        browser.uiDelegate = self
        browser.load(URLRequest(url: host.url))
    }

    func close() {
        browser.stopLoading()
    }

    func open(_ session: String) {
        pending = session
        if !browser.isLoading { selectSession() }
    }

    private func selectSession() {
        guard let pending else { return }
        self.pending = nil
        browser.callAsyncJavaScript("window.dispatchEvent(new CustomEvent('agent-session', {detail: session}))",
                                    arguments: ["session": pending], in: nil, in: .page, completionHandler: nil)
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { selectSession() }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard let url = action.request.url else { decisionHandler(.cancel); return }
        let local = url.scheme == host.url.scheme && url.host == host.url.host && url.port == host.url.port
        if action.targetFrame?.isMainFrame == false {
            let preview = local && url.path.hasPrefix("/files/") && url.query == "preview"
            decisionHandler(preview ? .allow : .cancel)
            return
        }
        if local {
            if action.shouldPerformDownload || url.path.hasPrefix("/files/") { decisionHandler(.download) }
            else { decisionHandler(url.path == "/" || url.path.isEmpty ? .allow : .cancel) }
            return
        }
        if action.navigationType == .linkActivated && ["https", "http"].contains(url.scheme) { NSWorkspace.shared.open(url) }
        decisionHandler(.cancel)
    }

    func webView(_ webView: WKWebView, navigationAction: WKNavigationAction, didBecome download: WKDownload) {
        download.delegate = self
    }

    func download(_ download: WKDownload, decideDestinationUsing response: URLResponse,
                  suggestedFilename: String, completionHandler: @escaping (URL?) -> Void) {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = suggestedFilename
        panel.begin { result in completionHandler(result == .OK ? panel.url : nil) }
    }

    func webView(_ webView: WKWebView, runOpenPanelWith parameters: WKOpenPanelParameters,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping ([URL]?) -> Void) {
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = parameters.allowsMultipleSelection
        panel.begin { result in completionHandler(result == .OK ? panel.urls : nil) }
    }

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin,
                 initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType,
                 decisionHandler: @escaping (WKPermissionDecision) -> Void) {
        decisionHandler(frame.isMainFrame && type == .microphone && origin.host == host.url.host &&
                        origin.port == host.url.port ? .grant : .deny)
    }
}
