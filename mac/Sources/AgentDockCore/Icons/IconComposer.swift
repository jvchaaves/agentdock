import AppKit
import Foundation

public enum IconComposer {
    /// The clone icon, drawn like the Windows version: a rounded tile with a light wash and a ring in
    /// the clone's color, the base picture inside (app icon, agent face, initial or your image), a
    /// round badge with the first letter, and optionally black and white.
    /// `base` is the official app's icon; it's used for the `.app` look (and when nothing else is set).
    public static func image(from spec: IconSpec, base: NSImage? = nil, size: CGFloat = 1024) -> NSImage {
        let tint = NSColor(hex: spec.tintHex) ?? .systemBlue
        let letter = String(spec.badge.trimmingCharacters(in: .whitespacesAndNewlines).prefix(1)).uppercased()
        let inner: NSImage? = {
            switch spec.look {
            case .letter: return letterTile(letter.isEmpty ? "?" : letter, tint: tint, size: 512)
            case .agent, .image: return pngImage(spec.customImagePNG) ?? base
            case .app: return base ?? pngImage(spec.customImagePNG)
            }
        }()

        let canvas = NSImage(size: NSSize(width: size, height: size))
        canvas.lockFocus()
        NSGraphicsContext.current?.imageInterpolation = .high
        let ring = max(2, size * 0.06)
        let outer = NSRect(x: ring / 2, y: ring / 2, width: size - ring, height: size - ring)
        let path = NSBezierPath(roundedRect: outer, xRadius: size * 0.22, yRadius: size * 0.22)
        tint.withAlphaComponent(0.16).setFill()
        path.fill()
        if let inner {
            let pad = size * 0.14
            inner.draw(in: NSRect(x: pad, y: pad, width: size - 2 * pad, height: size - 2 * pad),
                       from: .zero, operation: .sourceOver, fraction: 1)
        }
        tint.setStroke()
        path.lineWidth = ring
        path.stroke()

        if spec.showsBadge, spec.look != .letter, !letter.isEmpty, size >= 24 {
            let d = size * 0.46
            let circle = NSRect(x: size - d - size * 0.02, y: size * 0.02, width: d, height: d)
            let disc = NSBezierPath(ovalIn: circle)
            tint.setFill()
            disc.fill()
            NSColor.white.setStroke()
            disc.lineWidth = max(1, size * 0.03)
            disc.stroke()
            drawCentered(letter, in: circle, fontSize: d * 0.5)
        }
        canvas.unlockFocus()
        return spec.mono ? grayscale(canvas) ?? canvas : canvas
    }

    /// Colored rounded tile with a letter (the "Initial" look).
    public static func letterTile(_ letter: String, tint: NSColor, size: CGFloat) -> NSImage {
        let image = NSImage(size: NSSize(width: size, height: size))
        image.lockFocus()
        tint.setFill()
        NSBezierPath(roundedRect: NSRect(x: 0, y: 0, width: size, height: size), xRadius: size * 0.24, yRadius: size * 0.24).fill()
        drawCentered(letter, in: NSRect(x: 0, y: -size * 0.02, width: size, height: size), fontSize: size * 0.5)
        image.unlockFocus()
        return image
    }

    private static func drawCentered(_ text: String, in rect: NSRect, fontSize: CGFloat) {
        let attributes: [NSAttributedString.Key: Any] = [
            .font: NSFont.systemFont(ofSize: fontSize, weight: .bold),
            .foregroundColor: NSColor.white,
        ]
        let s = NSAttributedString(string: text, attributes: attributes)
        let t = s.size()
        s.draw(at: NSPoint(x: rect.midX - t.width / 2, y: rect.midY - t.height / 2))
    }

