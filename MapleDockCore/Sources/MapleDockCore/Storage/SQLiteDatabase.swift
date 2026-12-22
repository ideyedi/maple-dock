import Foundation
import SQLite3

/// 시스템 SQLite 를 필요한 만큼만 감싼다. 한 actor 안에서만 쓴다.
final class SQLiteDatabase {
    struct Failure: Error, Equatable {
        let code: Int32
        let message: String
    }

    enum Value {
        case text(String)
        case blob(Data)
        case real(Double)
        case integer(Int)
        case null

        static func optional(_ number: Int?) -> Value { number.map(Value.integer) ?? .null }
        static func optional(_ number: Double?) -> Value { number.map(Value.real) ?? .null }
    }

    private var handle: OpaquePointer?

    init(path: String) throws {
        let code = sqlite3_open_v2(path, &handle, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, nil)
        guard code == SQLITE_OK else {
            // 여는 데 실패해도 핸들은 닫아야 한다. 초기화가 끝나지 않으면 deinit 이 불리지 않는다.
            let failure = failure(code)
            sqlite3_close_v2(handle)
            throw failure
        }
    }

    deinit { sqlite3_close_v2(handle) }

    func execute(_ sql: String, _ values: [Value] = []) throws {
        try withStatement(sql, values) { statement in
            let code = sqlite3_step(statement)
            guard code == SQLITE_DONE else { throw failure(code) }
        }
    }

    /// 첫 줄만 읽는다. 결과가 없으면 nil.
    func firstRow<Row>(_ sql: String, _ values: [Value], read: (OpaquePointer) throws -> Row) throws -> Row? {
        try withStatement(sql, values) { statement in
            switch sqlite3_step(statement) {
            case SQLITE_ROW: try read(statement)
            case SQLITE_DONE: nil
            case let code: throw failure(code)
            }
        }
    }

    func rows<Row>(_ sql: String, _ values: [Value] = [], read: (OpaquePointer) throws -> Row) throws -> [Row] {
        try withStatement(sql, values) { statement in
            var rows: [Row] = []
            while true {
                switch sqlite3_step(statement) {
                case SQLITE_ROW: rows.append(try read(statement))
                case SQLITE_DONE: return rows
                case let code: throw failure(code)
                }
            }
        }
    }

    func transaction(_ body: () throws -> Void) throws {
        try execute("BEGIN")
        do {
            try body()
            try execute("COMMIT")
        } catch {
            try? execute("ROLLBACK")
            throw error
        }
    }

    static func integer(_ statement: OpaquePointer, _ column: Int32) -> Int {
        Int(sqlite3_column_int64(statement, column))
    }

    static func optionalInteger(_ statement: OpaquePointer, _ column: Int32) -> Int? {
        sqlite3_column_type(statement, column) == SQLITE_NULL ? nil : integer(statement, column)
    }

    static func optionalReal(_ statement: OpaquePointer, _ column: Int32) -> Double? {
        sqlite3_column_type(statement, column) == SQLITE_NULL ? nil : sqlite3_column_double(statement, column)
    }

    static func text(_ statement: OpaquePointer, _ column: Int32) -> String {
        sqlite3_column_text(statement, column).map { String(cString: $0) } ?? ""
    }

    static func blob(_ statement: OpaquePointer, _ column: Int32) -> Data {
        guard let bytes = sqlite3_column_blob(statement, column) else { return Data() }
        return Data(bytes: bytes, count: Int(sqlite3_column_bytes(statement, column)))
    }

    private func withStatement<Output>(
        _ sql: String,
        _ values: [Value],
        _ body: (OpaquePointer) throws -> Output
    ) throws -> Output {
        var prepared: OpaquePointer?
        let code = sqlite3_prepare_v2(handle, sql, -1, &prepared, nil)
        guard code == SQLITE_OK, let statement = prepared else { throw failure(code) }
        defer { sqlite3_finalize(statement) }
        for (index, value) in values.enumerated() {
            let code = bind(value, to: statement, at: Int32(index + 1))
            guard code == SQLITE_OK else { throw failure(code) }
        }
        return try body(statement)
    }

    private func bind(_ value: Value, to statement: OpaquePointer, at index: Int32) -> Int32 {
        // 넘긴 값을 SQLite 가 복사해 두게 한다.
        let transient = unsafeBitCast(-1, to: sqlite3_destructor_type.self)
        return switch value {
        case .text(let text): sqlite3_bind_text(statement, index, text, -1, transient)
        case .blob(let data): data.withUnsafeBytes {
            sqlite3_bind_blob(statement, index, $0.baseAddress, Int32($0.count), transient)
        }
        case .real(let number): sqlite3_bind_double(statement, index, number)
        case .integer(let number): sqlite3_bind_int64(statement, index, Int64(number))
        case .null: sqlite3_bind_null(statement, index)
        }
    }

    private func failure(_ code: Int32) -> Failure {
        Failure(code: code, message: handle.map { String(cString: sqlite3_errmsg($0)) } ?? "")
    }
}
