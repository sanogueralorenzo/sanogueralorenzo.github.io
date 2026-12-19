import SwiftUI

private struct SetupSiteIcon: View {
    static let sites = [
        ("Gmail", "mail.google.com"), ("Calendar", "calendar.google.com"),
        ("YouTube", "www.youtube.com"), ("GitHub", "github.com"),
        ("Figma", "www.figma.com"), ("Slack", "app.slack.com"),
        ("Notion", "www.notion.so"), ("Spotify", "open.spotify.com"),
    ].map { ($0.0, URL(string: "https://\($0.1)/")!) }

    let name: String

    var body: some View {
        Image(name == "GitHub" ? "AboutGitHub" : "Setup" + name)
            .resizable().scaledToFit().frame(width: 18, height: 18)
            .accessibilityHidden(true)
    }
}

struct BrowserSetupPreview: View {
    let spaces: [BrowserSpace]
    let space: BrowserSpace
    let favoritesOnly: Bool
    let select: (UUID) -> Void

    var body: some View {
        let outline = BrowserSidebarOutline(space)
        VStack(alignment: .leading, spacing: BrowserSpacing.medium) {
            ScrollView(.horizontal) {
                HStack(spacing: 4) {
                    ForEach(spaces) { item in
                        let name = BrowserSpace.normalizedName(item.name)
                        Button { select(item.id) } label: {
                            BrowserSpaceTabLabel(name: name, width: BrowserSpaceTabLabel.width(for: name), selected: item.id == space.id)
                        }
                        .buttonStyle(.plain).id(item.id).help(name)
                        .accessibilityAddTraits(item.id == space.id ? .isSelected : [])
                    }
                }.scrollTargetLayout()
            }
            .scrollIndicators(.hidden)
            .scrollPosition(id: .constant(space.id), anchor: .center)
            if !outline.pins.isEmpty {
                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())]) {
                    ForEach(outline.pins) { tab in
                        let name = tab.customTitle ?? tab.title
                        HStack(spacing: 6) {
                            if let site = SetupSiteIcon.sites.first(where: { BrowserURLs.same($0.1, tab.url) }) {
                                SetupSiteIcon(name: site.0)
                            }
                            Text(name).font(.callout.weight(.medium)).lineLimit(1)
                        }
                        .padding(.horizontal, 6)
                        .frame(maxWidth: .infinity, minHeight: SidebarGeometry.rowHeight)
                        .browserInteractiveSurface(isSelected: false, isHovering: false, showsRestingSurface: true)
                        .help(tab.url?.absoluteString ?? name)
                    }
                }
            }
            if favoritesOnly {
                if outline.pins.isEmpty {
                    Label("Pin a site to see it here", systemImage: "pin")
                        .foregroundStyle(.secondary).padding(.vertical, 8)
                }
            } else if space.tabs.isEmpty && space.folders.isEmpty {
                Label("No tabs yet", systemImage: "rectangle.on.rectangle")
                    .foregroundStyle(.secondary).padding(.vertical, 8)
            } else if space.tabs.count > outline.pins.count || !space.folders.isEmpty {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 12) {
                        ForEach([BrowserTab.Placement.saved, .current], id: \.self) { placement in
                            if !outline.entries(parentID: nil, placement: placement).isEmpty {
                                Divider()
                                Text(placement == .saved ? "Saved" : "Tabs").font(.caption).foregroundStyle(.secondary)
                                rows(outline, placement: placement)
                            }
                        }
                    }.lineLimit(1)
                }.id(space.id)
            }
        }
        .padding(SidebarGeometry.contentInset)
        .modifier(BrowserSidebarPanel())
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
    let editing: FocusState<BrowserSetupView.Field?>.Binding
    let activate: () -> Void
    @State private var address = ""

    var body: some View {
        let pins = space.pinnedTabs
        let limit = BrowserSpace.maximumPinnedTabCount
        let full = pins.count >= limit || space.tabs.count >= BrowserSpace.maximumTabCount
        VStack(alignment: .leading, spacing: BrowserSpacing.medium) {
            VStack(alignment: .leading, spacing: 5) {
                Text("Choose favorites").font(.headline).accessibilityAddTraits(.isHeader)
                HStack {
                    Text("Pin to \(BrowserSpace.normalizedName(space.name))").lineLimit(1)
                    Spacer()
                    Text("\(pins.count) of \(limit)").monospacedDigit()
                }.foregroundStyle(.secondary)
            }
            LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())]) {
                ForEach(SetupSiteIcon.sites, id: \.0) { name, url in
                    let pinned = pins.first { BrowserURLs.same($0.url, url) }
                    Button {
                        if let pinned { remove(pinned) } else { add(name, url) }
                    } label: {
                        HStack(spacing: 8) {
                            SetupSiteIcon(name: name)
                            Text(name).lineLimit(1)
                            Spacer(minLength: 0)
                            if pinned != nil {
                                Image(systemName: "checkmark.circle.fill").accessibilityHidden(true)
                            }
                        }
                        .padding(.horizontal, 10)
                        .frame(minHeight: 36)
                        .background(pinned == nil ? BrowserBrandTheme.surface : BrowserColor.hover, in: .rect(cornerRadius: BrowserRadius.compact))
                    }
                    .buttonStyle(BrowserChromeButtonStyle(controlSize: nil))
                    .disabled(pinned == nil && full)
                    .accessibilityAddTraits(pinned == nil ? [] : .isSelected)
                }
            }
            let text = address.trimmingCharacters(in: .whitespacesAndNewlines)
            let url = SearchProvider.explicitAddress(text).flatMap { BrowserImport.webURL($0.absoluteString) }
            let duplicate = url != nil && pins.contains { BrowserURLs.same($0.url, url) }
            let pin = {
                guard let url, !full, !duplicate else { return }
                if let site = SetupSiteIcon.sites.first(where: { BrowserURLs.same($0.1, url) }) {
                    add(site.0, site.1)
                } else {
                    add(url.host ?? text, url)
                }
                address = ""
            }
            HStack {
                BrowserSetupField(title: "Add a website", text: $address, field: .website, editing: editing)
                    .onSubmit(pin)
                Button(action: pin) {
                    Text("Pin").padding(.horizontal, BrowserSpacing.medium).frame(minHeight: 32)
                }
                .buttonStyle(BrowserChromeButtonStyle(controlSize: nil, showsRestingFill: true))
                .disabled(url == nil || duplicate)
            }.disabled(full)
            if full {
                Text("Remove a favorite to pin another.").foregroundStyle(.secondary)
            } else if !text.isEmpty && (url == nil || duplicate) {
                Text(duplicate ? "Already pinned." : "Enter a website such as example.com.").foregroundStyle(.secondary)
            }
            ForEach(pins.filter { pin in !SetupSiteIcon.sites.contains { BrowserURLs.same($0.1, pin.url) } }) { pin in
                Button(pin.url?.absoluteString ?? pin.title, systemImage: "minus.circle") { remove(pin) }
                    .lineLimit(1).buttonStyle(.plain).help("Remove \(pin.title)")
            }
        }
    }

    private func add(_ name: String, _ url: URL) {
        activate()
        space.tabs.append(BrowserTab(title: name, url: url, savedURL: url, placement: .pinned))
    }

    private func remove(_ tab: BrowserTab) {
        activate()
        var updated = space
        updated.detachFromSplits(tab.id)
        updated.sidebarOrderIDs?.removeAll { $0 == tab.id }
        updated.tabs.removeAll { $0.id == tab.id }
        space = updated
    }
}
