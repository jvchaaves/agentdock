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
        applyPendingRebuilds()
    }

    /// Clones edited while open. Their app is rebuilt (renamed, new icon) as soon as they quit.
    @Published private(set) var pendingRebuild: Set<UUID> = []
    /// Clones being quit and reopened by "Apply now".
    @Published private(set) var restarting: Set<UUID> = []

    /// Saved by you while the clone was open (not just a launcher refresh waiting for it to quit).
    @Published private(set) var editedWhileOpen: Set<UUID> = []

    func hasPendingChanges(_ p: Profile) -> Bool { editedWhileOpen.contains(p.id) && pendingRebuild.contains(p.id) }

    /// "Apply now": quit the open clone the normal way (it may ask to save), rebuild its app with
    /// the saved changes, and open it again. Only the Dock icon and the name need this.
    func applyNow(_ p: Profile) {
        guard let app = runningApp(p), !restarting.contains(p.id) else { return }
        restarting.insert(p.id)
        app.terminate()
        Task { @MainActor in
            defer { restarting.remove(p.id) }
            for _ in 0..<100 where !app.isTerminated {   // up to 20 s, e.g. for a "save?" prompt
                try? await Task.sleep(nanoseconds: 200_000_000)
            }
            guard app.isTerminated else {
                errorMessage = L("\(p.wrapperDisplayName) didn't quit. Quit it yourself and the change applies.",
                                 "\(p.wrapperDisplayName) não fechou. Feche o app e a mudança entra sozinha.")
                return
            }
            guard let current = profiles.first(where: { $0.id == p.id }) else { return }
            pendingRebuild.remove(p.id)
            editedWhileOpen.remove(p.id)
            open(current)   // closed now, so open() rebuilds the app before launching it
        }
    }

    /// The running copy of a clone, if any (matched by bundle ID, so it survives a rename).
    private func runningApp(_ p: Profile) -> NSRunningApplication? {
        NSRunningApplication.runningApplications(withBundleIdentifier: p.wrapperBundleIdentifier)
            .first { $0.processIdentifier != getpid() && !$0.isTerminated }
    }

    private func applyPendingRebuilds() {
        for id in pendingRebuild {
            guard let p = profiles.first(where: { $0.id == id }), runningApp(p) == nil else { continue }
            pendingRebuild.remove(id)
            editedWhileOpen.remove(id)
            do { try installSupport(for: p) } catch {
                NSLog("AgentDock: rebuilding \(p.wrapperFileName) failed: \(error.localizedDescription)")
            }
        }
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
            try store.update(profile)
            if runningApp(profile) != nil { editedWhileOpen.insert(profile.id) }
            // A rename builds the app under the new name and removes the old one (see
            // installSupport); while the clone is open both wait until it quits.
            try installSupport(for: profile)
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
        // Already open (maybe under its old name, with a rename pending): bring that copy forward.
        if let running = runningApp(profile), let url = running.bundleURL,
           FileManager.default.fileExists(atPath: url.path) {
            let config = NSWorkspace.OpenConfiguration()
            config.activates = true
            NSWorkspace.shared.openApplication(at: url, configuration: config) { _, error in
                if let error { NSLog("AgentDock: focusing \(profile.wrapperFileName) failed: \(error.localizedDescription)") }
            }
            CloneUsage.record(profile.id)
            return
        }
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
        // Never rebuild, rename or remove the app of a running clone: the process would keep
        // running from a deleted path and a second copy could start beside it.
        if let running = runningApp(profile) {
            pendingRebuild.insert(profile.id)
            replaceIconInPlace(profile, bundle: running.bundleURL)
            return
        }
        guard let binary = WrapperAppBuilder.locateLauncherBinary() else { return }
        let image = icon(for: profile, size: 1024)
        _ = try wrappers.install(profile: profile, store: store, launcherBinary: binary, iconImage: image)
        removeOutdatedApps(of: profile)
        syncDesktopLink(profile)
    }

    /// While the clone is open, only its icon file is swapped inside the app it runs from (nothing
    /// is moved or rebuilt), so the Desktop, Finder and Spotlight show the new look right away.
    /// The Dock icon of a running app belongs to that process; it changes when the clone reopens.
    private func replaceIconInPlace(_ profile: Profile, bundle: URL?) {
        guard let bundle, FileManager.default.fileExists(atPath: bundle.path) else { return }
        let base = IconComposer.baseIcon(for: profile.recipeID)
        do {
            try IconComposer.writeICNS(spec: profile.icon, to: bundle.appendingPathComponent("Contents/Resources/AppIcon.icns"), base: base)
            try IconComposer.writeICNS(spec: profile.icon, to: store.iconURL(for: profile), base: base)
        } catch {
            NSLog("AgentDock: updating the icon of \(bundle.lastPathComponent) failed: \(error.localizedDescription)")
            return
        }
        try? FileManager.default.setAttributes([.modificationDate: Date()], ofItemAtPath: bundle.path)
        WrapperAppBuilder.refreshLaunchServices(for: bundle)
        NSWorkspace.shared.noteFileSystemChanged(bundle.path)
        replaceDesktopLink(to: bundle)
    }

    /// Finder keeps a link's old icon until the link itself is new.
    private func replaceDesktopLink(to app: URL) {
        let fm = FileManager.default
        let link = fm.homeDirectoryForCurrentUser.appendingPathComponent("Desktop").appendingPathComponent(app.lastPathComponent)
        guard let target = try? fm.destinationOfSymbolicLink(atPath: link.path),
              URL(fileURLWithPath: target).standardizedFileURL.path == app.standardizedFileURL.path else { return }
        try? fm.removeItem(at: link)
        try? fm.createSymbolicLink(at: link, withDestinationURL: app)
        NSWorkspace.shared.noteFileSystemChanged(link.deletingLastPathComponent().path)
    }

    /// After a rename: the clone's app (and Desktop link) under its previous name.
    private func removeOutdatedApps(of profile: Profile) {
        let fm = FileManager.default
        let current = wrappers.wrapperURL(for: profile).standardizedFileURL
        let dir = AgentDockPaths.wrappersDirectory(fileManager: fm)
        guard let apps = try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) else { return }
        for app in apps where app.pathExtension == "app" && app.standardizedFileURL.path != current.path {
            let info = NSDictionary(contentsOf: app.appendingPathComponent("Contents/Info.plist"))
            let owner = (info?["AgentDockProfileID"] ?? info?["TwoCursorsProfileID"]) as? String
            guard owner == profile.id.uuidString else { continue }
            try? fm.removeItem(at: app)
            let link = fm.homeDirectoryForCurrentUser.appendingPathComponent("Desktop").appendingPathComponent(app.lastPathComponent)
            if let target = try? fm.destinationOfSymbolicLink(atPath: link.path),
               URL(fileURLWithPath: target).standardizedFileURL.path == app.standardizedFileURL.path {
                try? fm.removeItem(at: link)
            }
        }
    }

    private func desktopLinkURL(_ p: Profile) -> URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Desktop").appendingPathComponent(p.wrapperFileName)
    }

    /// "Desktop shortcut": a link to the clone's app on the Desktop (pinning to the Dock stays up to you).
    private func syncDesktopLink(_ p: Profile) {
        let link = desktopLinkURL(p)
        let fm = FileManager.default
        if p.desktopShortcut == true {
            // Finder keeps showing a link's old icon until the link itself is new, so after a
            // rebuild (new color or look) replace our link. A real file there is left alone.
            if (try? fm.destinationOfSymbolicLink(atPath: link.path)) != nil {
                try? fm.removeItem(at: link)
            } else if fm.fileExists(atPath: link.path) {
                return
            }
            try? fm.createSymbolicLink(at: link, withDestinationURL: wrappers.wrapperURL(for: p))
            NSWorkspace.shared.noteFileSystemChanged(link.deletingLastPathComponent().path)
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
        // Also catches a rename saved while the clone was open and AgentDock quit before it did.
        for profile in profiles where wrappers.needsRefresh(profile: profile, launcherBinary: binary)
            || !FileManager.default.fileExists(atPath: wrappers.wrapperURL(for: profile).path) {
            do { try installSupport(for: profile) } catch {
                NSLog("AgentDock: refreshing \(profile.wrapperFileName) failed: \(error.localizedDescription)")
            }
        }
    }

    /// Picker order: most opened first.
    var pickerOrder: [Profile] { CloneUsage.sorted(profiles, usage: CloneUsage.load()) }
}
