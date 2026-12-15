import SwiftUI

enum Card {
    static let size = CGSize(width: 560, height: 350)
    static let gold = Color(red: 0.98, green: 0.85, blue: 0.60)
    static let ivory = Color(red: 1, green: 0.97, blue: 0.89)
    static let ink = Color(red: 0.02, green: 0.13, blue: 0.11)
    static let foil = LinearGradient(colors: [gold, ivory, Color(red: 0.82, green: 0.60, blue: 0.30), gold],
                                     startPoint: .topLeading, endPoint: .bottomTrailing)
    static let bee = asset("Bee")
    static let texture = asset("Card")

    private static func asset(_ name: String) -> Image {
        let url = Bundle.main.url(forResource: name, withExtension: "png")
            ?? Bundle.module.url(forResource: name, withExtension: "png")
        guard let url, let image = NSImage(contentsOf: url) else { return Image(systemName: "key.fill") }
        return Image(nsImage: image)
    }
}

struct CardButton: ButtonStyle {
    var primary = false
    @Environment(\.isEnabled) private var enabled
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var hover = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 14, weight: .semibold))
            .foregroundStyle(primary ? Card.ink : Card.ivory)
            .frame(maxWidth: .infinity).frame(height: 40)
            .background {
                if primary {
                    LinearGradient(colors: [Card.gold, Card.ivory, Card.gold], startPoint: .topLeading, endPoint: .bottomTrailing)
                } else {
                    Card.ink.opacity(0.75).overlay(.white.opacity(hover ? 0.14 : 0.03))
                }
            }
            .clipShape(.rect(cornerRadius: 12))
            .overlay { RoundedRectangle(cornerRadius: 12).strokeBorder(Card.gold.opacity(hover ? 0.85 : 0.36)) }
            .shadow(color: primary && hover ? Card.gold.opacity(0.27) : .clear, radius: 9)
            .scaleEffect(reduceMotion ? 1 : (configuration.isPressed ? 0.96 : (hover ? 1.02 : 1)))
            .opacity(enabled ? 1 : 0.4)
            .contentShape(.rect)
            .onHover { hover = $0 }
            .animation(.easeOut(duration: 0.14), value: hover)
            .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
    }
}

struct CardIcon: ButtonStyle {
    @State private var hover = false
    @Environment(\.isEnabled) private var enabled
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 14, weight: .medium))
            .foregroundStyle(hover ? Card.gold : Card.ivory)
            .frame(minWidth: 28, minHeight: 28)
            .background(.white.opacity(hover ? 0.12 : 0), in: .capsule)
            .opacity(enabled ? (configuration.isPressed ? 0.6 : 1) : 0.4)
            .contentShape(.rect).onHover { hover = $0 }
    }
}

struct CardSurface<Content: View>: View {
    @ViewBuilder let content: Content
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var pointer: CGPoint?
    @State private var shine = false
    private let outline = RoundedRectangle(cornerRadius: 24, style: .continuous)

    var body: some View {
        ZStack {
            Card.ink
            Card.texture.resizable().frame(width: Card.size.width, height: Card.size.height)
                .accessibilityHidden(true)
            if !reduceMotion {
                LinearGradient(colors: [.clear, Card.gold.opacity(0.17), .white.opacity(0.08), .clear],
                               startPoint: .leading, endPoint: .trailing)
                    .frame(width: 155, height: 500).rotationEffect(.degrees(23))
                    .offset(x: shine ? 460 : -460)
                    .blendMode(.plusLighter)
                if let pointer {
                    RadialGradient(colors: [Card.gold.opacity(0.16), .clear], center: .center,
                                   startRadius: 0, endRadius: 175)
                        .frame(width: 350, height: 350).position(pointer)
                        .blendMode(.plusLighter).allowsHitTesting(false)
                }
            }
            content
                .foregroundStyle(Card.ivory).tint(Card.gold)
                .padding(.horizontal, 26).padding(.top, 17).padding(.bottom, 22)
                .frame(width: Card.size.width, height: Card.size.height)
        }
        .frame(width: Card.size.width, height: Card.size.height)
        .clipShape(outline)
        .overlay {
            outline.strokeBorder(LinearGradient(colors: [Card.gold.opacity(0.9), .white.opacity(0.14), Card.gold.opacity(0.55),
                                                         .white.opacity(0.1), Card.gold.opacity(0.7)],
                                                startPoint: .topLeading, endPoint: .bottomTrailing), lineWidth: 1)
                .allowsHitTesting(false)
        }
        .onContinuousHover { phase in
            guard !reduceMotion else { return }
            switch phase {
            case .active(let point): pointer = point
            case .ended: pointer = nil
            }
        }
        .onAppear {
            if !reduceMotion { withAnimation(.easeInOut(duration: 1.45).delay(0.2)) { shine = true } }
        }
    }
}

struct CardTurn: ViewModifier {
    let angle: Double
    func body(content: Content) -> some View {
        content.rotation3DEffect(.degrees(angle), axis: (x: 0, y: 1, z: 0), perspective: 0.25)
    }
}

// The title area doubles as the drag handle for the borderless floating panel.
struct CardHandle: NSViewRepresentable {
    final class Handle: NSView {
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override func mouseDown(with event: NSEvent) { window?.performDrag(with: event) }
    }
    func makeNSView(context: Context) -> Handle { Handle() }
    func updateNSView(_ nsView: Handle, context: Context) {}
}

struct CardHeader<Actions: View>: View {
    let model: AppModel
    @ViewBuilder var actions: Actions

    var body: some View {
        HStack(spacing: 6) {
            HStack(spacing: 7) {
                Card.bee.resizable().frame(width: 42, height: 42).padding(.leading, -4).accessibilityHidden(true)
                Text("小密").font(.system(size: 21, weight: .bold)).tracking(3).foregroundStyle(Card.ivory)
                Spacer()
            }
            .frame(height: 42).contentShape(.rect).overlay(CardHandle()).help("拖动小密")
            actions
            Button { model.panel?.miniaturize(nil) } label: { Image(systemName: "minus") }
                .buttonStyle(CardIcon()).help("最小化")
            Button { NSApp.terminate(nil) } label: { Image(systemName: "xmark") }
                .buttonStyle(CardIcon()).help("退出小密")
        }
    }
}

struct Chip: View {
    var body: some View {
        HStack(spacing: 9) {
            RoundedRectangle(cornerRadius: 7).fill(Card.foil)
                .overlay {
                    Path { path in
                        for x in [0.0, 46.0] {
                            let inner = x == 0 ? 12.0 : 34.0
                            for y in [11.0, 23.0] {
                                path.move(to: CGPoint(x: x, y: y))
                                path.addLine(to: CGPoint(x: inner, y: y))
                            }
                            path.move(to: CGPoint(x: x, y: 0))
                            path.addLine(to: CGPoint(x: inner, y: 9))
                            path.addLine(to: CGPoint(x: inner, y: 25))
                            path.addLine(to: CGPoint(x: x, y: 34))
                        }
                        path.addRoundedRect(in: CGRect(x: 12, y: 6, width: 22, height: 22), cornerSize: .init(width: 6, height: 6))
                    }
                    .stroke(Color.brown.opacity(0.8), lineWidth: 0.85)
                    .clipShape(.rect(cornerRadius: 7))
                }
                .frame(width: 46, height: 34)
            Image(systemName: "wave.3.right").font(.system(size: 19)).foregroundStyle(Card.gold.opacity(0.8))
        }
        .accessibilityHidden(true)
    }
}
