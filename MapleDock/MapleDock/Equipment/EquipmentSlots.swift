import MapleDockCore

/// 게임 장비창과 같은 자리 배치. nil 은 빈 자리.
enum EquipmentSlots {
    static let columns = 5

    private static let layout: [String?] = [
        "반지4", nil, "모자", nil, "엠블렘",
        "반지3", "펜던트2", "얼굴장식", nil, "뱃지",
        "반지2", "펜던트", "눈장식", "귀고리", "훈장",
        "반지1", "무기", "상의", "어깨장식", "보조무기",
        "포켓 아이템", "벨트", "하의", "장갑", "망토",
        "예비 특수 반지", nil, "신발", nil, "기계 심장",
    ]

    /// 배치에 없는 슬롯이 오면 빠뜨리지 않고 뒤에 붙인다.
    static func arranged(for items: [EquippedItem]) -> [String?] {
        let known = Set(layout.compactMap(\.self))
        return layout + items.map(\.slot).filter { !known.contains($0) }
    }
}
