import Foundation
import MapleDockCore

/// 개요에 보일 스탯 묶음. 이름은 응답의 스탯 이름과 같아야 한다.
struct StatGroup: Identifiable {
    struct Line {
        let name: String
        let label: String
        let unit: String

        init(_ name: String, label: String? = nil, unit: String = "") {
            self.name = name
            self.label = label ?? name
            self.unit = unit
        }

        func text(from stat: CharacterStat) -> String {
            guard let value = stat[name] else { return "-" }
            // 큰 수는 전투력과 같은 표기로 맞춘다.
            if let integer = Int(value), integer >= 1_000_000 { return integer.koreanGrouped }
            // "85.00" 처럼 뒤에 붙는 0 은 뗀다.
            guard let number = Decimal(string: value) else { return value + unit }
            return number.formatted(.number.precision(.fractionLength(0...2))) + unit
        }
    }

    let title: String
    let lines: [Line]

    var id: String { title }

    /// 화면에 세로 칸으로 나누어 보이는 순서.
    static let columns = [[attack], [ability], [hunting, force]]

    private static let attack = StatGroup(title: "공격", lines: [
        Line("최대 스탯공격력", label: "스탯 공격력"),
        Line("데미지", unit: "%"),
        Line("보스 몬스터 데미지", unit: "%"),
        Line("최종 데미지", unit: "%"),
        Line("방어율 무시", unit: "%"),
        Line("크리티컬 확률", unit: "%"),
        Line("크리티컬 데미지", unit: "%"),
    ])

    private static let ability = StatGroup(title: "능력치", lines: [
        Line("STR"), Line("DEX"), Line("INT"), Line("LUK"), Line("HP"),
        Line("공격력"), Line("마력"),
    ])

    private static let hunting = StatGroup(title: "사냥", lines: [
        Line("일반 몬스터 데미지", unit: "%"),
        Line("아이템 드롭률", unit: "%"),
        Line("메소 획득량", unit: "%"),
        Line("추가 경험치 획득", unit: "%"),
        Line("버프 지속시간", unit: "%"),
    ])

    private static let force = StatGroup(title: "포스", lines: [
        Line("스타포스"), Line("아케인포스"), Line("어센틱포스"),
    ])
}
