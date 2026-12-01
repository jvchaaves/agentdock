# AgentDock para macOS — plano de implementação

> Fork/renomeação do projeto MIT `carllippert/lots_of_agents` (Swift, macOS 14+), levando para o Mac
> as funcionalidades novas que fizemos na versão Windows (`lots-of-agents-windows/src`, C#/WPF).
> Este documento é um plano: os trechos de Swift são só ilustrativos.
> Identificadores de código ficam em inglês.

---

## 0. Resumo em uma tela

- **A parte difícil do Mac já está pronta no original.** Cada clone vira um `.app` de verdade em
  `~/Applications` (cópia APFS do app oficial, bundle ID próprio, ícone próprio, binário re-assinado
  ad-hoc, `execve` do binário real). Com isso, Dock, Cmd-Tab, Spotlight e barra de menus mostram o
  nome e o ícone do clone. É o equivalente ao `Taskbar.cs` do Windows, e funciona melhor.
- **O que falta é o produto novo:** app residente na barra de menus, atalho global, seletor
  flutuante, onboarding de 4 passos com o agente espião, gerenciador com editor ao vivo, ícones com
  "visual" (logo do app / agente / inicial / imagem, P&B, selo), roteamento de login com detecção
  de "quem pediu", cartão "Ativar login", EN + PT-BR, e a identidade visual de caneta e papel.
- **O maior risco é o roteamento de login no macOS.** O original já faz a sua versão: cada clone
  vira o handler padrão de `claude://`/`codex://` quando abre (vence o último aberto). Antes de
  construir a UI, precisamos de um **spike de 1–2 dias num Mac real** para responder às perguntas da
  seção 4.6.
- Estimativa: **~5 semanas** para uma pessoa, em 9 marcos (seção 7).

---

## 1. O que o app Swift original já faz

### 1.1 Estrutura (SwiftPM, sem projeto Xcode)

```
Package.swift                       macOS 14, 4 alvos
Sources/TwoCursorsCore/             lógica (biblioteca)
Sources/TwoCursors/                 app SwiftUI (janela "Lots of Agents")
Sources/TwoCursorsLauncher/main.swift  executável que vira o CFBundleExecutable de cada clone
Sources/TwoCursorsTests/main.swift  testes num executável próprio (`swift run TwoCursorsTests`)
scripts/build-app.sh                monta o .app universal (lipo arm64 + x86_64), Info.plist inline
scripts/notarize.sh, make-dmg.sh    Developer ID + notarização (opcional)
WRAPPER_ARCHITECTURE.md             explica a identidade no Launch Services
```

### 1.2 Como um clone funciona hoje

1. `ProfileStore` grava `~/Library/Application Support/LotsOfAgents/profiles.json`; dados de cada
   clone em `Profiles/<UUID>/{user-data,extensions,home,icon.icns}`. O caminho vem de `getpwuid`,
   não de `$HOME` (`TwoCursorsPaths.accountHome`).
2. `WrapperAppBuilder.install` → para receitas com `clonesAppBundle = true` (todas as quatro:
   Grok Bot, Cursor, Claude, ChatGPT) chama `BundleCloner.build`:
   - `cp -c -R` do app oficial (clone APFS, quase sem custo de disco);
   - reescreve o `Info.plist`: `CFBundleIdentifier = app.lotsofagents.clone.<receita>.<slug>`,
     `CFBundleDisplayName`, `CFBundleIconFile = AppIcon`, remove `CFBundleIconName`,
     `CFBundleExecutable = TwoCursorsLauncher`, desliga Sparkle, guarda `TwoCursorsRealExecutable`,
     `TwoCursorsSourceVersion`, `TwoCursorsProfileID`, `TwoCursorsCatalog`, `TwoCursorsLauncherStamp`;
   - mantém `CFBundleName` quando existe `<CFBundleName> Helper.app` (Electron acha os helpers
     pelo nome);
   - remove os instaladores do Sparkle/Squirrel **só na cópia**;
   - re-assina ad-hoc o binário principal mantendo entitlements que não dependem do time do
     fornecedor (ex.: `com.apple.security.virtualization` do Claude);
   - `lsregister -f -R` + `touch` para o Launch Services ver o ícone novo.
3. Ao abrir o clone, `TwoCursorsLauncher` (`main.swift`):
   - se o AgentDock instalado tem um launcher mais novo, reconstrói o clone e faz `execv` de novo;
   - se o app oficial atualizou (`BundleCloner.isCurrent`), reconstrói a cópia;
   - prepara diretórios, *seed* (Cursor: marketplace e cores na barra de título; Grok: `update.mode`);
   - monta o ambiente (`CloneLaunchEnvironment`): tira `ELECTRON_RUN_AS_NODE`; no modo
     `fullHomeOverlay` troca `HOME` por uma "casa sobreposta" onde tudo é symlink para a casa real,
     menos `.cursor`, `.codex`, `.claude` e (ChatGPT) `Library/Application Support/OpenAI|Codex|com.openai.codex`;
     ChatGPT ganha `CODEX_HOME` e `CODEX_ELECTRON_USER_DATA_PATH`;
   - argumentos: `--user-data-dir`, `--extensions-dir`, `--use-mock-keychain` (a cópia re-assinada
     é outra identidade de código; sem isso o Keychain pediria senha a cada abertura);
   - Cursor usa um symlink curto `~/.lotsofagents/cursor-<slug>` (limite de 103 caracteres do socket);
   - **`LSSetDefaultHandlerForURLScheme(scheme, bundleIDdoClone)`** para cada esquema da receita:
     o último clone aberto vira o dono de `claude://` / `codex://`. O próprio comentário avisa:
     "o Claude retoma o esquema sozinho ao abrir, então o último aberto vence de qualquer jeito";
   - `execve` do binário real: mesmo PID, mesmo bundle, uma única identidade.
4. `RunningCloneDetector` descobre clones abertos lendo o argv de cada processo (`KERN_PROCARGS2`)
   e comparando `--user-data-dir`. A UI faz *polling* a cada 2 s.
5. `SignInCoordinator` ("modo login"): fecha os outros clones da mesma receita para o
   `claude://` cair no certo, e reabre depois. É a solução antiga para o problema que o
   `Links.cs` resolve no Windows.
6. `IconComposer`: ícone oficial rasterizado + véu de cor (38%) + etiqueta de texto embaixo;
   ou imagem personalizada; grava `.icns` via `iconutil`.
7. `CLIShimInstaller`: script opcional em `~/.local/bin/<receita>-<slug>`.

### 1.3 Notas que procurei no repositório

- **Não há nenhuma menção a `ASWebAuthenticationSession`** no repositório original (procurei em
  todos os `.swift`, `.md` e `.sh`). As únicas notas sobre login são as do `WRAPPER_ARCHITECTURE.md`,
  do `BundleCloner.swift` e do `main.swift` (o esquema volta pelo navegador; o clone se declara
  handler ao abrir) e o "modo login" do `SignInCoordinator` (`PRIVACY.md`, `LAUNCH.md`).
- Os testes (`TwoCursorsTests/main.swift`) verificam, entre outras coisas, que o clone mantém
  `CFBundleURLTypes` "para o retorno do login".

---

## 2. Mapa de arquivos: o que muda, o que é novo, o que sai

Legenda: **M** = muda · **N** = novo · **R** = removido/substituído · **=** = fica igual.

### 2.1 Núcleo (`Sources/AgentDockCore`, ex-`TwoCursorsCore`)

| Arquivo original | Ação | O que fazer | Contraparte Windows |
|---|---|---|---|
| `Paths.swift` | M | Renomear para `AgentDockPaths`. `appBundleIdentifier = "app.agentdock.mac"`, `productName = "AgentDock"`, raiz `~/Library/Application Support/AgentDock`. Novos: `settingsJSON`, `iconsDirectory`, `stampsDirectory`. Migração de `LotsOfAgents/` (ver 6.4). | `Profiles.cs` → `Paths` |
| `Profiles/Profile.swift` | M | `IconSpec` ganha `look: IconLook` (`.app/.agent/.letter/.image`), `mono: Bool`, `hidesBadge: Bool`; selo vira a **inicial** num círculo no canto (igual Windows), não mais texto livre embaixo. Decoder tolerante com o JSON antigo (`badge`, `showsBadge`, `customImagePNG` → `look = .image`). `Profile` ganha `desktopAlias: Bool` e **`bundleIdentifier` gravado** (para clones antigos manterem `app.lotsofagents.clone.*`). **Renomear não muda mais o slug** (hoje `ProfileDetailView` refaz o slug, o que troca o bundle ID e quebra o Dock). | `Profile` (`Look`, `Mono`, `HideBadge`, `DesktopShortcut`) |
| `Profiles/ProfileStore.swift` | M | Migração; `create` recusa nome duplicado com erro amigável (como `Onboarding.StyleStep`); `delete(removeData:)` também remove apelido na Mesa, ícone salvo e `lsregister -u`. | `ProfileStore` |
| — | N | `Settings.swift`: `hotkey`, `launchAtLogin`, `showsMenuBarIcon`, `onboarded`, `language` (`"en"`, `"pt"` ou vazio = sistema), `signInRouting: Bool`. Grava `settings.json`. | `Assets.cs` → `Settings` |
| `Recipes/AppRecipe.swift` | M | Novas receitas **VS Code** (`com.microsoft.VSCode`, esquema `vscode`) e **Windsurf/Devin** (`com.exafunction.windsurf`, esquema `windsurf`); IDs a confirmar. Mantém Grok Bot (não existe no Windows). Novos campos: `experimental`, `brandLogo` (nome do recurso), `signInLogPatterns`, `signInLogLocations(profile:)`, `forwardsURLViaAppleEvent`. `RecipeRegistry.all` na ordem do Windows: Claude, ChatGPT, Cursor, VS Code, Windsurf, Grok Bot. | `Recipes.cs` |
| `Recipes/AppStatus.swift` | = | — | `InstalledApp` |
| `Detection/InstalledAppDetector.swift` | M | Além de `/Applications` e `~/Applications`, tentar `NSWorkspace.urlForApplication(withBundleIdentifier:)` (app em outra pasta). Informar "Mac App Store" se existir `Contents/_MASReceipt`, senão "Download direto" (substitui o "Microsoft Store" do passo 2). | `AppDetector` |
| `Detection/GrokDetector.swift` | R | Os quatro `*Detector` viram um dicionário `[recipeID: AppStatus]` no modelo. | — |
| `Detection/ProcessArguments.swift` | = | Continua servindo para achar clones antigos (wrapper fino) e o `--user-data-dir`. | `Taskbar.RunningClones` |
| `Icons/IconComposer.swift` | M | Portar o `ComposeFor` do Windows: fundo da cor a 16%, anel na cor, ícone com margem de 14%, selo com a inicial no canto; `.letter` = bloco colorido com a inicial; `.agent` = rosto do mascote de cor mais próxima (`Assets.FaceNameFor`, por matiz); `.mono` = filtro de saturação 0 (Core Image `CIColorControls`). Mantém `writeICNS` e os truques de rasterização do ícone oficial. | `Icons.cs` → `IconComposer` |
| `Isolation/HomeOverlay.swift` | M (talvez) | Só se o spike mostrar que os logs do Claude/ChatGPT são compartilhados: isolar também `Library/Logs/<App>` por clone (ver 4.5). | `localappdata` privado |
| `Isolation/ProfileSeeder.swift` | M | Seed para VS Code/Windsurf igual ao Cursor (sem trocar o marketplace do VS Code). | — |
| `Launch/CloneLaunchEnvironment.swift` | = | — | `Launcher.cs` |
| `Launch/ProfileLauncher.swift` | M | `launch(_:url:)` para entregar um link (seção 4.4). Remover `SignInCoordinator` (substituído pelo roteador). `RunningCloneDetector` passa a usar primeiro `NSRunningApplication.runningApplications(withBundleIdentifier:)` (agora cada clone tem bundle ID próprio) e só depois o argv. | `Launcher.cs`, `Links.Forward` |
| `Wrappers/BundleCloner.swift` | M (pouco) | Prefixo novo do bundle ID; chaves `AgentDock*` no `Info.plist` com leitura de fallback das `TwoCursors*`. Decidir no spike se a cópia **mantém** `CFBundleURLTypes` (ver 4.3). | — (o Windows não copia o app) |
| `Wrappers/WrapperAppBuilder.swift` | M | Apelido na Mesa (`URL.bookmarkData(options: .suitableAsBookmarkFile)` + `writeBookmarkData`); `remove` desregistra no Launch Services; `locateLauncherBinary` procura `AgentDockLauncher`. | `Shortcuts` (atalhos `.lnk`) |
| `Wrappers/CLIShimInstaller.swift` | = | — | — |
| — | N | `Links/LinkRouter.swift`: esquema → receita, "quem pediu o login" (4.5), carimbos `last-launch-<receita>`/`auth-used-<id>`, encaminhamento. | `Links.cs` |
| — | N | `Links/SchemeOwnership.swift`: consultar/assumir o handler padrão, reassumir depois que um app oficial abre. | `Links.Register/IsActive` |
| — | N | `Links/SignInWatcher.swift`: observa logs (`DispatchSource` de arquivo) e a troca de app ativo (`NSWorkspace.didActivateApplicationNotification`). | `Links.LastAuthStart` |
| — | N | `Strings.swift` gerado (ver 5.2). | `L(en, pt)` espalhado |

### 2.2 App (`Sources/AgentDock`, ex-`TwoCursors`)

| Arquivo original | Ação | Substituído por |
|---|---|---|
| `TwoCursorsApp.swift` | M→R | `AgentDockApp.swift` (entrada com `@NSApplicationDelegateAdaptor`, `LSUIElement`), `AppHost.swift` (barra de menus, atalho, janelas, URLs), `AppModel.swift` (estado; sai o `Timer` de 2 s em favor de notificações do `NSWorkspace`). |
| `Views/ContentView.swift` | R | `Manager/ManagerWindow.swift`. O `SignInBanner` sai. |
| `Views/LandingView.swift` | R | `Onboarding/` (o "flutuar" dos ícones vira as animações dos agentes). Os estilos de botão `E2B*` viram `Design/PenButton.swift`. |
| `Views/CreateProfileSheet.swift` | R | Passos 2 e 3 do onboarding; `IconEditorView` vira `Design/StyleEditor.swift`, usado também pelo gerenciador. |
| `Views/ProfileListView.swift` | R | Lista do gerenciador. `ProfileIconView` fica (com prévia ao vivo). |
| `Views/ProfileDetailView.swift` | R | Editor ao vivo do gerenciador. Isolamento e CLI shim ficam numa seção "Avançado". |
| `Views/PrimaryInstallView.swift` | R | Linha "original" no seletor e no chooser de login. |
| — | N | `MenuBar/StatusItemController.swift` · `Hotkey/HotkeyCenter.swift` · `Picker/PickerPanel.swift` + `PickerView.swift` · `Onboarding/OnboardingWindow.swift`, `HelloStep`, `PickStep`, `StyleStep`, `ShortcutStep`, `TrailView.swift`, `AgentSprite.swift`, `SpeechBubble.swift` · `Links/LinkChooserPanel.swift`, `LinkSetupWindow.swift` · `Design/Theme.swift`, `PaperDots.swift`, `PenButton.swift`, `PenToggle.swift`, `Motion.swift`, `InkFx.swift` · `Manager/ManagerWindow.swift`, `CloneEditor.swift`, `SettingsPanel.swift`. |
| `Resources/` | M | `Assets.xcassets` não funciona bem em SwiftPM puro sem Xcode; usar pasta `Resources/` processada com PNGs @1x/@2x (ou PDF vetorial), `Localizable.xcstrings`, fonte de mão (ver 5.3). |

### 2.3 Launcher e testes

| Arquivo | Ação | O que fazer |
|---|---|---|
| `TwoCursorsLauncher/main.swift` | M | Renomear para `AgentDockLauncher`. `upgradeFrom…` procura o bundle `app.agentdock.mac` e, se não achar, o antigo `app.lotsofagents.macos`. **Tirar o `LSSetDefaultHandlerForURLScheme` incondicional**: só fazer se `settings.signInRouting == false` (modo legado). Gravar o carimbo `last-launch-<receita>` (equivale ao `Links.MarkLaunched`). |
| `TwoCursorsTests/main.swift` | M | Novos testes na seção 9. |
| `scripts/build-app.sh` | M | Nome, bundle ID, `LSUIElement = true`, `CFBundleURLTypes` (claude, codex, cursor, vscode, windsurf, sand), `CFBundleLocalizations = [en, pt-BR]`, copiar o executável `AgentDockLauncher`, fonte, recursos; dependência SPM `KeyboardShortcuts`. |

---

## 3. Equivalentes macOS de cada funcionalidade do Windows

### 3.1 App residente + barra de menus (`AppHost.cs` → `AppHost.swift` + `StatusItemController`)

- `LSUIElement = true`: sem ícone no Dock quando só está residente. Ao abrir onboarding ou
  gerenciador, `NSApp.setActivationPolicy(.regular)` + `NSApp.activate()`; volta para `.accessory`
  quando a última janela fecha (assim a janela aparece no Cmd-Tab enquanto está aberta).
- `NSStatusItem` com imagem *template* do espião (monocromática, 18 pt, a partir de `spy-icon.png`
  redesenhado em traço). Clique esquerdo abre o seletor; clique direito abre o menu, como a bandeja
  do Windows:
  `Abrir clones ⌃⇧Space` · `Novo clone…` · `Gerenciar clones…` · `Login dos clones…` · — · `Sair do AgentDock`.
- `MenuBarExtra` do SwiftUI não separa clique esquerdo/direito; usar `NSStatusItem` direto:

```swift
item.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
@objc func clicked(_ sender: NSStatusBarButton) {
    if NSApp.currentEvent?.type == .rightMouseUp { item.menu = menu; item.button?.performClick(nil); item.menu = nil }
    else { host.showPicker() }
}
```

- Instância única: o Launch Services já garante uma por bundle. Abrir o app de novo
  (`applicationShouldHandleReopen`) faz o que o `ShowEventName` faz no Windows: abre o seletor
  (ou o onboarding se ainda não terminou).
- "Iniciar com o Windows" → **"Abrir ao iniciar sessão"** com `SMAppService.mainApp.register()`
  (macOS 13+; aparece em Ajustes > Geral > Itens de Início). Sem `LaunchAgent` manual.
- "Ícone perto do relógio" → **"Ícone na barra de menus"**. Se desligado, o app continua acessível
  pelo atalho e reabrindo o app (Spotlight/Finder).
- Primeira abertura sem onboarding concluído: abre o onboarding. Se a pessoa fechar, mostrar um
  balão no item da barra de menus ("Fico aqui em cima. Clique em mim quando quiser seu primeiro clone.")
  usando um `NSPopover` pequeno com o desenho do espião, que é o equivalente ao `ShowBalloonTip`.

### 3.2 Atalho global (`AppHost.RegisterHotkey` → `HotkeyCenter`)

- Recomendação: biblioteca **KeyboardShortcuts** (sindresorhus, MIT, via SPM). Por baixo usa
  **Carbon `RegisterEventHotKey`**, que **não pede permissão de Acessibilidade**. Também guarda o
  atalho em `UserDefaults` e avisa quando ele colide com atalhos do sistema ou do menu.
- Alternativa sem dependência: `RegisterEventHotKey` + `InstallEventHandler` direto (~80 linhas).
  Não usar `NSEvent.addGlobalMonitorForEvents`, que exige Acessibilidade e não "consome" a tecla.
- Padrão proposto: **⌃⇧Space** (paridade com Ctrl+Shift+Space). Evitar ⌃Space e ⌃⌥Space (fontes
  de entrada) e ⌘Space (Spotlight).
- Lista de reservados no gravador (equivale ao `Onboarding.Reserved`): ⌘Space, ⌃Space, ⌃⌥Space,
  ⌘Tab, ⌘\`, ⌘Q, ⌘W, ⌘H, ⌘M, ⌘⇧3/4/5, ⌃⌘Q, ⌃⌘F, ⌥⌘Esc, ⌃←/→/↑/↓. Exigir pelo menos um
  modificador além de ⇧.
- O gravador do passo 4 é **desenhado por nós** (teclas em "capinhas" com sombra de caneta, como no
  Windows): captura com `NSEvent.addLocalMonitorForEvents(matching: .keyDown)` enquanto grava e
  salva com `KeyboardShortcuts.setShortcut(_:for:)`. O `KeyboardShortcuts.Recorder` pronto não
  combina com o estilo.

```swift
extension KeyboardShortcuts.Name {
    static let picker = Self("picker", default: .init(.space, modifiers: [.control, .shift]))
}
KeyboardShortcuts.onKeyUp(for: .picker) { AppHost.shared.togglePicker() }
```

### 3.3 Seletor flutuante (`Picker` → `PickerPanel`, `NSPanel`)

- `NSPanel` sem borda, `styleMask: [.borderless, .nonactivatingPanel]`, subclasse com
  `canBecomeKey = true` (para digitar na busca sem roubar o app da frente), `level = .floating`,
  `collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]`,
  `hidesOnDeactivate = false`, fundo transparente com `NSHostingView` do SwiftUI.
- Posição: monitor onde está o ponteiro (`NSEvent.mouseLocation` → `NSScreen`), centralizado na
  horizontal, a 28% do topo da área visível (igual Windows).
- Fecha em `windowDidResignKey`, Esc, ou depois de escolher. No Mac não precisamos do truque
  `AttachThreadInput`/"retomar foco por 700 ms" do Windows.
- Conteúdo idêntico: campo de busca com lupa e "Esc", linhas com ícone do clone, nome, número 1–9,
  ↑/↓/Enter, números só quando a busca está vazia, rodapé "+ Novo clone" / "Gerenciar". Linha de
  prévia com selo "novo" quando aberto pelo botão "Testar" do passo 4.
- Clone aberto: `NSRunningApplication.activate()`; fechado: `ProfileLauncher.launch`.
- Animação de entrada: opacidade 0→1 em 180 ms + escala 0,94→1 com mola (seção 5.4), âncora em
  (0,5; 0,3).

### 3.4 Onboarding em SwiftUI (`Onboarding.cs` + `Trail.cs`)

Janela `NSWindow` 920×720 (mínimo 820×640), título oculto, fundo do tema. Layout igual: palco à
esquerda (papel pontilhado, agentes, balão de fala, camada de efeitos), texto à direita com a pílula
EN/PT no topo, trilha de pegadas embaixo (128 pt de altura).

| Passo | Windows | macOS |
|---|---|---|
| 1 Olá | 3 rostos (roxo, azul, verde) com entrada escalonada, *idle* (flutua/inclina), hover com fala própria e marcas de tinta, clique = pulo com amassado + explosão | Igual. `AgentSprite` com `.onHover`, `.keyframeAnimator` (macOS 14) para amassar/pular e balançar, `TimelineView` só para o *idle*. Falas iguais (EN/PT). |
| 2 Escolher app | Lista dos apps encontrados (ícone, "Microsoft Store · vX", tags "N clones"/"Encontrado"), "Mais agentes que dá para clonar (7)" com logos oficiais, "Procurar de novo" | Igual, com "Mac App Store"/"Download direto". VS Code e Windsurf/Devin são receitas reais no Mac: aparecem na lista se instalados; no expansor só aparecem os não instalados ("Compatível · Baixar ↗"). Kiro, Antigravity, Trae, Perplexity, Gemini como "Em breve". Grok Bot aparece se instalado. |
| 3 Personalizar | Nome com prefixo do app, chips, 8 cores + cor livre, P&B, Visual (logo do app/agente/inicial/imagem), atalho na Área de Trabalho, selo com inicial; prévia ao vivo grande + barra de tarefas + menu Iniciar | Igual. Cor livre com `ColorPicker`; imagem com `fileImporter` (PNG/JPEG/HEIC/ICNS). "Atalho na Área de Trabalho" → **"Criar atalho na Mesa"** (apelido do Finder). Prévia: ícone grande, **Dock** com bolinha de "aberto", **Cmd-Tab** e linha do **Spotlight** ("Aplicativos · AgentDock") no lugar de barra de tarefas/Iniciar. |
| 4 Atalho | Gravador, "Testar" abre o seletor com prévia, "Iniciar com o Windows", "Ícone perto do relógio", "Criar e abrir" | Igual com os nomes do Mac. Ao terminar, a criação roda em segundo plano (cópia APFS + assinatura + `lsregister`, alguns segundos): o botão mostra "Montando Claude Trabalho…" e o espião caminha até o fim da trilha; depois explosão e "Missão cumprida!". |

Depois do onboarding (igual `AppHost.OpenWizard`): se a receita tem esquema e o roteamento ainda
não está ativo, abre o cartão "Ativar login" (4.7) e só então abre o clone.

**Trilha (`TrailView`)**: o caminho é o mesmo SVG
`M44 70 C134 30 206 98 278 66 S408 32 480 62 S612 98 712 62` num canvas de 756×118, escalado.
O SwiftUI não tem `getPointAtFractionLength`: amostrar as 3 cúbicas (o `S` reflete o controle
anterior) em ~1000 pontos, montar uma tabela de comprimento acumulado e interpolar. Pegadas: 27 pares
de elipses ao longo do caminho, rotacionadas pela tangente, que aparecem com mola quando o andador
passa. Paradas: elipses 38×15 que crescem 1,35× no hover; paradas já feitas são clicáveis (voltar).
O andador anda 1100 ms com *ease-in-out* quadrático e quica (`|sin(6πk)|·5·(1−k)`), espelhado se
anda para trás.

### 3.5 Gerenciador (`Manager.cs` → `ManagerWindow`)

- Janela SwiftUI (`Window` com id) com `NavigationSplitView`: lista de clones à esquerda (ícone,
  nome, "aberto agora" com bolinha), editor ao vivo à direita.
- Topo do editor: ícone 104 pt com prévia ao vivo, nome, "Claude · aberto agora · criado em…",
  botões **Abrir/Mostrar**, **Pasta de dados** (`NSWorkspace.activateFileViewerSelecting`).
- Cartão "Aparência" = `StyleEditor` (o mesmo do passo 3). Salvar reconstrói o `.app` do clone.
  Se o clone estiver aberto, avisar: "Vale na próxima vez que ele abrir" (o `BundleCloner` não troca
  um bundle em uso).
- Cartão "Avançado": isolamento (do `ProfileDetailView` original), CLI shim, bundle ID, caminhos.
- Apagar: duas opções, "Remover da lista (manter dados)" e "Apagar tudo" (pede para fechar o clone
  antes, como no Windows). Confirmação com `confirmationDialog`. Mandar para o Lixo
  (`FileManager.trashItem`) em vez de apagar de vez.
- Painel "Ajustes": atalho do seletor (gravador), abrir ao iniciar sessão, ícone na barra de menus,
  idioma (Sistema/EN/PT), "Login dos clones" (abre o cartão 4.7), versão e créditos MIT.
- Estado "aberto" em tempo real: `NSWorkspace.didLaunchApplicationNotification` /
  `didTerminateApplicationNotification` filtrando o prefixo de bundle dos clones. Nada de polling.

### 3.6 Ícone próprio por clone no Dock (`Taskbar.cs` + `Icons.cs`)

O Windows precisou de um vigia por clone para marcar cada janela com um AppUserModelID. **No Mac
isso já está resolvido pelo `BundleCloner`**: bundle ID único + `AppIcon.icns` próprio + `execve` no
mesmo processo. O original documenta por que a primeira tentativa (wrapper fino com `posix_spawn`)
não bastou para Claude e ChatGPT: o filho se registrava com o bundle oficial. O que muda:

- O ícone passa a seguir o `IconComposer` novo (anel + selo de inicial, visuais, P&B).
- "Atalho na Área de Trabalho" → apelido do Finder na Mesa (opcional). Fixar no Dock fica com o
  usuário ("Manter no Dock"): mexer em `com.apple.dock persistent-apps` + `killall Dock` é invasivo.
  Se for feito um dia, só com pedido explícito.
- O cache de ícones do Dock: o original já faz `touch` + `lsregister -f` + remove `Icon\r`. Manter.
  Diferente do Windows, não precisamos colocar um hash do ícone no ID.
- Título da janela: o Windows renomeia a janela para "Claude Trabalho — …". No Mac o nome do app
  na barra de menus já vem do `CFBundleDisplayName`; não mexer nas janelas de outro processo.

---

## 4. Roteamento do login no macOS (`Links.cs` + `LinkSetup.cs`)

### 4.1 O problema, no Mac

Os apps de IA abrem o navegador para o login e recebem a resposta por um link (`claude://…`,
`codex://…`, `cursor://…`, `vscode://…`). O macOS entrega o link ao **handler padrão** do esquema.
O original resolve "pela última abertura": cada clone se declara handler ao abrir. Isso falha
quando dois clones estão abertos e o login começa no que abriu antes, e quando o app oficial abre
depois e retoma o esquema.