    /// Luminance-only copy of an image (keeps transparency).
    public static func grayscale(_ image: NSImage) -> NSImage? {
        guard let cg = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return nil }
        let w = cg.width, h = cg.height
        guard let ctx = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4,
                                  space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
              let data = ctx.data else { return nil }
        ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))
        let px = data.bindMemory(to: UInt8.self, capacity: w * h * 4)
        for i in stride(from: 0, to: w * h * 4, by: 4) {
            let r: Double = Double(px[i]) * 0.30
            let g: Double = Double(px[i + 1]) * 0.59
            let b: Double = Double(px[i + 2]) * 0.11
            let y = UInt8(min(255.0, r + g + b))
            px[i] = y
            px[i + 1] = y
            px[i + 2] = y
        }
        guard let out = ctx.makeImage() else { return nil }
        return NSImage(cgImage: out, size: image.size)
    }

    public static func writeICNS(
        spec: IconSpec,
        to destination: URL,
        base: NSImage? = nil,
        fileManager: FileManager = .default
    ) throws {
        let image = image(from: spec, base: base)
        let temp = fileManager.temporaryDirectory.appendingPathComponent("twocursors-icon-\(UUID().uuidString)", isDirectory: true)
        let iconset = temp.appendingPathComponent("AppIcon.iconset", isDirectory: true)
        try fileManager.createDirectory(at: iconset, withIntermediateDirectories: true)
        defer { try? fileManager.removeItem(at: temp) }

        let sizes: [(Int, Int)] = [
            (16, 1), (16, 2),
            (32, 1), (32, 2),
            (128, 1), (128, 2),
            (256, 1), (256, 2),
            (512, 1), (512, 2),
        ]
        for (baseSize, scale) in sizes {
            let pixel = baseSize * scale
            let name = scale == 1 ? "icon_\(baseSize)x\(baseSize).png" : "icon_\(baseSize)x\(baseSize)@2x.png"
            guard let png = pngDataPreservingAlpha(image, pixels: pixel) else {
                throw AgentDockError.iconFailed("Could not encode PNG at \(pixel)px.")
            }
            try png.write(to: iconset.appendingPathComponent(name))
        }

        try fileManager.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
        process.arguments = ["-c", "icns", iconset.path, "-o", destination.path]
        let err = Pipe()
        process.standardError = err
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else {
            let message = String(data: err.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
            throw AgentDockError.iconFailed(message.isEmpty ? "iconutil failed" : message)
        }
    }

    public static func applyFinderIcon(image: NSImage, to fileURL: URL) -> Bool {
        NSWorkspace.shared.setIcon(image, forFile: fileURL.path, options: [])
    }

    /// `NSWorkspace.setIcon` writes an `Icon\r` resource-fork override. A stub
    /// override (a few hundred bytes) beats `AppIcon.icns` and shows a folder.
    public static func removeCustomIconOverride(from appURL: URL, fileManager: FileManager = .default) {
        let iconFile = appURL.appendingPathComponent("Icon\r")
        if fileManager.fileExists(atPath: iconFile.path) {
            try? fileManager.removeItem(at: iconFile)
        }
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/xattr")
        process.arguments = ["-d", "com.apple.FinderInfo", appURL.path]
        process.standardOutput = Pipe()
        process.standardError = Pipe()
        try? process.run()
        process.waitUntilExit()
    }

    public static func officialAppURL(for recipeID: String) -> URL {
        switch recipeID {
        case GrokRecipe().id:
            return URL(fileURLWithPath: "/Applications/Grok Bot.app")
        case CursorRecipe().id:
            return URL(fileURLWithPath: "/Applications/Cursor.app")
        case ClaudeRecipe().id:
            return URL(fileURLWithPath: "/Applications/Claude.app")
        case ChatGPTRecipe().id:
            return URL(fileURLWithPath: "/Applications/ChatGPT.app")
        default:
            return URL(fileURLWithPath: "/Applications/Grok Bot.app")
        }
    }

    public static func baseIcon(for recipeID: String) -> NSImage? {
        let app = officialAppURL(for: recipeID)
        guard FileManager.default.fileExists(atPath: app.path) else { return nil }
        if let raster = rasterizedAppIcon(from: app) {
            return raster
        }
        return NSWorkspace.shared.icon(forFile: app.path)
    }

    /// Load the official icon from the bundle itself. `NSWorkspace.icon(forFile:)`
    /// on a modern `ic13` app (Grok Bot) returns a generic folder tile.
    public static func rasterizedAppIcon(from appURL: URL, fileManager: FileManager = .default) -> NSImage? {
        let resources = appURL.appendingPathComponent("Contents/Resources")
        let plist = NSDictionary(contentsOf: appURL.appendingPathComponent("Contents/Info.plist")) as? [String: Any]
        var candidates: [URL] = []

        let preferredPNG = ["icon-chatgpt.png", "icon.png", "app.png", "Icon.png"]
        for name in preferredPNG {
            candidates.append(resources.appendingPathComponent(name))
        }
        if let listed = plist?["CFBundleIconFile"] as? String {
            let file = listed.hasSuffix(".icns") || listed.hasSuffix(".png") ? listed : "\(listed).icns"
            candidates.append(resources.appendingPathComponent(file))
        }
        candidates.append(contentsOf: [
            resources.appendingPathComponent("icon-chatgpt.icns"),
            resources.appendingPathComponent("icon.icns"),
            resources.appendingPathComponent("Icon.icns"),
            resources.appendingPathComponent("electron.icns"),
            resources.appendingPathComponent("Cursor.icns"),
            resources.appendingPathComponent("app.icns"),
        ])

        if let children = try? fileManager.contentsOfDirectory(at: resources, includingPropertiesForKeys: [.fileSizeKey], options: [.skipsHiddenFiles]) {
            let extras = children.filter { url in
                let name = url.lastPathComponent.lowercased()
                return name.hasSuffix(".png") && (name.contains("icon") || name.contains("app"))
            }.sorted { lhs, rhs in
                let l = (try? lhs.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0
                let r = (try? rhs.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0
                return l > r
            }
            candidates.append(contentsOf: extras)
        }

        var seen = Set<String>()
        for url in candidates {
            let path = url.standardizedFileURL.path
            guard seen.insert(path).inserted, fileManager.fileExists(atPath: path) else { continue }
            if url.pathExtension.lowercased() == "png", let image = NSImage(contentsOf: url), isUsableIcon(image) {
                return image
            }
            if let image = rasterizeICNS(url) {
                return image
            }
        }
        return nil
    }

    public static func isUsableIcon(_ image: NSImage) -> Bool {
        let maxPixels = image.representations.map { max($0.pixelsWide, $0.pixelsHigh) }.max() ?? 0
        if maxPixels >= 64 { return true }
        return image.size.width >= 64 && image.size.height >= 64
    }

    public static func cursorBaseIcon() -> NSImage? {
        baseIcon(for: CursorRecipe().id)
    }

    /// Build a PNG iconset from an existing image that already has transparency.
    public static func writeICNS(from image: NSImage, to destination: URL, fileManager: FileManager = .default) throws {
        let temp = fileManager.temporaryDirectory.appendingPathComponent("twocursors-icon-\(UUID().uuidString)", isDirectory: true)
        let iconset = temp.appendingPathComponent("AppIcon.iconset", isDirectory: true)
        try fileManager.createDirectory(at: iconset, withIntermediateDirectories: true)
        defer { try? fileManager.removeItem(at: temp) }

        let sizes: [(Int, Int)] = [
            (16, 1), (16, 2),
            (32, 1), (32, 2),
            (128, 1), (128, 2),
            (256, 1), (256, 2),
            (512, 1), (512, 2),
        ]
        for (baseSize, scale) in sizes {
            let pixel = baseSize * scale
            let name = scale == 1 ? "icon_\(baseSize)x\(baseSize).png" : "icon_\(baseSize)x\(baseSize)@2x.png"
            guard let png = pngDataPreservingAlpha(image, pixels: pixel) else {
                throw AgentDockError.iconFailed("Could not encode PNG at \(pixel)px.")
            }
            try png.write(to: iconset.appendingPathComponent(name))
        }

        try fileManager.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
        process.arguments = ["-c", "icns", iconset.path, "-o", destination.path]
        let err = Pipe()
        process.standardError = err
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else {
            let message = String(data: err.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
            throw AgentDockError.iconFailed(message.isEmpty ? "iconutil failed" : message)
        }
    }

    private static func drawTextBadge(_ badge: String, size: CGFloat) {
        let fontSize = size * 0.14
        let font = NSFont.systemFont(ofSize: fontSize, weight: .bold)
        let attributes: [NSAttributedString.Key: Any] = [
            .font: font,
            .foregroundColor: NSColor.white,
        ]
        let text = NSAttributedString(string: String(badge.prefix(8)).uppercased(), attributes: attributes)
        let textSize = text.size()
        let padding = size * 0.05
        let badgeRect = NSRect(
            x: (size - textSize.width) / 2 - padding,
            y: size * 0.08,
            width: textSize.width + padding * 2,
            height: textSize.height + padding * 0.55
        )
        NSColor.black.withAlphaComponent(0.78).setFill()
        NSBezierPath(roundedRect: badgeRect, xRadius: size * 0.04, yRadius: size * 0.04).fill()
        let textOrigin = NSPoint(
            x: badgeRect.midX - textSize.width / 2,
            y: badgeRect.midY - textSize.height / 2
        )
        text.draw(at: textOrigin)
    }

    private static func rasterizeICNS(_ url: URL, fileManager: FileManager = .default) -> NSImage? {
        if let image = NSImage(contentsOf: url), isUsableIcon(image) {
            return image
        }
        let temp = fileManager.temporaryDirectory.appendingPathComponent("twocursors-raster-\(UUID().uuidString)", isDirectory: true)
        try? fileManager.createDirectory(at: temp, withIntermediateDirectories: true)
        defer { try? fileManager.removeItem(at: temp) }

        let iconset = temp.appendingPathComponent("out.iconset", isDirectory: true)
        let iconutil = Process()
        iconutil.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
        iconutil.arguments = ["-c", "iconset", url.path, "-o", iconset.path]
        iconutil.standardOutput = Pipe()
        iconutil.standardError = Pipe()
        try? iconutil.run()
        iconutil.waitUntilExit()
        if iconutil.terminationStatus == 0,
           let files = try? fileManager.contentsOfDirectory(at: iconset, includingPropertiesForKeys: [.fileSizeKey], options: []),
           let best = files.max(by: { lhs, rhs in
               ((try? lhs.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0)
                   < ((try? rhs.resourceValues(forKeys: [.fileSizeKey]).fileSize) ?? 0)
           }),
           let image = NSImage(contentsOf: best),
           isUsableIcon(image) {
            return image
        }

        let png = temp.appendingPathComponent("icon.png")
        let sips = Process()
        sips.executableURL = URL(fileURLWithPath: "/usr/bin/sips")
        sips.arguments = ["-z", "1024", "1024", "-s", "format", "png", url.path, "--out", png.path]
        sips.standardOutput = Pipe()
        sips.standardError = Pipe()
        try? sips.run()
        sips.waitUntilExit()
        if sips.terminationStatus == 0, let image = NSImage(contentsOf: png), isUsableIcon(image) {
            return image
        }
        return nil
    }

    private static func pngImage(_ data: Data?) -> NSImage? {
        guard let data, let image = NSImage(data: data) else { return nil }
        return image
    }

    /// Resize with an explicit RGBA bitmap so Dock/Finder keep transparent corners.
    private static func pngDataPreservingAlpha(_ image: NSImage, pixels: Int) -> Data? {
        guard let rep = NSBitmapImageRep(
            bitmapDataPlanes: nil,
            pixelsWide: pixels,
            pixelsHigh: pixels,
            bitsPerSample: 8,
            samplesPerPixel: 4,
            hasAlpha: true,
            isPlanar: false,
            colorSpaceName: .deviceRGB,
            bytesPerRow: 0,
            bitsPerPixel: 0
        ) else { return nil }
        rep.size = NSSize(width: pixels, height: pixels)

        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
        NSGraphicsContext.current?.imageInterpolation = .high
        NSColor.clear.setFill()
        NSRect(x: 0, y: 0, width: pixels, height: pixels).fill()
        image.draw(
            in: NSRect(x: 0, y: 0, width: pixels, height: pixels),
            from: .zero,
            operation: .sourceOver,
            fraction: 1,
            respectFlipped: false,
            hints: [.interpolation: NSImageInterpolation.high]
        )
        NSGraphicsContext.restoreGraphicsState()

        return rep.representation(using: .png, properties: [:])
    }
}

public extension NSColor {
    convenience init?(hex: String) {
        var value = hex.trimmingCharacters(in: .whitespacesAndNewlines)
        if value.hasPrefix("#") { value.removeFirst() }
        guard value.count == 6, let int = Int(value, radix: 16) else { return nil }
        let r = CGFloat((int >> 16) & 0xFF) / 255
        let g = CGFloat((int >> 8) & 0xFF) / 255
        let b = CGFloat(int & 0xFF) / 255
        self.init(calibratedRed: r, green: g, blue: b, alpha: 1)
    }
}
