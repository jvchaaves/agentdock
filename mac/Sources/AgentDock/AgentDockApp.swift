import AppKit
import Combine
import ServiceManagement
import SwiftUI
import AgentDockCore

@main
enum AgentDockMain {
    static func main() {
        // `AgentDock --snapshots <folder>` renders every screen to PNG (used by CI to review the UI).
        if let i = CommandLine.arguments.firstIndex(of: "--snapshots") {
            let dir = CommandLine.arguments.indices.contains(i + 1) ? CommandLine.arguments[i + 1] : "snapshots"
            MainActor.assumeIsolated { Snapshots.run(to: URL(fileURLWithPath: dir)) }
            return
        }
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.delegate = delegate
        app.setActivationPolicy(.accessory)   // menu bar app: no Dock icon
        app.run()
    }
}

/// Lives in the menu bar (like the Windows tray icon): left click opens the picker, right click the menu.
@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private(set) var model: AppModel!
    private var statusItem: NSStatusItem!
    private var picker: PickerPanel?
    private var onboarding: NSWindow?
    private var manager: NSWindow?
    private var bag = Set<AnyCancellable>()

    func applicationDidFinishLaunching(_ notification: Notification) {
        model = AppModel()
        setUpStatusItem()
        registerHotkeys()
        applyLoginItem()
        // re-register when clones (their shortcuts) change
        model.$revision.dropFirst().sink { [weak self] _ in self?.registerHotkeys() }.store(in: &bag)
        SettingsStore.shared.$settings.dropFirst().sink { [weak self] _ in
            DispatchQueue.main.async { self?.setUpMenu() }
        }.store(in: &bag)
        if !SettingsStore.shared.settings.onboarded { openOnboarding(step: 0) }
    }

    /// Opening AgentDock again (Finder, Spotlight) shows the picker.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if SettingsStore.shared.settings.onboarded { showPicker() } else { openOnboarding(step: 0) }
        return false
    }

    // MARK: menu bar

    private func setUpStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            let icon = Assets.mascot("spy-icon")
            icon?.size = NSSize(width: 20, height: 20)
            button.image = icon
            button.toolTip = "AgentDock"
            button.target = self
            button.action = #selector(statusClicked(_:))
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }
        setUpMenu()
    }

    private var menu = NSMenu()

    private func setUpMenu() {
        menu = NSMenu()
        let shortcut = KeyCombo(SettingsStore.shared.settings.hotkey)?.symbols.joined() ?? ""
        menu.addItem(withTitle: L("Open clones", "Abrir clones") + (shortcut.isEmpty ? "" : "   \(shortcut)"), action: #selector(showPickerAction), keyEquivalent: "").target = self
        menu.addItem(withTitle: L("New clone…", "Novo clone…"), action: #selector(newCloneAction), keyEquivalent: "").target = self
        menu.addItem(withTitle: L("Manage clones…", "Gerenciar clones…"), action: #selector(manageAction), keyEquivalent: "").target = self
        menu.addItem(.separator())
        menu.addItem(withTitle: L("Quit AgentDock", "Sair do AgentDock"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
    }

    @objc private func statusClicked(_ sender: NSStatusBarButton) {
        if NSApp.currentEvent?.type == .rightMouseUp {
            statusItem.menu = menu
            statusItem.button?.performClick(nil)
            statusItem.menu = nil
        } else {
            showPicker()
        }
    }

    @objc private func showPickerAction() { showPicker() }
    @objc private func newCloneAction() { openOnboarding(step: SettingsStore.shared.settings.onboarded ? 1 : 0) }
    @objc private func manageAction() { openManager() }

    // MARK: shortcuts

    func registerHotkeys() {
        let center = HotkeyCenter.shared
        center.unregisterAll()
        if let combo = KeyCombo(SettingsStore.shared.settings.hotkey) {
            center.register(combo) { [weak self] in self?.showPicker() }
        }
        for p in model.profiles {
            guard let combo = KeyCombo(p.hotkey) else { continue }
            let id = p.id
            center.register(combo) { [weak self] in
                guard let self, let p = self.model.profiles.first(where: { $0.id == id }) else { return }
                self.model.open(p)
            }
        }
    }

    /// "Open at login" through SMAppService (no helper app needed on macOS 13+).
    func applyLoginItem() {
        let want = SettingsStore.shared.settings.startAtLogin
        let service = SMAppService.mainApp
        do {
            if want, service.status != .enabled { try service.register() }
            if !want, service.status == .enabled { try service.unregister() }
        } catch {
            NSLog("AgentDock: login item: \(error.localizedDescription)")
        }
    }

    // MARK: windows

    func showPicker(previewOnly: Bool = false) {
        picker?.orderOut(nil)
        let panel = PickerPanel(content: PickerView(
            model: model,
            onOpen: { [weak self] p in self?.picker?.orderOut(nil); if !previewOnly { self?.model.open(p) } },
            onNew: { [weak self] in self?.picker?.orderOut(nil); self?.openOnboarding(step: 1) },
            onManage: { [weak self] in self?.picker?.orderOut(nil); self?.openManager() },
            onClose: { [weak self] in self?.picker?.orderOut(nil) }))
        picker = panel
        panel.present()
    }

    func openOnboarding(step: Int) {
        onboarding?.close()
        let view = OnboardingView(model: model, startStep: step, onFinish: { [weak self] created in
            self?.onboarding?.close()
            self?.registerHotkeys()
            self?.applyLoginItem()
            if let created { self?.model.open(created) }
        }, onTryPicker: { [weak self] in self?.showPicker(previewOnly: true) })
        onboarding = makeWindow(title: "AgentDock", view: view, resizable: false)
    }

    func openManager() {
        if let manager, manager.isVisible { NSApp.activate(ignoringOtherApps: true); manager.makeKeyAndOrderFront(nil); return }
        let view = ManagerView(model: model, onNewClone: { [weak self] in self?.openOnboarding(step: 1) },
                               onSettingsChanged: { [weak self] in self?.registerHotkeys(); self?.applyLoginItem(); self?.setUpMenu() })
        manager = makeWindow(title: L("AgentDock · Clones", "AgentDock · Clones"), view: view, resizable: true)
    }

    private func makeWindow(title: String, view: some View, resizable: Bool) -> NSWindow {
        let host = NSHostingController(rootView: view)
        let window = NSWindow(contentViewController: host)
        window.title = title
        var mask: NSWindow.StyleMask = [.titled, .closable, .miniaturizable]
        if resizable { mask.insert(.resizable) }
        window.styleMask = mask
        window.isReleasedWhenClosed = false
        window.center()
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        return window
    }
}
