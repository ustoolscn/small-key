import SwiftUI
import UniformTypeIdentifiers

struct EditorView: View {
    let model: AppModel
    let entry: Entry?
    @State var draft: Entry
    @State private var binding = false
    @State private var error: String?

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            SheetHeading(title: entry == nil ? "新增记录" : "编辑记录", symbol: entry == nil ? "plus" : "pencil")
            field("备注") { TextField("网站、应用或用途", text: $draft.title).inputStyle() }
            field("账号") { TextField("用户名、邮箱或手机号", text: $draft.login).inputStyle() }
            field("密码") {
                SecureField(entry?.hasPassword == true ? "留空保留原密码" : "输入密码", text: $draft.password)
                    .inputStyle().privacySensitive()
            }
            field("分类", help: "可直接输入新分类") {
                CategoryField(value: $draft.category, categories: model.categories)
            }
            HStack {
                Label(draft.otp == nil ? "可单独保存验证器" : "已绑定验证器", systemImage: "checkmark.shield")
                    .foregroundStyle(draft.otp == nil ? Palette.muted : Palette.accent)
                Spacer()
                Button(draft.otp == nil ? "绑定验证器" : "管理验证器") { binding = true }
                    .buttonStyle(KeyButton())
            }
            Divider()
            SheetFooter(error: error) {
                do { try model.save([draft], editing: entry) }
                catch { self.error = message(error) }
            }
        }
        .frame(width: 346).padding(22)
        .sheet(isPresented: $binding) { BindingView(draft: $draft) }
    }

    private func field<Content: View>(_ name: String, help: String? = nil,
                                      @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Text(name).fontWeight(.medium)
                if let help { Text(help).font(.caption).foregroundStyle(Palette.muted) }
            }
            content()
        }
    }
}

private struct BindingView: View {
    @Binding var draft: Entry
    @Environment(\.dismiss) private var dismiss
    @State private var text = ""
    @State private var preview: TOTP?
    @State private var error: String?
    @State private var busy = false

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            SheetHeading(title: "绑定验证器", symbol: "qrcode.viewfinder")
            Text("在本机识别单个二维码，或粘贴设置密钥。").foregroundStyle(Palette.muted)
            HStack {
                Button("框选屏幕") { capture() }
                Button("选择图片") { choose() }
                Button("粘贴截图") { parse { try QRCode.paste() } }
            }.buttonStyle(KeyButton(expand: true))
            HStack {
                SecureField("Base32 密钥或 otpauth 链接", text: $text)
                    .inputStyle().privacySensitive().onChange(of: text) { preview = nil; error = nil }
                    .onSubmit { parse { try TOTP.parse(text) } }
                Button("解析") { parse { try TOTP.parse(text) } }
                    .buttonStyle(KeyButton(height: 36)).disabled(text.isEmpty)
            }
            if let otp = preview ?? draft.otp {
                HStack {
                    VStack(alignment: .leading, spacing: 5) {
                        Text([otp.issuer, otp.label].filter { !$0.isEmpty }.joined(separator: " ").nonempty ?? "动态验证码")
                            .fontWeight(.semibold).lineLimit(1)
                        Text("\(otp.algorithm.rawValue) · \(otp.digits) 位 · \(otp.period) 秒")
                            .foregroundStyle(Palette.muted).font(.caption)
                    }
                    Spacer()
                    TimelineView(.periodic(from: .now, by: 1)) { context in
                        Text(otp.code(at: Int64(context.date.timeIntervalSince1970)))
                            .font(.title2.weight(.semibold)).monospacedDigit().foregroundStyle(Palette.accent)
                    }
                }.padding(14).surface()
            }
            if draft.otp != nil {
                Button("移除绑定", role: .destructive) { draft.otp = nil; dismiss() }
            }
            SheetFooter(error: error, title: "确认绑定", disabled: preview == nil) {
                guard let preview else { return }
                draft.otp = preview
                if draft.title.isEmpty { draft.title = preview.issuer }
                if draft.login.isEmpty { draft.login = preview.label }
                dismiss()
            }
        }
        .frame(width: 380).padding(22).background(Palette.background).tint(Palette.accent)
        .disabled(busy)
    }

    private func parse(_ read: () throws -> TOTP) {
        preview = nil
        do { preview = try read(); error = nil }
        catch { self.error = message(error, fallback: "无法识别，请更换图片或设置密钥。") }
    }

    private func choose() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.png, .jpeg, .bmp, .tiff, .heic]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        parse { try QRCode.read(CGImageSourceCreateWithURL(url as CFURL, nil)) }
    }

    private func capture() {
        busy = true
        preview = nil
        error = nil
        Task {
            defer { busy = false }
            do { preview = try await QRCode.screenshot() }
            catch { self.error = message(error, fallback: "无法读取选区，请检查录屏权限或使用图片。") }
        }
    }
}

private extension String {
    var nonempty: String? { isEmpty ? nil : self }
}
