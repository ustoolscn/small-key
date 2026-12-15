import SwiftUI

enum Palette {
    static let background = Color(red: 0.035, green: 0.115, blue: 0.108)
    static let card = Color(red: 0.067, green: 0.17, blue: 0.156)
    static let ink = Card.ivory
    static let muted = Color(red: 0.70, green: 0.78, blue: 0.74)
    static let accent = Card.gold
    static let border = Card.gold.opacity(0.22)
}

struct KeyButton: ButtonStyle {
    enum Kind { case primary, secondary, plain }
    var kind: Kind = .secondary
    var height: CGFloat = 33
    var expand = false

    @Environment(\.isEnabled) private var enabled
    @State private var hover = false

    func makeBody(configuration: Configuration) -> some View {
        let tint = Palette.accent
        let fill = kind == .primary ? Palette.accent : (kind == .plain ? Color.clear : Palette.card)
        configuration.label
            .font(.system(size: height > 36 ? 14 : 13, weight: .semibold))
            .labelStyle(.titleAndIcon)
            .lineLimit(1)
            .foregroundStyle(kind == .primary ? Card.ink : tint)
            .padding(.horizontal, expand ? 4 : 12)
            .frame(maxWidth: expand ? .infinity : nil)
            .frame(height: height)
            .background(fill)
            .background(kind == .plain && hover ? tint.opacity(0.08) : .clear)
            .overlay(configuration.isPressed ? Color.black.opacity(0.11) : Color.clear)
            .clipShape(.rect(cornerRadius: 10))
            .overlay {
                if kind != .plain {
                    RoundedRectangle(cornerRadius: 10)
                        .stroke(hover && enabled ? tint.opacity(0.65) : (kind == .primary ? .clear : Palette.border))
                }
            }
            .opacity(enabled ? 1 : 0.46)
            .contentShape(.rect)
            .onHover { hover = $0 }
    }
}

extension View {
    func surface(radius: CGFloat = 12, fill: Color = Palette.card, border: Color = Palette.border) -> some View {
        self.background(fill, in: .rect(cornerRadius: radius))
            .overlay { RoundedRectangle(cornerRadius: radius).strokeBorder(border, lineWidth: 1).allowsHitTesting(false) }
    }

    func inputStyle() -> some View {
        self.textFieldStyle(.plain)
            .autocorrectionDisabled()
            .padding(.horizontal, 11)
            .frame(height: 36)
            .surface(radius: 9)
    }
}

struct SheetHeading: View {
    let title: String
    let symbol: String

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: symbol).font(.system(size: 16, weight: .medium)).foregroundStyle(Palette.accent)
                .frame(width: 34, height: 34).background(Card.gold.opacity(0.12), in: .rect(cornerRadius: 10))
            Text(title).font(.system(size: 19, weight: .bold)).foregroundStyle(Palette.ink)
        }
    }
}

struct SheetFooter: View {
    let error: String?
    var title = "保存"
    var disabled = false
    let save: () -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            if let error { Text(error).foregroundStyle(.red).font(.callout).fixedSize(horizontal: false, vertical: true) }
            HStack {
                Spacer()
                Button("取消") { dismiss() }.keyboardShortcut(.cancelAction).buttonStyle(KeyButton(kind: .plain))
                Button(action: save) { Text(title).frame(minWidth: 56) }
                    .keyboardShortcut(.defaultAction).buttonStyle(KeyButton(kind: .primary)).disabled(disabled)
            }
        }
    }
}

struct CategoryField: View {
    @Binding var value: String
    let categories: [String]

    var body: some View {
        HStack {
            TextField("未分类", text: $value)
            Menu {
                Button("未分类") { value = "" }
                ForEach(categories, id: \.self) { name in Button(name) { value = name } }
            } label: {
                Image(systemName: "chevron.up.chevron.down").foregroundStyle(Palette.muted).frame(width: 18)
            }
            .buttonStyle(.plain).menuIndicator(.hidden).help("选择已有分类")
        }
        .inputStyle()
    }
}
