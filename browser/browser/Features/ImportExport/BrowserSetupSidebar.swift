import SwiftUI

struct BrowserSetupSidebar: View {
    let spaces: [BrowserSpace]
    @Binding var selection: UUID?
    let space: BrowserSpace

    var body: some View {
        let outline = BrowserSidebarOutline(space)
        VStack(alignment: .leading, spacing: 16) {
            ScrollView(.horizontal) {
                HStack(spacing: 4) {
                    ForEach(spaces) { item in
                        let name = BrowserSpace.normalizedName(item.name)
                        Button { selection = item.id } label: {
                            BrowserSpaceTabLabel(name: name, width: BrowserSpaceTabLabel.width(for: name), selected: item.id == space.id)
                        }.buttonStyle(.plain).id(item.id)
                    }
                }.scrollTargetLayout()
            }
            .scrollIndicators(.hidden)
            .scrollPosition(id: .constant(space.id), anchor: .center)
            if !outline.pins.isEmpty {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible()), count: 4)) {
                    ForEach(outline.pins) { tab in
                        let name = tab.customTitle ?? tab.title
                        Text(name.prefix(1).uppercased()).font(.title3.bold())
                            .frame(maxWidth: .infinity, minHeight: 38)
                            .background(BrowserBrandTheme.canvas, in: RoundedRectangle(cornerRadius: 10))
                            .help(name).accessibilityLabel(name)
                    }
                }
            }
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 12) {
                    Text("Saved").font(.caption).foregroundStyle(.secondary)
                    rows(outline, placement: .saved)
                    Divider()
                    Text("Tabs").font(.caption).foregroundStyle(.secondary)
                    rows(outline, placement: .current)
                    Label("New Tab", systemImage: "plus").foregroundStyle(.secondary)
                }.lineLimit(1)
            }
        }
        .padding(14).padding(.top, 32)
        .background(BrowserBrandTheme.surface, in: RoundedRectangle(cornerRadius: 18))
    }

    private func rows(_ outline: BrowserSidebarOutline, placement: BrowserTab.Placement, parent: UUID? = nil) -> some View {
        ForEach(outline.entries(parentID: parent, placement: placement)) { entry in
            switch entry.kind {
            case .tab(let tab):
                Label(tab.customTitle ?? tab.title, systemImage: "globe").help(tab.url?.absoluteString ?? "")
            case .folder(let folder):
                DisclosureGroup(folder.title) {
                    AnyView(rows(outline, placement: placement, parent: folder.id))
                }
            }
        }
    }
}

struct BrowserSetupPins: View {
    @Binding var space: BrowserSpace
    @State private var address = ""
    private static let sites = [
        ("Gmail", "mail.google.com"), ("Calendar", "calendar.google.com"),
        ("YouTube", "www.youtube.com"), ("GitHub", "github.com"),
        ("Figma", "www.figma.com"), ("Slack", "app.slack.com"),
        ("Notion", "www.notion.so"), ("Spotify", "open.spotify.com"),
    ]

    var body: some View {
        let pins = space.pinnedTabs
        VStack(alignment: .leading, spacing: 16) {
            Text("Pin your favorites").font(.title.bold())
            Text("Choose up to eight sites for \(BrowserSpace.normalizedName(space.name)). You can pin more later with ⌘D.")
                .foregroundStyle(.secondary)
            LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())]) {
                ForEach(Self.sites, id: \.0) { name, host in
                    let pinned = pins.first { $0.url?.absoluteString == "https://\(host)/" }
                    Button {
                        if let pinned { remove(pinned) }
                        else if let url = URL(string: "https://\(host)/") { add(name, url) }
                    } label: {
                        Label(name, systemImage: pinned == nil ? "plus" : "checkmark")
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }.disabled(pinned == nil && !space.canAddPins(1))
                }
            }
            let url = SearchProvider.explicitAddress(address).flatMap { BrowserImport.webURL($0.absoluteString) }
            HStack {
                TextField("Add a website", text: $address)
                Button("Pin") { if let url { add(url.host ?? address, url); address = "" } }
                    .disabled(url == nil || !space.canAddPins(1) || pins.contains { $0.url == url })
            }
            ForEach(pins.filter { pin in !Self.sites.contains { "https://\($0.1)/" == pin.url?.absoluteString } }) { pin in
                Button(pin.url?.absoluteString ?? pin.title, systemImage: "minus.circle") { remove(pin) }
                    .lineLimit(1).buttonStyle(.plain)
            }
        }.controlSize(.large)
    }

    private func add(_ name: String, _ url: URL) {
        space.tabs.append(BrowserTab(title: name, url: url, savedURL: url, placement: .pinned))
    }

    private func remove(_ tab: BrowserTab) {
        space.tabs.removeAll { $0.id == tab.id }
    }
}
