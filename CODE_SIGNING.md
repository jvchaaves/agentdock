# Code signing policy

> **Status:** AgentDock has applied to the [SignPath Foundation](https://signpath.org/) open-source
> program. Until it's approved, release binaries are **not code-signed** and the release notes say so.
> Once approved, Windows releases will carry:
>
> **Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).**

## What gets signed

- Only `AgentDock.exe`, built from this repository.
- Only builds made by the [**Build and release**](.github/workflows/release.yml) GitHub Actions workflow
  from a version tag (`v1.2.3`) on this repository. Nothing built on a personal computer is ever signed.
- The workflow checks that the tag matches the version stored in the executable; the product name is
  always `AgentDock` (see the assembly attributes in [`src/Program.cs`](src/Program.cs)).
- AgentDock has no third-party code or libraries: it's compiled with the C# compiler that ships with
  Windows (.NET Framework). The app logos shown in the onboarding are images belonging to their owners,
  used only to identify those apps; they aren't code.

## Team roles

AgentDock is maintained by one person, who holds every role:

| Role | Members |
|---|---|
| Committers and reviewers | [@jvchaaves](https://github.com/jvchaaves) |
| Approvers | [@jvchaaves](https://github.com/jvchaaves) |

- Changes from anyone else come as pull requests and are reviewed before merging.
- Every signing request is approved manually in SignPath by an approver.
- Everyone with these roles uses multi-factor authentication on GitHub and SignPath.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically
requested by the user or the person installing or operating it.

AgentDock itself makes no network connections and collects no data. It starts apps you already have
installed (Claude, ChatGPT, Cursor, VS Code, Windsurf); what those apps send is covered by their own
privacy policies. When you sign in, AgentDock passes the sign-in link it receives from your browser to
the right copy of the app on your PC; the link is never stored or sent anywhere.

## Changes to your system

AgentDock only changes things for your Windows user, never machine-wide, and only what it tells you about:

| Change | When | How to undo |
|---|---|---|
| App in `%LOCALAPPDATA%\AgentDock` and a Start menu entry | Install | Uninstall |
| Start menu / desktop shortcuts for each clone | When you create a clone | Delete the clone or uninstall |
| "Start with Windows" entry | Only if you leave it on (onboarding / settings) | Turn it off, or uninstall |
| Sign-in link handler ("Claude · pick account" in *Open with*) | Install | Uninstall. Choosing it as the default is your own choice in Windows' dialog, after the onboarding explains it |

The uninstaller (`Uninstall AgentDock.cmd`, or `scripts/uninstall.ps1`) removes all of the above. It
keeps your clones' logins and chats unless you ask it to delete them (`-DeleteClones`).
