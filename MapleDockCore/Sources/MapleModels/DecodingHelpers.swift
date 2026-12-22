import Foundation

/// 실제 Open API 응답의 느슨한 형식(`""`, `"5%"`, 숫자/문자열 혼용, 불리언 문자열 등)을 읽는 공용 도우미.
extension KeyedDecodingContainer {
    /// 빈 문자열이나 null 을 nil 로 돌려준다. 잘못된 URL 형식도 앱을 죽이지 않고 nil 로 둔다.
    package func decodeOptionalURL(forKey key: Key) throws -> URL? {
        guard let raw = try decodeIfPresent(String.self, forKey: key), !raw.isEmpty else { return nil }
        return URL(string: raw)
    }

    /// 숫자·숫자 문자열·빈 문자열·null 을 허용하는 정수. 비어 있거나 해석할 수 없으면 0.
    package func decodeLenientInt(forKey key: Key) throws -> Int {
        guard contains(key), try !decodeNil(forKey: key) else { return 0 }
        if let number = try? decode(Int.self, forKey: key) { return number }
        if let text = try? decode(String.self, forKey: key) {
            let trimmed = text.trimmingCharacters(in: .whitespaces)
            if trimmed.isEmpty { return 0 }
            if let number = Int(trimmed) { return number }
        }
        return 0
    }

    /// `"5%"`, `"10"`, `10`, `"5.0%"`, `""`, `null` 을 정수로 읽는다.
    package func decodePercentInt(forKey key: Key) throws -> Int {
        guard contains(key), try !decodeNil(forKey: key) else { return 0 }
        if let number = try? decode(Int.self, forKey: key) { return number }
        if let number = try? decode(Double.self, forKey: key), number.isFinite { return Int(number.rounded()) }
        if let text = try? decode(String.self, forKey: key) {
            let cleaned = text.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "%", with: "")
            if cleaned.isEmpty { return 0 }
            if let number = Int(cleaned) { return number }
            if let number = Double(cleaned), number.isFinite { return Int(number.rounded()) }
        }
        return 0
    }

    /// 문자열 또는 정수 식별자(`slot_id` 등)를 문자열로 읽는다.
    package func decodeStringOrInt(forKey key: Key, default fallback: String = "") throws -> String {
        if let text = try? decodeIfPresent(String.self, forKey: key) { return text }
        if let number = try? decodeIfPresent(Int.self, forKey: key) { return String(number) }
        return fallback
    }

    /// `Bool`, `Int`, `"true"/"false"/"1"/"0"/"y"/"n"` 을 불리언으로 읽는다. 없거나 모르는 값이면 nil.
    package func decodeFlag(forKey key: Key) -> Bool? {
        guard contains(key), (try? decodeNil(forKey: key)) == false else { return nil }
        if let value = try? decode(Bool.self, forKey: key) { return value }
        if let value = try? decode(Int.self, forKey: key) { return value != 0 }
        if let text = try? decode(String.self, forKey: key) {
            switch text.trimmingCharacters(in: .whitespaces).lowercased() {
            case "true", "1", "y", "yes": return true
            case "false", "0", "n", "no": return false
            default: return nil
            }
        }
        return nil
    }
}
