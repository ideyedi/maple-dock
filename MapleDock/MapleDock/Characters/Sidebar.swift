import MapleStorage
import MapleUpdate
import SwiftUI

enum Destination: Hashable {
    case character(ocid: String)
    case enhancement
    case auction
}

struct Sidebar: View {
    let access: APIAccess
    let library: CharacterLibrary
    let update: UpdateModel
    @Binding var selection: Destination?
    @State private var isAdding = false
    @AppStorage("sidebar.world") private var world = ""
    @State private var showsHidden = false

    var body: some View {
        List(selection: $selection) {
            Section("캐릭터") {
                ForEach(shownCharacters) { character in
                    CharacterRow(character: character)
                        .tag(Destination.character(ocid: character.ocid))
                        .contextMenu {
                            switch character.origin {
                            case .account: Button("숨기기") { hide(character) }
                            case .manual: Button("목록에서 빼기") { remove(character) }
                            }
                        }
                }
            }
            if !library.hiddenCharacters.isEmpty {
                Section("숨긴 캐릭터 (\(library.hiddenCharacters.count))", isExpanded: $showsHidden) {
                    ForEach(library.hiddenCharacters) { character in
                        CharacterRow(character: character)
                            .tag(Destination.character(ocid: character.ocid))
                            .contextMenu {
                                Button("다시 보이기") { Task { await library.setHidden(false, character) } }
                            }
                    }
                }
            }
            Section("계정") {
                Label("강화 통계", systemImage: "star")
                    .tag(Destination.enhancement)
            }
            Section("거래") {
                Label("웹 옥션", systemImage: "storefront")
                    .tag(Destination.auction)
            }
        }
        .safeAreaInset(edge: .top, spacing: 0) {
            if worlds.count > 1 { worldPicker }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) { footer }
        .toolbar {
            ToolbarItemGroup {
                Button("계정 캐릭터 불러오기", systemImage: "arrow.down.circle") {
                    Task { await library.syncAccount() }
                }
                .disabled(!canFetch)
                Button("닉네임으로 추가", systemImage: "plus") { isAdding = true }
                    .disabled(!canFetch)
                    .popover(isPresented: $isAdding, arrowEdge: .bottom) {
                        AddCharacterForm(library: library) { selection = .character(ocid: $0) }
                    }
            }
        }
    }

    private var characters: [SavedCharacter] { library.visibleCharacters }

    private var worlds: [String] { Set(characters.map(\.world)).sorted() }

    /// 골라 둔 월드의 캐릭터가 모두 없어졌으면 전체를 보인다.
    private var chosenWorld: String { worlds.contains(world) ? world : "" }

    private var shownCharacters: [SavedCharacter] {
        chosenWorld.isEmpty ? characters : characters.filter { $0.world == chosenWorld }
    }

    private var worldPicker: some View {
        Picker("월드", selection: Binding(get: { chosenWorld }, set: { world = $0 })) {
            Text("전체 월드 (\(characters.count))").tag("")
            Divider()
            ForEach(worlds, id: \.self) { name in
                Text("\(name) (\(characters.count { $0.world == name }))").tag(name)
            }
        }
        .labelsHidden()
        .buttonSizing(.flexible)
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
    }

    private var canFetch: Bool { access.client != nil && !library.isLoading }

    private var footer: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let error = library.error {
                Text(error).foregroundStyle(.red)
            }
            if let release = update.available {
                Link(destination: release.page) {
                    Label("새 버전 \(release.version.description)", systemImage: "arrow.up.forward.square")
                }
                .foregroundStyle(Theme.maple)
            }
            Group {
                Text("Data based on NEXON Open API")
                Text("이미지 출처: 넥슨 메이플스토리")
            }
            .foregroundStyle(.tertiary)
        }
        .font(.caption)
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(12)
    }

    private func hide(_ character: SavedCharacter) {
        if selection == .character(ocid: character.ocid) { selection = nil }
        Task { await library.setHidden(true, character) }
    }

    private func remove(_ character: SavedCharacter) {
        if selection == .character(ocid: character.ocid) { selection = nil }
        Task { await library.remove(character) }
    }
}

private struct CharacterRow: View {
    let character: SavedCharacter

    var body: some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) {
                Text(character.name)
                HStack(spacing: 4) {
                    WorldIcon(world: character.world)
                    Text("\(character.world) · \(character.job)")
                }
                .font(.caption)
                .foregroundStyle(.secondary)
            }
            .lineLimit(1)
            Spacer()
            Text("\(character.level)")
                .monospacedDigit()
                .foregroundStyle(.secondary)
        }
        .padding(.vertical, 2)
    }
}

private struct AddCharacterForm: View {
    let library: CharacterLibrary
    let onAdd: (String) -> Void
    @State private var name = ""
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                TextField("닉네임", text: $name)
                    .frame(width: 180)
                    .onSubmit(add)
                Button("추가", action: add)
                    .disabled(trimmed.isEmpty || library.isLoading)
            }
            if let error = library.error {
                Text(error).font(.callout).foregroundStyle(.red)
            }
        }
        .padding(14)
        .onAppear { library.error = nil }
    }

    private var trimmed: String { name.trimmingCharacters(in: .whitespaces) }

    private func add() {
        guard !trimmed.isEmpty else { return }
        Task {
            guard let ocid = await library.add(name: trimmed) else { return }
            onAdd(ocid)
            dismiss()
        }
    }
}
