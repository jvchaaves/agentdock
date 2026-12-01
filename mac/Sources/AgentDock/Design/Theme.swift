import AppKit
import SwiftUI
import AgentDockCore

// MARK: - Language

/// Settings shared by every window (language, shortcut, start at login).
final class SettingsStore: ObservableObject {
    static let shared = SettingsStore()
    /// Off while rendering snapshots, so they never touch the user's settings file.
    static var persists = true
    @Published var settings: AgentDockSettings { didSet { if Self.persists { settings.save() } } }
    private init() { settings = AgentDockSettings.load() }
}

/// English / Português (BR) text, following the setting or the system language.
func L(_ en: String, _ pt: String) -> String {
    SettingsStore.shared.settings.isPortuguese ? pt : en
}

// MARK: - Colors (same tokens as the Windows version, light and dark)

enum Theme {
    private static func dynamic(_ light: String, _ dark: String) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            let isDark = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            return NSColor(hex: isDark ? dark : light) ?? .black
        })
    }

    static let win = dynamic("#ffffff", "#17171a")
    static let paper = dynamic("#fafafa", "#1b1b1e")
    static let line = dynamic("#ececec", "#2c2c31")
    static let ink = dynamic("#1d1d1f", "#ececee")
    static let muted = dynamic("#6e6e73", "#9b9ba1")
    static let soft = dynamic("#f5f5f7", "#232327")
    static let card = dynamic("#ffffff", "#1f1f23")
    static let accent = dynamic("#3a6ff0", "#6f9bff")
    static let onAccent = dynamic("#ffffff", "#0b1020")
    static let trail = dynamic("#d6d6da", "#3a3a40")
    static let pen = dynamic("#c9c9ce", "#4a4a52")
    static let ok = dynamic("#1f9d55", "#3fbf7f")
    static let warn = dynamic("#b7791f", "#e0a84a")
    static let taskbar = dynamic("#ececf0", "#0b0b0d")

    static func tint(_ hex: String) -> Color { Color(nsColor: NSColor(hex: hex) ?? .systemBlue) }
}

// MARK: - Images

/// Mascot art and app logos shipped with AgentDock.
enum Assets {
    /// SwiftPM's generated accessor doesn't look inside a hand-assembled .app, so search the usual places.
    static let bundle: Bundle = {
        let name = "AgentDock_AgentDock.bundle"
        let candidates = [
            Bundle.main.resourceURL?.appendingPathComponent(name),
            Bundle.main.bundleURL.appendingPathComponent(name),
            Bundle.main.bundleURL.appendingPathComponent("Contents/Resources/\(name)"),
        ]
        for case let url? in candidates {
            if let b = Bundle(url: url) { return b }
        }
        return Bundle.module
    }()

    static func image(_ name: String, _ folder: String) -> NSImage? {
        guard let url = bundle.url(forResource: name, withExtension: "png", subdirectory: folder)
                ?? bundle.url(forResource: name, withExtension: "png") else { return nil }
        return NSImage(contentsOf: url)
    }

    static func mascot(_ name: String) -> NSImage? { image(name, "mascot") }
    static func logo(_ name: String) -> NSImage? { image(name, "logos") }

    /// Menu bar glyph: one-color template, so macOS tints it like every other menu bar icon
    /// (black or white with the menu bar, no background).
    static func menuBarIcon() -> NSImage? {
        let icon = NSImage(size: NSSize(width: 18, height: 18))
        for suffix in ["", "@2x", "@3x"] {
            guard let url = bundle.url(forResource: "MenuBarIconTemplate\(suffix)", withExtension: "png", subdirectory: "menubar"),
                  let rep = NSImageRep(contentsOf: url) else { continue }
            rep.size = icon.size
            icon.addRepresentation(rep)
        }
        guard !icon.representations.isEmpty else { return nil }
        icon.isTemplate = true
        return icon
    }

    /// The agent face whose color is closest to the clone's (purple, blue or green), like Windows.
    static func faceName(for hex: String) -> String {
        guard let c = NSColor(hex: hex)?.usingColorSpace(.deviceRGB) else { return "face-blue" }
        let hue = c.hueComponent * 360
        if c.saturationComponent < 0.15 { return "face-blue" }
        if hue >= 70 && hue < 170 { return "face-green" }
        if hue >= 250 && hue < 340 { return "face-purple" }
        return "face-blue"
    }

    static func face(for hex: String) -> NSImage? { mascot(faceName(for: hex)) }

    /// Small PNG of the agent face, stored in the clone's icon spec for the "Agent" look.
    static func facePNG(for hex: String) -> Data? {
        guard let image = face(for: hex) else { return nil }
        return pngData(image, pixels: 256)
    }

