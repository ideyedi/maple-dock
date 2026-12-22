import Foundation
import MapleModels

/// 강화 이력을 받지 않은 날.
public struct EnhancementPlan: Sendable, Equatable {
    package struct Item: Sendable, Equatable {
        package let kind: EnhancementKind
        package let date: GameDate
    }

    package let items: [Item]
    public let account: AccountID

    /// 적어도 드는 호출 횟수. 하루에 1,000건이 넘으면 더 든다.
    public var callCount: Int { items.count }
}

/// 기간 안에 강화한 결과를 센 것.
public struct EnhancementStatistics: Sendable, Equatable {
    public struct Starforce: Sendable, Equatable, Identifiable {
        /// 시도하기 전의 스타포스.
        public let star: Int
        public let tries: Int
        public let successes: Int
        public let destroyed: Int

        public var id: Int { star }
    }

    public struct Potential: Sendable, Equatable, Identifiable {
        /// 큐브나 재설정의 종류.
        public let source: String
        public let tries: Int
        public let gradeUps: Int

        public var id: String { source }
    }

    /// 높은 단계부터.
    public let starforce: [Starforce]
    /// 주문서나 특수 재화로 올린 횟수. 위의 표에는 들어가지 않는다.
    public let scrollTries: Int
    /// 많이 쓴 것부터.
    public let potential: [Potential]
}

extension SnapshotStore {
    /// 받은 원본. 하루를 다 받아야 넣으므로 0번 장이 있으면 그날은 끝난 것이다.
    static let enhancementPageTable = """
        CREATE TABLE IF NOT EXISTS enhancement_page (
            account TEXT NOT NULL DEFAULT '', kind TEXT NOT NULL, date TEXT NOT NULL, page INTEGER NOT NULL, body BLOB NOT NULL,
            PRIMARY KEY (account, kind, date, page)
        )
        """
    static let starforceTable = """
        CREATE TABLE IF NOT EXISTS starforce_try (
            account TEXT NOT NULL DEFAULT '', id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            before INTEGER NOT NULL, after INTEGER NOT NULL, destroyed INTEGER NOT NULL, scroll TEXT NOT NULL,
            PRIMARY KEY (account, id)
        )
        """
    static let potentialTable = """
        CREATE TABLE IF NOT EXISTS potential_try (
            account TEXT NOT NULL DEFAULT '', kind TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            source TEXT NOT NULL, grade_up INTEGER NOT NULL,
            PRIMARY KEY (account, kind, id)
        )
        """
    /// 셀 때 쓰는 값을 모두 넣어, 표를 읽지 않고 색인만으로 기간을 센다.
    static let enhancementIndexes = [
        "CREATE INDEX IF NOT EXISTS starforce_by_date ON starforce_try (account, date, character, scroll, before, after, destroyed)",
        "CREATE INDEX IF NOT EXISTS starforce_by_character ON starforce_try (account, character)",
        "CREATE INDEX IF NOT EXISTS potential_by_date ON potential_try (account, date, character, source, grade_up)",
        "CREATE INDEX IF NOT EXISTS potential_by_character ON potential_try (account, character)",
    ]

    public func enhancementPlan(for account: AccountID, from first: GameDate, through last: GameDate) throws -> EnhancementPlan {
        let saved = Set(try database.rows("SELECT kind, date FROM enhancement_page WHERE account = ? AND page = 0", [.text(account.ouid)]) {
            "\(SQLiteDatabase.text($0, 0)) \(SQLiteDatabase.text($0, 1))"
        })
        var items: [EnhancementPlan.Item] = []
        var day = last
        while day >= first {
            items += EnhancementKind.allCases
                .filter { !saved.contains("\($0.rawValue) \(day)") }
                .map { EnhancementPlan.Item(kind: $0, date: day) }
            day = day.adding(days: -1)
        }
        return EnhancementPlan(items: items, account: account)
    }

