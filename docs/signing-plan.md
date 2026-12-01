# Plano: assinatura digital do AgentDock.exe

**Objetivo:** tirar (ou reduzir) o alerta "O Windows protegeu o computador" (SmartScreen) ao baixar e
abrir o AgentDock, e mostrar um editor verificado em vez de "Editor desconhecido".

## O que a assinatura resolve, e o que não resolve

- Sem assinatura, o Windows mostra **"Editor desconhecido"** e o SmartScreen bloqueia até alguém clicar
  em "Mais informações > Executar assim mesmo".
- Com assinatura, o editor aparece com nome. O SmartScreen **ainda pode avisar** nas primeiras
  semanas: ele decide pela reputação do certificado e do arquivo, que cresce com downloads. Um
  certificado que já tem reputação (como o do SignPath, usado por muitos projetos) costuma passar bem
  mais rápido.

## Opções para quem é pessoa física no Brasil

| Opção | Custo | Editor que aparece | Observações |
|---|---|---|---|
| **A. SignPath Foundation** (programa open source) | Grátis | "SignPath Foundation" | Exige projeto 100% open source, build automático (CI) a partir do repositório público, 2FA no GitHub e no SignPath, e a frase de crédito nas releases. Recomendado. |
| B. Certificado de "open source" de uma autoridade certificadora (ex.: Certum) | Pago, anual (conferir preço) | Seu nome | Verificação de identidade; o certificado fica num token na nuvem. Reputação começa do zero. |
| C. Microsoft Artifact Signing (ex-Trusted Signing) | Mensal | Seu nome | **Hoje não atende pessoa física fora dos EUA e do Canadá**; reavaliar no futuro. |
| D. Não assinar | Grátis | "Editor desconhecido" | Situação atual; o README já explica como liberar. |

**Recomendação:** A. É grátis, combina com o projeto (MIT, público) e o certificado já tem reputação.
Se o SignPath não aprovar, B.

## Passos (opção A)

1. **Publicar o repositório** (`jvchaaves/agentdock`) e a release 1.0.0 sem assinatura, como hoje.
2. **Build automático no GitHub Actions** (`.github/workflows/release.yml`):
   - roda em `windows-latest` quando uma tag `v*` é criada;
   - executa `scripts/package.ps1` (o compilador do .NET Framework já vem no Windows do runner);
   - envia o `AgentDock.exe` para o SignPath, recebe de volta assinado, refaz o zip;
   - publica o zip na release da tag.
   Isso também é bom sem assinatura: o zip da release passa a sair sempre do código do repositório.
3. **Preparar o repositório para o pedido:**
   - `CODE_SIGNING.md` com a política: quem pode publicar, que só builds do CI são assinados, e a frase
     "Free code signing provided by SignPath.io, certificate by SignPath Foundation";
   - 2FA ativado na sua conta do GitHub;
   - confirmar que nada no projeto é proprietário (logos dos apps: ver abaixo).
4. **Pedir no site do SignPath Foundation** (formulário de projetos open source) e aguardar a aprovação
   (costuma levar alguns dias).
5. **Ligar o SignPath ao workflow** (ação oficial do SignPath para GitHub Actions + token nos
   *secrets* do repositório) e soltar a v1.0.1 assinada.
6. **Depois:** conferir no Windows de outra pessoa se o editor aparece e como o SmartScreen se comporta.

## Pontos de atenção

- **Logos de terceiros** (`assets/logos`, `docs/img/logos`): são marcas dos donos, usadas só para
  identificar os apps. Não são código proprietário, mas vale citar no `CODE_SIGNING.md`/README que não
  fazem parte do que é assinado e pertencem aos donos.
- **O `.exe` hoje embute os PNGs do mascote** (8 MB). Não atrapalha a assinatura.
- **Instalador:** hoje é um `.cmd` + PowerShell. O que se assina é o `AgentDock.exe`. O `.cmd` continua
  sem assinatura; o Windows não costuma bloquear `.cmd` extraído de zip da mesma forma, mas um
  instalador `.msi`/`.exe` assinado seria o próximo nível (opcional, depois).
- **Fontes que precisei consultar** (dezembro de 2026): os termos do SignPath Foundation e as páginas
  de preço/elegibilidade do Artifact Signing mudam; reconferir no momento do pedido.

## Ordem sugerida

1. Publicar 1.0.0 (sem assinatura).
2. Workflow de release no GitHub Actions (útil por si só).
3. `CODE_SIGNING.md` + 2FA + pedido ao SignPath.
4. Aprovado: assinar e lançar 1.0.1.

## Situação (1 de dezembro de 2026)

- [x] 1.0.0 publicada sem assinatura.
- [x] Workflow de release no GitHub Actions, com os passos do SignPath prontos e desligados até
      existirem as configurações (`SIGNPATH_ORGANIZATION_ID` e `SIGNPATH_API_TOKEN`).
- [x] `CODE_SIGNING.md`, seção no README e aviso na página da release.
- [ ] 2FA no GitHub, pedido no site do SignPath, configuração após a aprovação: passo a passo e
      respostas do formulário em [signpath/SETUP.md](signpath/SETUP.md).
