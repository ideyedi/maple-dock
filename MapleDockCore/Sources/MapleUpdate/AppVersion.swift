/// 숫자 세 자리로 비교하는 앱 버전.
public struct AppVersion: Sendable, Hashable {
    public let major: Int
    public let minor: Int
    public let patch: Int

    /// 앱에 적힌 버전. "1.0"처럼 뒤가 빠지면 0 으로 본다.
    public init?(_ text: String) {
        let parts = text.split(separator: ".", omittingEmptySubsequences: false)
        guard (1...3).contains(parts.count) else { return nil }
        var numbers = [0, 0, 0]
        for (index, part) in parts.enumerated() {
            guard part.allSatisfy({ ("0"..."9").contains($0) }), let number = Int(part) else { return nil }
            numbers[index] = number
        }
        (major, minor, patch) = (numbers[0], numbers[1], numbers[2])
    }

    /// 릴리스 태그. "v1.2.3" 형식만 받는다.
    init?(tag: String) {
        guard tag.first == "v", tag.count(where: { $0 == "." }) == 2 else { return nil }
        self.init(String(tag.dropFirst()))
    }
}

extension AppVersion: Comparable {
    public static func < (lhs: AppVersion, rhs: AppVersion) -> Bool {
        (lhs.major, lhs.minor, lhs.patch) < (rhs.major, rhs.minor, rhs.patch)
    }
}

extension AppVersion: CustomStringConvertible {
    public var description: String { "\(major).\(minor).\(patch)" }
}