### 4.2 Desenho proposto: o AgentDock vira o handler e repassa

Igual ao Windows:

1. O `Info.plist` do AgentDock declara `CFBundleURLTypes` para `claude`, `codex`, `cursor`,
   `vscode`, `windsurf` e `sand`.
2. O AgentDock se torna o handler padrão de cada esquema que tem clones (4.3).
3. Ao receber um link (`application(_:open:)`):
   - URL de teste `<esquema>://agentdock-setup/` → avisa o cartão de ativação e termina;
   - receita sem clones → repassa para o app oficial;
   - **um clone abriu o navegador para login nos últimos 10 minutos e essa vez ainda não foi usada**
     (4.5) → repassa direto para ele, sem perguntar;
   - senão → painel **"Entrar com qual agente?"** (original + clones, o clone aberto há menos de
     30 min já vem selecionado, 1–9, ↑/↓, Enter, Esc).

```swift
func application(_ app: NSApplication, open urls: [URL]) {
    for url in urls { LinkRouter.shared.handle(url) }   // mesmo fluxo do Links.Handle
}
```

4. Repassar (4.4): `NSWorkspace.shared.open([url], withApplicationAt: cloneAppURL, configuration:)`.

### 4.3 Virar o handler padrão (e continuar sendo)

- API moderna: `NSWorkspace.shared.setDefaultApplication(at: agentDockURL, toOpenURLsWithScheme: "claude")`
  (macOS 12+). A antiga `LSSetDefaultHandlerForURLScheme` (que o original usa) está obsoleta desde o
  macOS 12, mas funciona.
