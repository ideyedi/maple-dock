import MapleModels
import MapleOpenAPI
import MapleStorage
import MapleSync
import Observation

/// 목록에 올려 둔 캐릭터들.
@Observable
final class CharacterLibrary {
    private(set) var characters: [SavedCharacter] = []
    private(set) var isLoading = false
    var error: String?

    var visibleCharacters: [SavedCharacter] { characters.filter { !$0.isHidden } }
    var hiddenCharacters: [SavedCharacter] { characters.filter(\.isHidden) }

    private let access: APIAccess
    private let store: SnapshotStore

    init(access: APIAccess, store: SnapshotStore) {
        self.access = access
        self.store = store
    }

    func load() async {
        await perform { }
    }

    /// 키를 발급받은 계정의 캐릭터를 불러온다.
    func syncAccount() async {
        await perform { [access, store] in
            guard let client = access.client else { return }
            let list = try Endpoint.characterList.decode(await client.data(for: .characterList))
            try await store.replaceAccountCharacters(with: list.accounts.flatMap(\.characters).map(SavedCharacter.init))
        }
    }

    /// 닉네임으로 찾아 목록에 넣고 ocid 를 돌려준다. 실패하면 nil.
    func add(name: String) async -> String? {
        var added: String?
        await perform { [access, store] in
            guard let client = access.client else { return }
            let ocid = try Endpoint.characterID(name: name).decode(await client.data(for: .characterID(name: name))).ocid
            // 이미 계정 캐릭터로 있으면 그대로 두고, 숨겨 두었으면 다시 보인다.
            try await store.setHidden(false, ocid: ocid)
            if try await !store.characters().contains(where: { $0.ocid == ocid }) {
                try await SnapshotLoader(client: client, store: store).refresh(.basic, ocid: ocid)
                guard let basic = try await store.latest(.basic, ocid: ocid)?.value else { return }
                try await store.save(SavedCharacter(ocid: ocid, basic: basic, origin: .manual))
            }
            added = ocid
        }
        return added
    }

    func remove(_ character: SavedCharacter) async {
        await perform { [store] in try await store.removeCharacter(ocid: character.ocid) }
    }

    func setHidden(_ isHidden: Bool, _ character: SavedCharacter) async {
        await perform { [store] in try await store.setHidden(isHidden, ocid: character.ocid) }
    }

    private func perform(_ action: () async throws -> Void) async {
        isLoading = true
        defer { isLoading = false }
        do {
            try await action()
            characters = try await store.characters()
            error = nil
        } catch {
            self.error = message(for: error)
        }
    }
}
