import AppKit
import Darwin
import Foundation
import AgentDockCore

@main
enum AgentDockLauncherMain {
    static let delegate = LauncherDelegate()

    static func main() {
        upgradeFromManagerIfNeeded()
        let info = Bundle.main.infoDictionary ?? [:]
        let recipeID = (info["AgentDockRecipeID"] ?? info["TwoCursorsRecipeID"]) as? String ?? ""   // TwoCursors*: clones built by Lots of Agents
        // Old-style wrappers for a cloning recipe convert themselves on first launch.
        if info[BundleCloner.realExecutableKey] is String
            || RecipeRegistry.recipe(id: recipeID)?.clonesAppBundle == true {
            do {
                try execClonedBundle()
            } catch {
                FileHandle.standardError.write(Data("AgentDock launcher: \(error.localizedDescription)\n".utf8))
                exit(1)
            }
        }
        let app = NSApplication.shared
        app.setActivationPolicy(.regular)
        applyWrapperIcon()
        IconComposer.removeCustomIconOverride(from: Bundle.main.bundleURL)
        WrapperAppBuilder.refreshLaunchServices(for: Bundle.main.bundleURL)
        app.delegate = delegate
        app.activate(ignoringOtherApps: true)
        app.run()
    }

    /// A wrapper carries a copy of the launcher from whichever AgentDock built it. When the
    /// installed AgentDock has a newer launcher, rebuild this wrapper with it and re-exec, so
    /// fixes reach clones the next time they open (not only when AgentDock itself restarts).
    static func upgradeFromManagerIfNeeded() {
        guard let manager = NSWorkspace.shared.urlForApplication(withBundleIdentifier: AgentDockPaths.appBundleIdentifier) else {
            return
        }
        let managerLauncher = manager.appendingPathComponent("Contents/MacOS/AgentDockLauncher")
        guard FileManager.default.isExecutableFile(atPath: managerLauncher.path),
              Bundle.main.infoDictionary?[WrapperAppBuilder.launcherStampKey] as? String
                != WrapperAppBuilder.launcherStamp(managerLauncher),
              let (profile, store, _) = try? loadProfile(),
              let rebuilt = try? WrapperAppBuilder().install(profile: profile, store: store, launcherBinary: managerLauncher) else {
            return
        }
        let info = NSDictionary(contentsOf: rebuilt.appendingPathComponent("Contents/Info.plist"))
        guard info?[WrapperAppBuilder.launcherStampKey] as? String == WrapperAppBuilder.launcherStamp(managerLauncher) else {
            return // rebuild was skipped (e.g. clone already running); carry on with this copy
        }
        let launcher = rebuilt.appendingPathComponent("Contents/MacOS/AgentDockLauncher").path
        var argv = ([launcher] + CommandLine.arguments.dropFirst()).map { strdup($0) } + [nil]
        execv(launcher, &argv)
    }

    static func applyWrapperIcon() {
        let candidates = [
            Bundle.main.url(forResource: "AppIcon", withExtension: "icns"),
            Bundle.main.bundleURL.appendingPathComponent("Contents/Resources/AppIcon.icns"),
        ]
        for url in candidates {
            guard let url, FileManager.default.fileExists(atPath: url.path),
                  let image = NSImage(contentsOf: url) else { continue }
            NSApplication.shared.applicationIconImage = image
            return
        }
    }

    static func launchProfile() throws -> Int32 {
        let (profile, store, recipe) = try loadProfile()

        let detector = InstalledAppDetector()
        let status = recipe.detect(using: detector)
        guard let executable = status.executableURL, status.isInstalled else {
            throw AgentDockError.appNotInstalled(recipe.displayName)
        }

        try store.prepareDirectories(for: profile)
        try CloneLaunchEnvironment.seedIfNeeded(recipe: recipe, profile: profile, store: store)

        let env = try CloneLaunchEnvironment.make(profile: profile, store: store, recipe: recipe)
        let extra = recipe.launchArguments(
            userData: try CloneLaunchEnvironment.userDataArgumentURL(profile: profile, store: store, recipe: recipe),
            extensions: store.extensionsURL(for: profile)
        ) + Array(CommandLine.arguments.dropFirst())

        return spawnAndWait(executable: executable.path, arguments: extra, environment: env)
    }

