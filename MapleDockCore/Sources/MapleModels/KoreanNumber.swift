extension Int {
    /// 게임처럼 만 단위로 끊어 쓴다. 12345678 → "1234만 5678"
    public var koreanGrouped: String {
        var rest = magnitude
        var parts: [String] = []
        for unit in ["", "만", "억", "조", "경"] where rest > 0 {
            let part = rest % 10_000
            if part > 0 { parts.insert("\(part)\(unit)", at: 0) }
            rest /= 10_000
        }
        guard !parts.isEmpty else { return "0" }
        return (self < 0 ? "-" : "") + parts.joined(separator: " ")
    }
}
