import SwiftUI

struct LibraryView: View {
    @Bindable var model: AppModel
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        ZStack {
            if model.unlocked {
                CardSurface { AccountsView(model: model) }.transition(flip)
            } else {
                CardSurface { LoginView(model: model) }.transition(flip)
            }
        }
        .frame(width: Card.size.width, height: Card.size.height)
        .animation(reduceMotion ? nil : .easeInOut(duration: 0.32), value: model.unlocked)
        .sheet(item: $model.dialog) { dialog in
            Group {
                switch dialog {
                case .editor(let entry, let draft): EditorView(model: model, entry: entry, draft: draft)
                case .organize: OrganizerView(model: model)
                case .shortcuts: ShortcutsView(model: model)
                }
            }
            .foregroundStyle(Palette.ink).background(Palette.background).tint(Palette.accent)
            .environment(\.colorScheme, .dark)
        }
        .alert("删除「\(model.pendingDelete?.name ?? "")」？",
               isPresented: Binding(get: { model.pendingDelete != nil }, set: { if !$0 { model.pendingDelete = nil } }),
               presenting: model.pendingDelete) { entry in
            Button("取消", role: .cancel) {}
            Button("删除", role: .destructive) { model.delete(entry) }
        } message: { _ in Text("这条记录及绑定的验证器将被永久删除。") }
    }

    private var flip: AnyTransition {
        if reduceMotion { return .identity }
        return .asymmetric(
            insertion: .modifier(active: CardTurn(angle: 90), identity: CardTurn(angle: 0))
                .animation(.easeOut(duration: 0.22).delay(0.16)),
            removal: .modifier(active: CardTurn(angle: -90), identity: CardTurn(angle: 0))
                .animation(.easeIn(duration: 0.16))
        )
    }
}

private struct LoginView: View {
    let model: AppModel
    @State private var password = ""
    @State private var confirmation = ""
    @State private var error: String?
    @FocusState private var focus: Field?
    private enum Field { case password, confirmation }
    @State private var creating: Bool

    init(model: AppModel) {
        self.model = model
        _creating = State(initialValue: model.vault.needsSetup)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            CardHeader(model: model) { EmptyView() }
            Spacer()
            VStack(alignment: .leading, spacing: 10) {
                Chip().padding(.bottom, 5)
                Text(creating ? "设置管理员密码" : "输入管理员密码")
                    .font(.system(size: 20, weight: .semibold)).tracking(1)
                field(.password, text: $password)
                if creating { field(.confirmation, text: $confirmation) }
                if let error {
                    Text(error).foregroundStyle(Card.gold).font(.system(size: 12)).fixedSize(horizontal: false, vertical: true)
                }
                Button(action: submit) {
                    HStack {
                        Text(creating ? "创建并进入" : "解锁")
                        Image(systemName: "arrow.right")
                    }
                }
                .buttonStyle(CardButton(primary: true))
            }
            .frame(width: 242)
            Spacer()
        }
        .onAppear { focus = .password }
    }

    private func field(_ field: Field, text: Binding<String>) -> some View {
        SecureField("", text: text, prompt: Text(field == .password ? "管理员密码" : "再次输入密码")
            .foregroundColor(Card.ivory.opacity(0.59)))
            .textFieldStyle(.plain).focused($focus, equals: field)
            .padding(.horizontal, 12).frame(height: 37)
            .surface(radius: 10, fill: .black.opacity(0.25), border: Card.gold.opacity(focus == field ? 0.74 : 0.26))
            .privacySensitive()
            .onSubmit {
                if creating && field == .password { focus = .confirmation }
                else { submit() }
            }
    }

    private func submit() {
        guard !creating || password.utf8.elementsEqual(confirmation.utf8) else {
            error = "两次输入的密码不一致。"
            confirmation = ""
            focus = .confirmation
            return
        }
        do {
            try model.enter(password: password, creating: creating)
            password = ""
            confirmation = ""
        } catch {
            self.error = message(error, fallback: "无法打开密码库，请检查文件。")
            focus = .password
        }
    }
}

