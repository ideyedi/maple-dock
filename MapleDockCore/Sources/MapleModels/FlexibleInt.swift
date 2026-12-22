extension KeyedDecodingContainer {
    /// 같은 뜻의 수치가 항목에 따라 숫자로도, 숫자 문자열로도 온다. 값이 없으면 nil.
    package func decodeFlexibleInt(forKey key: Key) throws -> Int? {
        guard contains(key), try !decodeNil(forKey: key) else { return nil }
        if let number = try? decode(Int.self, forKey: key) { return number }
        let text = try decode(String.self, forKey: key)
        guard let number = Int(text) else {
            throw DecodingError.dataCorruptedError(forKey: key, in: self, debugDescription: "정수가 아닌 값")
        }
        return number
    }
}
