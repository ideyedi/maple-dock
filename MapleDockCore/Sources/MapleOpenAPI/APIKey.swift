import Foundation

/// 사용자가 발급받은 Open API 키. 로그나 오류 문구에 섞여도 값이 드러나지 않게 출력을 가린다.
public struct APIKey: Sendable, Equatable {
    public let value: String

    /// 붙여 넣을 때 딸려 온 앞뒤 공백은 버린다. 비었거나, 너무 길거나, 헤더에 실을 수 없는 문자가 있으면 nil.
    public init?(_ text: String) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard (1...512).contains(trimmed.utf8.count), trimmed.utf8.allSatisfy({ (0x21...0x7E).contains($0) }) else { return nil }
        value = trimmed
    }
}

extension APIKey: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "APIKey(가림)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}
