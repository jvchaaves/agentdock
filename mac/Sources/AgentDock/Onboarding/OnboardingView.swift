import AppKit
import SwiftUI
import AgentDockCore

/// First run (and "New clone"): Hello → Pick an app → Make it yours → Shortcut → done.
/// Same flow, copy and look as the Windows onboarding.
struct OnboardingView: View {
    @ObservedObject var model: AppModel
    @ObservedObject private var settingsStore = SettingsStore.shared
    var startStep = 0
    /// Called with the created clone (or nil if the window should just close).
    var onFinish: (Profile?) -> Void
    var onTryPicker: () -> Void

    @State private var step = 0
    @State private var draft = CloneDraft(recipeID: RecipeRegistry.claude.id)
    @State private var bubble = ""
    @State private var nameError = ""
    @State private var created: Profile?
    @State private var startAtLogin = SettingsStore.shared.settings.startAtLogin
    @State private var hotkey: String? = SettingsStore.shared.settings.hotkey
    @State private var moreOpen = false

    private var steps: [String] { [L("Hello", "Olá"), L("Pick an app", "Escolher app"), L("Make it yours", "Personalizar"), L("Shortcut", "Atalho")] }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                stage.frame(maxWidth: .infinity, maxHeight: .infinity)
                VStack(alignment: .leading, spacing: 0) {
                    HStack { Spacer(); languagePill }
                    ScrollView { copy.padding(.top, 8).padding(.trailing, 4) }
                        .scrollIndicators(.never)
                    // Back / Continue stay pinned under the scrolling copy, never behind the trail.
                    footer
                }
                .padding(EdgeInsets(top: 18, leading: 30, bottom: 18, trailing: 30))
                .frame(width: 480)
                .background(Theme.win)
            }
            Divider().overlay(Theme.line)
            TrailView(labels: steps, step: min(step, 3)) { go($0) }
                .padding(.horizontal, 40)
                .background(Theme.win)
        }
        .frame(width: 920, height: 660)
        .background(Theme.win)
        .onAppear {
            step = startStep
            if let first = model.installedRecipes.first { draft.recipeID = first.id }
            if draft.name.isEmpty { draft.name = L("Work", "Trabalho") }
            say(bubbleFor(step))
        }
    }

    // MARK: language

    private var languagePill: some View {
        HStack(spacing: 2) {
            ForEach(["en", "pt"], id: \.self) { code in
                let on = settingsStore.settings.isPortuguese == (code == "pt")
                Button(code.uppercased()) { settingsStore.settings.language = code; say(bubbleFor(step)) }
                    .buttonStyle(.plain)
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundStyle(on ? Theme.ink : Theme.muted)
                    .padding(.horizontal, 9).padding(.vertical, 3)
                    .background(on ? Theme.card : .clear, in: Capsule())
            }
        }
        .padding(3)
        .background(Theme.soft, in: Capsule())
        .overlay(Capsule().strokeBorder(Theme.line))
    }

    // MARK: left stage

    private var stage: some View {
        ZStack(alignment: .top) {
            PaperDots()
            VStack(spacing: 0) {
                SpeechBubble(text: bubble).padding(.top, 22)
                Spacer()
            }
            .animation(.spring(response: 0.35, dampingFraction: 0.7), value: bubble)
            Group {
                switch step {
                case 0: HelloFaces { say($0) }
                case 1: PoseArt(name: "spy-think", height: 330)
                case 2: LivePreview(draft: draft).padding(.top, 70)
                default: PoseArt(name: created == nil ? "spy-celebrate" : "spy-wave", height: 330)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .transition(.opacity.combined(with: .scale(scale: 0.97)))
            .id(step)
        }
        .clipped()
    }

    // MARK: right column

    @ViewBuilder private var copy: some View {
        switch step {
        case 0: hello
        case 1: pick
        case 2: style
        case 3: shortcut
        default: done
        }
    }

    private func header(_ title: String, _ lead: String) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title).font(.system(size: 30, weight: .semibold)).foregroundStyle(Theme.ink)
            Text(lead).font(.system(size: 14.5)).foregroundStyle(Theme.muted).fixedSize(horizontal: false, vertical: true)
        }
        .padding(.bottom, 14)
    }

    private var hello: some View {
        VStack(alignment: .leading, spacing: 0) {
            header(L("Welcome to AgentDock", "Boas-vindas ao AgentDock"),
                   L("Keep several accounts of your AI apps signed in at once. Each one becomes its own app on your Mac.",
                     "Mantenha várias contas dos seus apps de IA abertas ao mesmo tempo. Cada uma vira um app próprio no seu Mac."))
            ForEach(Array([
                L("One Claude install, many accounts: work, personal, a client.", "Uma instalação do Claude, várias contas: trabalho, pessoal, um cliente."),
                L("Give every clone its own name, color and look.", "Dê a cada clone um nome, uma cor e um visual."),
                L("Jump between them from anywhere with one shortcut.", "Pule entre eles de qualquer lugar com um atalho."),
            ].enumerated()), id: \.offset) { i, t in
                HStack(alignment: .top, spacing: 10) {
                    Text("\(i + 1)").font(.system(size: 12.5, weight: .semibold)).foregroundStyle(Theme.ink)
                        .frame(width: 24, height: 24).background(Theme.soft, in: Circle())
                    Text(t).font(.system(size: 14)).foregroundStyle(Theme.ink).padding(.top, 3)
                }
                .padding(.bottom, 10)
            }
            Button(L("Create your first clone  →", "Criar meu primeiro clone  →")) { go(1) }
                .buttonStyle(PrimaryButton(fullWidth: true)).padding(.top, 10)
            Text(L("Takes about a minute. You can change everything later.", "Leva um minuto. Dá para mudar tudo depois."))
                .font(.system(size: 12)).foregroundStyle(Theme.muted).frame(maxWidth: .infinity).padding(.top, 10)
        }
    }

    private var pick: some View {
        VStack(alignment: .leading, spacing: 8) {
            header(L("Which app should we clone?", "Qual app vamos clonar?"),
                   L("We looked for supported apps on this Mac. Pick one to start. You can clone the others later.",
                     "Procuramos os apps compatíveis neste Mac. Escolha um para começar. Dá para clonar os outros depois."))
            ForEach(RecipeRegistry.all, id: \.id) { recipe in
                appRow(recipe)
            }
            DisclosureGroup(isExpanded: $moreOpen) {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 120), spacing: 8)], spacing: 8) {
                    ForEach(["vscode", "kiro", "trae", "gemini", "perplexity", "antigravity", "devin"], id: \.self) { id in
                        HStack(spacing: 8) {
                            Image(ns: Assets.logo(id)).resizable().scaledToFit().frame(width: 22, height: 22)
                            Text(moreName(id)).font(.system(size: 12.5, weight: .medium)).foregroundStyle(Theme.ink)
                            Spacer()
                            Text(L("soon", "em breve")).font(.system(size: 10.5, weight: .semibold)).foregroundStyle(Theme.muted)
                        }
                        .padding(8).background(Theme.soft, in: RoundedRectangle(cornerRadius: 10))
                    }
                }
                .padding(.top, 8)
            } label: {
                Text(L("More agents you can clone (7)", "Mais agentes para clonar (7)")).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.ink)
            }
            .padding(12)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Theme.line))
            Button(L("Scan again", "Procurar de novo")) { model.refreshStatuses(); say(L("Looking again…", "Procurando de novo…")) }
                .buttonStyle(QuietButton())
        }
    }

    private func moreName(_ id: String) -> String {
        ["vscode": "VS Code", "kiro": "Kiro", "trae": "Trae", "gemini": "Gemini", "perplexity": "Perplexity",
         "antigravity": "Antigravity", "devin": "Devin"][id] ?? id
    }

    private func appRow(_ recipe: any AppRecipe) -> some View {
        let status = model.status(for: recipe.id)
        let selected = draft.recipeID == recipe.id
        let clones = model.profiles.filter { $0.recipeID == recipe.id }.count
        return Button {
            if status.isInstalled { draft.recipeID = recipe.id; say(L("Good pick.", "Boa escolha.")) }
            else { NSWorkspace.shared.open(recipe.downloadURL) }
        } label: {
            HStack(spacing: 12) {
                Image(ns: AppModel.appIcon(recipe.id)).resizable().frame(width: 34, height: 34)
                    .padding(4).background(Theme.soft, in: RoundedRectangle(cornerRadius: 10))
                VStack(alignment: .leading, spacing: 1) {
                    Text(recipe.displayName).font(.system(size: 14.5, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text(status.isInstalled ? (status.versionLabel) : L("Not installed — click to get it", "Não instalado — clique para baixar"))
                        .font(.system(size: 12)).foregroundStyle(Theme.muted)
                }
                Spacer()
                if clones > 0 { tag(L("\(clones) clone", "\(clones) clone") + (clones > 1 ? "s" : ""), Theme.accent) }
                if status.isInstalled { tag(L("Found", "Encontrado"), Theme.ok) }
            }
            .padding(10)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(selected && status.isInstalled ? Theme.pen : Theme.line, lineWidth: selected ? 2 : 1))
            .opacity(status.isInstalled ? 1 : 0.6)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private func tag(_ text: String, _ color: Color) -> some View {
        Text(text).font(.system(size: 10.5, weight: .semibold)).foregroundStyle(color)
            .padding(.horizontal, 8).padding(.vertical, 2)
            .background(color.opacity(0.12), in: Capsule())
    }

    private var style: some View {
        VStack(alignment: .leading, spacing: 0) {
            header(L("Make the clone yours", "Deixe o clone com a sua cara"),
                   L("This is how it shows up on your Mac. You can change all of it later.", "É assim que ele aparece no seu Mac. Dá para mudar tudo depois."))
            StyleEditor(draft: $draft)
            if !nameError.isEmpty {
                Text(nameError).font(.system(size: 12)).foregroundStyle(Theme.warn).padding(.top, 8)
            }
        }
        .onChange(of: draft.tint) { say(L("Good look.", "Caiu bem.")) }
        .onChange(of: draft.look) { _, look in
            say(look == .agent ? L("Hey, that's me!", "Ei, esse sou eu!") : look == .letter ? L("Minimal. I like it.", "Minimalista. Gostei.") : L("Classic.", "Clássico."))
        }
    }

    private var shortcut: some View {
        VStack(alignment: .leading, spacing: 0) {
            header(L("One shortcut to switch", "Um atalho para trocar"),
                   L("AgentDock waits quietly in the menu bar. Press the shortcut from anywhere to open your clones.",
                     "O AgentDock fica quietinho na barra de menus. Aperte o atalho de qualquer lugar para abrir seus clones."))
            HStack(alignment: .top, spacing: 10) {
                ShortcutRecorder(combo: $hotkey, large: true)
                Button { onTryPicker() } label: { Label(L("Try it now", "Testar agora"), systemImage: "play.fill") }
                    .buttonStyle(SecondaryButton())
            }
            Divider().overlay(Theme.line).padding(.vertical, 14)
            ToggleRow(title: L("Open at login", "Abrir ao iniciar a sessão"),
                      subtitle: L("Stays in the menu bar with no window. Uses very little memory.", "Fica na barra de menus, sem janela. Usa pouquíssima memória."),
                      isOn: $startAtLogin)
        }
    }

    private var done: some View {
        VStack(alignment: .leading, spacing: 0) {
            header(L("Ready. One note about signing in", "Pronto. Uma dica sobre o login"),
                   L("On the Mac each clone is its own app, so a browser sign-in goes back to the clone you just opened. Nothing to set up.",
                     "No Mac cada clone é um app próprio, então o login feito no navegador volta para o clone que você acabou de abrir. Não precisa configurar nada."))
            HStack(spacing: 12) {
                Image(systemName: "checkmark").font(.system(size: 15, weight: .bold)).foregroundStyle(.white)
                    .frame(width: 30, height: 30).background(Theme.ok, in: Circle())
                VStack(alignment: .leading, spacing: 2) {
                    Text(L("Sign-in goes to the right clone", "O login vai para o clone certo")).font(.system(size: 15, weight: .semibold)).foregroundStyle(Theme.ink)
                    Text(L("Open the clone, click “Sign in”, finish in the browser.", "Abra o clone, clique em “Entrar” e termine no navegador."))
                        .font(.system(size: 12.5)).foregroundStyle(Theme.muted)
                }
            }
            .padding(14)
            .background(Theme.card, in: RoundedRectangle(cornerRadius: 14))
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Theme.ok, lineWidth: 1.5))
            Button(L("Open ", "Abrir ") + (created?.wrapperDisplayName ?? draft.displayName)) { onFinish(created) }
                .buttonStyle(PrimaryButton(fullWidth: true)).padding(.top, 18)
        }
    }

    @ViewBuilder private var footer: some View {
        switch step {
        case 1:
            actions(next: L("Continue with ", "Continuar com ") + draft.appName,
                    enabled: model.status(for: draft.recipeID).isInstalled) { go(2) }
        case 2:
            actions(next: L("Continue", "Continuar"), enabled: true) { continueFromStyle() }
        case 3:
            actions(next: L("Create and open", "Criar e abrir"), enabled: true) { finish() }
        default:
            EmptyView()
        }
    }

    private func continueFromStyle() {
        let name = draft.name.trimmingCharacters(in: .whitespaces)
        if name.isEmpty { nameError = L("Give the clone a name.", "Dê um nome ao clone."); return }
        let slug = Profile.makeSlug(name)
        if model.profiles.contains(where: { $0.recipeID == draft.recipeID && $0.slug == slug }) {
            nameError = L("You already have a clone with this name.", "Você já tem um clone com esse nome."); return
        }
        nameError = ""
        go(3)
    }

    private func actions(next: String, enabled: Bool, _ action: @escaping () -> Void) -> some View {
        HStack(spacing: 10) {
            if step > 0 {
                Button(L("Back", "Voltar")) { go(step - 1) }.buttonStyle(SecondaryButton())
            }
            Button(next + "  →", action: action).buttonStyle(PrimaryButton(fullWidth: true))
                .disabled(!enabled).opacity(enabled ? 1 : 0.5)
        }
        .padding(.top, 16)
    }

    // MARK: flow

    private func go(_ n: Int) {
        withAnimation(.spring(response: 0.45, dampingFraction: 0.85)) { step = n }
        say(bubbleFor(n))
    }

    private func say(_ text: String) {
        withAnimation(.spring(response: 0.35, dampingFraction: 0.7)) { bubble = text }
    }

    private func bubbleFor(_ s: Int) -> String {
        switch s {
        case 0: return L("Ready when you are.", "Quando quiser, a gente começa.")
        case 1: return L("Let's see what you've got.", "Vamos ver o que você tem.")
        case 2: return L("Let's dress it up.", "Bora deixar ele estiloso.")
        case 3: return L("One shortcut. All your agents.", "Um atalho. Todos os agentes.")
        default: return L("Mission complete!", "Missão cumprida!")
        }
    }

    private func finish() {
        var s = settingsStore.settings
        s.hotkey = hotkey ?? s.hotkey
        s.startAtLogin = startAtLogin
        s.onboarded = true
        settingsStore.settings = s
        created = model.create(recipeID: draft.recipeID, name: draft.name, icon: draft.spec, desktop: draft.desktop, hotkey: nil)
        if created != nil { go(4) } else { say(model.errorMessage ?? L("Something went wrong.", "Algo deu errado.")) }
    }
}

