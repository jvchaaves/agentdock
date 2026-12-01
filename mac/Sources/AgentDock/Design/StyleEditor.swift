import AppKit
import SwiftUI
import UniformTypeIdentifiers
import AgentDockCore

/// What the user is choosing for a clone, before it's saved.
struct CloneDraft: Equatable {
    var recipeID: String
    var name: String = ""
    var tint: String = IconSpec.palette[0]
    var look: IconLook = .app
    var mono = false
    var showsBadge = true
    var desktop = true
    var customPNG: Data?
    var hotkey: String?

    init(recipeID: String) { self.recipeID = recipeID }

    init(profile p: Profile) {
        recipeID = p.recipeID
        name = p.name
        tint = p.icon.tintHex
        look = p.icon.look
        mono = p.icon.mono
        showsBadge = p.icon.showsBadge
        desktop = p.desktopShortcut ?? false
        customPNG = p.icon.look == .image ? p.icon.customImagePNG : nil
        hotkey = p.hotkey
    }

    var appName: String { RecipeRegistry.recipe(id: recipeID)?.displayName ?? "App" }

    /// "Claude Work": the app name is only added if you didn't type it.
    var displayName: String {
        let n = name.trimmingCharacters(in: .whitespaces)
        if n.isEmpty { return appName }
        return n.lowercased().hasPrefix(appName.lowercased()) ? n : "\(appName) \(n)"
    }

    var letter: String { String(name.trimmingCharacters(in: .whitespaces).prefix(1)).uppercased() }

    var spec: IconSpec {
        let picture: Data? = {
            switch look {
            case .agent: return Assets.facePNG(for: tint)
            case .image: return customPNG
            default: return nil
            }
        }()
        return IconSpec(tintHex: tint, badge: letter, showsBadge: showsBadge, customImagePNG: picture, look: look, mono: mono)
    }

    func apply(to p: inout Profile) {
        p.name = name.trimmingCharacters(in: .whitespaces)
        p.icon = spec
        p.desktopShortcut = desktop
        p.hotkey = hotkey
    }
}

/// Name, color, look, black & white, badge and Desktop shortcut, with live updates.
struct StyleEditor: View {
    @Binding var draft: CloneDraft
    var showsChips = true
    var showsDesktop = true

    private let colorNames: [(String, String)] = [("Blue", "Azul"), ("Green", "Verde"), ("Orange", "Laranja"), ("Red", "Vermelho"),
                                                  ("Purple", "Roxo"), ("Cyan", "Ciano"), ("Pink", "Rosa"), ("Brown", "Marrom")]

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            FieldLabel(text: L("Name", "Nome"))
            HStack(spacing: 0) {
                Text(draft.appName + " ").foregroundStyle(Theme.muted)
                TextField("", text: $draft.name).textFieldStyle(.plain)
            }
            .font(.system(size: 14, weight: .semibold))
            .padding(.horizontal, 12).padding(.vertical, 9)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Theme.line))

            if showsChips {
                HStack(spacing: 6) {
                    ForEach(chips, id: \.self) { c in
                        Button(c) { draft.name = c }
                            .buttonStyle(.plain)
                            .font(.system(size: 12)).foregroundStyle(Theme.muted)
                            .padding(.horizontal, 10).padding(.vertical, 3)
                            .overlay(Capsule().strokeBorder(Theme.line))
                    }
                }
                .padding(.top, 8)
            }

            FieldLabel(text: L("Color", "Cor"))
            HStack(spacing: 9) {
                ForEach(Array(IconSpec.palette.enumerated()), id: \.element) { i, hex in
                    Button { draft.tint = hex } label: {
                        Circle().fill(Theme.tint(hex)).frame(width: 26, height: 26)
                            .overlay(Circle().strokeBorder(Theme.win, lineWidth: draft.tint == hex ? 3 : 0))
                            .overlay(Circle().strokeBorder(Theme.tint(hex), lineWidth: draft.tint == hex ? 1.5 : 0).padding(-2))
                    }
                    .buttonStyle(.plain)
                    .help(L(colorNames[i % colorNames.count].0, colorNames[i % colorNames.count].1))
                }
                ColorPicker("", selection: Binding(
                    get: { Theme.tint(draft.tint) },
                    set: { draft.tint = hex(of: $0) }), supportsOpacity: false)
                    .labelsHidden()
                    .help(L("Custom color", "Outra cor"))
            }

            FieldLabel(text: L("Look", "Visual"))
            HStack(spacing: 8) {
                lookTile(.app, L("App logo", "Logo do app"))
                lookTile(.agent, L("Agent", "Agente"))
                lookTile(.letter, L("Initial", "Inicial"))
                lookTile(.image, L("Your image", "Imagem sua"))
            }

            VStack(alignment: .leading, spacing: 10) {
                ToggleRow(title: L("Black & white", "Preto e branco"), isOn: $draft.mono)
                ToggleRow(title: L("Show the first letter as a badge", "Mostrar a inicial como selo"), isOn: $draft.showsBadge)
                if showsDesktop {
                    ToggleRow(title: L("Desktop shortcut", "Atalho na Mesa"),
                              subtitle: L("It's always in ~/Applications and Spotlight.", "Ele sempre fica em ~/Aplicativos e no Spotlight."),
                              isOn: $draft.desktop)
                }
            }
            .padding(.top, 14)
        }
    }

    private var chips: [String] {
        SettingsStore.shared.settings.isPortuguese ? ["Trabalho", "Pessoal", "Projeto", "Cliente", "Estudo"]
                                                   : ["Work", "Personal", "Side project", "Client", "Study"]
    }

    private func lookTile(_ look: IconLook, _ title: String) -> some View {
        var preview = draft
        preview.look = look
        if look == .image, preview.customPNG == nil { preview.look = .app }
        let selected = draft.look == look
        return Button {
            if look == .image { pickImage() } else { draft.look = look }
        } label: {
            VStack(spacing: 5) {
                if look == .image && draft.customPNG == nil {
                    Image(systemName: "arrow.up.doc").font(.system(size: 18)).foregroundStyle(Theme.muted).frame(width: 38, height: 38)
                } else {
                    Image(nsImage: AppModel.icon(preview.spec, recipeID: draft.recipeID, size: 96)).resizable().frame(width: 38, height: 38)
                }
                Text(title).font(.system(size: 11.5)).foregroundStyle(Theme.muted)
            }
            .frame(maxWidth: .infinity).padding(.vertical, 8)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(selected ? Theme.pen : Theme.line, lineWidth: selected ? 2 : 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private func pickImage() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.png, .jpeg, .gif, .bmp, .tiff, .icns, .heic]
        panel.title = L("Pick a logo", "Escolha um logo")
        guard panel.runModal() == .OK, let url = panel.url, let image = NSImage(contentsOf: url),
              let png = Assets.pngData(image, pixels: 512) else { return }
        draft.customPNG = png
        draft.look = .image
    }

    private func hex(of color: Color) -> String {
        guard let c = NSColor(color).usingColorSpace(.deviceRGB) else { return draft.tint }
        return String(format: "#%02X%02X%02X", Int(c.redComponent * 255), Int(c.greenComponent * 255), Int(c.blueComponent * 255))
    }
}

