import Foundation

/// App settings (same fields as the Windows version's settings.json).
public struct AgentDockSettings: Codable, Equatable, Sendable {
    /// Global shortcut that opens the picker, e.g. "ctrl+shift+space".
    public var hotkey: String = "ctrl+shift+space"
    /// Open AgentDock (in the menu bar) when you log in.
    public var startAtLogin: Bool = true
    /// "" follows the system language; "en" or "pt" force one.
    public var language: String = ""
    /// The onboarding was completed once.
    public var onboarded: Bool = false

    public init() {}

    enum CodingKeys: String, CodingKey { case hotkey, startAtLogin, language, onboarded }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        hotkey = try c.decodeIfPresent(String.self, forKey: .hotkey) ?? "ctrl+shift+space"
        startAtLogin = try c.decodeIfPresent(Bool.self, forKey: .startAtLogin) ?? true
        language = try c.decodeIfPresent(String.self, forKey: .language) ?? ""
        onboarded = try c.decodeIfPresent(Bool.self, forKey: .onboarded) ?? false
    }

    public static func url(fileManager: FileManager = .default) -> URL {
        AgentDockPaths.applicationSupport(fileManager: fileManager).appendingPathComponent("settings.json")
    }

    public static func load(from url: URL = AgentDockSettings.url()) -> AgentDockSettings {
        guard let data = try? Data(contentsOf: url),
              let s = try? JSONDecoder().decode(AgentDockSettings.self, from: data) else { return AgentDockSettings() }
        return s
    }

    public func save(to url: URL = AgentDockSettings.url()) {
        try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try? encoder.encode(self).write(to: url, options: .atomic)
    }

    /// True when the UI should be in Portuguese.
    public var isPortuguese: Bool {
        if language == "pt" { return true }
        if language == "en" { return false }
        return Locale.preferredLanguages.first?.hasPrefix("pt") ?? false
    }
}

/// How often and how recently each clone was opened; orders the picker (most used first).
public enum CloneUsage {
    public struct Entry: Codable, Equatable, Sendable {
        public var count: Int
        public var last: Date
    }

    public static func url(fileManager: FileManager = .default) -> URL {
        AgentDockPaths.applicationSupport(fileManager: fileManager).appendingPathComponent("usage.json")
    }

    public static func load(from url: URL = CloneUsage.url()) -> [UUID: Entry] {
        guard let data = try? Data(contentsOf: url) else { return [:] }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return (try? decoder.decode([UUID: Entry].self, from: data)) ?? [:]
    }

    public static func record(_ id: UUID, at url: URL = CloneUsage.url(), now: Date = Date()) {
        var all = load(from: url)
        var entry = all[id] ?? Entry(count: 0, last: now)
        entry.count += 1
        entry.last = now
        all[id] = entry
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? encoder.encode(all).write(to: url, options: .atomic)
    }

    /// Profiles sorted for the picker: most opened first, then most recent, then by name.
    public static func sorted(_ profiles: [Profile], usage: [UUID: Entry]) -> [Profile] {
        profiles.sorted { a, b in
            let ua = usage[a.id], ub = usage[b.id]
            if (ua?.count ?? 0) != (ub?.count ?? 0) { return (ua?.count ?? 0) > (ub?.count ?? 0) }
            if (ua?.last ?? .distantPast) != (ub?.last ?? .distantPast) { return (ua?.last ?? .distantPast) > (ub?.last ?? .distantPast) }
            return a.wrapperDisplayName.localizedCaseInsensitiveCompare(b.wrapperDisplayName) == .orderedAscending
        }
    }
}
