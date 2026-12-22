import Foundation

/// 서버에서 받아 저장소에 넣는다. 저장된 것을 읽을 때는 키가 필요 없으므로 `SnapshotStore` 를 바로 쓴다.
public actor SnapshotLoader {
    private struct RecordKey: Hashable {
        let ocid: String
        let resource: String
        let date: GameDate
    }

    private let client: OpenAPIClient
    private let store: SnapshotStore
    private var loading: [RecordKey: Task<Void, any Error>] = [:]

    public init(client: OpenAPIClient, store: SnapshotStore) {
        self.client = client
        self.store = store
    }

    /// 그날의 기록을 저장소에 채운다. 이미 있으면 부르지 않고, 같은 기록을 받는 중이면 그 결과를 함께 기다린다.
    public func loadRecord<Response>(
        _ resource: CharacterResource<Response>,
        ocid: String,
        on date: GameDate,
        priority: CallPriority = .userInitiated
    ) async throws {
        let key = RecordKey(ocid: ocid, resource: resource.name, date: date)
        if let task = loading[key] { return try await task.value }

        let task = Task { [client, store] in
            if try await store.hasRecord(resource, ocid: ocid, on: date) { return }
            let body = try await client.data(for: .character(resource, ocid: ocid, on: date), priority: priority)
            try await store.saveRecord(body, for: resource, ocid: ocid, on: date)
        }
        loading[key] = task
        defer { loading[key] = nil }
        try await task.value
    }

    func markAbsent(ocid: String, on date: GameDate) async throws {
        try await store.markAbsent(ocid: ocid, on: date)
    }

    /// 서버 데이터는 평균 15분 뒤에 반영된다. 그 안에 다시 불러도 같은 값이 온다.
    public static let updateInterval: TimeInterval = 15 * 60

    /// 화면에 쓰는 최신 값 중 오래된 것만 다시 받는다. 받은 것이 있으면 true.
    public func refreshStale(ocid: String, now: Date = Date()) async throws -> Bool {
        let basic = try await refreshIfStale(.basic, ocid: ocid, now: now)
        let stat = try await refreshIfStale(.stat, ocid: ocid, now: now)
        let equipment = try await refreshIfStale(.itemEquipment, ocid: ocid, now: now)
        return basic || stat || equipment
    }

    private func refreshIfStale<Response>(
        _ resource: CharacterResource<Response>,
        ocid: String,
        now: Date
    ) async throws -> Bool {
        if let fetchedAt = try await store.latestFetchDate(resource, ocid: ocid),
           now.timeIntervalSince(fetchedAt) < Self.updateInterval { return false }
        try await refresh(resource, ocid: ocid)
        return true
    }

    /// 최신 값을 받아 덮어쓴다.
    public func refresh<Response>(_ resource: CharacterResource<Response>, ocid: String) async throws {
        let body = try await client.data(for: .character(resource, ocid: ocid))
        try await store.saveLatest(body, for: resource, ocid: ocid, fetchedAt: Date())
    }
}
