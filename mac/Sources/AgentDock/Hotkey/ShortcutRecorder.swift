import AppKit
import SwiftUI

/// Key caps + "Change": press the new combination, Esc cancels. `validate` returns an error message
/// (e.g. "already opens Claude Work") or nil to accept.
struct ShortcutRecorder: View {
    @Binding var combo: String?
    var emptyText: String = ""
    var allowsRemove = false
    var large = false
    var validate: (KeyCombo) -> String? = { _ in nil }

    @State private var recording = false
    @State private var hint = ""
    @State private var hintIsError = false
    @State private var monitor: Any?

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: 10) {
                Button { recording ? stop() : start() } label: {
                    HStack {
                        if recording {
                            Text(L("Press the new combination…", "Aperte a nova combinação…"))
                                .font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.accent)
                        } else if let c = KeyCombo(combo) {
                            KeyCaps(parts: c.symbols, size: large ? 15 : 12)
                        } else {
                            Text(emptyText).font(.system(size: 13)).foregroundStyle(Theme.muted)
                        }
                        Spacer(minLength: 0)
                    }
                    .padding(.horizontal, 12).padding(.vertical, large ? 14 : 8)
                    .background(Theme.card, in: RoundedRectangle(cornerRadius: 12))
                    .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(recording ? Theme.accent : Theme.line, lineWidth: recording ? 1.5 : 1))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                Button(L("Change", "Mudar")) { start() }.buttonStyle(QuietButton())
                if allowsRemove, combo != nil {
                    Button(L("Remove", "Remover")) { combo = nil; hint = L("Removed.", "Removido."); hintIsError = false }
                        .buttonStyle(QuietButton(color: Theme.muted))
                }
            }
            if !hint.isEmpty {
                Text(hint).font(.system(size: 11.5)).foregroundStyle(hintIsError ? Theme.warn : Theme.muted)
            }
        }
        .onDisappear { stop() }
    }

    private func start() {
        guard !recording else { return }
        recording = true
        hint = L("Use ⌃, ⌥, ⇧ or ⌘ with a key. Esc cancels.", "Use ⌃, ⌥, ⇧ ou ⌘ com uma tecla. Esc cancela.")
        hintIsError = false
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            if event.keyCode == 53 { stop(); hint = ""; return nil }      // Esc
            guard let c = KeyCombo(event: event) else { return nil }
            if c.modifiers.isEmpty {
                hint = L("Add ⌃, ⌥, ⇧ or ⌘.", "Inclua ⌃, ⌥, ⇧ ou ⌘."); hintIsError = true; return nil
            }
            if c.isReserved {
                hint = L("macOS uses that one. Try another.", "Essa é do macOS. Tente outra."); hintIsError = true; return nil
            }
            if let error = validate(c) { hint = error; hintIsError = true; return nil }
            combo = c.text
            stop()
            hint = L("Saved. Works from any app.", "Salvo. Funciona em qualquer app."); hintIsError = false
            return nil
        }
    }

    private func stop() {
        recording = false
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }
}