/// One mascot pose, gently floating.
struct PoseArt: View {
    let name: String
    var height: CGFloat = 300
    @State private var up = false
    var body: some View {
        Image(ns: Assets.mascot(name)).resizable().scaledToFit().frame(height: height)
            .offset(y: up ? -6 : 0)
            .animation(.easeInOut(duration: 2.2).repeatForever(autoreverses: true), value: up)
            .onAppear { up = true }
            .padding(.top, 40)
    }
}

/// The three agent faces on the Hello step: idle float, each with its own hover move, click to bounce.
struct HelloFaces: View {
    var say: (String) -> Void
    @State private var hovered: Int?
    @State private var idle = false
    @State private var bounce: Int?

    private let faces = ["face-purple", "face-blue", "face-green"]

    var body: some View {
        HStack(alignment: .bottom, spacing: -18) {
            ForEach(0..<3, id: \.self) { i in
                let isHovered = hovered == i
                let neighbour = hovered != nil && hovered != i
                Image(ns: Assets.mascot(faces[i])).resizable().scaledToFit()
                    .frame(width: i == 1 ? 180 : 140)
                    .rotationEffect(.degrees(isHovered ? [-9, 0, 7][i] : (neighbour ? (i < (hovered ?? 0) ? -4 : 4) : 0)))
                    .offset(y: (isHovered ? -14 : 0) + (idle ? [-4, 3, -3][i] : [2, -3, 3][i]) + (bounce == i ? -24 : 0))
                    .scaleEffect(isHovered ? 1.06 : 1)
                    .shadow(color: .black.opacity(0.12), radius: 8, y: 6)
                    .zIndex(i == 1 ? 1 : 0)
                    .onHover { inside in
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.55)) { hovered = inside ? i : (hovered == i ? nil : hovered) }
                        if inside { say([L("Psst. Over here.", "Psiu. Aqui."), L("Agent ready.", "Agente pronto."), L("Cool, cool.", "Tranquilo.")][i]) }
                    }
                    .onTapGesture {
                        withAnimation(.spring(response: 0.3, dampingFraction: 0.4)) { bounce = i }
                        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { withAnimation(.spring()) { bounce = nil } }
                    }
            }
        }
        .animation(.easeInOut(duration: 2.4).repeatForever(autoreverses: true), value: idle)
        .onAppear { idle = true }
        .frame(maxHeight: .infinity, alignment: .center)
    }
}
