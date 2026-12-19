import SwiftUI

struct BrowserRoot: View {
    let store: BrowserStore
    @State private var windowCornerRadius: CGFloat?
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.layoutDirection) private var layoutDirection

    var body: some View {
        GeometryReader { geometry in
            ZStack {
                BrowserBrandTheme.canvas
                if let draft = store.setup, draft.isWelcome {
                    BrowserSetupView(store: store, draft: draft)
                        .background(BrowserNativeWindowControlsBridge(sidebarOffset: 0))
                        .overlay(alignment: .top) {
                            BrowserWindowTitleBarSurface().frame(height: SidebarGeometry.titlebarHeight + SidebarGeometry.inset)
                        }
                } else {
                    browsing(height: geometry.size.height)
                }
                if let notice = store.notice ?? store.owner.storageError {
                    Text(notice).font(.callout).padding(.horizontal, 16).padding(.vertical, 10)
                        .background(BrowserBrandTheme.surface, in: Capsule())
                        .padding(.top, 12).frame(maxHeight: .infinity, alignment: .top)
                        .allowsHitTesting(false)
                }
            }
        }
        .sheet(isPresented: Binding(get: { store.setup?.isWelcome == false }, set: { if !$0 { store.setup = nil } })) {
            if let draft = store.setup, !draft.isWelcome {
                BrowserSetupView(store: store, draft: draft).frame(width: 700, height: 480)
            }
        }
        .onGeometryChange(for: CGFloat?.self) { proxy in
            SidebarGeometry.windowCornerRadius(from: proxy.containerCornerInsets)
        } action: { radius in
            windowCornerRadius = radius
        }
        .sheet(isPresented: Binding(get: { store.siteSettingsPresented }, set: { store.siteSettingsPresented = $0 })) {
            BrowserSiteSettings(store: store)
        }
        .sheet(item: Binding(get: { store.clearingBrowsingData }, set: { store.clearingBrowsingData = $0 })) { target in
            BrowserClearBrowsingData(store: store, target: target)
        }
        .frame(minWidth: 700, minHeight: 480)
        .ignoresSafeArea()
        .tint(BrowserBrandTheme.textDisplay)
    }

    private func browsing(height: CGFloat) -> some View {
        ZStack {
            pageContent.padding(
                layoutDirection == .leftToRight ? .leading : .trailing,
                store.sidebarDocked ? store.sidebarRegionWidth : 0
            )
            .accessibilityHidden(store.addressPresented)
            BrowserSidebarSurface(store: store, height: height)
                .animation(BrowserMotion.floatingPane.unlessReducingMotion(reduceMotion), value: store.showsSidebar)
                .accessibilityHidden(store.addressPresented)
            if store.addressPresented {
                AddressPalette(
                    store: store, cornerRadius: windowCornerRadius ?? SidebarGeometry.defaultWindowRadius
                )
                .id(store.addressPresentationID)
            }
            if store.recentSwitcherPresented { BrowserRecentSwitcher(store: store) }
        }
        .overlay { BrowserSidebarDropDestination(store: store).accessibilityHidden(true) }
    }

    @ViewBuilder private var pageContent: some View {
        if store.selectedTab?.isSettings == true {
            BrowserSettings(store: store)
        } else {
            let pages = store.visiblePages
            if !pages.isEmpty {
                BrowserNativeSplit(
                    store: store, pages: pages, split: store.activeSplit,
                    drop: store.sidebarReorder.splitProjection(in: store))
            }
        }
    }
}
