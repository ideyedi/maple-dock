import Foundation
import MapleModels
import MapleOpenAPI
import MapleStorage

extension SnapshotLoader {
    /// 저장해 둔 최신 값을 하루에 한 번 다시 받는다. 넥슨은 받은 데이터를 30일 안에 갱신하도록 요구한다.
    ///
    /// 오늘 받은 것은 부르지 않으므로 중간에 멈춰도 다음에 남은 것부터 이어진다.
    /// 그 종류만의 오류면 그 종류를, 식별자가 틀렸으면 그 캐릭터를 내일로 미루고, 계속해도 소용없는 오류는 던진다.
    public func refreshOutdated(
        today: GameDate = GameDate(containing: Date()),
        onRefresh: @Sendable (_ ocid: String) async -> Void
    ) async throws {
        var invalid: Set<String> = []
        for item in try await store.outdatedLatest(today: today) where !invalid.contains(item.ocid) {
            try Task.checkCancellation()
            do {
                if try await refresh(item, today: today) { await onRefresh(item.ocid) }
            } catch OpenAPIError.invalidIdentifier {
                invalid.insert(item.ocid)
                try await store.markRefreshFailed(ocid: item.ocid, on: today)
            } catch let error where Self.isLimitedToResource(error) {
                try await store.markRefreshFailed(item, on: today)
            }
        }
    }

    private func refresh(_ item: OutdatedLatest, today: GameDate) async throws -> Bool {
        switch item.kind {
        case .basic: try await refresh(.basic, ocid: item.ocid, today: today)
        case .stat: try await refresh(.stat, ocid: item.ocid, today: today)
        case .itemEquipment: try await refresh(.itemEquipment, ocid: item.ocid, today: today)
        case .linkSkills: try await refresh(.linkSkills, ocid: item.ocid, today: today)
        case .symbolEquipment: try await refresh(.symbolEquipment, ocid: item.ocid, today: today)
        case .hexaMatrix: try await refresh(.hexaMatrix, ocid: item.ocid, today: today)
        case .hexaMatrixStat: try await refresh(.hexaMatrixStat, ocid: item.ocid, today: today)
        case .petEquipment: try await refresh(.petEquipment, ocid: item.ocid, today: today)
        case .cashItemEquipment: try await refresh(.cashItemEquipment, ocid: item.ocid, today: today)
        case .scheduler: try await refresh(.scheduler, ocid: item.ocid, today: today)
        case .skills(let grade): try await refresh(.skills(gradeKey: grade), ocid: item.ocid, today: today)
        }
    }

    private func refresh<Response>(_ resource: CharacterResource<Response>, ocid: String, today: GameDate) async throws -> Bool {
        // 차례를 기다리는 사이 사용자가 새로고침했을 수 있다.
        if let fetchedAt = try await store.latestFetchDate(resource, ocid: ocid), GameDate(containing: fetchedAt) == today { return false }
        let endpoint = Endpoint.character(resource, ocid: ocid)
        let body = try await client.data(for: endpoint, priority: .background)
        // 접속하지 않은 캐릭터는 값이 비어 올 수 있다. 사용자가 부르지 않은 갱신이 보이던 값을 지우지 않게, 풀리지 않거나 빈 것은 저장하지 않는다.
        if resource.isEmpty(try endpoint.decode(body)),
           let saved = try? await store.latest(resource, ocid: ocid)?.value, !resource.isEmpty(saved) {
            try await store.markRefreshFailed(OutdatedLatest(ocid: ocid, kind: resource.kind), on: today)
            return false
        }
        try await store.saveLatest(body, for: resource, ocid: ocid, fetchedAt: Date())
        return true
    }
}

extension SnapshotLoader {
    /// 가장 오래된 값부터 부르므로, 한 종류의 오류에 전체를 멈추면 그 뒤의 값은 끝내 갱신되지 않는다.
    /// 식별자가 틀리면 그 캐릭터의 어느 종류를 불러도 실패하므로 여기에 넣지 않는다. 문서에 없는 오류는 키나 서버의 문제로 보고 멈춘다.
    static func isLimitedToResource(_ error: any Error) -> Bool {
        switch error {
        case OpenAPIError.invalidParameter, OpenAPIError.dataNotReady, OpenAPIError.malformedResponse, is DecodingError: true
        default: false
        }
    }
}