- **O macOS pode pedir confirmação ao usuário.** Para `http`/`https` sempre aparece o diálogo
  "Usar X como navegador padrão?". Para esquemas próprios isso **precisa ser verificado** no 14, 15 e
  26. O cartão "Ativar login" (4.7) é desenhado para os dois casos: se houver diálogo, ensinamos qual
  botão clicar; se não houver, o cartão só confirma.
- Consultar o dono atual: `NSWorkspace.shared.urlForApplication(toOpen: URL(string: "claude://x")!)`.
- **Quem pode tirar o esquema da gente:**
  - o Claude oficial (e outros Electron) chama `app.setAsDefaultProtocolClient` ao abrir. O
    comentário do original diz que o Claude retoma o esquema;
  - as cópias (clones) são o mesmo binário: também vão tentar se declarar ao abrir;
  - o próprio launcher original (vamos desligar isso, ver 2.3).
- Estratégia: o `SchemeOwnership` observa `didLaunchApplicationNotification` dos apps da receita e
  dos clones e, ~2 s depois, se o dono mudou, reassume em silêncio. **Só é viável se reassumir não
  mostrar diálogo.** Se mostrar, use o plano B abaixo.
- Teste do spike: tirar `CFBundleURLTypes` da cópia impede o clone de se declarar? Se sim, a
  `BundleCloner` passa a removê-lo (sobra só o app oficial para vigiar). O Apple Event `GURL`
  enviado com `open(_:withApplicationAt:)` deve chegar mesmo sem a declaração, mas isso também
  precisa ser confirmado.

