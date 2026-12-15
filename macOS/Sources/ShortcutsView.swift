import SwiftUI

struct ShortcutsView: View {
    let model: AppModel
    @State private var bindings = [Action: Shortcut]()
    @State private var recording: Action?
    @State private var monitor: Any?
    @State private var error: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            SheetHeading(title: "快捷键", symbol: "keyboard")
            Text("选中一个动作，按 ⌃ ⌥ ⇧ ⌘ 中至少两个修饰键，再加字母、数字或 F1–F11。")
                .foregroundStyle(Palette.muted).fixedSize(horizontal: false, vertical: true)
            ForEach(Action.allCases) { action in
                HStack {
                    Text(action.title)
                    Spacer()
                    Button { record(action) } label: {
                        Text(recording == action ? "按下组合键…" : bindings[action]?.label ?? "未绑定")
                            .frame(width: 110)
                    }
                    .buttonStyle(KeyButton(kind: recording == action ? .primary : .secondary))
                    Button("清除") {
                        stop()
                        bindings[action] = nil
                        error = nil
                    }.buttonStyle(KeyButton(kind: .plain))
                }
            }
            Divider()
            SheetFooter(error: error, disabled: recording != nil) {
                do { try model.setShortcuts(bindings) }
                catch { self.error = message(error) }
            }
        }
        .frame(width: 362).padding(22)
        .onAppear { bindings = model.vault.shortcuts }
        .onDisappear { stop() }
    }

    private func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
        recording = nil
    }

    private func record(_ action: Action) {
        stop()
        recording = action
        error = nil
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            guard event.window == NSApp.keyWindow else { return event }
            if event.keyCode == 53 { stop(); return nil }
            var next = bindings
            next[action] = Shortcut(event: event)
            do {
                try Shortcut.validate(next)
                bindings = next
                error = nil
                stop()
            } catch { self.error = message(error) }
            return nil
        }
    }
}
