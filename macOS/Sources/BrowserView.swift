import SwiftUI

struct BrowserView: View {
    @Bindable var model: AppModel
    @FocusState private var searching: Bool

    var body: some View {
        VStack(spacing: 9) {
            HStack(spacing: 12) {
                Image(systemName: "magnifyingglass")
                TextField("", text: $model.query, prompt: Text("搜索备注或账号").foregroundColor(Card.ivory.opacity(0.58)))
                    .textFieldStyle(.plain).focused($searching).autocorrectionDisabled()
                    .onExitCommand { model.browsing = false }
                    .onSubmit { if model.selected != nil { model.browsing = false } }
                if !model.query.isEmpty {
                    Button { model.query = "" } label: { Image(systemName: "xmark.circle.fill") }
                        .buttonStyle(.plain).help("清空搜索")
                }
                Rectangle().fill(Card.gold.opacity(0.28)).frame(width: 1, height: 16)
                Menu {
                    Button("全部分类") { model.category = nil }
                    Button("未分类") { model.category = "" }
                    ForEach(model.categories, id: \.self) { name in Button(name) { model.category = name } }
                } label: {
                    HStack {
                        Text(model.category.map { $0.isEmpty ? "未分类" : $0 } ?? "全部分类")
                            .lineLimit(1).frame(maxWidth: 100, alignment: .trailing)
                        Image(systemName: "chevron.down").font(.caption)
                    }.foregroundStyle(Card.gold)
                }
                .menuIndicator(.hidden).buttonStyle(.plain)
            }
            .padding(.horizontal, 14).frame(height: 37)
            .surface(radius: 11, fill: Card.ink, border: Card.gold.opacity(0.42))
            if model.filtered.isEmpty {
                VStack(spacing: 12) {
                    Text(model.entries.isEmpty ? "还没有账号" : "没有匹配的账号")
                    if model.entries.isEmpty {
                        Button("新增记录") { model.edit() }.buttonStyle(.plain).foregroundStyle(Card.gold)
                    } else {
                        Button("清除筛选") { model.category = nil; model.query = "" }
                            .buttonStyle(.plain).foregroundStyle(Card.gold)
                    }
                }.frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollViewReader { proxy in
                    ScrollView {
                        LazyVStack(spacing: 2) {
                            ForEach(model.filtered) { entry in
                                HStack(spacing: 10) {
                                    Image(systemName: model.selection == entry.id ? "checkmark.circle.fill" : "circle")
                                        .foregroundStyle(Card.gold.opacity(model.selection == entry.id ? 1 : 0.26))
                                    Text(entry.name).fontWeight(.semibold).frame(width: 121, alignment: .leading)
                                    Text(entry.title.isEmpty ? "" : entry.login).truncationMode(.middle)
                                        .foregroundStyle(Card.ivory.opacity(0.78))
                                    Spacer()
                                    Text(entry.category).font(.caption).foregroundStyle(Card.gold).frame(maxWidth: 65, alignment: .trailing)
                                    Button { model.edit(entry) } label: { Image(systemName: "pencil") }
                                        .buttonStyle(CardIcon()).help("编辑")
                                }
                                .lineLimit(1).padding(.horizontal, 10).frame(height: 40)
                                .background(Card.gold.opacity(model.selection == entry.id ? 0.14 : 0), in: .rect(cornerRadius: 8))
                                .contentShape(.rect)
                                .onTapGesture { model.selection = entry.id; model.browsing = false }
                                .id(entry.id)
                            }
                        }
                    }
                    .onChange(of: model.selection, initial: true) { _, id in
                        if let id { proxy.scrollTo(id) }
                    }
                }
            }
        }
        .padding(10)
        .surface(radius: 16, fill: Card.ink.opacity(0.97), border: Card.gold.opacity(0.23))
        .onAppear { searching = true }
    }
}
