import Foundation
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
    /// 보이는 차수 중 가장 먼저 받은 것의 시각.
    private(set) var skillsFetchedAt: Date?
    private var hasAllSkills = false
    private(set) var symbols: LatestSnapshot<SymbolEquipment>?
    private(set) var hexaMatrix: LatestSnapshot<HexaMatrix>?
    private(set) var hexaStat: LatestSnapshot<HexaMatrixStat>?
    private(set) var pets: LatestSnapshot<PetEquipment>?
    private(set) var cash: LatestSnapshot<CashItemEquipment>?
    private(set) var scheduler: LatestSnapshot<CharacterScheduler>?
    /// 받는 중이거나 차례를 기다리는 일의 수.
    private var fetchCount = 0
    private var lastFetch: Task<Void, Never>?
    var isRefreshing: Bool { fetchCount > 0 }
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
        await readPhase2Leniently()
        if basic == nil || stat == nil || equipment == nil { await refresh() }
    }

    /// 장비, 펫, 캐시 중 받은 것에서 모은다. 하나도 받지 않았으면 nil.
    var expirationItems: [ExpirationItem]? {
        guard equipment != nil || pets != nil || cash != nil else { return nil }
        return ExpirationItem.collect(equipment: equipment?.value, pets: pets?.value, cash: cash?.value)
    }

    /// 어제 받은 일정에는 어제 한 일이 적혀 있어 점검과 요약에 쓰지 않는다.
    private var todayScheduler: CharacterScheduler? {
        scheduler.flatMap { $0.isFetched(on: GameDate(containing: .now)) ? $0.value : nil }
    }

    var urgentExpirationCount: Int {
        expirationItems.map { ExpirationItem.Summary(items: $0).urgentCount } ?? 0
    }

    var diagnostics: [DiagnosticItem] {
        DiagnosticItem.evaluate(
            basic: basic?.value,
            equipment: equipment?.value,
            symbols: symbols?.value,
            hexaMatrix: hexaMatrix?.value,
            pets: pets?.value,
            cash: cash?.value,
            scheduler: todayScheduler
        )
    }

    var summaryText: String? {
        guard let basic = basic?.value, let stat = stat?.value else { return nil }
        return CharacterSummaryText.make(
            basic: basic,
            stat: stat,
            equipment: equipment?.value,
            symbols: symbols?.value,
            scheduler: todayScheduler
        )
    }

    func refresh() async {
        await fetch(read: readSaved) { [ocid] in try await $0.refreshStale(ocid: ocid) }
    }

    /// 뒤에서 갱신된 값을 다시 읽는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.
    func reload() async {
        try? await readSaved()
        try? await readSkills()
        await readPhase2Leniently()
    }

    func openSymbols() async {
        await capture { symbols = try await store.latest(.symbolEquipment, ocid: ocid) }
        if symbols == nil { await refreshSymbols() }
    }

    func refreshSymbols() async {
        await fetch(read: { self.symbols = try await self.store.latest(.symbolEquipment, ocid: self.ocid) }) { [ocid] in
            try await $0.refreshStaleSymbols(ocid: ocid)
        }
    }

    func openHexa() async {
        await capture {
            hexaMatrix = try await store.latest(.hexaMatrix, ocid: ocid)
            hexaStat = try await store.latest(.hexaMatrixStat, ocid: ocid)
        }
        if hexaMatrix == nil || hexaStat == nil { await refreshHexa() }
    }

    func refreshHexa() async {
        await fetch(read: {
            self.hexaMatrix = try await self.store.latest(.hexaMatrix, ocid: self.ocid)
            self.hexaStat = try await self.store.latest(.hexaMatrixStat, ocid: self.ocid)
        }) { [ocid] in try await $0.refreshStaleHexa(ocid: ocid) }
    }

    func openExpiration() async {
        await capture { try await readExpiration() }
        if pets == nil || cash == nil || equipment == nil { await refreshExpiration() }
    }

    func refreshExpiration() async {
        await fetch(read: {
            self.equipment = try await self.store.latest(.itemEquipment, ocid: self.ocid)
            try await self.readExpiration()
        }) { [ocid] in try await $0.refreshStaleExpiration(ocid: ocid) }
    }

    func openScheduler() async {
        await capture { scheduler = try await store.latest(.scheduler, ocid: ocid) }
        if scheduler?.isFetched(on: GameDate(containing: .now)) != true { await refreshScheduler() }
    }

    func refreshScheduler() async {
        await fetch(read: { self.scheduler = try await self.store.latest(.scheduler, ocid: self.ocid) }) { [ocid] in
            try await $0.refreshStaleScheduler(ocid: ocid)
        }
    }

    func openSkills() async {
        await capture { try await readSkills() }
        if skills == nil || !hasAllSkills { await refreshSkills() }
    }

    func refreshSkills() async {
        await fetch(read: readSkills) { [ocid] in try await $0.refreshStaleSkills(ocid: ocid) }
    }

    /// 한 번에 하나씩 받는다. 앞의 일이 있으면 끝나기를 기다렸다가 받고, 그사이 취소되면 부르지 않는다.
    /// `action` 은 새로 받은 것이 있으면 true 를 돌려준다.
    private func fetch(
        read: @escaping () async throws -> Void,
        _ action: @escaping (SnapshotLoader) async throws -> Bool
    ) async {
        guard access.client != nil else { return }
        let previous = fetchCount > 0 ? lastFetch : nil
        let task = Task {
            await previous?.value
            guard !Task.isCancelled, let client = access.client else { return }
            await capture {
                let hasFetched: Bool
                do {
                    hasFetched = try await action(SnapshotLoader(client: client, store: store))
                } catch {
                    // 여러 건 중 일부만 받고 멈췄어도 받은 것은 보인다.
                    try? await read()
                    throw error
                }
                // 기다렸다면 앞의 일이 방금 받은 것이라 알릴 것이 없다.
                isUpToDate = !hasFetched && previous == nil
                try await read()
            }
        }
        lastFetch = task
        fetchCount += 1
        await withTaskCancellationHandler { await task.value } onCancel: { task.cancel() }
        fetchCount -= 1
    }

    /// 이미 저장된 차수는 먼저 보여 주고, 빠진 차수가 있으면 `openSkills` 에서 마저 받아 온다.
    private func readSkills() async throws {
        var groups: [SkillGroup] = []
        var fetchDates: [Date] = []
        var missing = false
        for grade in SnapshotLoader.allSkillGradeKeys {
            guard let saved = try await store.latest(.skills(gradeKey: grade), ocid: ocid) else {
                missing = true
                continue
            }
            fetchDates.append(saved.fetchedAt)
            let learned = saved.value.skills.filter { $0.level > 0 }
            if !learned.isEmpty {
                let (title, shortTitle) = SkillGroup.labels(forGradeKey: grade)
                groups.append(SkillGroup(title: title, shortTitle: shortTitle, skills: learned))
            }
        }
        if let links = try await store.latest(.linkSkills, ocid: ocid) {
            fetchDates.append(links.fetchedAt)
            let linkSkills = [links.value.own].compactMap(\.self) + links.value.received
            if !linkSkills.isEmpty {
                groups.append(SkillGroup(title: "링크 스킬", shortTitle: "링크", skills: linkSkills))
            }
        } else {
            missing = true
        }
        hasAllSkills = !missing
        skillsFetchedAt = fetchDates.min()
        skills = groups.isEmpty && missing ? nil : groups
    }

    func dismissUpToDate() { isUpToDate = false }

    func clearError() { error = nil }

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

    private func readPhase2Leniently() async {
        if let value = try? await store.latest(.symbolEquipment, ocid: ocid) { symbols = value }
        if let value = try? await store.latest(.hexaMatrix, ocid: ocid) { hexaMatrix = value }
        if let value = try? await store.latest(.hexaMatrixStat, ocid: ocid) { hexaStat = value }
        if let value = try? await store.latest(.scheduler, ocid: ocid) { scheduler = value }
        try? await readExpiration()
    }

    private func readExpiration() async throws {
        pets = try await store.latest(.petEquipment, ocid: ocid)
        cash = try await store.latest(.cashItemEquipment, ocid: ocid)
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
