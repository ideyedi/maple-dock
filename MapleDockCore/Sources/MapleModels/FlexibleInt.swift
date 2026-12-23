/// 더하다가 넘치지 않도록, 게임에 나올 수 없는 이보다 큰 값은 오류로 본다.
let flexibleIntLimit = 1_000_000_000

extension KeyedDecodingContainer {
    /// 같은 뜻의 수치가 항목에 따라 숫자로도, 숫자 문자열로도 온다. 값이 없으면 nil.
    package func decodeFlexibleInt(forKey key: Key) throws -> Int? {
        guard contains(key), try !decodeNil(forKey: key) else { return nil }
        let number = try (try? decode(Int.self, forKey: key)) ?? Int(decode(String.self, forKey: key))
        guard let number, (-flexibleIntLimit...flexibleIntLimit).contains(number) else { throw tooLargeInt(forKey: key) }
        return number
    }

    func tooLargeInt(forKey key: Key) -> DecodingError {
        .dataCorruptedError(forKey: key, in: self, debugDescription: "정수가 아니거나 너무 큰 값")
    }
}
