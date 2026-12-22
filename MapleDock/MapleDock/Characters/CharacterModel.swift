import MapleModels
import MapleStorage
import MapleSync
import Observation

/// 한 캐릭터의 최신 값. 저장된 것을 먼저 보여 주고, 없을 때만 저절로 받아 온다.
@Observable
final class CharacterModel {
    private(set) var basic: LatestSnapshot<CharacterBasic>?
    private(set) var stat: LatestSnapshot<CharacterStat>?
    private(set) var equipment: LatestSnapshot<ItemEquipment>?
    /// 스킬 화면을 열기 전이거나 아직 받지 않았으면 nil.
    private(set) var skills: [SkillGroup]?
    private(set) var isRefreshing = false
    private(set) var error: String?
    /// 새로고침했지만 받은 지 얼마 안 돼 다시 부르지 않았다.
    private(set) var isUpToDate = false

    /// 과거 기록을 보는 중이면 그날의 값. nil 이면 최신 값을 본다.
    private(set) var day: DayValues?
    private var recordedDays: [GameDate] = []
    /// 하루치 장비를 푸는 데 10ms 를 넘어, 옮겨 갈 수 있는 앞뒤 날을 미리 풀어 둔다.
    private var readyDays: [GameDate: DayValues] = [:]

    struct DayValues {
        let date: GameDate
        let basic: CharacterBasic?
        let stat: CharacterStat?
        let equipment: ItemEquipment?
    }

    private let ocid: String
    private let access: APIAccess
    private let store: SnapshotStore

    init(ocid: String, access: APIAccess, store: SnapshotStore) {
        self.ocid = ocid
        self.access = access
        self.store = store
    }

    func open() async {
        await capture { try await readSaved() }
        if basic == nil || stat == nil || equipment == nil { await refresh() }
    }

    func refresh() async {
        await fetch { [ocid] in try await $0.refreshStale(ocid: ocid) }
    }

    /// 뒤에서 갱신된 값을 다시 읽는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.
    func reload() async {
        try? await readSaved()
        try? await readSkills()
    }

    func openSkills() async {
        await capture { try await readSkills() }
        if skills == nil { await refreshSkills() }
    }

    func refreshSkills() async {
        await fetch { [ocid] in try await $0.refreshStaleSkills(ocid: ocid) }
    }

    /// `action` 은 새로 받은 것이 있으면 true 를 돌려준다.
    private func fetch(_ action: (SnapshotLoader) async throws -> Bool) async {
        guard let client = access.client, !isRefreshing else { return }
        isRefreshing = true
        defer { isRefreshing = false }
        let loader = SnapshotLoader(client: client, store: store)
        await capture {
            isUpToDate = try await !action(loader)
            try await readSaved()
            try await readSkills()
        }
    }

    /// 하나라도 받지 않았으면 nil 로 둔다.
    private func readSkills() async throws {
        var groups: [SkillGroup] = []
        for grade in SnapshotLoader.skillGrades {
            guard let saved = try await store.latest(.skills(grade: grade), ocid: ocid) else { return skills = nil }
            groups.append(SkillGroup(title: "\(grade)차 스킬", skills: saved.value.skills.filter { $0.level > 0 }))
        }
        guard let links = try await store.latest(.linkSkills, ocid: ocid)?.value else { return skills = nil }
        groups.append(SkillGroup(title: "링크 스킬", skills: [links.own].compactMap(\.self) + links.received))
        skills = groups.filter { !$0.skills.isEmpty }
    }

    func dismissUpToDate() { isUpToDate = false }

    func show(_ date: GameDate?) async {
        guard let date else { return day = nil }
        await capture {
            recordedDays = try await store.history(ocid: ocid, from: .firstRecorded).map(\.date)
            let values = try await values(on: date)
            day = values
            var ready = [date: values]
            for near in [earlierDay, laterDay].compactMap(\.self) { ready[near] = try await self.values(on: near) }
            readyDays = ready
        }
    }

    private func values(on date: GameDate) async throws -> DayValues {
        if let ready = readyDays[date] { return ready }
        return DayValues(
            date: date,
            basic: try await store.recordIfComplete(.basic, ocid: ocid, on: date),
            stat: try await store.recordIfComplete(.stat, ocid: ocid, on: date),
            equipment: try await store.recordIfComplete(.itemEquipment, ocid: ocid, on: date)
        )
    }

    /// 보고 있는 날의 바로 앞뒤 기록.
    var earlierDay: GameDate? { day.flatMap { day in recordedDays.last { $0 < day.date } } }
    var laterDay: GameDate? { day.flatMap { day in recordedDays.first { $0 > day.date } } }

    private func readSaved() async throws {
        basic = try await store.latest(.basic, ocid: ocid)
        stat = try await store.latest(.stat, ocid: ocid)
        equipment = try await store.latest(.itemEquipment, ocid: ocid)
    }

    private func capture(_ action: () async throws -> Void) async {
        do {
            try await action()
            error = nil
        } catch is CancellationError {
            // 다른 캐릭터로 옮겨 가면 취소된다.
        } catch {
            self.error = message(for: error)
        }
    }
}