private struct AccountsView: View {
    @Bindable var model: AppModel
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var forward = true

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            CardHeader(model: model) {
                if !model.browsing {
                    Button { browse() } label: { Image(systemName: "magnifyingglass") }
                        .buttonStyle(CardIcon()).help("搜索账号和分类")
                    Button { model.edit() } label: { Label("新增", systemImage: "plus").padding(.horizontal, 7) }
                        .buttonStyle(CardIcon())
                    more
                    Rectangle().fill(Card.ivory.opacity(0.24)).frame(width: 1, height: 14).padding(.horizontal, 3)
                } else {
                    Button("返回") { model.browsing = false }.buttonStyle(CardIcon())
                }
            }
            if model.browsing {
                BrowserView(model: model).padding(.top, 8).transition(.opacity)
            } else if let entry = model.selected {
                details(entry)
                actions
            } else {
                empty
            }
        }
        .animation(reduceMotion ? nil : .easeOut(duration: 0.2), value: model.browsing)
        .overlay(alignment: .bottom) {
            if let status = model.status {
                Text(status).font(.system(size: 12, weight: .medium))
                    .foregroundStyle(model.isError ? Card.gold : Card.ivory)
                    .multilineTextAlignment(.center)
                    .padding(.horizontal, 14).padding(.vertical, 9)
                    .surface(radius: 12, fill: Card.ink, border: Card.gold.opacity(0.4))
                    .shadow(radius: 6).padding(.bottom, 50)
                    .allowsHitTesting(false).transition(.opacity)
                    .task(id: status) {
                        try? await Task.sleep(for: .seconds(model.isError ? 5 : 1.6))
                        if !Task.isCancelled { model.status = nil }
                    }
            }
        }
    }

    private var more: some View {
        Menu {
            if let entry = model.selected {
                Button("编辑…", systemImage: "pencil") { model.edit(entry) }
                Button("删除…", systemImage: "trash", role: .destructive) {
                    NSApp.activate()
                    model.panel?.makeKeyAndOrderFront(nil)
                    model.pendingDelete = entry
                }
                Divider()
            }
            Button("AI 整理…", systemImage: "sparkles") { model.open(.organize) }
            Button("快捷键…", systemImage: "keyboard") { model.open(.shortcuts) }
            Divider()
            Button("锁定小密", systemImage: "lock") { model.lock() }
        } label: {
            Image(systemName: "ellipsis").font(.system(size: 16)).frame(width: 28, height: 28).contentShape(.rect)
        }
        .menuIndicator(.hidden).buttonStyle(.plain).help("更多").disabled(model.busy)
    }

    private func details(_ entry: Entry) -> some View {
        let rows = model.filtered
        let index = (rows.firstIndex(where: { $0.id == entry.id }) ?? 0) + 1
        return VStack(alignment: .leading, spacing: 0) {
            Spacer()
            HStack(spacing: 14) {
                Chip()
                Button { browse() } label: {
                    HStack(spacing: 5) {
                        Text(entry.category.isEmpty ? "未分类" : entry.category).lineLimit(1)
                        Image(systemName: "chevron.down").font(.caption)
                    }
                    .font(.system(size: 12)).foregroundStyle(Card.gold)
                }.buttonStyle(.plain).help("选择分类和账号")
            }.frame(width: 244, alignment: .leading)
            Spacer()
            HStack {
                Text(entry.name).font(.system(size: 23, weight: .semibold)).lineLimit(1).truncationMode(.middle)
                Button { model.edit(entry) } label: { Image(systemName: "pencil") }
                    .buttonStyle(CardIcon()).help("编辑")
            }
            .frame(width: 248, alignment: .leading).onTapGesture(count: 2) { model.edit(entry) }
            VStack(alignment: .leading, spacing: 2) {
                if !entry.login.isEmpty {
                    credential(entry.login, password: false, entry: entry)
                }
                if entry.hasPassword { credential("••••  ••••", password: true, entry: entry) }
            }.frame(width: 248, height: 60, alignment: .leading)
            Spacer()
            HStack {
                Button { change(-1) } label: { Image(systemName: "chevron.left") }
                    .buttonStyle(CardIcon()).disabled(rows.count < 2).help("上一条")
                Button { browse() } label: {
                    HStack(spacing: 8) {
                        Image(systemName: "rectangle.stack")
                        Text("\(index) / \(rows.count)").monospacedDigit()
                    }.foregroundStyle(Card.gold).font(.system(size: 13, weight: .medium))
                }.buttonStyle(.plain).help("打开账号列表")
                Button { change(1) } label: { Image(systemName: "chevron.right") }
                    .buttonStyle(CardIcon()).disabled(rows.count < 2).help("下一条")
                Spacer()
                if let otp = entry.otp { CodeButton(otp: otp) { model.perform(.code) } }
            }.frame(height: 34)
            Spacer()
        }
        .contentShape(.rect)
        .gesture(DragGesture(minimumDistance: 30).onEnded { gesture in
            if abs(gesture.translation.width) > 56 { change(gesture.translation.width < 0 ? 1 : -1) }
        })
        .id(entry.id)
        .transition(.asymmetric(insertion: .offset(x: forward ? 36 : -36).combined(with: .opacity),
                                removal: .offset(x: forward ? -36 : 36).combined(with: .opacity)))
    }

    private func credential(_ value: String, password: Bool, entry: Entry) -> some View {
        Button { model.copy(entry, password: password) } label: {
            HStack {
                Text(value).font(.system(size: 15, weight: .regular, design: .monospaced))
                    .lineLimit(1).truncationMode(.middle)
                Spacer()
                Image(systemName: "doc.on.doc").foregroundStyle(Card.gold).font(.system(size: 13))
            }
            .padding(.trailing, 6).frame(height: 26).contentShape(.rect)
        }
        .buttonStyle(.plain).help(password ? "复制密码" : "复制账号")
    }

    private func browse() {
        NSApp.activate()
        model.panel?.makeKeyAndOrderFront(nil)
        model.browsing = true
    }

    private func change(_ offset: Int) {
        guard !model.busy else { return }
        forward = offset > 0
        withAnimation(reduceMotion ? nil : .smooth(duration: 0.25)) { model.step(offset) }
    }

    private var empty: some View {
        let first = model.entries.isEmpty
        return VStack(alignment: .leading, spacing: 15) {
            Spacer()
            Chip()
            Text(first ? "添加第一个账号" : "没有匹配的账号").font(.system(size: 21, weight: .semibold))
            Button {
                if first { model.edit() }
                else { model.query = ""; model.category = nil }
            } label: {
                Label(first ? "新增记录" : "清除筛选", systemImage: first ? "plus" : "xmark")
            }.buttonStyle(CardButton(primary: true))
            Spacer()
        }.frame(width: 213)
    }

    private var actions: some View {
        HStack(spacing: 10) {
            ForEach([Action.both, .login, .password]) { action in
                Button { model.perform(action) } label: {
                    Label(action.title, systemImage: action == .both ? "arrow.right.to.line" : (action == .login ? "person" : "key"))
                }
                .buttonStyle(CardButton(primary: action == .both))
                .disabled(!action.available(for: model.selected) || model.busy)
                .help(action == .both ? "先点目标框，发送账号 → Tab → 密码" : "请先点一下目标输入框")
            }
        }
    }
}

private struct CodeButton: View {
    let otp: TOTP
    let copy: () -> Void

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { context in
            let time = Int64(context.date.timeIntervalSince1970)
            let seconds = otp.remaining(at: time)
            let code = otp.code(at: time)
            Button(action: copy) {
                HStack(spacing: 9) {
                    Circle().trim(from: 0, to: CGFloat(seconds) / CGFloat(otp.period))
                        .stroke(Card.gold, style: StrokeStyle(lineWidth: 2, lineCap: .round))
                        .rotationEffect(.degrees(-90)).frame(width: 17, height: 17)
                    Text("\(code.prefix(otp.digits / 2)) \(code.suffix(otp.digits / 2))")
                        .font(.system(size: 17, weight: .semibold, design: .monospaced))
                    Image(systemName: "doc.on.doc").font(.system(size: 12))
                }
                .foregroundStyle(Card.gold).padding(.horizontal, 11).frame(height: 32)
                .surface(radius: 12, fill: Card.ink.opacity(0.94), border: Card.gold.opacity(0.25))
            }
            .buttonStyle(.plain).help("复制验证码，剩余 \(seconds) 秒")
        }
    }
}
