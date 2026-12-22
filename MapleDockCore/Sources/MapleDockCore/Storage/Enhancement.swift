import Foundation

/// 강화 이력을 받지 않은 날.
public struct EnhancementPlan: Sendable, Equatable {
    struct Item: Sendable, Equatable {
        let kind: EnhancementKind
        let date: GameDate
    }

    let items: [Item]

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
            kind TEXT NOT NULL, date TEXT NOT NULL, page INTEGER NOT NULL, body BLOB NOT NULL,
            PRIMARY KEY (kind, date, page)
        )
        """
    static let starforceTable = """
        CREATE TABLE IF NOT EXISTS starforce_try (
            id TEXT NOT NULL PRIMARY KEY, date TEXT NOT NULL, character TEXT NOT NULL,
            before INTEGER NOT NULL, after INTEGER NOT NULL, destroyed INTEGER NOT NULL, scroll TEXT NOT NULL
        )
        """
    static let potentialTable = """
        CREATE TABLE IF NOT EXISTS potential_try (
            kind TEXT NOT NULL, id TEXT NOT NULL, date TEXT NOT NULL, character TEXT NOT NULL,
            source TEXT NOT NULL, grade_up INTEGER NOT NULL,
            PRIMARY KEY (kind, id)
        )
        """
    /// 셀 때 쓰는 값을 모두 넣어, 표를 읽지 않고 색인만으로 기간을 센다.
    static let enhancementIndexes = [
        "CREATE INDEX IF NOT EXISTS starforce_by_date ON starforce_try (date, character, scroll, before, after, destroyed)",
        "CREATE INDEX IF NOT EXISTS starforce_by_character ON starforce_try (character)",
        "CREATE INDEX IF NOT EXISTS potential_by_date ON potential_try (date, character, source, grade_up)",
        "CREATE INDEX IF NOT EXISTS potential_by_character ON potential_try (character)",
    ]

    public func enhancementPlan(from first: GameDate, through last: GameDate) throws -> EnhancementPlan {
        let saved = Set(try database.rows("SELECT kind, date FROM enhancement_page WHERE page = 0") {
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
        return EnhancementPlan(items: items)
    }

    func saveEnhancements(_ pages: [(body: Data, page: EnhancementPage)], of kind: EnhancementKind, on date: GameDate) throws {
        let day = date.description
        try database.transaction {
            for (index, entry) in pages.enumerated() {
                try database.execute(
                    "INSERT OR REPLACE INTO enhancement_page (kind, date, page, body) VALUES (?, ?, ?, ?)",
                    [.text(kind.rawValue), .text(day), .integer(index), .blob(Self.compress(entry.body))]
                )
                // 다음 장이 다른 날로 넘어갈 수 있어, 물어본 날의 것만 센다.
                for item in entry.page.starforce where item.date == day {
                    try database.execute(
                        "INSERT OR REPLACE INTO starforce_try (id, date, character, before, after, destroyed, scroll) VALUES (?, ?, ?, ?, ?, ?, ?)",
                        [
                            .text(item.id), .text(day), .text(item.character), .integer(item.before),
                            .integer(item.after), .integer(item.isDestroyed ? 1 : 0), .text(item.scroll ?? ""),
                        ]
                    )
                }
                for item in entry.page.potential where item.date == day {
                    try database.execute(
                        "INSERT OR REPLACE INTO potential_try (kind, id, date, character, source, grade_up) VALUES (?, ?, ?, ?, ?, ?)",
                        [.text(kind.rawValue), .text(item.id), .text(day), .text(item.character), .text(item.source), .integer(item.isGradeUp ? 1 : 0)]
                    )
                }
            }
        }
    }

    /// 강화한 적이 있는 캐릭터 이름.
    public func enhancedCharacters() throws -> [String] {
        try database.rows("SELECT character FROM starforce_try UNION SELECT character FROM potential_try ORDER BY 1") {
            SQLiteDatabase.text($0, 0)
        }
    }

    /// `character` 가 nil 이면 계정 전체를 센다.
    public func enhancementStatistics(
        from first: GameDate,
        through last: GameDate,
        character: String? = nil
    ) throws -> EnhancementStatistics {
        // `+` 를 붙여 캐릭터 색인 대신 날짜 색인을 쓰게 한다. 캐릭터로 찾으면 모든 기간의 줄을 읽는다.
        let scope = "date BETWEEN ? AND ?" + (character == nil ? "" : " AND +character = ?")
        let values: [SQLiteDatabase.Value] = [.text(first.description), .text(last.description)] + (character.map { [.text($0)] } ?? [])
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

extension SnapshotLoader {
    /// 최근 날짜부터 채운다. 하루치를 다 받아야 저장하므로 멈춰도 다음에 남은 것부터 이어진다.
    public func loadEnhancements(_ plan: EnhancementPlan, onProgress: @Sendable (_ finished: Int) async -> Void) async throws {
        for (index, item) in plan.items.enumerated() {
            try Task.checkCancellation()
            try await store.saveEnhancements(pages(of: item.kind, on: item.date), of: item.kind, on: item.date)
            await onProgress(index + 1)
        }
    }

    /// 다음 장이 같은 날로 끝나는지 앞의 날로 이어지는지 문서에 없어, 다른 날이 나오면 거기서 멈춘다.
    private func pages(of kind: EnhancementKind, on date: GameDate) async throws -> [(body: Data, page: EnhancementPage)] {
        var pages: [(body: Data, page: EnhancementPage)] = []
        var cursor: String?
        repeat {
            let endpoint = Endpoint.enhancements(kind, on: date, cursor: cursor)
            let body = try await client.data(for: endpoint, priority: .background)
            let page = try endpoint.decode(body)
            // 건수는 있는데 그날의 것이 하나도 없으면 날짜 형식이 예상과 다른 것이다. 0건으로 저장하면 안 된다.
            if pages.isEmpty, page.count ?? 0 > 0, !page.dates.contains(date.description) {
                throw DecodingError.dataCorrupted(.init(codingPath: [], debugDescription: "물어본 날의 이력이 없음"))
            }
            pages.append((body, page))
            let next = page.nextCursor
            guard next != cursor, !page.dates.isEmpty, page.dates.allSatisfy({ $0 == date.description }) else { break }
            cursor = next
        } while cursor != nil
        return pages
    }
}
