# SignPath setup (maintainer checklist)

Free code signing through the [SignPath Foundation](https://signpath.org/) open-source program.
Plan and background: [docs/signing-plan.md](../signing-plan.md). Policy: [CODE_SIGNING.md](../../CODE_SIGNING.md).

## Already done in the repository

- [x] Public repo, MIT license, no proprietary code, release v1.0.0 published.
- [x] Release builds only from GitHub Actions on version tags ([release.yml](../../.github/workflows/release.yml)).
- [x] Signing steps in the workflow. They stay off until the settings below exist, then every
      `v*` tag is signed (after your manual approval in SignPath) and the release notes carry the
      SignPath attribution automatically.
- [x] Exe metadata: product name `AgentDock`, version from `src/Program.cs`; the workflow passes the
      exact version to SignPath.
- [x] `CODE_SIGNING.md` (attribution, roles, privacy, system changes) and a "Code signing policy"
      section in the README and on the release page.
- [x] [artifact-configuration.xml](artifact-configuration.xml) ready to paste into SignPath.

## Your part

1. **Turn on 2FA on GitHub** (Settings > Password and authentication). Required by the program.
2. **Apply:** https://signpath.org/apply.html (it creates a SignPath account in your name, has a
   reCAPTCHA and asks you to accept their Code of Conduct). Answers below.
3. **When approved,** in SignPath:
   - create/confirm the project with slug `agentdock`, connect it to the GitHub repository
     (SignPath's GitHub integration / trusted build system);
   - paste [artifact-configuration.xml](artifact-configuration.xml) as the default artifact configuration;
   - use the signing policy `release-signing` (or set the variable `SIGNPATH_SIGNING_POLICY_SLUG`);
   - create an API token for CI.
4. **In GitHub** (repo > Settings > Secrets and variables > Actions):
   - variable `SIGNPATH_ORGANIZATION_ID` = your SignPath organization ID;
   - secret `SIGNPATH_API_TOKEN` = the API token;
   - optional variables `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG` if they differ.
5. **Release 1.0.1:** bump the version in `src/Program.cs`, tag `v1.0.1`, push the tag, approve the
   signing request in SignPath. The workflow waits for the approval (up to 6 hours).
6. Update the "Status" line in `CODE_SIGNING.md` and the README section to say releases are signed.

## Answers for the application form

| Field | Answer |
|---|---|
| Project Name | AgentDock |
| Repository URL | https://github.com/jvchaaves/agentdock |
| Homepage URL | https://github.com/jvchaaves/agentdock |
| Download URL | https://github.com/jvchaaves/agentdock/releases |
| Privacy Policy URL | https://github.com/jvchaaves/agentdock/blob/main/CODE_SIGNING.md#privacy-policy |
| Wikipedia URL | (leave empty) |
| Tagline | Run several signed-in copies of your AI desktop apps side by side on Windows. |
| Category | Developer tools (or Productivity / Utilities, whichever the list offers) |
| Description | AgentDock lets people keep several accounts of AI desktop apps (Claude, ChatGPT/Codex, Cursor, VS Code) signed in at the same time on one Windows PC. Each "clone" starts the same installed app with its own data folder, gets its own taskbar button and icon, and browser sign-ins are routed back to the clone that started them. It's a small open-source C# (.NET Framework/WPF) tray app, MIT licensed, built on the macOS project carllippert/lots_of_agents. It makes no network connections and collects no data. |
| Reputation | New project (first release December 2026), built on carllippert/lots_of_agents (macOS). Repository: https://github.com/jvchaaves/agentdock, releases: https://github.com/jvchaaves/agentdock/releases. Release builds come only from GitHub Actions. (Add stars/downloads/posts here once there are some.) |
| Maintainer Type | Individual |
| Build System | GitHub Actions |
| First / Last name, Email | yours (this becomes your SignPath account) |
| Company Name | (leave empty) |
| Primary Discovery Channel | whatever fits (e.g. "Other" / "AI assistant") |

**Heads-up on "Reputation":** the program looks for projects that are already used or known. A
brand-new repository may be asked to come back later. If that happens, keep releasing unsigned
(the README explains the SmartScreen step) and apply again once there are some stars, downloads or
a post about it. The repository setup above doesn't need to change.
