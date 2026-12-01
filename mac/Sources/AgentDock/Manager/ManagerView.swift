import AppKit
import SwiftUI
import AgentDockCore

/// "Manage clones": list on the left (grouped by app, a dot on open clones, settings at the bottom),
/// live editor on the right. Same structure as the Windows manager.
struct ManagerView: View {
    @ObservedObject var model: AppModel
    @ObservedObject private var settingsStore = SettingsStore.shared
    var onNewClone: () -> Void
    var onSettingsChanged: () -> Void

    @State private var selectedID: UUID?
    @State private var draft: CloneDraft?
    @State private var confirmDelete = false
    @State private var slide: CGFloat = 0
    @State private var nameError = ""

    private var selected: Profile? { model.profiles.first { $0.id == selectedID } ?? model.profiles.first }

    var body: some View {
        HStack(spacing: 0) {
            sidebar.frame(width: 300)
            Divider().overlay(Theme.line)
            ZStack {
                PaperDots()
                if let p = selected, draft != nil {
                    ScrollView { editor(p).padding(28).frame(maxWidth: 640) }
                        .id(p.id)
                        .transition(.asymmetric(insertion: .offset(y: slide).combined(with: .opacity), removal: .opacity))
                } else {
                    emptyState
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .frame(minWidth: 860, minHeight: 580)
        .background(Theme.win)
        .onAppear { select(selected) }
        .onChange(of: model.revision) {
            // a clone was created or removed elsewhere: keep a valid selection
            if !model.profiles.contains(where: { $0.id == selectedID }) { select(model.profiles.first) }
        }
    }

    // MARK: sidebar

    private var sidebar: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 10) {
                Image(ns: Assets.mascot("spy-icon")).resizable().scaledToFit().frame(width: 40, height: 40)
                VStack(alignment: .leading, spacing: 1) {
                    Text(L("Your clones", "Seus clones")).font(.system(size: 21, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text(model.profiles.count == 1 ? "1 clone" : "\(model.profiles.count) clones").font(.system(size: 12.5)).foregroundStyle(Theme.muted)
                }
            }
            .padding(.bottom, 14)
            Button(L("+  New clone", "+  Novo clone"), action: onNewClone).buttonStyle(PrimaryButton(fullWidth: true))
            ScrollView {
                VStack(alignment: .leading, spacing: 4) {
                    ForEach(RecipeRegistry.all, id: \.id) { recipe in
                        let clones = model.profiles.filter { $0.recipeID == recipe.id }
                        if !clones.isEmpty {
                            Text(recipe.displayName.uppercased()).font(.system(size: 11, weight: .bold)).foregroundStyle(Theme.muted)
                                .padding(.top, 14).padding(.leading, 6)
                            ForEach(clones) { p in cloneRow(p) }
                        }
                    }
                }
            }
            .scrollIndicators(.never)
            Divider().overlay(Theme.line).padding(.vertical, 8)
            settingsPanel
        }
        .padding(20)
        .background(Theme.paper)
    }

    private func cloneRow(_ p: Profile) -> some View {
        let on = p.id == selected?.id
        return Button { select(p) } label: {
            HStack(spacing: 10) {
                Image(nsImage: model.icon(for: p, size: 72)).resizable().frame(width: 34, height: 34)
                VStack(alignment: .leading, spacing: 1) {
                    Text(p.wrapperDisplayName).font(.system(size: 13.5, weight: .semibold)).foregroundStyle(Theme.ink).lineLimit(1)
                    HStack(spacing: 5) {
                        if model.isOpen(p) { Circle().fill(Theme.ok).frame(width: 6, height: 6) }
                        Text(model.isOpen(p) ? L("Open now", "Aberto agora") : L("Closed", "Fechado")).font(.system(size: 11.5)).foregroundStyle(Theme.muted)
                    }
                }
                Spacer()
            }
            .padding(9)
            .background(on ? Theme.soft : .clear, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(on ? Theme.line : .clear))
            .scaleEffect(on ? 1 : 0.995)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private var settingsPanel: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(L("SETTINGS", "AJUSTES")).font(.system(size: 11, weight: .bold)).foregroundStyle(Theme.muted)
            Text(L("Picker shortcut", "Atalho do seletor")).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink)
            ShortcutRecorder(combo: Binding(
                get: { settingsStore.settings.hotkey },
                set: { settingsStore.settings.hotkey = $0 ?? "ctrl+shift+space"; onSettingsChanged() }),
                validate: { combo in conflict(combo, except: nil) })
            Text(L("Language", "Idioma")).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink).padding(.top, 4)
            HStack(spacing: 6) {
                ForEach([("", L("Auto (macOS)", "Auto (macOS)")), ("en", "EN"), ("pt", "PT")], id: \.0) { code, label in
                    let on = settingsStore.settings.language == code
                    Button(label) { settingsStore.settings.language = code }
                        .buttonStyle(.plain)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(on ? Theme.onAccent : Theme.muted)
                        .padding(.horizontal, 10).padding(.vertical, 4)
                        .background(on ? Theme.accent : .clear, in: Capsule())
                        .overlay(Capsule().strokeBorder(on ? Theme.accent : Theme.line))
                }
            }
            ToggleRow(title: L("Open at login", "Abrir ao iniciar a sessão"), isOn: Binding(
                get: { settingsStore.settings.startAtLogin },
                set: { settingsStore.settings.startAtLogin = $0; onSettingsChanged() }))
                .padding(.top, 4)
        }
    }

