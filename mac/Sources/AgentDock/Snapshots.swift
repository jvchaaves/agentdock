import AppKit
import SwiftUI
import AgentDockCore

/// `AgentDock --snapshots <folder>`: renders every screen to PNG, in light and dark, English and
/// Portuguese, with a few sample clones in a temporary catalog. CI uploads them so the UI can be
/// reviewed without a Mac at hand. Never touches the user's clones or settings.
@MainActor
enum Snapshots {
    static func run(to dir: URL) {
        _ = NSApplication.shared
        NSApp.setActivationPolicy(.prohibited)
        SettingsStore.persists = false
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)

        let root = FileManager.default.temporaryDirectory.appendingPathComponent("agentdock-snap-\(UUID().uuidString)")
        guard let store = try? ProfileStore(root: root) else { return }
        addSample(store, recipe: "claude", name: "Work", tint: "#FF453A", look: .image, picture: Assets.logo("claude"), hotkey: "ctrl+shift+1")
        addSample(store, recipe: "claude", name: "Personal", tint: "#5B8DEF", look: .letter, picture: nil, hotkey: nil)
        addSample(store, recipe: "chatgpt", name: "Pessoal", tint: "#34C759", look: .agent, picture: Assets.face(for: "#34C759"), hotkey: nil)
        let model = AppModel(store: store, live: false)
        let empty = AppModel(store: try! ProfileStore(root: root.appendingPathComponent("empty")), live: false)

        for lang in ["en", "pt"] {
            SettingsStore.shared.settings.language = lang
            for dark in [false, true] {
                let tag = "\(lang)-\(dark ? "dark" : "light")"
                for step in 0...4 {
                    render(OnboardingView(model: model, startStep: step, onFinish: { _ in }, onTryPicker: {}),
                           size: CGSize(width: 920, height: 660), dark: dark, to: dir.appendingPathComponent("onboarding-\(step)-\(tag).png"))
                }
                render(PickerView(model: model, onOpen: { _ in }, onNew: {}, onManage: {}, onClose: {}).padding(20),
                       size: nil, dark: dark, to: dir.appendingPathComponent("picker-\(tag).png"))
                render(ManagerView(model: model, onNewClone: {}, onSettingsChanged: {}),
                       size: CGSize(width: 1000, height: 760), dark: dark, to: dir.appendingPathComponent("manager-\(tag).png"))
                render(ManagerView(model: empty, onNewClone: {}, onSettingsChanged: {}),
                       size: CGSize(width: 1000, height: 600), dark: dark, to: dir.appendingPathComponent("manager-empty-\(tag).png"))
            }
        }
        try? FileManager.default.removeItem(at: root)
        print("Snapshots written to \(dir.path)")
    }

    private static func addSample(_ store: ProfileStore, recipe: String, name: String, tint: String, look: IconLook, picture: NSImage?, hotkey: String?) {
        let png = picture.flatMap { Assets.pngData($0, pixels: 256) }
        let spec = IconSpec(tintHex: tint, badge: String(name.prefix(1)), showsBadge: true, customImagePNG: png, look: look)
        guard var p = try? store.create(name: name, recipeID: recipe, icon: spec) else { return }
        p.hotkey = hotkey
        try? store.update(p)
    }

    private static func render(_ view: some View, size: CGSize?, dark: Bool, to url: URL) {
        let host = NSHostingView(rootView: view.environment(\.colorScheme, dark ? .dark : .light))
        let frame = CGRect(origin: .zero, size: size ?? host.fittingSize)
        host.frame = frame
        let window = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        window.backgroundColor = dark ? .black : .white
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        // let onAppear run and springs settle
        RunLoop.main.run(until: Date().addingTimeInterval(1.2))
        host.layoutSubtreeIfNeeded()
        guard let rep = host.bitmapImageRepForCachingDisplay(in: host.bounds) else { return }
        host.cacheDisplay(in: host.bounds, to: rep)
        try? rep.representation(using: .png, properties: [:])?.write(to: url)
    }
}
