import SwiftUI

struct OrganizerView: View {
    let model: AppModel
    @State private var source = ""
    @State private var drafts = [Entry]()
    @State private var category = ""
    @State private var reveal = false
    @State private var settings = false
    @State private var error: String?
    @State private var task: Task<Void, Never>?

    var body: some View {
        VStack(alignment: .leading, spacing: 13) {
            HStack {
                SheetHeading(title: "AI 整理", symbol: "sparkles")
                Spacer()
                Button("密钥设置") { settings = true }.buttonStyle(KeyButton(kind: .plain)).disabled(task != nil)
            }
            Text("粘贴账号和密码，可一行一组。请勿粘贴验证器密钥。").foregroundStyle(Palette.muted)
            PlainTextBox(text: $source, editable: task == nil)
                .frame(height: 88).padding(8).surface()
                .onChange(of: source) { drafts = []; error = nil; reveal = false }
            HStack(spacing: 10) {
                Button("本地拆分") { run(online: false) }.buttonStyle(KeyButton(kind: .primary))
                Button("用 DeepSeek 整理") { run(online: true) }.buttonStyle(KeyButton())
                if task != nil { ProgressView().controlSize(.small) }
            }.disabled(task != nil || source.trimmed.isEmpty)
            Text("选择 DeepSeek 才会联网，可能计费。仅发送片段编号、行号、标签和类型，原文留在本机。")
                .font(.callout).foregroundStyle(Palette.muted).fixedSize(horizontal: false, vertical: true)
            preview
            HStack(spacing: 12) {
                Toggle("显示并编辑密码", isOn: $reveal)
                Spacer()
                Text("归入分类")
                CategoryField(value: $category, categories: model.categories).frame(width: 200)
            }
            SheetFooter(error: error, title: "确认保存", disabled: task != nil || drafts.isEmpty) {
                do {
                    let batch = drafts.map { row in
                        var draft = row
                        draft.category = category
                        return draft
                    }
                    try model.save(batch)
                } catch { self.error = message(error) }
            }
        }
        .frame(width: 532).padding(22)
        .onAppear { category = model.category ?? "" }
        .onDisappear { task?.cancel() }
        .sheet(isPresented: $settings) { KeyView(vault: model.vault) }
    }

    private var preview: some View {
        VStack(spacing: 8) {
            HStack {
                ForEach(["备注", "账号", "密码"], id: \.self) { title in
                    Text(title).fontWeight(.medium).frame(maxWidth: .infinity, alignment: .leading)
                }
                Color.clear.frame(width: 22, height: 1)
            }
            Divider()
            if drafts.isEmpty {
                Text("拆分后可在这里核对和修改").foregroundStyle(Palette.muted)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    VStack(spacing: 7) {
                        ForEach($drafts) { $draft in
                            HStack {
                                TextField("备注", text: $draft.title)
                                TextField("账号", text: $draft.login)
                                if reveal {
                                    TextField("密码", text: $draft.password).privacySensitive()
                                } else {
                                    Text(draft.password.isEmpty ? "缺少密码" : "••••••••")
                                        .frame(maxWidth: .infinity, alignment: .leading)
                                }
                                Button {
                                    let id = draft.id
                                    drafts.removeAll { $0.id == id }
                                } label: { Image(systemName: "minus.circle").frame(width: 22) }
                                    .buttonStyle(.plain).help("删除此行")
                            }
                            .textFieldStyle(.roundedBorder).autocorrectionDisabled()
                        }
                    }
                }
            }
        }
        .frame(height: 133).padding(12).surface()
    }

    private func run(online: Bool) {
        guard task == nil else { return }
        if online && !model.vault.hasAPIKey { settings = true; return }
        error = nil
        drafts = []
        reveal = false
        do {
            let pieces = try Organizer.split(source)
            if !online { drafts = Organizer.local(pieces); return }
            let key = try model.vault.apiKey()
            task = Task {
                defer { task = nil }
                do {
                    let result = try await DeepSeek.online(pieces, key: key)
                    try Task.checkCancellation()
                    drafts = result
                } catch {
                    self.error = message(error, fallback: "DeepSeek 连接失败。请重试或改用本地拆分。")
                }
            }
        } catch { self.error = message(error) }
    }
}

private struct KeyView: View {
    let vault: Vault
    @State private var key = ""
    @State private var error: String?
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            SheetHeading(title: "DeepSeek 密钥", symbol: "key")
            Text(vault.hasAPIKey ? "已配置。保存新密钥会替换原密钥。" : "API Key 会以明文保存在本机 SQLite 数据库中。")
                .foregroundStyle(Palette.muted)
            SecureField("DeepSeek API Key", text: $key).inputStyle().privacySensitive()
            if vault.hasAPIKey {
                Button("清除密钥", role: .destructive) { save(nil) }
            }
            SheetFooter(error: error, disabled: key.trimmed.isEmpty) { save(key.trimmed) }
        }
        .frame(width: 335).padding(22).background(Palette.background)
    }

    private func save(_ key: String?) {
        do { try vault.setAPIKey(key); dismiss() }
        catch { self.error = message(error) }
    }
}

// Preserve punctuation exactly when editing a multiline batch of credentials.
private struct PlainTextBox: NSViewRepresentable {
    @Binding var text: String
    let editable: Bool

    final class Coordinator: NSObject, NSTextViewDelegate {
        let text: Binding<String>
        init(_ text: Binding<String>) { self.text = text }
        func textDidChange(_ notification: Notification) {
            if let view = notification.object as? NSTextView { text.wrappedValue = view.string }
        }
    }

    func makeCoordinator() -> Coordinator { Coordinator($text) }
    func makeNSView(context: Context) -> NSScrollView {
        let scroll = NSTextView.scrollableTextView()
        let view = scroll.documentView as! NSTextView
        view.isRichText = false
        view.isAutomaticQuoteSubstitutionEnabled = false
        view.isAutomaticDashSubstitutionEnabled = false
        view.isAutomaticTextReplacementEnabled = false
        view.isAutomaticSpellingCorrectionEnabled = false
        view.isContinuousSpellCheckingEnabled = false
        view.isAutomaticDataDetectionEnabled = false
        if #available(macOS 15.0, *) { view.writingToolsBehavior = .none }
        view.drawsBackground = false
        scroll.drawsBackground = false
        view.font = .systemFont(ofSize: 13)
        view.delegate = context.coordinator
        return scroll
    }

    func updateNSView(_ scroll: NSScrollView, context: Context) {
        guard let view = scroll.documentView as? NSTextView else { return }
        view.isEditable = editable
        if view.string != text { view.string = text }
    }
}
