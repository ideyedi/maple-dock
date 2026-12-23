import Foundation
import MapleModels
import MapleOpenAPI
import MapleStorage

/// 서버에서 받아 저장소에 넣는다. 저장된 것을 읽을 때는 키가 필요 없으므로 `SnapshotStore` 를 바로 쓴다.
public actor SnapshotLoader {
    private struct RecordKey: Hashable {
        let ocid: String
        let resource: String
        let date: GameDate
    }

    let client: OpenAPIClient
    let store: SnapshotStore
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

    /// 서버 데이터는 평균 15분 뒤에 반영된다. 그 안에 다시 불러도 같은 값이 온다.
    public static let updateInterval: TimeInterval = 15 * 60

    /// 화면에 쓰는 최신 값 중 오래된 것만 다시 받는다. 받은 것이 있으면 true.
    public func refreshStale(ocid: String, now: Date = Date()) async throws -> Bool {
        try await refreshEach([
            { try await self.refreshIfStale(.basic, ocid: ocid, now: now) },
            { try await self.refreshIfStale(.stat, ocid: ocid, now: now) },
            { try await self.refreshIfStale(.itemEquipment, ocid: ocid, now: now) },
        ])
    }

    /// 모든 스킬 차수(0~6 + 1.5/2.5 + 하이퍼). 기존 저장 키(`skill-4/5/6`)와 호환된다.
    public static let allSkillGradeKeys = ["6", "5", "hyperactive", "hyperpassive", "4", "3", "2.5", "2", "1.5", "1", "0"]

    /// 스킬은 그 화면을 열 때만 받는다. 받은 것이 있으면 true.
    public func refreshStaleSkills(ocid: String, now: Date = Date()) async throws -> Bool {
        try await refreshEach(Self.allSkillGradeKeys.map { grade in
            { try await self.refreshIfStale(.skills(gradeKey: grade), ocid: ocid, now: now) }
        } + [{ try await self.refreshIfStale(.linkSkills, ocid: ocid, now: now) }])
    }

    public func refreshStaleSymbols(ocid: String, now: Date = Date()) async throws -> Bool {
        try await refreshIfStale(.symbolEquipment, ocid: ocid, now: now)
    }

    public func refreshStaleHexa(ocid: String, now: Date = Date()) async throws -> Bool {
        try await refreshEach([
            { try await self.refreshIfStale(.hexaMatrix, ocid: ocid, now: now) },
            { try await self.refreshIfStale(.hexaMatrixStat, ocid: ocid, now: now) },
        ])
    }

    public func refreshStaleExpiration(ocid: String, now: Date = Date()) async throws -> Bool {
        try await refreshEach([
            { try await self.refreshIfStale(.itemEquipment, ocid: ocid, now: now) },
            { try await self.refreshIfStale(.petEquipment, ocid: ocid, now: now) },
            { try await self.refreshIfStale(.cashItemEquipment, ocid: ocid, now: now) },
        ])
    }

    /// 일정은 자정에 초기화되므로 받은 지 얼마 안 됐어도 어제 받은 것이면 다시 받는다.
    public func refreshStaleScheduler(ocid: String, now: Date = Date()) async throws -> Bool {
        if let fetchedAt = try await store.latestFetchDate(.scheduler, ocid: ocid),
           GameDate(containing: fetchedAt) == GameDate(containing: now) {
            return try await refreshIfStale(.scheduler, ocid: ocid, now: now)
        }
        try await refresh(.scheduler, ocid: ocid)
        return true
    }

    /// 그 종류만의 오류면 나머지를 마저 받고 끝에 던진다. 계속해도 소용없는 오류는 거기서 던진다.
    private func refreshEach(_ steps: [() async throws -> Bool]) async throws -> Bool {
        var hasFetched = false
        var failure: (any Error)?
        for step in steps {
            do {
                hasFetched = try await step() || hasFetched
            } catch where Self.isLimitedToResource(error) {
                failure = failure ?? error
            }
        }
        if let failure { throw failure }
        return hasFetched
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

    /// 최신 값을 받아 덮어쓴다. 풀리지 않는 응답은 저장하지 않아 보이던 값이 남는다.
    public func refresh<Response>(_ resource: CharacterResource<Response>, ocid: String) async throws {
        let endpoint = Endpoint.character(resource, ocid: ocid)
        let body = try await client.data(for: endpoint)
        _ = try endpoint.decode(body)
        try await store.saveLatest(body, for: resource, ocid: ocid, fetchedAt: Date())
    }
}
