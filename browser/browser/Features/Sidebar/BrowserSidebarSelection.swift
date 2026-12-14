import AppKit
import SwiftUI

extension BrowserStore {
    var sidebarSelectionUnits: [[UUID]] {
        let space = activeSpace
        let ids = BrowserSidebarOutline(space).itemIDs { self.sidebarFolders.state(for: $0).keptTabID }
        let groups = space.splitGroups
        var seen = Set<UUID>()
        return ids.compactMap { id in
            guard let group = groups[id] else { return [id] }
            return seen.insert(group.first ?? id).inserted ? group : nil
        }
    }

    var selectedSidebarItems: Set<UUID> {
        get { selectedTabs.union(selectedFolders) }
        set {
            selectedFolders = newValue.intersection(activeSpace.folders.map(\.id))
            selectedTabs = newValue.intersection(activeSpace.tabs.map(\.id))
        }
    }
    var selectedFolderTree: Set<UUID> { activeSpace.folderTree(selectedFolders) }

    var selectionRootFolders: [UUID] {
        guard !selectedFolders.isEmpty else { return [] }
        let covered = selectedFolderTree
        let roots = Set(activeSpace.folders.filter {
            selectedFolders.contains($0.id) && $0.parentID.map(covered.contains) != true
        }.map(\.id))
        return activeSpace.sidebarItemIDs.filter(roots.contains)
    }

    var selectedActionTabIDs: [UUID] { selectedActionTabIDs(in: sidebarOrder) }

    private func selectedActionTabIDs(in tabs: [BrowserTab]) -> [UUID] {
        let covered = selectedFolderTree
        return relatedTabIDs(tabs.filter {
            selectedTabs.contains($0.id) || $0.folderID.map(covered.contains) == true
        }.map(\.id))
    }

    var selectedLooseTabIDs: [UUID] {
        let covered = selectedFolderTree
        return relatedTabIDs(sidebarOrder.filter {
            selectedTabs.contains($0.id) && $0.folderID.map(covered.contains) != true
        }.map(\.id))
    }

    func clearSidebarSelection() {
        selectedSidebarItems = []
        selectionAnchor = nil
        selectionRangeBase = nil
        sidebarKeyboardSelection = false
    }
    func clickTab(
        _ id: UUID, modifiers: NSEvent.ModifierFlags = NSApp.currentEvent?.modifierFlags ?? NSEvent.modifierFlags
    ) {
        guard !owner.sidebarDrag.suppressesActivation else { return }
        clickSidebarItem(id, modifiers: modifiers)
    }
    func clickFolder(
        _ id: UUID, modifiers: NSEvent.ModifierFlags = NSApp.currentEvent?.modifierFlags ?? NSEvent.modifierFlags
    ) {
        guard !owner.sidebarDrag.suppressesActivation else { return }
        if modifiers.contains(.command) || modifiers.contains(.shift) {
            clickSidebarItem(id, modifiers: modifiers)
        } else {
            clearSidebarSelection()
            guard let folder = activeSpace.folders.first(where: { $0.id == id }) else { return }
            withAnimation(NSWorkspace.shared.accessibilityDisplayShouldReduceMotion ? nil : BrowserMotion.disclosure) {
                sidebarFolders.expansionWillChange(
                    id, expanded: !folder.isExpanded, selected: selectedTab?.id, in: activeSpace)
                updateFolder(id) { $0.isExpanded.toggle() }
            }
        }
    }
    private func clickSidebarItem(_ id: UUID, modifiers: NSEvent.ModifierFlags) {
        let units = modifiers.isDisjoint(with: [.command, .shift]) ? [] : sidebarSelectionUnits
        let command = modifiers.contains(.command)
        selectionFocusedID = id
        if modifiers.contains(.shift), let anchor = selectionAnchor ?? selectedTab?.id,
            let first = units.firstIndex(where: { $0.contains(anchor) }),
            let last = units.firstIndex(where: { $0.contains(id) })
        {
            selectionAnchor = anchor
            if selectionRangeBase == nil { selectionRangeBase = command ? selectedSidebarItems : [] }
            selectedSidebarItems = (selectionRangeBase ?? []).union(
                units[min(first, last)...max(first, last)].flatMap { $0 })
            sidebarKeyboardSelection = true
            window?.makeFirstResponder(nil)
        } else if command {
            selectionRangeBase = nil
            selectionAnchor = id
            let unit = Set(units.first { $0.contains(id) } ?? [id])
            var picks = selectedSidebarItems
            if unit.isSubset(of: picks) { picks.subtract(unit) } else { picks.formUnion(unit) }
            selectedSidebarItems = picks
            sidebarKeyboardSelection = true
            window?.makeFirstResponder(nil)
        } else {
            selectTab(id)
            selectionAnchor = id
            selectionRangeBase = nil
        }
    }
    func selectedFolderContainsTab(_ id: UUID) -> Bool {
        guard !selectedFolders.isEmpty, let folder = activeSpace.tabs.first(where: { $0.id == id })?.folderID
        else { return false }
        return selectedFolderTree.contains(folder)
    }

    func actionTabs(_ id: UUID) -> [UUID] {
        selectedTabs.contains(id) || selectedFolderContainsTab(id) ? selectedActionTabIDs : relatedTabIDs([id])
    }

    func fileSidebarSelection(as placement: BrowserTab.Placement, folderID: UUID? = nil) {
        moveSidebarItems(
            BrowserDragPayload(
                kind: .tabs, spaceID: activeSpace.id, ids: selectedLooseTabIDs,
                folderIDs: selectionRootFolders, activeTabID: selectedTab?.id),
            to: activeSpace.id, parentID: folderID, placement: placement)
    }

