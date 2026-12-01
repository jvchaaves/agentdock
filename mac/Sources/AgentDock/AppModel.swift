import AppKit
import Combine
import SwiftUI
import AgentDockCore

/// Clones, installed apps and what's running. Shared by the picker, the onboarding and the manager.
@MainActor
final class AppModel: ObservableObject {
    @Published private(set) var statuses: [String: AppStatus] = [:]
    @Published private(set) var profiles: [Profile] = []
    @Published private(set) var liveIDs: Set<UUID> = []
    @Published var errorMessage: String?
    /// Bumped whenever clones change, so the app can re-register per-clone shortcuts.
    @Published private(set) var revision = 0

    let store: ProfileStore
    let launcher = ProfileLauncher()
    let wrappers = WrapperAppBuilder()
    let shims = CLIShimInstaller()
    let detector = InstalledAppDetector()
    private var timer: Timer?

    /// `live: false` is used for screenshots: no timers, no wrapper rebuilds, no real store.
    init(store: ProfileStore? = nil, live: Bool = true) {
        if let store {
            self.store = store
        } else {
            do { self.store = try ProfileStore() } catch {
                self.store = try! ProfileStore(root: FileManager.default.temporaryDirectory.appendingPathComponent("AgentDock-fallback"))
                errorMessage = error.localizedDescription
            }
        }
        profiles = self.store.profiles
        refreshStatuses()
        guard live else { return }
        refreshLive()
        DispatchQueue.main.async { [weak self] in self?.refreshStaleWrappers() }
        timer = Timer.scheduledTimer(withTimeInterval: 3, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.refresh() }
        }
    }

    // MARK: apps

    func status(for recipeID: String) -> AppStatus {
        statuses[recipeID] ?? AppStatus(recipeID: recipeID, displayName: RecipeRegistry.recipe(id: recipeID)?.displayName ?? recipeID)
    }

    var installedRecipes: [any AppRecipe] { RecipeRegistry.all.filter { status(for: $0.id).isInstalled } }

    func refreshStatuses() {
        var s: [String: AppStatus] = [:]
        for r in RecipeRegistry.all { s[r.id] = r.detect(using: detector) }
        statuses = s
    }

    func refresh() {
        refreshStatuses()
        profiles = store.profiles
        refreshLive()
    }

    func refreshLive() {
        liveIDs = RunningCloneDetector.runningProfileIDs(profiles: profiles, store: store)
    }

    func isOpen(_ p: Profile) -> Bool { liveIDs.contains(p.id) }

    // MARK: icons

    /// The clone's icon as it will look in the Dock (same drawing as the clone's .icns).
    static func icon(_ spec: IconSpec, recipeID: String, size: CGFloat = 256) -> NSImage {
        IconComposer.image(from: spec, base: IconComposer.baseIcon(for: recipeID), size: size)
    }

    func icon(for p: Profile, size: CGFloat = 256) -> NSImage { Self.icon(p.icon, recipeID: p.recipeID, size: size) }

    static func appIcon(_ recipeID: String) -> NSImage? {
        IconComposer.baseIcon(for: recipeID) ?? Assets.logo(recipeID)
    }

    // MARK: clones

    @discardableResult
    func create(recipeID: String, name: String, icon: IconSpec, desktop: Bool, hotkey: String?) -> Profile? {
        do {
            var p = try store.create(name: name, recipeID: recipeID, icon: icon,
                                     isolation: IsolationMode.recommended(for: recipeID))
            p.desktopShortcut = desktop
            p.hotkey = hotkey
            try store.update(p)
            if let recipe = RecipeRegistry.recipe(id: p.recipeID) {
                try CloneLaunchEnvironment.seedIfNeeded(recipe: recipe, profile: p, store: store)
            }
            try installSupport(for: p)
            changed()
            return p
        } catch {
            errorMessage = error.localizedDescription
            return nil
        }
    }

    func save(_ profile: Profile) {
        do {
            let previous = store.profile(id: profile.id)
            try store.update(profile)
            try installSupport(for: profile)
            if let previous, previous.wrapperFileName != profile.wrapperFileName {
                try wrappers.remove(profile: previous)
                removeDesktopLink(previous)
            }
            changed()
        } catch {
            errorMessage = error.localizedDescription
        }
    }

    func delete(_ profile: Profile, keepData: Bool) {
        do {
            launcher.quit(profile: profile, store: store)
            try wrappers.remove(profile: profile)
            try shims.remove(profile: profile)
            removeDesktopLink(profile)
            try store.delete(profile.id, removeData: !keepData)
            changed()
        } catch {
            errorMessage = error.localizedDescription
        }
    }

    func open(_ profile: Profile) {
        guard let recipe = RecipeRegistry.recipe(id: profile.recipeID) else { return }
        do {
            try installSupport(for: profile)
            try launcher.launch(profile, store: store, recipe: recipe, status: status(for: profile.recipeID))
            CloneUsage.record(profile.id)
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { self.refreshLive() }
        } catch {
            errorMessage = error.localizedDescription
        }
    }

    func revealData(_ profile: Profile) {
        NSWorkspace.shared.activateFileViewerSelecting([store.profileRoot(for: profile)])
    }

    func revealApp(_ profile: Profile) {
        NSWorkspace.shared.activateFileViewerSelecting([wrappers.wrapperURL(for: profile)])
    }

    private func changed() {
        profiles = store.profiles
        revision += 1
        refreshLive()
    }

    // MARK: clone app bundles

    func installSupport(for profile: Profile) throws {
        guard let binary = WrapperAppBuilder.locateLauncherBinary() else { return }
        let image = icon(for: profile, size: 1024)
        _ = try wrappers.install(profile: profile, store: store, launcherBinary: binary, iconImage: image)
        syncDesktopLink(profile)
    }

    private func desktopLinkURL(_ p: Profile) -> URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Desktop").appendingPathComponent(p.wrapperFileName)
    }

    /// "Desktop shortcut": a link to the clone's app on the Desktop (pinning to the Dock stays up to you).
    private func syncDesktopLink(_ p: Profile) {
        let link = desktopLinkURL(p)
        let fm = FileManager.default
        if p.desktopShortcut == true {
            guard (try? fm.destinationOfSymbolicLink(atPath: link.path)) == nil, !fm.fileExists(atPath: link.path) else { return }
            try? fm.createSymbolicLink(at: link, withDestinationURL: wrappers.wrapperURL(for: p))
        } else {
            removeDesktopLink(p)
        }
    }

    private func removeDesktopLink(_ p: Profile) {
        let link = desktopLinkURL(p)
        if (try? FileManager.default.destinationOfSymbolicLink(atPath: link.path)) != nil {
            try? FileManager.default.removeItem(at: link)
        }
    }

    /// Rebuild clone apps made by an older version so they pick up launcher fixes.
    private func refreshStaleWrappers() {
        guard let binary = WrapperAppBuilder.locateLauncherBinary() else { return }
        for profile in profiles where wrappers.needsRefresh(profile: profile, launcherBinary: binary) {
            do { try installSupport(for: profile) } catch {
                NSLog("AgentDock: refreshing \(profile.wrapperFileName) failed: \(error.localizedDescription)")
            }
        }
    }

    /// Picker order: most opened first.
    var pickerOrder: [Profile] { CloneUsage.sorted(profiles, usage: CloneUsage.load()) }
}