    package func saveEnhancements(
        _ pages: [(body: Data, page: EnhancementPage)],
        of item: EnhancementPlan.Item,
        for account: AccountID
    ) throws {
        let day = item.date.description
        let owner = SQLiteDatabase.Value.text(account.ouid), kind = SQLiteDatabase.Value.text(item.kind.rawValue)
        try database.transaction {
            for (index, (body, page)) in pages.enumerated() {
                try database.execute(
                    "INSERT OR REPLACE INTO enhancement_page (account, kind, date, page, body) VALUES (?, ?, ?, ?, ?)",
                    [owner, kind, .text(day), .integer(index), .blob(Self.compress(body))]
                )
                // 다음 장이 다른 날로 넘어갈 수 있어, 물어본 날의 것만 센다.
                for entry in page.starforce where entry.date == day {
                    try database.execute(
                        "INSERT OR REPLACE INTO starforce_try (account, id, date, character, before, after, destroyed, scroll) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                        [
                            owner, .text(entry.id), .text(day), .text(entry.character), .integer(entry.before),
                            .integer(entry.after), .integer(entry.isDestroyed ? 1 : 0), .text(entry.scroll ?? ""),
                        ]
                    )
                }
                for entry in page.potential where entry.date == day {
                    try database.execute(
                        "INSERT OR REPLACE INTO potential_try (account, kind, id, date, character, source, grade_up) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        [owner, kind, .text(entry.id), .text(day), .text(entry.character), .text(entry.source), .integer(entry.isGradeUp ? 1 : 0)]
                    )
                }
            }
        }
    }

    /// 강화한 적이 있는 캐릭터 이름. 줄을 모두 읽지 않고 색인에서 다음 이름으로 건너뛴다.
    public func enhancedCharacters(of account: AccountID) throws -> [String] {
        let names = try ["starforce_try", "potential_try"].flatMap { table in
            try database.rows(
                """
                WITH RECURSIVE name(value) AS (
                    SELECT MIN(character) FROM \(table) WHERE account = ?1
                    UNION ALL
                    SELECT (SELECT MIN(character) FROM \(table) WHERE account = ?1 AND character > value)
                    FROM name WHERE value IS NOT NULL
                )
                SELECT value FROM name WHERE value IS NOT NULL
                """,
                [.text(account.ouid)]
            ) { SQLiteDatabase.text($0, 0) }
        }
        return Set(names).sorted()
    }

    /// `character` 가 nil 이면 계정 전체를 센다.
    public func enhancementStatistics(
        for account: AccountID,
        from first: GameDate,
        through last: GameDate,
        character: String? = nil
    ) throws -> EnhancementStatistics {
        // `+` 를 붙여 캐릭터 색인 대신 날짜 색인을 쓰게 한다. 캐릭터로 찾으면 모든 기간의 줄을 읽는다.
        let scope = "account = ? AND date BETWEEN ? AND ?" + (character == nil ? "" : " AND +character = ?")
        let values: [SQLiteDatabase.Value] = [.text(account.ouid), .text(first.description), .text(last.description)] + (character.map { [.text($0)] } ?? [])
        return EnhancementStatistics(
            starforce: try database.rows(
                """
                SELECT before, COUNT(*), SUM(after > before), SUM(destroyed) FROM starforce_try
                WHERE \(scope) AND scroll = '' GROUP BY before ORDER BY before DESC
                """,
                values
            ) {
                .init(
                    star: SQLiteDatabase.integer($0, 0), tries: SQLiteDatabase.integer($0, 1),
                    successes: SQLiteDatabase.integer($0, 2), destroyed: SQLiteDatabase.integer($0, 3)
                )
            },
            scrollTries: try database.firstRow("SELECT COUNT(*) FROM starforce_try WHERE \(scope) AND scroll <> ''", values) {
                SQLiteDatabase.integer($0, 0)
            } ?? 0,
            potential: try database.rows(
                "SELECT source, COUNT(*), SUM(grade_up) FROM potential_try WHERE \(scope) GROUP BY source ORDER BY 2 DESC, source",
                values
            ) {
                .init(source: SQLiteDatabase.text($0, 0), tries: SQLiteDatabase.integer($0, 1), gradeUps: SQLiteDatabase.integer($0, 2))
            }
        )
    }
}
