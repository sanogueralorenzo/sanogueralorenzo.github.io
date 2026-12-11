import SafariServices

final class SafariWebExtensionHandler: NSObject, NSExtensionRequestHandling {
    func beginRequest(with context: NSExtensionContext) {
        let item = context.inputItems.first as? NSExtensionItem
        let group = Bundle.main.object(forInfoDictionaryKey: "PairingGroup") as! String
        guard let request = item?.userInfo?[SFExtensionMessageKey] as? [String: String],
              request["type"] == "pair",
              let folder = FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: group),
              let data = try? Data(contentsOf: folder.appendingPathComponent("pairing.json")),
              let pairing = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let expires = pairing["expiresAt"] as? Double,
              expires > Date().timeIntervalSince1970 * 1000 else {
            context.completeRequest(returningItems: nil)
            return
        }
        let response = NSExtensionItem()
        response.userInfo = [SFExtensionMessageKey: pairing]
        context.completeRequest(returningItems: [response])
    }
}
