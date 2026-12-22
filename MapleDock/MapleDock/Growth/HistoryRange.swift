import MapleDockCore

/// 추이를 볼 기간.
enum HistoryRange: Int, CaseIterable, Identifiable {
    case month = 30
    case quarter = 90
    case year = 365
    case all = 0

    var id: Self { self }

    var title: String {
        switch self {
        case .month: "30일"
        case .quarter: "90일"
        case .year: "1년"
        case .all: "전체"
        }
    }

    /// 기간의 첫날. 조회할 수 있는 첫날보다 앞서지 않는다.
    func firstDay(through last: GameDate, earliest: GameDate) -> GameDate {
        self == .all ? earliest : max(earliest, last.adding(days: 1 - rawValue))
    }
}
