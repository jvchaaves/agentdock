import AppKit
import SwiftUI
import AgentDockCore

/// The floating clone picker the global shortcut opens (same behaviour as on Windows):
/// type to filter, ↑/↓ + ↩ or 1–9 to open, Esc to close. Most used first, a dot on open clones.
struct PickerView: View {
    @ObservedObject var model: AppModel
    var onOpen: (Profile) -> Void
    var onNew: () -> Void
    var onManage: () -> Void
    var onClose: () -> Void

    @State private var query = ""
    @State private var selection = 0
    @FocusState private var searchFocused: Bool

    private var items: [Profile] {
        let all = model.pickerOrder
        let q = query.trimmingCharacters(in: .whitespaces).lowercased()
        return q.isEmpty ? all : all.filter { $0.wrapperDisplayName.lowercased().contains(q) }
    }

    var body: some View {
        VStack(spacing: 6) {
            HStack(spacing: 8) {
                Image(systemName: "magnifyingglass").foregroundStyle(Theme.muted)
                TextField(L("Search clones", "Buscar clones"), text: $query)
                    .textFieldStyle(.plain).font(.system(size: 14))
                    .focused($searchFocused)
                    .onSubmit { openSelected() }
                KeyCaps(parts: ["Esc"], size: 10.5)
            }
            .padding(.horizontal, 12).padding(.vertical, 9)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Theme.accent, lineWidth: 1))

            if items.isEmpty {
                Text(model.profiles.isEmpty ? L("No clones yet. Create your first one below.", "Nenhum clone ainda. Crie o primeiro aqui embaixo.")
                                            : L("Nothing matches.", "Nada encontrado."))
                    .font(.system(size: 13)).foregroundStyle(Theme.muted)
                    .frame(maxWidth: .infinity, alignment: .leading).padding(12)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(items.enumerated()), id: \.element.id) { index, p in
                        row(p, index: index)
                    }
                }
            }

            Divider().overlay(Theme.line).padding(.top, 2)
            HStack {
                Button(L("+ New clone", "+ Novo clone"), action: onNew).buttonStyle(QuietButton())
                Spacer()
                Button(L("Manage", "Gerenciar"), action: onManage).buttonStyle(QuietButton(color: Theme.muted))
            }
            .padding(.horizontal, 6).padding(.top, 2)
        }
        .padding(10)
        .frame(width: 420)
        .background(Theme.win, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(Theme.line))
        .onAppear { query = ""; selection = 0; searchFocused = true }
        .onChange(of: query) { selection = 0 }
        .onKeyPress(.downArrow) { move(1); return .handled }
        .onKeyPress(.upArrow) { move(-1); return .handled }
        .onKeyPress(.escape) { onClose(); return .handled }
        .onKeyPress(characters: .decimalDigits) { press in
            guard query.isEmpty, let n = Int(press.characters), n >= 1, n <= min(9, items.count) else { return .ignored }
            onOpen(items[n - 1])
            return .handled
        }
    }

    private func row(_ p: Profile, index: Int) -> some View {
        let app = RecipeRegistry.recipe(id: p.recipeID)?.displayName ?? ""
        let name = p.wrapperDisplayName.hasPrefix(app + " ") ? String(p.wrapperDisplayName.dropFirst(app.count + 1)) : p.wrapperDisplayName
        return Button { onOpen(p) } label: {
            HStack(spacing: 10) {
                Image(nsImage: model.icon(for: p, size: 64)).resizable().frame(width: 28, height: 28)
                (Text(app.isEmpty ? "" : app + "  ·  ").foregroundStyle(Theme.muted) + Text(name).fontWeight(.semibold).foregroundStyle(Theme.ink))
                    .font(.system(size: 13.5))
                if model.isOpen(p) { Circle().fill(Theme.ok).frame(width: 7, height: 7).help(L("Open", "Aberto")) }
                Spacer()
                if index < 9 { KeyCaps(parts: ["\(index + 1)"], size: 10.5) }
            }
            .padding(.horizontal, 8).padding(.vertical, 7)
            .background(index == selection ? Theme.accent.opacity(0.12) : .clear, in: RoundedRectangle(cornerRadius: 10))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { if $0 { selection = index } }
    }

    private func move(_ d: Int) {
        guard !items.isEmpty else { return }
        selection = (selection + d + items.count) % items.count
    }

    private func openSelected() {
        guard selection < items.count else { return }
        onOpen(items[selection])
    }
}

/// Borderless floating panel that can take the keyboard, centered near the top of the screen
/// the mouse is on. Hides itself when it loses focus.
final class PickerPanel: NSPanel, NSWindowDelegate {
    init(content: some View) {
        super.init(contentRect: NSRect(x: 0, y: 0, width: 460, height: 300),
                   styleMask: [.borderless, .nonactivatingPanel, .fullSizeContentView], backing: .buffered, defer: false)
        isFloatingPanel = true
        level = .floating
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        isMovableByWindowBackground = true
        hidesOnDeactivate = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        delegate = self
        contentView = NSHostingView(rootView: content.padding(20))
    }

    override var canBecomeKey: Bool { true }

    func present() {
        if let size = contentView?.fittingSize { setContentSize(size) }
        let mouse = NSEvent.mouseLocation
        let screen = NSScreen.screens.first { $0.frame.contains(mouse) } ?? NSScreen.main
        if let area = screen?.visibleFrame {
            setFrameOrigin(NSPoint(x: area.midX - frame.width / 2, y: area.maxY - area.height * 0.26 - frame.height))
        }
        alphaValue = 0
        NSApp.activate(ignoringOtherApps: true)
        makeKeyAndOrderFront(nil)
        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.16
            animator().alphaValue = 1
        }
    }

    func windowDidResignKey(_ notification: Notification) { orderOut(nil) }
}
