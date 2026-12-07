# Primeiro teste do macOS num Mac real

1º de dezembro de 2026. macOS 27.0.1 (26A434), Apple M4, Claude Desktop 7.37095.0, Swift 6.4.2.
Build `ARM64_ONLY=1 ./scripts/build-app.sh`, testes `swift run -c release AgentDockTests` passando.

## Roteiro

| # | Passo | Resultado |
|---|---|---|
| 1 | Onboarding | Abre sozinho na primeira vez, 5 passos, trilha anda, EN/PT funciona. "Auto" só existe no gerenciador. Voltar/Continuar ficavam cortados pela trilha: corrigido. |
| 2 | Criar clone | `~/Applications`, Spotlight e Mesa ok; ícone certo no Dock e no Finder. |
| 3 | Abrir com o original aberto | Dois processos, dois ícones no Dock, clone na tela de login (sem a conta A). A barra de menus do clone diz "Claude" (o `CFBundleName` fica por causa dos helpers do Electron). |
| 4 | Login | Conta B logou no clone pelo navegador e `claude://`; o original continuou na conta A; o clone reabre logado. |
| 5 | Seletor | Clique esquerdo e ⌃⇧Espaço abrem; bolinha nos abertos; mais usados primeiro; "Claude · Work". Nenhuma permissão pedida (Carbon `RegisterEventHotKey`). |
| 6 | Atalho por clone | ⌃⇧1 abre ou traz o clone para frente. |
| 7 | Gerenciador | "Salvar" só acende com mudança real. Renomear com o clone aberto apagava o app em uso: corrigido. |
| 8 | Iniciar com o Mac | `SMAppService` registrado e habilitado (`sfltool dumpbtm`). Logout/login ainda não testado. |
| 9 | Excluir clone | App, atalho da Mesa e dados somem; o Claude original fica intacto (assinatura válida). |
| 10 | Visual | Claro/escuro e PT/EN ok. Quadro branco em volta do seletor de cor no escuro; "Mostrar no Finder" quebra em duas linhas em PT. |

## Corrigido nesta rodada

- Salvar um nome novo com o clone aberto montava o app novo e apagava o que estava rodando: o
  processo seguia num caminho inexistente, "Sair" não o alcançava e reabrir subia uma segunda cópia
  sobre os mesmos dados. Agora nada do app de um clone aberto é movido ou reconstruído; a mudança
  espera ele fechar, e "Abrir" traz para frente a cópia que já roda. Depois de renomear, o app e o
  atalho da Mesa com o nome antigo são removidos.
- Com o clone aberto, só o arquivo de ícone é trocado no lugar: Mesa, Finder e Spotlight mudam na
  hora. O ícone do Dock de um app aberto é do próprio processo; o gerenciador oferece "Aplicar
  agora" (fecha, reconstrói e reabre).
- O Finder guarda o ícone antigo de um link: o atalho da Mesa é recriado a cada reconstrução.
- Onboarding: Voltar/Continuar fixos abaixo da coluna que rola.
- Ícone da barra de menus: glifo *template* de uma cor, como os outros.
- Ícone do app: o detetive, igual ao Windows (era o antigo de robôs empilhados).
- Variáveis de ambiente por clone (`Profile.environment`), por exemplo
  `CLAUDE_CONFIG_DIR=~/.claude-work` para o Claude Code dentro do clone usar outra conta.
- Erros do modelo (`errorMessage`) aparecem no gerenciador; antes sumiam.

## Pendências

- Logout/login do macOS com "Abrir ao iniciar a sessão" ligado.
- Ícone do clone no ⌘-Tab (não conferido).
- O log do clone mostra "enabling initial check and auto-updates": conferir se o Squirrel do clone
  está mesmo desligado (o `ShipIt` é removido, mas o updater ainda liga).
- O clone escreve no mesmo `~/Library/Logs/Claude/main.log` do Claude original.
- `claude://` fica com o último clone aberto; o Claude original só o retoma quando reabre.
- Visual: quadro branco do seletor de cor no escuro; "Mostrar no Finder" em duas linhas.
- O controle de computador do Claude não enxerga apps só de barra de menus (`LSUIElement`); para
  automatizar a interface foi usada uma cópia local com ícone no Dock.