    func deleteSidebarSelection() {
        requestDeleteSidebarItems(selectedActionTabIDs, folders: selectionRootFolders, in: activeSpace.id)
    }

    func requestDeleteSidebarItems(_ tabIDs: [UUID], folders rootIDs: [UUID] = [], in spaceID: UUID) {
        guard !isClosed, let source = session.spaces.first(where: { $0.id == spaceID }),
            Set(tabIDs).isSubset(of: Set(source.tabs.map(\.id))),
            Set(rootIDs).isSubset(of: Set(source.folders.map(\.id)))
        else { return }
        let requested = Set(tabIDs)
        let nested = source.folderTree(rootIDs)
        let members = source.tabs.filter { requested.contains($0.id) || $0.folderID.map(nested.contains) == true }
        let tabs = members.map(\.id)
        let tabSet = Set(tabs)
        guard !tabs.isEmpty || !nested.isEmpty else { return }
        Task {
            // Revalidate the folder after awaiting close checks so newly added tabs stay safe.
            guard await prepareTabs(tabs), let index = session.spaces.firstIndex(where: { $0.id == spaceID }) else {
                return
            }
            let current = session.spaces[index]
            let currentTabs = Dictionary(uniqueKeysWithValues: current.tabs.map { ($0.id, $0) })
            guard Set(rootIDs).isSubset(of: Set(current.folders.map(\.id))),
                current.folderTree(rootIDs) == nested,
                Set(
                    current.tabs.filter {
                        requested.contains($0.id) || $0.folderID.map(nested.contains) == true
                    }.map(\.id)) == tabSet,
                members.allSatisfy({ original in
                    currentTabs[original.id].map {
                        $0.folderID == original.folderID && $0.placement == original.placement
                    } == true
                })
            else { return }
            for id in tabs { deleteTab(id) }
            if session.spaces[index].folders.contains(where: { nested.contains($0.id) && $0.kind == .github }) {
                session.spaces[index].githubDismissed = true
                owner.integrations.removeValue(forKey: spaceID)?.invalidate()
            }
            session.spaces[index].folders.removeAll { nested.contains($0.id) }
            if activeSpace.id == spaceID {
                selectedTabs.subtract(tabSet)
                selectedFolders.subtract(nested)
                if selectionAnchor.map({ tabSet.contains($0) || nested.contains($0) }) == true {
                    selectionAnchor = nil
                    selectionRangeBase = nil
                }
            }
            changed()
        }
    }
    func handleSidebarSelectionKey(_ event: NSEvent, modifiers: NSEvent.ModifierFlags) -> Bool {
        guard sidebarKeyboardSelection, !(window?.firstResponder is NSTextView), editingTabID == nil,
            editingFolderID == nil
        else { return false }
        if event.keyCode == 53 {
            clearSidebarSelection()
            return true
        }
        if modifiers == .command {
            switch event.charactersIgnoringModifiers?.lowercased() {
            case "a":
                selectedSidebarItems = Set(sidebarSelectionUnits.flatMap { $0 })
                return true
            case "c":
                copySelectedLinks()
                return true
            case "d":
                if selectedFolders.isEmpty { duplicateTabs(selectedActionTabIDs) }
                return true
            case "w":
                requestDeleteTabs(
                    selectedActionTabIDs.filter { id in
                        activeSpace.tabs.contains { $0.id == id && $0.placement == .current }
                    })
                return true
            default: break
            }
        }
        if event.keyCode == 51 {
            deleteSidebarSelection()
            return true
        }
        if event.keyCode == 36, let id = selectionFocusedID {
            if activeSpace.folders.contains(where: { $0.id == id }) {
                guard let folder = activeSpace.folders.first(where: { $0.id == id }) else { return false }
                withAnimation(NSWorkspace.shared.accessibilityDisplayShouldReduceMotion ? nil : BrowserMotion.disclosure) {
                    sidebarFolders.expansionWillChange(
                        id, expanded: !folder.isExpanded, selected: selectedTab?.id, in: activeSpace)
                    updateFolder(id) { $0.isExpanded.toggle() }
                }
            } else {
                selectTab(id)
            }
            return true
        }
        let units = sidebarSelectionUnits
        if [123, 124, 125, 126, 115, 119].contains(event.keyCode), !units.isEmpty {
            let current = units.firstIndex { $0.contains(selectionFocusedID ?? selectedTab?.id ?? UUID()) } ?? 0
            let backwards = [123, 126, 115].contains(event.keyCode)
            let edge = modifiers.contains(.command) || [115, 119].contains(event.keyCode)
            let index =
                edge ? (backwards ? 0 : units.count - 1) : min(max(current + (backwards ? -1 : 1), 0), units.count - 1)
            let id = units[index][0]
            if modifiers.contains(.shift) {
                clickSidebarItem(id, modifiers: modifiers)
            } else {
                selectedSidebarItems = Set(units[index])
                selectionFocusedID = id
                selectionAnchor = id
                selectionRangeBase = nil
            }
            return true
        }
        return false
    }
    func copySelectedLinks() {
        let tabs = sidebarOrder
        let selection = Set(selectedActionTabIDs(in: tabs))
        let links = tabs.filter { selection.contains($0.id) }.compactMap { $0.url?.absoluteString }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(links.joined(separator: "\n"), forType: .string)
    }
}