**Plano B: entregar "na hora certa" (sem roteador).** É a evolução do mecanismo atual, que já
funciona sem diálogo no original. No momento em que o `SignInWatcher` detecta que o clone X abriu o
navegador para login (4.5), o AgentDock aponta o esquema para o bundle ID de X. O link chega direto
nele. Não tem chooser; quando a detecção falha, cai no comportamento antigo ("vence o último
aberto"). O Plano B também serve como modo de compatibilidade se o usuário recusar o diálogo.

### 4.4 Repassar o link para o clone

- Clone aberto: `open([url], withApplicationAt:)` manda o Apple Event `GURL` ao processo; o
  Electron dispara `open-url`. Para receitas VS Code (Cursor/VS Code/Windsurf) isso também funciona
  pelo mesmo evento.
- **Clone fechado (a verificar):** o clone abre pelo `AgentDockLauncher`, que faz `execve`. Não
  sabemos se o evento de abertura com URL sobrevive ao `execve` antes do `NSApplication` do Electron
  existir. Se não sobreviver: abrir o clone, esperar `NSRunningApplication.isFinishedLaunching` (com
  limite de 20 s) e então mandar o link. Alternativa: o launcher lê o URL do evento inicial e passa
  como argumento (`-- <url>`), como o Windows faz em `Links.UrlArgs`.
- Original (sem clone escolhido): `open([url], withApplicationAt: appOficialURL)`.

### 4.5 "Quem pediu o login?": detecção no Mac

O Windows lê o fim (256 KB) do `logs\main.log` de cada clone e procura a última linha com
`Using system browser for: /login`, `login/app-google-auth` ou `Opening external .*login`, com
data `yyyy-MM-dd HH:mm:ss` nos últimos 10 min e ainda não usada (`auth-used-<id>.txt`).

No Mac, **onde fica esse log é a primeira pergunta do spike**:

| Candidato | Quando vale | Como verificar |
|---|---|---|
| `<user-data-dir>/logs/main.log` | se o Claude grava o log dentro do `userData` (é o que acontece no Windows) | abrir um clone, fazer login, `ls -la <Profiles/<UUID>/user-data>/logs` |
| `~/Library/Logs/Claude/main.log` | padrão do Electron/electron-log no Mac (`os.homedir()/Library/Logs/<nome do app>`) | `tail -f ~/Library/Logs/Claude/main.log` enquanto um clone inicia o login |
| `<home sobreposta>/Library/Logs/…` | clones com `fullHomeOverlay` (ChatGPT), se o log usa `$HOME` | conferir se o caminho resolve para a casa real (é symlink) |
| Logs do ChatGPT/Codex | desconhecido | `lsof -p <pid do clone> \| grep -i log` |
| Cursor/VS Code/Windsurf: `<user-data-dir>/logs/<timestamp>/main.log` (+ `exthost`) | já é por clone | procurar a linha de abertura do login do GitHub/Microsoft/Cursor |

A ferramenta definitiva do spike: `lsof -p <pid>` em cada processo de clone mostra exatamente qual
arquivo de log ele tem aberto.

**Se o log do Claude for compartilhado** (`~/Library/Logs/Claude`), não dá para saber o clone pelo
arquivo. Ordem de alternativas:

1. **Histórico de app ativo (nativo, sem log):** o `SignInWatcher` guarda a sequência de
   `didActivateApplicationNotification`. Quando o navegador padrão é ativado e o app ativo logo
   antes (≤ 3 s) era um clone, ele é o "quem pediu". Os clones têm bundle ID próprio, então isso é
   barato e confiável para o caso comum (clicar "Entrar" no clone abre o navegador na frente).
2. Isolar `Library/Logs/Claude` por clone na casa sobreposta (`HomeOverlay`) e, se o Claude
   respeitar `HOME` para logs, cada clone passa a ter o seu. Custo: Claude em modo
   `fullHomeOverlay`; precisa de teste com o Claude Code embutido.
3. Linha nova no log compartilhado + qual clone estava ativo naquele segundo.
4. Carimbo "aberto há menos de 30 min" só para **pré-selecionar** no chooser (nunca para mandar
   sem perguntar).

Implementação: em vez de ler o log só quando o link chega (Windows), observar com
`DispatchSource.makeFileSystemObjectSource(..., eventMask: [.write, .extend])` e registrar
`(clone, horário)` assim que a linha aparece. Isso serve ao roteador (4.2) e ao Plano B (4.3).
Os padrões de linha ficam na receita (`signInLogPatterns`) para ajustar sem mexer no roteador.

### 4.6 `ASWebAuthenticationSession` e outros fluxos que fogem do problema

- O repositório original **não tem nenhuma nota** sobre `ASWebAuthenticationSession`.
- Se um app usa `ASWebAuthenticationSession` com `callbackURLScheme`, a resposta volta **dentro do
  próprio processo**, sem passar pelo handler padrão do Launch Services. Esse fluxo não precisa de
  roteamento, e é por isso que alguns logins "simplesmente funcionam" em clones.
- O Claude Desktop é Electron, que não usa essa API sozinho. A linha `Using system browser for: /login`
  no Windows indica navegador do sistema + `claude://`. **Verificar no Mac:** o login abre o Safari
  ou navegador padrão (precisa de roteamento) ou uma folha/janela do sistema (não precisa)? Testar
  e-mail, Google e SSO separadamente.
- ChatGPT/Codex: a CLI do Codex faz login com um servidor local (`localhost:1455`). Se o app
  desktop fizer o mesmo, **não há esquema a rotear**, mas dois clones fazendo login ao mesmo tempo
  disputariam a porta. Verificar.
- Cursor/VS Code: o retorno é `cursor://…` / `vscode://vscode.github-authentication/did-authenticate…`.
  Roteamento necessário.

Saída do spike: uma tabela "app × método de login × precisa rotear? × onde está o log × padrão".

### 4.7 Cartão "Ativar login" (`LinkSetup.cs` → `LinkSetupWindow`)

Mesmo cartão (espião pensando → comemorando, 3 passos, nota de privacidade com cadeado, "Agora não"
/ "Ativar" / "Tentar de novo" / "Concluir", balanço do espião, explosão no sucesso):

1. "Ativar" → `setDefaultApplication(at:toOpenURLsWithScheme:)` para o esquema da receita.
2. Se o macOS mostrar diálogo, o passo 2 do cartão mostra uma réplica do botão a clicar ("Usar
   AgentDock"), como o `DialogMock` do Windows.
3. Confirmação: conferir com `urlForApplication(toOpen:)` e mandar `<esquema>://agentdock-setup/`.
   Quando o próprio AgentDock recebe o link, o cartão fica verde. Só mandar o link de teste se o
   dono já for o AgentDock, senão ele abriria o Claude oficial.
4. Falhou em 25 s → mensagem com o que fazer + botão para os Ajustes do Sistema, se houver um
   caminho útil. No Mac não existe tela de "apps padrão" para esquemas próprios, então o plano é
   "Tentar de novo" ou ativar o Plano B.

No Mac os 3 passos ficam mais curtos que no Windows (não há "escolha na lista + marque Sempre").
O texto final depende do spike.

---

## 5. Recursos compartilhados, i18n e linguagem visual

### 5.1 Estrutura de repositório

Recomendado: **monorepo `agentdock/`**

```
agentdock/
  shared/
    mascot/      face-{blue,green,purple}, spy-{icon,wave,think,walk,celebrate,trio}  (PNG 2x + fonte Canva)
    logos/       claude, chatgpt, cursor, vscode, devin, kiro, antigravity, trae, perplexity, gemini
    i18n/        strings.json   { "picker.empty": { "en": "...", "pt": "..." }, ... }
    design/      tokens.json    cores claro/escuro, raios, espessuras, durações, molas
    prototypes/  onboarding.html, screen-*.html, lot-styles.html (hoje em lots-of-agents-windows/docs)
  windows/       (lots-of-agents-windows atual)
  mac/           (fork do lots_of_agents)
  scripts/sync-shared.{ps1,sh}   copia/gera recursos para cada plataforma
```

Se os repositórios precisarem ficar separados, use `shared/` como submódulo git nos dois.
`LICENSE` do Mac mantém o aviso MIT do Carl Lippert e soma o nosso. O "Sobre" e o README dão
os créditos.

### 5.2 Idiomas (EN + PT-BR)

- Hoje o Windows usa `L("en", "pt")` em cada tela, com troca ao vivo pela pílula EN/PT. No Mac
  vamos manter a troca ao vivo, e é isso que define a abordagem:
  - **Fonte única:** `shared/i18n/strings.json` (chave → en/pt). Extrair os pares do C# atual
    (Onboarding, AppHost, Picker, Manager, Links, LinkSetup) é trabalho mecânico (~250 textos).
  - **Geração:** `scripts/gen-strings` gera `Strings.swift` (funções tipadas que leem o idioma
    atual de `Settings.language` ou do sistema) e `Localizable.xcstrings` (para textos que o sistema
    lê: `InfoPlist` — nome, descrições de uso — e o menu do app).
  - SwiftUI observa `@AppStorage("language")`, então a pílula troca tudo na hora, como no Windows.
  - Plurais ("1 clone"/"2 clones") com uma função de plural simples para EN/PT.
- Mais tarde o Windows pode consumir o mesmo JSON (fora deste plano).

### 5.3 Linguagem visual: caneta, papel pontilhado, sombra dura

Portar os *tokens* do `Ui.cs → Theme.Init` para `Theme.swift` (seguindo
`NSApp.effectiveAppearance`):

| Token | Claro | Escuro |
|---|---|---|
| `win` | `#fbfaf7` | `#1d1c1a` |
| `paper` | `#fffdf8` | `#262420` |
| `line` | `#e4dfd5` | `#36322c` |
| `ink` / `pen` | `#1f1c19` | `#f3efe9` |
| `muted` | `#6c665e` | `#a69e93` |
| `soft` | `#f1ede6` | `#2c2925` |
| `card` | `#ffffff` | `#24221f` |
| `accent` / `onAccent` | `#3a6ff0` / `#ffffff` | `#7aa2ff` / `#0c1220` |
| `trail` | `#cfc6b8` | `#4d473f` |
| `ok` / `warn` | `#1f9d55` / `#b7791f` | `#4cc985` / `#e0a84a` |
| `dot` | `#ebe5da` | `#34302b` |

- **Papel pontilhado:** padrão de 18 pt com ponto de raio 1,2 (`Canvas` ou `ImagePaint` de um tile).
- **Visual limpo (decidido depois deste plano, já aplicado no Windows):** nada de sombra dura de
  caneta, contorno preto, rótulos inclinados ou fonte manuscrita. Botões lisos com raio 12
  (primário com cor de destaque, secundário cinza suave), cartões com linha fina de 1 pt, sombras
  suaves só em janelas flutuantes, cinzas neutros. O mascote continua no estilo de caneta; o resto da
  interface não. Ver `Theme`/`Ui` em `src/Ui.cs` (cores claras e escuras).
- **Marcas de tinta, sem estrelinhas:** `InkFx.marks` (traços curtos radiais, os "\ | /" da arte do
  espião), `glint` (reflexo nos óculos). A comemoração usa o mesmo confete discreto do Windows.
- **Tipografia:** SF Pro para texto e títulos (pesos Regular/Medium/Semibold, sem ExtraBold) e SF Mono
  para as teclas. Sem fonte de mão.- Mascotes: hoje são PNG. Para nitidez no Retina, exportar 2× (≥ 2× o maior tamanho de tela:
  rostos 336 px, poses 500 px) ou, melhor, PDF vetorial a partir das fontes do Canva.

### 5.4 Movimento (estilo transitions.dev)

| Windows (`Ui.cs`) | SwiftUI |
|---|---|
| `Spring()` = `BackEase(0,6)` | `.spring(response: 0.42, dampingFraction: 0.72)` |
| `Bounce()` = `ElasticEase(2, 5)` | `.spring(response: 0.5, dampingFraction: 0.45)` (ou `.bouncy(extraBounce: 0.2)`) |
| `Out()` = cúbica | `.easeOut(duration:)` |
| `Swap` (desfoca 7 + some 150 ms, troca, volta 220 ms) | `Transition` própria: `.modifier(active: Blur(7)+opacity 0, identity: …)` com `.asymmetric` |
| amassar/pular, balançar, `Shake` | `.keyframeAnimator` (macOS 14) |
| `Ui.Reduced` | `@Environment(\.accessibilityReduceMotion)` → durações ~0, sem partículas |

---

## 6. Estrutura do projeto Mac

### 6.1 Pacote

```
Package.swift            name "AgentDock", macOS 14
  AgentDockCore          (ex-TwoCursorsCore)          AppKit, CoreGraphics, CoreImage
  AgentDock              (app)                        SwiftUI, AppKit, Carbon; dep KeyboardShortcuts
  AgentDockLauncher      (ex-TwoCursorsLauncher)      AppKit
  AgentDockTests         (executável de testes)
Sources/AgentDock/
  App/        AgentDockApp, AppHost, AppModel
  MenuBar/    StatusItemController
  Hotkey/     HotkeyCenter, HotkeyRecorderView
  Picker/     PickerPanel, PickerView
  Onboarding/ OnboardingWindow, HelloStep, PickStep, StyleStep, ShortcutStep, TrailView, AgentSprite, SpeechBubble
  Manager/    ManagerWindow, CloneList, CloneEditor, SettingsPanel
  Links/      LinkChooserPanel, LinkSetupWindow
  Design/     Theme, PaperDots, PenButton, PenToggle, Motion, InkFx, StyleEditor
  Resources/  mascot/, logos/, fonts/, Localizable.xcstrings, AppIcon.icns, MenuBarIcon.pdf
Sources/AgentDockCore/
  (atuais) + Settings.swift, Links/{LinkRouter, SchemeOwnership, SignInWatcher}.swift, Strings.swift
```

Manter SwiftPM + `build-app.sh` (o original compila sem Xcode, só com as Command Line Tools).

### 6.2 Info.plist do AgentDock (gerado no `build-app.sh`)

`CFBundleIdentifier = app.agentdock.mac`, `CFBundleName/DisplayName = AgentDock`, `LSUIElement = true`,
`LSMinimumSystemVersion = 14.0`, `CFBundleURLTypes` com os esquemas da 4.2,
`CFBundleLocalizations = [en, pt-BR]`, `NSHumanReadableCopyright`.

### 6.3 Assinatura

Igual ao original: ad-hoc por padrão; Developer ID + notarização para distribuir (`docs/NOTARIZE.md`).
O `SMAppService` e a troca de handler padrão funcionam com ad-hoc; confirmar se a notarização muda
algo no diálogo da 4.3.

### 6.4 Renomeação e migração (de "Lots of Agents" para "AgentDock")

- Na primeira execução: se `~/Library/Application Support/LotsOfAgents` existir e `AgentDock` não,
  mover (ou copiar e deixar uma nota). Atualizar `TwoCursorsCatalog` dentro de cada clone na
  próxima reconstrução.
- Clones existentes **mantêm o bundle ID antigo** (`profile.bundleIdentifier` gravado). Assim
  o Dock e o `--use-mock-keychain` não se perdem. Clones novos usam `app.agentdock.clone.<receita>.<slug>`.
- Launcher novo lê chaves `AgentDock*` e cai para `TwoCursors*`.
- O launcher dos clones antigos procura o app pelo bundle ID antigo para se atualizar: manter
  um fallback por um tempo ou forçar a reconstrução de todos os clones na primeira abertura do
  AgentDock (o original já faz isso com `refreshStaleWrappers`).

---

## 7. Marcos, em ordem, com esforço aproximado (1 pessoa)

| # | Marco | Conteúdo | Esforço |
|---|---|---|---|
| M0 | **Spike num Mac real** | Responder 4.3–4.6: log por clone ou compartilhado (`lsof`), diálogo do `setDefaultApplication` para esquemas próprios (14/15/26), Claude oficial e clones retomando o esquema, `GURL` para clone fechado através do `execve`, método de login de Claude/ChatGPT/Cursor/VS Code, IDs de VS Code/Windsurf/Devin. Sair com a tabela da 4.6 e a escolha roteador × Plano B. | 1–2 d |
| M1 | Renomear e migrar | Alvos, bundle IDs, caminhos, chaves do plist, migração 6.4, scripts. Nenhuma mudança de comportamento; testes antigos passando. | 1–2 d |
| M2 | Núcleo novo | `Settings`, `IconSpec` novo + `IconComposer` (visuais, P&B, selo), receitas VS Code/Windsurf, nome sem mudar slug, apelido na Mesa, detecção por bundle ID, estado "aberto" por notificações. | 2–3 d |
| M3 | Base de design | `Theme`, papel pontilhado, `PenButton`, `PenToggle`, `SpeechBubble`, `Motion`, `InkFx`, fonte de mão, mascotes 2×, `Strings` gerado + EN/PT. | 2–3 d |
| M4 | Residente | `LSUIElement`, `NSStatusItem` + menu, `HotkeyCenter`, `PickerPanel` com busca/teclado/prévia, `SMAppService`, reabrir = seletor. | 2–3 d |
| M5 | Onboarding | 4 passos, agentes com hover/idle/clique, trilha de pegadas, prévia ao vivo (Dock/Cmd-Tab/Spotlight), gravador de atalho, criação em segundo plano com progresso. | 5–7 d |
| M6 | Gerenciador | Lista + editor ao vivo, abrir/mostrar/pasta, apagar (manter dados/tudo), ajustes, avançado. Remove as telas antigas. | 3–4 d |
| M7 | Login | `LinkRouter`, `SchemeOwnership`, `SignInWatcher`, chooser, cartão "Ativar login", ajuste do launcher; ou Plano B, conforme M0. | 4–6 d |
| M8 | Acabamento e entrega | Modo escuro, Reduzir movimento, VoiceOver nos controles desenhados, ícone do app, README/PRIVACY em EN+PT, DMG notarizado, QA completo (seção 9). | 3–4 d |

**Total: ~23–34 dias úteis (≈ 5–6 semanas).** M0 vem primeiro porque pode mudar o M7 e
pequenos detalhes do M5 (texto do passo final) e do M2 (`CFBundleURLTypes` nas cópias).
M3 e M4 podem andar em paralelo com o M2.

---

## 8. Riscos e incógnitas

| Risco | Impacto | Mitigação |
|---|---|---|
| `setDefaultApplication` mostra diálogo para esquemas próprios, e reassumir também | roteador incômodo ou inviável | Plano B (4.3): entrega na hora certa com `LSSetDefaultHandlerForURLScheme`, que o original já usa |
| Claude oficial/cópias retomam o esquema a cada abertura | links indo para o lugar errado | vigiar aberturas e reassumir; testar remover `CFBundleURLTypes` das cópias |
| Log do Claude no Mac é compartilhado entre clones | "quem pediu" não funciona pelo log | histórico de app ativo; isolar `Library/Logs/Claude`; chooser como rede de segurança |
| Link não chega a um clone fechado (por causa do `execve`) | login perdido na primeira vez | abrir, esperar, mandar; ou passar o URL como argumento |
| Login por `localhost` (Codex) | nada a rotear, mas clones simultâneos brigam pela porta | avisar "um login por vez"; nada mais a fazer |
| Atualização do app oficial muda a estrutura (helpers, Sparkle, entitlements) | clone não abre | o original já reconstrói por versão; manter testes de *fixture*; mensagem clara + "Reconstruir" no gerenciador |
| Gatekeeper/AMFI em versões novas do macOS rejeitar cópias re-assinadas ad-hoc | clones param de abrir | testar no macOS 26 no M0; acompanhar o upstream |
| Atalho já usado por outro app | atalho "não funciona" | `KeyboardShortcuts` avisa conflitos; mensagem no item da barra de menus, como o balão do Windows |
| Logos oficiais (marcas registradas) | questão legal | usar só para identificar o app, sem sugerir parceria; manter "não afiliado" |
| (removido: sem fonte de mão) | | |
| Bundle IDs/esquemas de VS Code, Windsurf, Devin, Grok mudarem | receita não acha o app | detectar por nome também; manter a lista fácil de atualizar |

---

## 9. Checklist de testes

### 9.1 Automáticos (`swift run AgentDockTests`)

- [ ] `IconSpec` decodifica JSON antigo (`badge`, `showsBadge`, `customImagePNG`) e novo (`look`, `mono`, `hidesBadge`).
- [ ] Renomear clone mantém slug, bundle ID e pasta de dados.
- [ ] Nome duplicado na mesma receita é recusado; em receitas diferentes é aceito.
- [ ] Migração `LotsOfAgents/` → `AgentDock/` com catálogo e perfis; clones antigos mantêm bundle ID.
- [ ] `FaceNameFor(hex)` escolhe o rosto certo pela matiz (mesmos limites do `Assets.cs`).
- [ ] `IconComposer` gera `.icns` válido para os 4 visuais, com e sem P&B/selo.
- [ ] `LinkRouter`: esquema → receita; URL de teste reconhecida; sem clones → oficial.
- [ ] "Quem pediu": linhas de log de exemplo (timestamps dentro/fora de 10 min, já usadas, dois clones) → escolha correta e carimbo `auth-used` gravado.
- [ ] Amostragem da trilha: as 4 paradas caem nos nós do SVG (erro < 1 pt).
- [ ] Validação do atalho: sem modificador → recusa; reservados → recusa.
- [ ] Os testes do original continuam passando (bundle clonado, `HomeOverlay`, ChatGPT forçado em isolamento total).

### 9.2 Manuais (macOS 14, 15 e 26; Apple Silicon e Intel se possível; claro e escuro; EN e PT)

Instalação e residente
- [ ] Primeira abertura mostra o onboarding; fechar no meio deixa o ícone na barra de menus com o balão.
- [ ] Sem ícone no Dock quando residente; com janela aberta, aparece no Cmd-Tab.
- [ ] "Abrir ao iniciar sessão" liga/desliga e aparece nos Itens de Início.
- [ ] Ícone da barra de menus desligado: atalho e reabrir o app ainda funcionam.

Onboarding
- [ ] Hover em cada rosto: fala certa, marcas de tinta, os outros se inclinam; clique = pulo.
- [ ] Passo 2 lista só apps instalados; "Procurar de novo" acha um app instalado depois; "Mais agentes" abre o site.
- [ ] Passo 3: prévia muda ao vivo com nome, cor, cor livre, P&B, 4 visuais, selo; imagem própria funciona; atalho na Mesa criado.
- [ ] Passo 4: gravador aceita/recusa combinações; "Testar" abre o seletor com a linha "novo".
- [ ] Trilha: anda para frente e para trás, pegadas aparecem/somem, paradas feitas são clicáveis.
- [ ] Pílula EN/PT troca tudo na hora, inclusive a trilha.
- [ ] "Reduzir movimento" ligado: sem partículas, transições instantâneas.
- [ ] "Criar e abrir": progresso durante a cópia; o clone abre com nome e ícone próprios no Dock, Cmd-Tab, Spotlight e barra de menus.

Seletor
- [ ] Atalho abre o seletor no monitor do ponteiro, em qualquer Espaço e sobre app em tela cheia.
- [ ] Busca, ↑/↓, Enter, 1–9, Esc; perder o foco fecha.
- [ ] Clone aberto vem para a frente; fechado abre.

Gerenciador
- [ ] Estado "aberto agora" muda ao abrir/fechar clones sem atraso visível.
- [ ] Editar aparência com o clone fechado → novo ícone na próxima abertura; com o clone aberto → aviso.
- [ ] Apagar mantendo dados / apagando tudo (vai para o Lixo); `.app`, apelido e shim somem.
- [ ] Ajustes: trocar atalho vale na hora; idioma muda todas as janelas.

Login (para cada app: Claude, ChatGPT, Cursor, VS Code; e-mail, Google, SSO)
- [ ] Cartão "Ativar login": caminho feliz, diálogo do sistema (se houver), recusa/tempo esgotado, "Tentar de novo".
- [ ] Dois clones abertos, login iniciado no que abriu **primeiro** → link chega nele sem perguntar.
- [ ] Clone fechado recebe o link (abre e conclui o login).
- [ ] Link sem pedido recente → chooser com o clone recente pré-selecionado; Esc cancela; "original" vai ao app oficial.
- [ ] Abrir o app oficial depois da ativação não quebra o roteamento (reassume ou Plano B).
- [ ] Contas ficam separadas depois de reiniciar o Mac (o login de um clone não desloga o outro).

Atualização e robustez
- [ ] App oficial atualiza → clone se reconstrói ao abrir e mantém o login.
- [ ] AgentDock novo → clones antigos se atualizam sozinhos (launcher stamp).
- [ ] Clone migrado do "Lots of Agents" abre, mantém Dock e login.
- [ ] Desinstalar o AgentDock não apaga clones nem os apps oficiais.

---

## 10. O que não deu para determinar daqui (sem um Mac)

1. Onde o Claude Desktop e o ChatGPT gravam `main.log` no Mac quando abertos com `--user-data-dir`
   (por clone ou compartilhado em `~/Library/Logs/<App>`), e se as linhas de login são as mesmas do
   Windows.
2. Se `NSWorkspace.setDefaultApplication(at:toOpenURLsWithScheme:)` mostra confirmação para esquemas
   próprios em cada versão do macOS, e se reassumir em seguida mostra de novo.
3. Se o login do Claude no Mac usa navegador + `claude://` em todos os casos ou alguma folha do
   sistema (`ASWebAuthenticationSession`). O repositório original não tem nenhuma nota sobre isso.
4. Se o ChatGPT/Codex desktop usa `codex://` ou um retorno por `localhost`.
5. Se o Apple Event com o link sobrevive ao `execve` do launcher quando o clone está fechado.
6. Bundle IDs atuais de VS Code, Windsurf/Devin Desktop e se o Grok Bot ainda usa `sand://`.

## 11. Atualizações depois deste plano (dezembro de 2026)

O Windows ganhou coisas que o Mac também deve ter. Encaixe em cada marco:

| Novo no Windows | Onde entra no Mac | Notas |
|---|---|---|
| Visual limpo (seção 5) | M2, base de design | Substitui a "sombra de caneta" e a fonte de mão. |
| Aviso "Login entregue ao Claude Work ✓" | M6, login | No Mac, `UNUserNotificationCenter` ou um painel próprio discreto no canto. |
| Atalho próprio por clone (ex.: ⌃⇧1) | M3, menu bar + atalhos | Mesmo `KeyboardShortcuts`, um nome por clone; avisar conflito com o atalho do seletor e entre clones. |
| Seletor: mais usados no topo, "Claude · Work", ponto verde nos abertos | M3, seletor | Contagem de uso em `usage.json`; abertos via `NSWorkspace.runningApplications` pelo bundle ID do clone (sem varrer processos). |
| Ativar o login dentro do onboarding | M4/M6 | Último painel do onboarding, não uma janela à parte. |
| Trilha de pegadas mais baixa (92 pt) | M4 | |
| Transição ao trocar de clone no gerenciador | M5 | Desliza na direção da mudança + "pulo" do ícone. |
| `CLAUDE_USER_DATA_DIR` isola o Claude sem trocar a pasta de dados do sistema | M0 (teste) | No Windows isso evitou que o navegador do login abrisse num perfil vazio. No Mac, confirmar se o clone em `.app` próprio já evita isso; se o original passar `HOME`/variáveis ao navegador, aplicar a mesma ideia. |
| ChatGPT faz login por fluxo local, sem link `codex://` | M0/M6 | Não precisa de roteamento de link para o ChatGPT. Confirmar no Mac. |
| Instalador que percebe a "caixa" de apps da Store | não se aplica | Específico do Windows. |

### Sem Mac à mão

- **Compilar e rodar testes:** GitHub Actions tem máquinas macOS; dá para compilar, rodar os testes
  automáticos e gerar o `.app`/`.dmg` sem ter um Mac.
- **Testar de verdade (login, Dock, atalhos):** precisa de tela. Opções: um Mac emprestado por 1–2 dias
  para o M0, ou um Mac alugado na nuvem por hora (pesquisar preço na hora de contratar).
- **Assinar e notarizar o `.app`:** exige conta paga no Apple Developer Program. Sem isso o macOS
  bloqueia o app baixado ("não é possível verificar o desenvolvedor") e o usuário precisa liberar em
  Ajustes > Privacidade e Segurança. Dá para lançar a primeira versão assim, avisando no README, como
  fizemos com o SmartScreen no Windows.
## 12. Andamento

| Marco | Situação |
|---|---|
| M0 Spike num Mac real | **Pendente** (precisa de um Mac com tela; ver seção 10) |
| M1 Renomear e migrar | **Feito** (dezembro de 2026): código em `mac/`, alvos/bundle IDs/pastas renomeados, migração da pasta `LotsOfAgents` com os bundle IDs antigos preservados, fallback das chaves `TwoCursors*`. Compila e passa nos testes no macOS 26 / Swift 6.3 pelo GitHub Actions (`.github/workflows/mac.yml`), que também gera um `AgentDock.app` sem assinatura. |
| M2 Núcleo novo | **Feito**: visuais de ícone (app, agente, inicial, imagem), preto e branco, moldura + selo como no Windows, `settings.json`, `usage.json`, atalho e link na Mesa por clone. |
| M3 Base de design | **Feito** no visual limpo (sem sombra de caneta nem fonte de mão), claro e escuro, EN/PT-BR, mascote e logos. |
| M4 Residente | **Feito**: barra de menus (sem ícone no Dock), atalho global via Carbon, seletor flutuante (mais usados, ponto de aberto, 1–9), abrir ao iniciar a sessão (`SMAppService`). |
| M5 Onboarding | **Feito**: Olá (3 rostos), escolher app, personalizar com prévia (Dock/Spotlight), atalho, tela final; trilha de pegadas. |
| M6 Gerenciador | **Feito**: lista + editor ao vivo, abrir/Finder/pasta, atalho por clone, apagar mantendo ou limpando dados, ajustes. Telas antigas removidas. |
| M7 Login | **Não precisa de roteador no Mac**: cada clone é um app e assume `claude://` ao abrir (comportamento do original). O onboarding e o gerenciador explicam isso. Confirmar no M0 com um login real. |
| M8 Acabamento | Parcial: modo escuro e EN/PT prontos. Falta assinatura/notarização, DMG e o teste num Mac de verdade (M0). |
