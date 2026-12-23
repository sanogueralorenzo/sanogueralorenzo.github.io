import PhotosUI
import UniformTypeIdentifiers

final class AttachmentPicker: NSObject, PHPickerViewControllerDelegate, UIDocumentPickerDelegate, UIImagePickerControllerDelegate, UINavigationControllerDelegate {
    weak var controller: UIViewController?
    private var completion: ((String, String, String) -> Void)?
    private let limit = 6 * 1024 * 1024

    func pick(_ source: String, done: @escaping (String, String, String) -> Void) {
        guard let controller, completion == nil else { return done("Couldn’t open the picker.", "", "") }
        completion = done
        switch source {
        case "Camera":
            let camera = UIImagePickerController()
            camera.sourceType = .camera
            camera.delegate = self
            controller.present(camera, animated: true)
        case "Photos":
            var config = PHPickerConfiguration()
            config.filter = .images
            let photos = PHPickerViewController(configuration: config)
            photos.delegate = self
            controller.present(photos, animated: true)
        default:
            var types: [UTType] = [.png, .jpeg, .webP, .pdf, .text, .json]
            if let docx = UTType(filenameExtension: "docx") { types.append(docx) }
            let files = UIDocumentPickerViewController(forOpeningContentTypes: types, asCopy: false)
            files.delegate = self
            controller.present(files, animated: true)
        }
    }

    private func finish(_ name: String = "", _ type: String = "", _ data: String = "") {
        DispatchQueue.main.async {
            let done = self.completion
            self.completion = nil
            done?(name, type, data)
        }
    }

    private func send(_ data: Data?, name: String, type: String) {
        guard let data, !data.isEmpty else { return finish("Couldn’t read this file.") }
        guard data.count <= limit else { return finish("Choose a file up to 6 MB.") }
        finish(name, type, data.base64EncodedString())
    }

    func documentPickerWasCancelled(_ controller: UIDocumentPickerViewController) { finish() }

    func documentPicker(_ controller: UIDocumentPickerViewController, didPickDocumentsAt urls: [URL]) {
        guard let url = urls.first else { return finish() }
        DispatchQueue.global(qos: .userInitiated).async {
            let access = url.startAccessingSecurityScopedResource()
            defer { if access { url.stopAccessingSecurityScopedResource() } }
            guard let file = try? FileHandle(forReadingFrom: url) else { return self.finish("Couldn’t open this file.") }
            defer { try? file.close() }
            let type = UTType(filenameExtension: url.pathExtension)?.preferredMIMEType ?? ""
            self.send(try? file.read(upToCount: self.limit + 1), name: url.lastPathComponent, type: type)
        }
    }

    func picker(_ picker: PHPickerViewController, didFinishPicking results: [PHPickerResult]) {
        picker.dismiss(animated: true)
        guard let item = results.first?.itemProvider else { return finish() }
        item.loadObject(ofClass: UIImage.self) { image, _ in
            let photo = image as? UIImage
            if item.hasItemConformingToTypeIdentifier(UTType.png.identifier) {
                self.send(photo?.pngData(), name: "Photo.png", type: "image/png")
            } else {
                self.send(photo?.jpegData(compressionQuality: 0.85), name: "Photo.jpg", type: "image/jpeg")
            }
        }
    }

    func imagePickerControllerDidCancel(_ picker: UIImagePickerController) {
        picker.dismiss(animated: true)
        finish()
    }

    func imagePickerController(_ picker: UIImagePickerController, didFinishPickingMediaWithInfo info: [UIImagePickerController.InfoKey: Any]) {
        picker.dismiss(animated: true)
        let photo = info[.originalImage] as? UIImage
        DispatchQueue.global(qos: .userInitiated).async {
            self.send(photo?.jpegData(compressionQuality: 0.85), name: "Camera.jpg", type: "image/jpeg")
        }
    }
}
