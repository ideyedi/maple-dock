import MapleModels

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
    /// 목록에서 숨겨 둔 캐릭터인지.
    public let isHidden: Bool

    public var id: String { ocid }

    public init(ocid: String, name: String, world: String, job: String, level: Int, origin: Origin, isHidden: Bool = false) {
        self.ocid = ocid
        self.name = name
        self.world = world
        self.job = job
        self.level = level
        self.origin = origin
        self.isHidden = isHidden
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

    /// 계정 목록을 새로 받으면 `character` 가 통째로 바뀌므로 따로 둔다.
    static let hiddenCharacterTable = "CREATE TABLE IF NOT EXISTS hidden_character (ocid TEXT NOT NULL PRIMARY KEY)"

    /// 레벨이 높은 순서.
    public func characters() throws -> [SavedCharacter] {
        try database.rows("""
            SELECT ocid, name, world, job, level, origin, ocid IN (SELECT ocid FROM hidden_character)
            FROM character ORDER BY level DESC, name
            """) {
            SavedCharacter(
                ocid: SQLiteDatabase.text($0, 0),
                name: SQLiteDatabase.text($0, 1),
                world: SQLiteDatabase.text($0, 2),
                job: SQLiteDatabase.text($0, 3),
                level: SQLiteDatabase.integer($0, 4),
                origin: .init(rawValue: SQLiteDatabase.text($0, 5)) ?? .manual,
                isHidden: SQLiteDatabase.integer($0, 6) != 0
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

    public func setHidden(_ isHidden: Bool, ocid: String) throws {
        try database.execute(
            isHidden
                ? "INSERT OR IGNORE INTO hidden_character (ocid) VALUES (?)"
                : "DELETE FROM hidden_character WHERE ocid = ?",
            [.text(ocid)]
        )
    }

    /// 목록에서만 뺀다. 받아 둔 기록은 지우지 않는다.
    public func removeCharacter(ocid: String) throws {
        try database.execute("DELETE FROM character WHERE ocid = ?", [.text(ocid)])
    }
}
