import SQLite3

/// 목록에 올려 둔 캐릭터.
public struct SavedCharacter: Sendable, Identifiable, Hashable {
    public enum Origin: String, Sendable {
        /// 키를 발급받은 계정의 캐릭터.
        case account
        /// 닉네임으로 추가한 캐릭터.
        case manual
    }

    public let ocid: String
    public let name: String
    public let world: String
    public let job: String
    public let level: Int
    public let origin: Origin

    public var id: String { ocid }

    public init(ocid: String, name: String, world: String, job: String, level: Int, origin: Origin) {
        self.ocid = ocid
        self.name = name
        self.world = world
        self.job = job
        self.level = level
        self.origin = origin
    }
}

extension SavedCharacter {
    public init(_ character: CharacterList.Character) {
        self.init(
            ocid: character.ocid,
            name: character.name,
            world: character.world,
            job: character.job,
            level: character.level,
            origin: .account
        )
    }

    public init(ocid: String, basic: CharacterBasic, origin: Origin) {
        self.init(
            ocid: ocid,
            name: basic.name,
            world: basic.world,
            job: basic.job,
            level: basic.level,
            origin: origin
        )
    }
}

extension SnapshotStore {
    static let characterTable = """
        CREATE TABLE IF NOT EXISTS character (
            ocid TEXT NOT NULL PRIMARY KEY, name TEXT NOT NULL, world TEXT NOT NULL,
            job TEXT NOT NULL, level INTEGER NOT NULL, origin TEXT NOT NULL
        )
        """

    /// 레벨이 높은 순서.
    public func characters() throws -> [SavedCharacter] {
        try database.rows("SELECT ocid, name, world, job, level, origin FROM character ORDER BY level DESC, name") {
            SavedCharacter(
                ocid: SQLiteDatabase.text($0, 0),
                name: SQLiteDatabase.text($0, 1),
                world: SQLiteDatabase.text($0, 2),
                job: SQLiteDatabase.text($0, 3),
                level: Int(sqlite3_column_int64($0, 4)),
                origin: .init(rawValue: SQLiteDatabase.text($0, 5)) ?? .manual
            )
        }
    }

    public func save(_ character: SavedCharacter) throws {
        try database.execute(
            "INSERT OR REPLACE INTO character (ocid, name, world, job, level, origin) VALUES (?, ?, ?, ?, ?, ?)",
            [
                .text(character.ocid), .text(character.name), .text(character.world),
                .text(character.job), .integer(character.level), .text(character.origin.rawValue),
            ]
        )
    }

    /// 계정 캐릭터를 새 목록으로 바꾼다. 닉네임으로 추가한 캐릭터는 남긴다.
    public func replaceAccountCharacters(with characters: [SavedCharacter]) throws {
        try database.transaction {
            try database.execute(
                "DELETE FROM character WHERE origin = ?",
                [.text(SavedCharacter.Origin.account.rawValue)]
            )
            for character in characters { try save(character) }
        }
    }

    /// 목록에서만 뺀다. 받아 둔 기록은 지우지 않는다.
    public func removeCharacter(ocid: String) throws {
        try database.execute("DELETE FROM character WHERE ocid = ?", [.text(ocid)])
    }
}
