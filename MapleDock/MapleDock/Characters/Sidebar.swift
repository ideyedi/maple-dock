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
    @AppStorage("character.mainOcid") private var mainCharacterOcid = ""
    @State private var isAdding = false
    @State private var isPickingCharacter = false
    @AppStorage("sidebar.world") private var world = ""
    @State private var showsHidden = false

    var body: some View {
        List(selection: $selection) {
            Section("캐릭터") {
                ForEach(shownCharacters) { character in
                    CharacterRow(
                        character: character,
                        isMain: character.ocid == mainCharacterOcid
                    )
                    .tag(Destination.character(ocid: character.ocid))
                    .contextMenu {
                        mainCharacterMenuButton(for: character)
                        Divider()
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
                        CharacterRow(
                            character: character,
                            isMain: character.ocid == mainCharacterOcid
                        )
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
            if !characters.isEmpty {
                characterSwitcher
            }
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

    private var characters: [SavedCharacter] {
        // 대표 캐릭터가 있으면 맨 위에 둔다.
        library.visibleCharacters.sorted { lhs, rhs in
            let leftMain = lhs.ocid == mainCharacterOcid
            let rightMain = rhs.ocid == mainCharacterOcid
            if leftMain != rightMain { return leftMain }
            return false
        }
    }

    private var worlds: [String] { Set(characters.map(\.world)).sorted() }

    /// 골라 둔 월드의 캐릭터가 모두 없어졌으면 전체를 보인다.
    private var chosenWorld: String { worlds.contains(world) ? world : "" }

    private var shownCharacters: [SavedCharacter] {
        chosenWorld.isEmpty ? characters : characters.filter { $0.world == chosenWorld }
    }

    private var activeCharacter: SavedCharacter? {
        if case .character(let ocid) = selection {
            return library.characters.first { $0.ocid == ocid }
        }
        return characters.first { $0.ocid == mainCharacterOcid } ?? characters.first
    }

    /// 메이플 핸즈처럼 위쪽 카드에서 서버와 캐릭터를 함께 고르고 바로 해당 캐릭터를 연다.
    private var characterSwitcher: some View {
        Button {
            isPickingCharacter.toggle()
        } label: {
            HStack(spacing: 10) {
                if let active = activeCharacter {
                    WorldIcon(world: active.world)
                        .frame(width: 18, height: 18)
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 4) {
                            if active.ocid == mainCharacterOcid {
                                Image(systemName: "star.fill")
                                    .font(.caption2)
                                    .foregroundStyle(Theme.maple)
                            }
                            Text(active.name)
                                .fontWeight(.semibold)
                                .lineLimit(1)
                        }
                        Text("\(active.world) · Lv.\(active.level)")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .monospacedDigit()
                            .lineLimit(1)
                    }
                } else {
                    Text("캐릭터 선택").foregroundStyle(.secondary)
                }
                Spacer()
                Image(systemName: "chevron.up.chevron.down")
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .background(Theme.raised, in: .rect(cornerRadius: 8))
            .overlay { RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.line) }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .popover(isPresented: $isPickingCharacter, arrowEdge: .bottom) {
            CharacterPickerPopover(
                characters: characters,
                worlds: worlds,
                selectedWorld: $world,
                activeOcid: activeCharacter?.ocid,
                mainCharacterOcid: $mainCharacterOcid,
                onSelect: { character in
                    selection = .character(ocid: character.ocid)
                    isPickingCharacter = false
                }
            )
        }
    }

    @ViewBuilder private func mainCharacterMenuButton(for character: SavedCharacter) -> some View {
        if character.ocid == mainCharacterOcid {
            Button("대표 캐릭터 해제") { mainCharacterOcid = "" }
        } else {
            Button("대표 캐릭터로 설정") { mainCharacterOcid = character.ocid }
        }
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
        if mainCharacterOcid == character.ocid { mainCharacterOcid = "" }
        if selection == .character(ocid: character.ocid) { selection = nil }
        Task { await library.setHidden(true, character) }
    }

    private func remove(_ character: SavedCharacter) {
        if mainCharacterOcid == character.ocid { mainCharacterOcid = "" }
        if selection == .character(ocid: character.ocid) { selection = nil }
        Task { await library.remove(character) }
    }
}

/// 메이플 핸즈 스타일의 서버·캐릭터 선택 팝오버.
private struct CharacterPickerPopover: View {
    let characters: [SavedCharacter]
    let worlds: [String]
    @Binding var selectedWorld: String
    let activeOcid: String?
    @Binding var mainCharacterOcid: String
    let onSelect: (SavedCharacter) -> Void

    private var chosenWorld: String { worlds.contains(selectedWorld) ? selectedWorld : "" }

    private var filteredCharacters: [SavedCharacter] {
        chosenWorld.isEmpty ? characters : characters.filter { $0.world == chosenWorld }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            if worlds.count > 1 {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        worldChip(title: "전체", count: characters.count, value: "")
                        ForEach(worlds, id: \.self) { name in
                            worldChip(title: name, count: characters.count { $0.world == name }, value: name)
                        }
                    }
                    .padding(.horizontal, 12)
                }
                Divider()
            }

            ScrollView {
                VStack(spacing: 4) {
                    ForEach(filteredCharacters) { character in
                        let isActive = character.ocid == activeOcid
                        let isMain = character.ocid == mainCharacterOcid
                        HStack(spacing: 8) {
                            Button {
                                onSelect(character)
                            } label: {
                                HStack(spacing: 8) {
                                    WorldIcon(world: character.world)
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(character.name)
                                            .fontWeight(isActive ? .semibold : .regular)
                                            .lineLimit(1)
                                        Text("\(character.world) · \(character.job)")
                                            .font(.caption)
                                            .foregroundStyle(.secondary)
                                            .lineLimit(1)
                                    }
                                    Spacer()
                                    Text("Lv.\(character.level)")
                                        .font(.caption)
                                        .monospacedDigit()
                                        .foregroundStyle(.secondary)
                                    if isActive {
                                        Image(systemName: "checkmark")
                                            .font(.caption.weight(.semibold))
                                            .foregroundStyle(Theme.maple)
                                    }
                                }
                                .contentShape(Rectangle())
                            }
                            .buttonStyle(.plain)

                            Button {
                                mainCharacterOcid = isMain ? "" : character.ocid
                            } label: {
                                Image(systemName: isMain ? "star.fill" : "star")
                                    .font(.caption)
                                    .foregroundStyle(isMain ? Theme.maple : .secondary)
                                    .frame(width: 22, height: 22)
                                    .contentShape(Rectangle())
                            }
                            .buttonStyle(.plain)
                            .help(isMain ? "대표 캐릭터 해제" : "대표 캐릭터로 설정")
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 7)
                        .background(isActive ? Theme.raised : .clear, in: .rect(cornerRadius: 8))
                    }
                }
                .padding(.horizontal, 10)
                .padding(.bottom, 10)
            }
            .frame(maxHeight: 320)
        }
        .padding(.top, 12)
        .frame(width: 320)
    }

    private func worldChip(title: String, count: Int, value: String) -> some View {
        let isSelected = chosenWorld == value
        return Button {
            selectedWorld = value
        } label: {
            HStack(spacing: 4) {
                if !value.isEmpty {
                    WorldIcon(world: value).frame(width: 14, height: 14)
                }
                Text("\(title) \(count)")
                    .font(.caption.weight(isSelected ? .semibold : .regular))
                    .monospacedDigit()
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 5)
            .foregroundStyle(isSelected ? .primary : .secondary)
            .background(isSelected ? Theme.raised : Theme.surface, in: Capsule())
            .overlay { Capsule().strokeBorder(isSelected ? Theme.maple : Theme.line) }
        }
        .buttonStyle(.plain)
    }
}

private struct CharacterRow: View {
    let character: SavedCharacter
    let isMain: Bool

    var body: some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 4) {
                    if isMain {
                        Image(systemName: "star.fill")
                            .font(.caption2)
                            .foregroundStyle(Theme.maple)
                    }
                    Text(character.name)
                }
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
