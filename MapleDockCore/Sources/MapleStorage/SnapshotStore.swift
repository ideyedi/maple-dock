import Foundation
import MapleModels
import SQLite3

/// 새로고침해 받은 최신 값과 받은 시각.
public struct LatestSnapshot<Response: Sendable>: Sendable {
    public let value: Response
    public let fetchedAt: Date

    /// 한국 날짜로 그날 받았는지. 일정처럼 자정에 초기화되는 값은 지난날의 것을 오늘 것으로 볼 수 없다.
    public func isFetched(on day: GameDate) -> Bool { GameDate(containing: fetchedAt) == day }
}

/// 응답 원본을 압축해 보관하고 읽을 때 푼다.
///
/// 날짜별 기록은 한 번 넣으면 바뀌지 않는다. 최신 값은 덮어쓰며 그날의 기록을 대신하지 않는다.
public actor SnapshotStore {
    let database: SQLiteDatabase
    /// 장비처럼 큰 응답은 푸는 데 10ms 를 넘어, 한 번 푼 최신 값을 들고 있는다.
    private var decodedLatest: [LatestKey: any Sendable] = [:]
    var summariesReady = false

    private struct LatestKey: Hashable {
        let ocid: String
        let resource: String
    }

    public init(fileURL: URL) throws {
        try FileManager.default.createDirectory(
            at: fileURL.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        database = try SQLiteDatabase(path: fileURL.path(percentEncoded: false))
        try database.execute("""
            CREATE TABLE IF NOT EXISTS record (
                ocid TEXT NOT NULL, resource TEXT NOT NULL, date TEXT NOT NULL,
                body BLOB NOT NULL,
                PRIMARY KEY (ocid, resource, date)
            )
            """)
        try database.execute("""
            CREATE TABLE IF NOT EXISTS latest (
                ocid TEXT NOT NULL, resource TEXT NOT NULL,
                body BLOB NOT NULL, fetched_at REAL NOT NULL,
                PRIMARY KEY (ocid, resource)
            )
            """)
        try Self.addRefreshFailureDate(in: database)
        try database.execute(Self.characterTable)
        try database.execute(Self.hiddenCharacterTable)
        try database.execute(Self.absentTable)
        try Self.addAbsentCheckDate(in: database)
        try database.execute(Self.dailyTable)
        try Self.separateEnhancementsByAccount(in: database)
        try database.execute(Self.enhancementPageTable)
        try database.execute(Self.starforceTable)
        try database.execute(Self.potentialTable)
        for index in Self.enhancementIndexes { try database.execute(index) }
    }

    public func record<Response>(
        _ resource: CharacterResource<Response>,
        ocid: String,
        on date: GameDate
    ) throws -> Response? {
        try database.firstRow(
            "SELECT body FROM record WHERE ocid = ? AND resource = ? AND date = ?",
            [.text(ocid), .text(resource.name), .text(date.description)]
        ) { try Self.decode(Response.self, from: SQLiteDatabase.blob($0, 0)) }
    }

    public func latest<Response>(
        _ resource: CharacterResource<Response>,
        ocid: String
    ) throws -> LatestSnapshot<Response>? {
        let key = LatestKey(ocid: ocid, resource: resource.name)
        if let decoded = decodedLatest[key] as? LatestSnapshot<Response> { return decoded }
        let snapshot = try database.firstRow(
            "SELECT body, fetched_at FROM latest WHERE ocid = ? AND resource = ?",
            [.text(ocid), .text(resource.name)]
        ) {
            LatestSnapshot(
                value: try Self.decode(Response.self, from: SQLiteDatabase.blob($0, 0)),
                fetchedAt: Date(timeIntervalSince1970: sqlite3_column_double($0, 1))
            )
        }
        decodedLatest[key] = snapshot
        return snapshot
    }

    package func latestFetchDate<Response>(_ resource: CharacterResource<Response>, ocid: String) throws -> Date? {
        try database.firstRow(
            "SELECT fetched_at FROM latest WHERE ocid = ? AND resource = ?",
            [.text(ocid), .text(resource.name)]
        ) { Date(timeIntervalSince1970: sqlite3_column_double($0, 0)) }
    }

    package func hasRecord<Response>(_ resource: CharacterResource<Response>, ocid: String, on date: GameDate) throws -> Bool {
        try database.firstRow(
            "SELECT 1 FROM record WHERE ocid = ? AND resource = ? AND date = ?",
            [.text(ocid), .text(resource.name), .text(date.description)]
        ) { _ in true } ?? false
    }

    package func saveRecord<Response>(
        _ body: Data,
        for resource: CharacterResource<Response>,
        ocid: String,
        on date: GameDate
    ) throws {
        try prepareSummaries()
        let compressed = try Self.compress(body)
        try database.transaction {
            try database.execute(
                "INSERT OR IGNORE INTO record (ocid, resource, date, body) VALUES (?, ?, ?, ?)",
                [.text(ocid), .text(resource.name), .text(date.description), .blob(compressed)]
            )
            try saveSummary(of: body, resource: resource.name, ocid: ocid, date: date.description)
        }
    }

    package func saveLatest<Response>(
        _ body: Data,
        for resource: CharacterResource<Response>,
        ocid: String,
        fetchedAt: Date
    ) throws {
        try database.execute(
            "INSERT OR REPLACE INTO latest (ocid, resource, body, fetched_at) VALUES (?, ?, ?, ?)",
            [.text(ocid), .text(resource.name), .blob(Self.compress(body)), .real(fetchedAt.timeIntervalSince1970)]
        )
        decodedLatest[LatestKey(ocid: ocid, resource: resource.name)] = nil
    }

    static func compress(_ body: Data) throws -> Data {
        try (body as NSData).compressed(using: .zlib) as Data
    }

    static func decode<Response: Decodable>(_ type: Response.Type, from stored: Data) throws -> Response {
        try JSONDecoder().decode(type, from: decompress(stored))
    }

    static func decompress(_ stored: Data) throws -> Data {
        try (stored as NSData).decompressed(using: .zlib) as Data
    }
}
