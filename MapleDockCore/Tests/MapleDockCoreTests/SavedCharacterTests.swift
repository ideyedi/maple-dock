import Foundation
import Testing
@testable import MapleDockCore

struct SavedCharacterTests {
    private func character(_ ocid: String, level: Int, _ origin: SavedCharacter.Origin) -> SavedCharacter {
        SavedCharacter(ocid: ocid, name: ocid, world: "월드", job: "직업", level: level, origin: origin)
    }

    @Test func 계정_목록을_바꿔도_직접_추가한_캐릭터는_남는다() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: directory.appending(path: "s.sqlite"))
        try await store.save(character("manual", level: 100, .manual))
        try await store.replaceAccountCharacters(with: [character("old", level: 200, .account)])
        try await store.replaceAccountCharacters(with: [character("new", level: 250, .account), character("low", level: 10, .account)])
        #expect(try await store.characters().map(\.ocid) == ["new", "manual", "low"])

        try await store.removeCharacter(ocid: "manual")
        #expect(try await store.characters().map(\.ocid) == ["new", "low"])
    }

    @Test func 숨긴_캐릭터는_계정_목록을_다시_받아도_숨겨져_있다() async throws {
        let directory = FileManager.default.temporaryDirectory.appending(path: "MapleDock-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: directory) }
        let store = try SnapshotStore(fileURL: directory.appending(path: "s.sqlite"))
        let account = [character("shown", level: 200, .account), character("gone", level: 100, .account)]
        try await store.replaceAccountCharacters(with: account)
        try await store.setHidden(true, ocid: "gone")
        try await store.replaceAccountCharacters(with: account)
        #expect(try await store.characters().map(\.isHidden) == [false, true])

        try await store.setHidden(false, ocid: "gone")
        #expect(try await store.characters().map(\.isHidden) == [false, false])
    }
}