    /// Cloned bundle (see `BundleCloner`): rebuild from the official app if it has updated, then
    /// execve the bundle's own copy of the real binary. Same PID and same bundle path, so Launch
    /// Services keeps showing the clone's name and icon — there is no second "ChatGPT" process.
    static func execClonedBundle() throws -> Never {
        let (profile, store, recipe) = try loadProfile()
        var bundle = Bundle.main.bundleURL

        let status = recipe.detect(using: InstalledAppDetector())
        if status.isInstalled, let source = status.appURL,
           !BundleCloner.isCurrent(wrapper: bundle, source: source),
           let launcher = Bundle.main.executableURL {
            do {
                bundle = try WrapperAppBuilder().install(profile: profile, store: store, launcherBinary: launcher)
            } catch {
                // Keep running the copy we have rather than refusing to open.
                FileHandle.standardError.write(Data("AgentDock: clone refresh failed: \(error.localizedDescription)\n".utf8))
            }
        }

        guard let info = NSDictionary(contentsOf: bundle.appendingPathComponent("Contents/Info.plist")),
              let real = info[BundleCloner.realExecutableKey] as? String else {
            throw AgentDockError.launchFailed("Clone bundle is missing its real executable.")
        }
        let executable = bundle.appendingPathComponent("Contents/MacOS").appendingPathComponent(real).path

        try store.prepareDirectories(for: profile)
        try CloneLaunchEnvironment.seedIfNeeded(recipe: recipe, profile: profile, store: store)
        let env = try CloneLaunchEnvironment.make(profile: profile, store: store, recipe: recipe)
        // The re-signed clone is a different code identity, so the shared "Safe Storage" keychain
        // item would trigger a keychain prompt on every launch and after every rebuild.
        let arguments = recipe.launchArguments(
            userData: try CloneLaunchEnvironment.userDataArgumentURL(profile: profile, store: store, recipe: recipe),
            extensions: store.extensionsURL(for: profile)
        ) + ["--use-mock-keychain"] + Array(CommandLine.arguments.dropFirst())

        // Browser sign-in hands back through claude:// / codex://. Make this clone the handler while
        // it is the one being opened, so the login lands here instead of in the official app.
        // (Claude re-claims the scheme itself on launch, so the last-opened copy wins either way.)
        if let bundleID = info["CFBundleIdentifier"] as? String {
            for scheme in recipe.urlSchemes {
                LSSetDefaultHandlerForURLScheme(scheme as CFString, bundleID as CFString)
            }
        }

        var argv = ([executable] + arguments).map { strdup($0) } + [nil]
        var envp = env.map { strdup("\($0.key)=\($0.value)") } + [nil]
        execve(executable, &argv, &envp)
        throw AgentDockError.launchFailed("execve failed: \(String(cString: strerror(errno)))")
    }

    static func loadProfile() throws -> (Profile, ProfileStore, any AppRecipe) {
        let info = Bundle.main.infoDictionary ?? [:]
        guard let profileIDString = (info["AgentDockProfileID"] ?? info["TwoCursorsProfileID"]) as? String,
              let profileID = UUID(uuidString: profileIDString) else {
            throw AgentDockError.launchFailed("Wrapper is missing AgentDockProfileID.")
        }
        let catalogPath = (info["AgentDockCatalog"] as? String).flatMap { FileManager.default.fileExists(atPath: $0) ? $0 : nil }
            ?? AgentDockPaths.profilesJSON().path
        let store = try ProfileStore(root: URL(fileURLWithPath: catalogPath).deletingLastPathComponent())
        guard let profile = store.profile(id: profileID) else {
            throw AgentDockError.profileNotFound(profileID)
        }
        guard let recipe = RecipeRegistry.recipe(id: profile.recipeID) else {
            throw AgentDockError.launchFailed("Unknown recipe \(profile.recipeID).")
        }
        return (profile, store, recipe)
    }

    /// Launch the official app binary as a child process and wait for it to complete.
    ///
    /// Unlike `execve`, this approach preserves the wrapper's Launch Services identity.
    /// The wrapper stays alive (maintaining its CFBundleIdentifier, icon, and name in Cmd-Tab),
    /// while the child process runs the actual Grok Bot / Cursor / Claude / ChatGPT binary.
    ///
    /// We do NOT copy the full .app bundle (which would break helpers, file pickers, updates,
    /// and code signing). We launch the one official binary with custom args/env.
    static func spawnAndWait(executable: String, arguments: [String], environment: [String: String]) -> Int32 {
        var pid: pid_t = 0
        var argv = ([executable] + arguments).map { strdup($0) } + [nil]
        var envp = environment.map { strdup("\($0.key)=\($0.value)") } + [nil]

        let status = posix_spawn(&pid, executable, nil, nil, &argv, &envp)

        argv.forEach { free($0) }
        envp.forEach { free($0) }

        guard status == 0 else {
            FileHandle.standardError.write(Data("posix_spawn failed: \(String(cString: strerror(status)))\n".utf8))
            return 127
        }

        var childStatus: Int32 = 0
        waitpid(pid, &childStatus, 0)
        return exitCode(fromWaitStatus: childStatus)
    }

    /// Darwin `sys/wait.h` macros (`WIFEXITED`, …) are not imported into Swift.
    private static func exitCode(fromWaitStatus status: Int32) -> Int32 {
        let wstatus = status & 0o177
        if wstatus == 0 {
            return (status >> 8) & 0xff
        }
        if wstatus != 0o177 {
            return 128 + wstatus
        }
        return 1
    }
}

final class LauncherDelegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let code = try AgentDockLauncherMain.launchProfile()
                DispatchQueue.main.async { exit(code) }
            } catch {
                FileHandle.standardError.write(Data("AgentDock launcher: \(error.localizedDescription)\n".utf8))
                DispatchQueue.main.async { exit(1) }
            }
        }
    }
}
