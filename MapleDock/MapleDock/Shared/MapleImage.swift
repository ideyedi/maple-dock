import SwiftUI

/// 메이플스토리 홈페이지가 쓰는 월드·직업 이미지. Open API 가 주지 않아 주소로만 불러오고, 파일은 앱에 넣지 않는다.
enum MapleImage {
    static func world(_ name: String) -> URL? {
        // 버닝 월드는 번호가 붙어도 아이콘이 같다.
        guard let number = name.hasPrefix("버닝") ? 16 : worlds[name] else { return nil }
        return URL(string: "https://ssl.nexon.com/s2/game/maplestory/renewal/common/world_icon/icon_\(number).png")
    }

    /// 전직을 마치지 않은 직업은 이미지가 없다.
    static func job(_ name: String) -> URL? {
        // 응답과 홈페이지의 띄어쓰기가 다르다.
        guard let index = jobs.firstIndex(of: name.replacing(" ", with: "")) else { return nil }
        return URL(string: "https://lwi.nexon.com/maplestory/guide/char_info/char\(index + 1).png")
    }

    private static let worlds = [
        "핼리오스": 2, "에오스": 3, "오로라": 4, "레드": 5, "이노시스": 6, "유니온": 7, "스카니아": 8, "루나": 9,
        "제니스": 10, "크로아": 11, "베라": 12, "엘리시움": 13, "아케인": 14, "노바": 15,
        "챌린저스": 20, "챌린저스2": 21, "챌린저스3": 22, "챌린저스4": 23,
    ]

    /// 순서가 주소의 번호와 같다. 44번은 쓰이지 않는다.
    private static let jobs = [
        "히어로", "팔라딘", "다크나이트", "소울마스터", "미하일", "블래스터", "데몬슬레이어", "데몬어벤져", "아란", "카이저",
        "아델", "제로", "아크메이지(불,독)", "아크메이지(썬,콜)", "비숍", "플레임위자드", "배틀메이지", "에반", "루미너스", "일리움",
        "라라", "키네시스", "보우마스터", "신궁", "패스파인더", "윈드브레이커", "와일드헌터", "메르세데스", "카인", "나이트로드",
        "섀도어", "듀얼블레이드", "나이트워커", "제논", "팬텀", "카데나", "칼리", "호영", "바이퍼", "캡틴",
        "캐논슈터", "스트라이커", "메카닉", "", "은월", "엔젤릭버스터", "아크", "렌", "레테",
    ]
}

/// 월드 이름 앞에 붙는 아이콘. 모르는 월드면 자리도 차지하지 않는다.
struct WorldIcon: View {
    let world: String

    var body: some View {
        if let url = MapleImage.world(world) {
            AsyncImage(url: url) { $0.interpolation(.none) } placeholder: { Color.clear }
                .frame(width: 14, height: 14)
                .accessibilityHidden(true)
        }
    }
}
