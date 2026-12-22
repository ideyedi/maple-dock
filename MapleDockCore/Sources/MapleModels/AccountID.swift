/// 키를 발급받은 계정의 식별자. 강화 이력을 계정별로 나누는 데 쓴다.
public struct AccountID: Sendable, Hashable {
    public let ouid: String

    /// 빈 값은 계정을 모르는 기록을 뜻하므로 받지 않는다.
    public init?(ouid: String) {
        guard !ouid.isEmpty else { return nil }
        self.ouid = ouid
    }
}

extension AccountID: Decodable {
    enum CodingKeys: String, CodingKey { case ouid }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        guard let id = Self(ouid: try container.decode(String.self, forKey: .ouid)) else {
            throw DecodingError.dataCorruptedError(forKey: .ouid, in: container, debugDescription: "빈 식별자")
        }
        self = id
    }
}