    // MARK: editor

    private func editor(_ p: Profile) -> some View {
        let binding = Binding<CloneDraft>(get: { draft ?? CloneDraft(profile: p) }, set: { draft = $0 })
        // compare what the editor shows, not the stored profile (unset fields read as "off" there)
        let dirty = draft.map { $0 != CloneDraft(profile: p) } ?? false
        return VStack(alignment: .leading, spacing: 14) {
            // hero
            HStack(spacing: 18) {
                Image(nsImage: AppModel.icon(binding.wrappedValue.spec, recipeID: p.recipeID, size: 256))
                    .resizable().frame(width: 104, height: 104)
                VStack(alignment: .leading, spacing: 4) {
                    Text(p.wrapperDisplayName).font(.system(size: 26, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text("\(RecipeRegistry.recipe(id: p.recipeID)?.displayName ?? "") · " + (model.isOpen(p) ? L("open now", "aberto agora") : L("closed", "fechado"))
                         + " · " + L("created ", "criado em ") + p.createdAt.formatted(.dateTime.day().month(.abbreviated).year()
                            .locale(Locale(identifier: settingsStore.settings.isPortuguese ? "pt_BR" : "en_US"))))
                        .font(.system(size: 12.5)).foregroundStyle(Theme.muted)
                    HStack(spacing: 10) {
                        Button(model.isOpen(p) ? L("Show", "Mostrar") : L("Open", "Abrir")) { model.open(p) }.buttonStyle(PrimaryButton())
                        Button(L("Show in Finder", "Mostrar no Finder")) { model.revealApp(p) }.buttonStyle(SecondaryButton())
                        Button(L("Data folder", "Pasta de dados")) { model.revealData(p) }.buttonStyle(SecondaryButton())
                    }
                    .padding(.top, 8)
                }
            }

            Card {
                Text(L("Appearance", "Aparência")).font(.system(size: 16, weight: .semibold)).foregroundStyle(Theme.ink)
                Text(L("How it shows in the Dock, ⌘-Tab and Spotlight. Applies the next time it opens.",
                       "Como ele aparece no Dock, no ⌘-Tab e no Spotlight. Vale na próxima vez que abrir."))
                    .font(.system(size: 12.5)).foregroundStyle(Theme.muted)
                StyleEditor(draft: binding, showsChips: false)
                FieldLabel(text: L("Shortcut to open this clone", "Atalho para abrir este clone")).padding(.top, 6)
                ShortcutRecorder(combo: binding.hotkey, emptyText: L("None. e.g. ⌃⇧1", "Nenhum. Ex.: ⌃⇧1"), allowsRemove: true,
                                 validate: { combo in conflict(combo, except: p.id) })
                if !nameError.isEmpty { Text(nameError).font(.system(size: 12)).foregroundStyle(Theme.warn).padding(.top, 6) }
                HStack(spacing: 10) {
                    Button(L("Save changes", "Salvar alterações")) { save(p) }.buttonStyle(PrimaryButton())
                    Button(L("Discard", "Descartar")) { draft = CloneDraft(profile: p); nameError = "" }.buttonStyle(SecondaryButton())
                }
                .padding(.top, 16)
                .opacity(dirty ? 1 : 0.45)
                .disabled(!dirty)
                if model.hasPendingChanges(p), model.isOpen(p) || model.restarting.contains(p.id) {
                    HStack(alignment: .center, spacing: 12) {
                        Text(L("Desktop and Finder already show the new icon. The Dock (and a new name) change when \(p.wrapperDisplayName) reopens.",
                               "A Mesa e o Finder já mostram o ícone novo. O Dock (e um nome novo) mudam quando o \(p.wrapperDisplayName) reabrir."))
                            .font(.system(size: 12)).foregroundStyle(Theme.muted)
                            .fixedSize(horizontal: false, vertical: true)
                        Spacer(minLength: 0)
                        Button(model.restarting.contains(p.id) ? L("Reopening…", "Reabrindo…") : L("Apply now", "Aplicar agora")) {
                            model.applyNow(p)
                        }
                        .buttonStyle(SecondaryButton())
                        .disabled(model.restarting.contains(p.id))
                        .help(L("Quits and reopens the clone", "Fecha e reabre o clone"))
                    }
                    .padding(.top, 10)
                }
                if let message = model.errorMessage {
                    HStack(spacing: 10) {
                        Text(message).font(.system(size: 12)).foregroundStyle(Theme.warn)
                            .fixedSize(horizontal: false, vertical: true)
                        Spacer(minLength: 0)
                        Button("OK") { model.errorMessage = nil }.buttonStyle(QuietButton(color: Theme.muted))
                    }
                    .padding(.top, 8)
                }
            }

            Card {
                HStack {
                    Text(L("Sign-in", "Login")).font(.system(size: 16, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text(L("on", "ativo")).font(.system(size: 11, weight: .semibold)).foregroundStyle(.white)
                        .padding(.horizontal, 8).padding(.vertical, 1).background(Theme.ok, in: Capsule())
                }
                Text(L("Each clone is its own app, so a browser sign-in returns to the clone you opened last. Nothing leaves your Mac.",
                       "Cada clone é um app próprio, então o login do navegador volta para o clone que você abriu por último. Nada sai do seu Mac."))
                    .font(.system(size: 12.5)).foregroundStyle(Theme.muted)
            }

            Card {
                Text(L("Delete clone", "Apagar clone")).font(.system(size: 16, weight: .semibold)).foregroundStyle(Theme.ink)
                Text(L("Removes its app and shortcuts. You can also erase its login, chats and settings.",
                       "Remove o app e os atalhos dele. Você também pode apagar o login, as conversas e as configurações."))
                    .font(.system(size: 12.5)).foregroundStyle(Theme.muted)
                if confirmDelete {
                    Text(L("Sure? This can't be undone.", "Certeza? Não dá para desfazer.")).font(.system(size: 13, weight: .semibold)).foregroundStyle(.red).padding(.top, 10)
                    HStack(spacing: 10) {
                        Button(L("Delete and erase data", "Apagar e limpar dados")) { remove(p, keepData: false) }.buttonStyle(DangerButton())
                        Button(L("Delete, keep data", "Apagar, manter dados")) { remove(p, keepData: true) }.buttonStyle(SecondaryButton())
                        Button(L("Cancel", "Cancelar")) { confirmDelete = false }.buttonStyle(QuietButton(color: Theme.muted))
                    }
                    .padding(.top, 6)
                } else {
                    Button(L("Delete…", "Apagar…")) { confirmDelete = true }.buttonStyle(DangerButton()).padding(.top, 10)
                }
            }
        }
    }

    private var emptyState: some View {
        VStack(spacing: 10) {
            Image(ns: Assets.mascot("spy-wave")).resizable().scaledToFit().frame(height: 170)
            Text(L("No clones yet", "Nenhum clone ainda")).font(.system(size: 24, weight: .semibold)).foregroundStyle(Theme.ink)
            Text(L("Make a second Claude, Cursor or ChatGPT with its own login.", "Crie um segundo Claude, Cursor ou ChatGPT com login próprio."))
                .font(.system(size: 14)).foregroundStyle(Theme.muted)
            Button(L("Create the first one", "Criar o primeiro"), action: onNewClone).buttonStyle(PrimaryButton()).padding(.top, 8)
        }
    }

    // MARK: actions

    private func select(_ p: Profile?) {
        guard let p else { draft = nil; selectedID = nil; return }
        let from = model.profiles.firstIndex { $0.id == selectedID } ?? 0
        let to = model.profiles.firstIndex { $0.id == p.id } ?? 0
        slide = to == from ? 10 : (to > from ? 28 : -28)
        withAnimation(.spring(response: 0.42, dampingFraction: 0.82)) {
            selectedID = p.id
            draft = CloneDraft(profile: p)
            confirmDelete = false
            nameError = ""
        }
    }

    private func save(_ p: Profile) {
        guard let d = draft else { return }
        let name = d.name.trimmingCharacters(in: .whitespaces)
        if name.isEmpty { nameError = L("Give the clone a name.", "Dê um nome ao clone."); return }
        var q = p
        d.apply(to: &q)
        model.save(q)
        nameError = ""
        onSettingsChanged()   // per-clone shortcut may have changed
    }

    private func remove(_ p: Profile, keepData: Bool) {
        model.delete(p, keepData: keepData)
        confirmDelete = false
        select(model.profiles.first)
        onSettingsChanged()
    }

    /// Who already uses this shortcut?
    private func conflict(_ combo: KeyCombo, except id: UUID?) -> String? {
        if id != nil, combo.text == settingsStore.settings.hotkey {
            return L("That one opens the picker. Try another.", "Essa abre o seletor. Tente outra.")
        }
        if let owner = model.profiles.first(where: { $0.id != id && KeyCombo($0.hotkey)?.text == combo.text }) {
            return combo.symbols.joined() + L(" already opens ", " já abre o ") + owner.wrapperDisplayName + "."
        }
        return nil
    }
}

/// Red outline action for deleting.
struct DangerButton: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13.5, weight: .semibold))
            .foregroundStyle(Color.red)
            .padding(.horizontal, 14).padding(.vertical, 8)
            .overlay(RoundedRectangle(cornerRadius: 11).strokeBorder(Color.red.opacity(configuration.isPressed ? 0.5 : 1), lineWidth: 1.5))
            .contentShape(Rectangle())
    }
}