    static func pngData(_ image: NSImage, pixels: Int) -> Data? {
        guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8,
                                         samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
                                         bytesPerRow: 0, bitsPerPixel: 0) else { return nil }
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        NSGraphicsContext.current?.imageInterpolation = .high
        // keep the picture's aspect ratio inside the square
        let s = image.size, side = CGFloat(pixels)
        let scale = min(side / max(s.width, 1), side / max(s.height, 1))
        let w = s.width * scale, h = s.height * scale
        image.draw(in: NSRect(x: (side - w) / 2, y: (side - h) / 2, width: w, height: h))
        NSGraphicsContext.restoreGraphicsState()
        return rep.representation(using: .png, properties: [:])
    }
}

extension Image {
    init(ns: NSImage?) {
        if let ns { self.init(nsImage: ns) } else { self.init(systemName: "app.dashed") }
    }
}

// MARK: - Controls

/// Primary action: flat accent fill, rounded, slight press-in.
struct PrimaryButton: ButtonStyle {
    var fullWidth = false
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 14, weight: .medium))
            .foregroundStyle(Theme.onAccent)
            .padding(.horizontal, 18).padding(.vertical, 10)
            .frame(maxWidth: fullWidth ? .infinity : nil)
            .background(Theme.accent.opacity(configuration.isPressed ? 0.85 : 1), in: RoundedRectangle(cornerRadius: 11, style: .continuous))
            .scaleEffect(configuration.isPressed ? 0.97 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.6), value: configuration.isPressed)
            .contentShape(Rectangle())
    }
}

/// Secondary action: quiet gray fill, no outline.
struct SecondaryButton: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 14, weight: .medium))
            .foregroundStyle(Theme.ink)
            .padding(.horizontal, 16).padding(.vertical, 10)
            .background(configuration.isPressed ? Theme.line : Theme.soft, in: RoundedRectangle(cornerRadius: 11, style: .continuous))
            .contentShape(Rectangle())
    }
}

/// Text-only action (e.g. "Change", "Not now").
struct QuietButton: ButtonStyle {
    var color: Color = Theme.accent
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(color.opacity(configuration.isPressed ? 0.6 : 1))
            .contentShape(Rectangle())
    }
}

/// Key caps for a shortcut ("⌃", "⇧", "Space").
struct KeyCaps: View {
    let parts: [String]
    var size: CGFloat = 12
    var body: some View {
        HStack(spacing: 4) {
            ForEach(Array(parts.enumerated()), id: \.offset) { _, p in
                Text(p)
                    .font(.system(size: size, weight: .semibold, design: .monospaced))
                    .foregroundStyle(Theme.ink)
                    .padding(.horizontal, 7).padding(.vertical, 2)
                    .background(Theme.card, in: RoundedRectangle(cornerRadius: 6))
                    .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Theme.line))
                    .overlay(alignment: .bottom) { Rectangle().fill(Theme.line).frame(height: 1.5).padding(.horizontal, 3) }
            }
        }
    }
}

/// Section label ("NAME", "COLOR"...).
struct FieldLabel: View {
    let text: String
    var body: some View {
        Text(text).font(.system(size: 12, weight: .semibold)).foregroundStyle(Theme.muted)
            .padding(.top, 12).padding(.bottom, 4)
    }
}

/// On/off row with a title and an optional subtitle.
struct ToggleRow: View {
    let title: String
    var subtitle: String? = nil
    @Binding var isOn: Bool
    var body: some View {
        Toggle(isOn: $isOn) {
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(.system(size: 13.5, weight: .semibold)).foregroundStyle(Theme.ink)
                if let subtitle { Text(subtitle).font(.system(size: 12)).foregroundStyle(Theme.muted) }
            }
        }
        .toggleStyle(.switch)
        .controlSize(.small)
    }
}

/// White card with a hairline border.
struct Card<Content: View>: View {
    @ViewBuilder var content: Content
    var body: some View {
        VStack(alignment: .leading, spacing: 0) { content }
            .padding(EdgeInsets(top: 16, leading: 20, bottom: 18, trailing: 20))
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(Theme.line))
    }
}

/// Faint dot grid used behind the agent art.
struct PaperDots: View {
    var body: some View {
        Canvas { ctx, size in
            let step: CGFloat = 18
            var y: CGFloat = 9
            while y < size.height {
                var x: CGFloat = 9
                while x < size.width {
                    ctx.fill(Path(ellipseIn: CGRect(x: x - 1.1, y: y - 1.1, width: 2.2, height: 2.2)), with: .color(Theme.line))
                    x += step
                }
                y += step
            }
        }
        .background(Theme.paper)
    }
}

/// Little speech bubble the agent "says" things in.
struct SpeechBubble: View {
    let text: String
    var body: some View {
        Text(text)
            .font(.system(size: 15, weight: .medium))
            .foregroundStyle(Theme.ink)
            .padding(.horizontal, 14).padding(.vertical, 8)
            .background(Theme.soft, in: UnevenRoundedRectangle(topLeadingRadius: 16, bottomLeadingRadius: 4, bottomTrailingRadius: 16, topTrailingRadius: 16))
            .id(text)
            .transition(.asymmetric(insertion: .scale(scale: 0.9).combined(with: .opacity), removal: .opacity))
    }
}
