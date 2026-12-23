import Foundation

/// 이미 불러온 캐릭터 정보만으로 만드는 자동 진단 항목과 요약 문자열.
public struct DiagnosticItem: Sendable, Equatable, Identifiable {
    public enum Severity: Sendable, Equatable {
        case warning
        case info
        case ok
    }

    public let id: String
    public let severity: Severity
    public let title: String
    public let detail: String

    public init(id: String, severity: Severity, title: String, detail: String) {
        self.id = id
        self.severity = severity
        self.title = title
        self.detail = detail
    }

    private static let coreSlots = ["무기", "보조무기", "엠블렘", "모자", "상의", "하의", "신발", "장갑", "망토", "어깨장식"]

    public static func evaluate(
        basic: CharacterBasic?,
        equipment: ItemEquipment?,
        symbols: SymbolEquipment?,
        hexaMatrix: HexaMatrix?,
        pets: PetEquipment?,
        cash: CashItemEquipment?,
        scheduler: CharacterScheduler?,
        now: Date = .now
    ) -> [DiagnosticItem] {
        var results: [DiagnosticItem] = []

        let expiring = ExpirationItem.Summary(items: ExpirationItem.collect(equipment: equipment, pets: pets, cash: cash), now: now)
        if expiring.expired > 0 {
            results.append(DiagnosticItem(
                id: "expired",
                severity: .warning,
                title: "만료된 아이템 \(expiring.expired)개",
                detail: "만료 탭에서 장비·펫·캐시 옵션을 확인하세요."
            ))
        }
        if expiring.withinWeek > 0 {
            results.append(DiagnosticItem(
                id: "soon-expire",
                severity: .warning,
                title: "7일 이내 만료 예정 \(expiring.withinWeek)개",
                detail: "기간 연장이나 교체가 필요한 항목이 있습니다."
            ))
        }

        if let equipment {
            let worn = Set(equipment.equipped.map(\.slot))
            let missing = coreSlots.filter { !worn.contains($0) }
            if !missing.isEmpty {
                results.append(DiagnosticItem(
                    id: "missing-slots",
                    severity: .warning,
                    title: "빈 핵심 장비 \(missing.count)곳",
                    detail: missing.joined(separator: ", ")
                ))
            }
            let unpotential = equipment.equipped.filter { coreSlots.contains($0.slot) && $0.potential == nil }
            if !unpotential.isEmpty {
                results.append(DiagnosticItem(
                    id: "no-potential",
                    severity: .info,
                    title: "잠재능력 없는 핵심 장비 \(unpotential.count)개",
                    detail: unpotential.map(\.slot).joined(separator: ", ")
                ))
            }
        }

        if let scheduler,
           let cleared = scheduler.weeklyBossClearCount,
           let limit = scheduler.weeklyBossClearLimitCount,
           limit > 0 {
            let remaining = max(limit - cleared, 0)
            results.append(DiagnosticItem(
                id: "weekly-boss",
                severity: remaining == 0 ? .ok : .info,
                title: remaining == 0 ? "주간 보스 결정석 완료" : "주간 보스 결정석 \(remaining)개 남음",
                detail: "\(cleared) / \(limit) 처치"
            ))
        }

        if let symbols, !symbols.symbols.isEmpty {
            let growing = symbols.symbols.count { $0.requireGrowthCount > 0 }
            results.append(DiagnosticItem(
                id: "symbols",
                severity: growing == 0 ? .ok : .info,
                title: growing == 0 ? "모든 심볼 최대 레벨" : "성장 중인 심볼 \(growing)개",
                detail: symbols.forceText
            ))
        }

        if let hexaMatrix, !hexaMatrix.cores.isEmpty {
            let maxed = hexaMatrix.cores.count { $0.level >= 30 }
            results.append(DiagnosticItem(
                id: "hexa",
                severity: maxed == hexaMatrix.cores.count ? .ok : .info,
                title: "HEXA 코어 \(maxed) / \(hexaMatrix.cores.count) 만렙",
                detail: "활성 코어 \(hexaMatrix.cores.count)개"
            ))
        }

        if results.isEmpty, basic != nil {
            let missing = [
                equipment == nil ? "장비" : nil,
                symbols == nil ? "심볼" : nil,
                hexaMatrix == nil ? "HEXA" : nil,
                pets == nil || cash == nil ? "만료" : nil,
                scheduler == nil ? "일정" : nil,
            ].compactMap(\.self)
            results.append(missing.isEmpty
                ? DiagnosticItem(id: "ready", severity: .ok, title: "특이 사항 없음", detail: "장비, 심볼, HEXA, 만료, 일정을 모두 확인했습니다.")
                : DiagnosticItem(
                    id: "partial",
                    severity: .info,
                    title: "받은 자료에서는 특이 사항 없음",
                    detail: "\(missing.joined(separator: "·")) 탭을 열면 함께 점검합니다."
                ))
        }

        return results
    }
}

/// 개요 화면에서 클립보드로 복사하는 캐릭터 요약 텍스트.
public enum CharacterSummaryText {
    public static func make(
        basic: CharacterBasic,
        stat: CharacterStat,
        equipment: ItemEquipment?,
        symbols: SymbolEquipment?,
        scheduler: CharacterScheduler?
    ) -> String {
        var lines: [String] = []
        let header = [basic.world, basic.job, "Lv.\(basic.level)"].joined(separator: " · ")
        lines.append("\(basic.name) (\(header))")
        if let power = stat.combatPower {
            lines.append("전투력: \(power.koreanGrouped)")
        }
        var statLine: [String] = []
        for (key, label) in [("보스 몬스터 데미지", "보공"), ("방어율 무시", "방무"), ("크리티컬 데미지", "크뎀")] {
            if let value = stat[key], !value.isEmpty { statLine.append("\(label) \(value)%") }
        }
        if !statLine.isEmpty { lines.append(statLine.joined(separator: " / ")) }
        if let equipment {
            let total = equipment.equipped.map(\.starforce).reduce(0, +)
            lines.append("스타포스 합계: ★\(total)")
        }
        if let symbols, !symbols.symbols.isEmpty {
            lines.append(symbols.forceText)
        }
        if let scheduler, let cleared = scheduler.weeklyBossClearCount, let limit = scheduler.weeklyBossClearLimitCount {
            lines.append("주간 보스 결정석: \(cleared) / \(limit)")
        }
        return lines.joined(separator: "\n")
    }
}