/// Big icon + name + a little Dock / ⌘-Tab / Spotlight mock, updated as you edit.
struct LivePreview: View {
    let draft: CloneDraft
    var compact = false
    @State private var bump = false

    var body: some View {
        let icon = AppModel.icon(draft.spec, recipeID: draft.recipeID, size: 256)
        VStack(spacing: 10) {
            Text(L("Live preview", "Prévia ao vivo")).font(.system(size: 12, weight: .medium)).foregroundStyle(Theme.muted)
            Image(nsImage: icon).resizable().frame(width: compact ? 96 : 132, height: compact ? 96 : 132)
                .scaleEffect(bump ? 0.9 : 1)
                .animation(.spring(response: 0.35, dampingFraction: 0.45), value: bump)
            Text(draft.displayName).font(.system(size: 19, weight: .semibold)).foregroundStyle(Theme.ink)
            if !compact {
                // Dock
                HStack(spacing: 10) {
                    Image(systemName: "face.smiling").font(.system(size: 22)).foregroundStyle(.white)
                        .frame(width: 34, height: 34).background(Color.blue.gradient, in: RoundedRectangle(cornerRadius: 8))
                    Image(nsImage: AppModel.appIcon(draft.recipeID) ?? NSImage()).resizable().frame(width: 32, height: 32)
                    VStack(spacing: 3) {
                        Image(nsImage: icon).resizable().frame(width: 34, height: 34)
                        Circle().fill(Theme.muted).frame(width: 4, height: 4)
                    }
                }
                .padding(.horizontal, 14).padding(.vertical, 8)
                .background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: 16))
                .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Theme.line))
                // Spotlight
                HStack(spacing: 10) {
                    Image(nsImage: icon).resizable().frame(width: 28, height: 28)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(draft.displayName).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink)
                        Text(L("Spotlight · ⌘-Tab · Dock", "Spotlight · ⌘-Tab · Dock")).font(.system(size: 11)).foregroundStyle(Theme.muted)
                    }
                    Spacer()
                }
                .padding(.horizontal, 12).padding(.vertical, 8)
                .frame(width: 260)
                .background(Theme.card, in: RoundedRectangle(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Theme.line))
            }
        }
        .onChange(of: draft) { bump = true; DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { bump = false } }
    }
}
