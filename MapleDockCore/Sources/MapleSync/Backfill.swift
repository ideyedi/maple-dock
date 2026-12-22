import Foundation
import MapleModels
import MapleOpenAPI
import MapleStorage

public struct BackfillProgress: Sendable, Equatable {
    /// 지나온 날짜 수. 건너뛴 날도 들어간다.
    public internal(set) var finished = 0
    /// 서버가 그날의 기록을 주지 않아 건너뛴 날짜 수.
    public internal(set) var skipped = 0

    public init() {}
}

extension SnapshotLoader {
    /// 하루씩 채운다. 그날의 기록만 없는 오류는 건너뛰고, 한도 초과처럼 계속해도 소용없는 오류는 던진다.
    ///
    /// 받은 날은 바로 저장되므로 중간에 멈춰도 다음에 남은 날부터 이어진다.
    public func backfill(
        _ plan: BackfillPlan,
        ocid: String,
        today: GameDate = GameDate(containing: Date()),
        onProgress: @Sendable (BackfillProgress) async -> Void
    ) async throws {
        var progress = BackfillProgress()
        for day in plan.days {
            try Task.checkCancellation()
            do {
                try await loadRecord(.basic, ocid: ocid, on: day, priority: .background)
                try await loadRecord(.stat, ocid: ocid, on: day, priority: .background)
                try await loadRecord(.itemEquipment, ocid: ocid, on: day, priority: .background)
            } catch OpenAPIError.dataNotReady, OpenAPIError.invalidParameter {
                progress.skipped += 1
                // 갓 지난 날은 곧 준비될 수 있다. 일주일이 지나도 없으면 없는 날로 본다.
                if day < today.adding(days: -7) { try await store.markAbsent(ocid: ocid, on: day, checkedOn: today) }
            }
            progress.finished += 1
            await onProgress(progress)
        }
    }
}
