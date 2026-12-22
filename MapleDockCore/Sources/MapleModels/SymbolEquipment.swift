import Foundation

/// 장착한 아케인·어센틱 심볼 정보 (`character/symbol-equipment`).
public struct SymbolEquipment: Sendable, Decodable {
    public let symbols: [EquippedSymbol]

    enum CodingKeys: String, CodingKey {
        case symbols = "symbol"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        symbols = try container.decodeIfPresent([EquippedSymbol].self, forKey: .symbols) ?? []
    }
}

public struct EquippedSymbol: Sendable, Equatable, Decodable, Identifiable {
    public var id: String { name }
    public let name: String
    public let iconURL: URL?
    public let description: String?
    public let force: Int
    public let level: Int
    public let str: Int
    public let dex: Int
    public let int: Int
    public let luk: Int
    public let hp: Int
    public let dropRate: Int
    public let mesoRate: Int
    public let expRate: Int
    public let growthCount: Int
    public let requireGrowthCount: Int

    public var isAuthentic: Bool { name.contains("어센틱심볼") || name.contains("그랜드") }

    public var progress: Double {
        guard requireGrowthCount > 0 else { return 1 }
        return min(max(Double(growthCount) / Double(requireGrowthCount), 0), 1)
    }

    enum CodingKeys: String, CodingKey {
        case name = "symbol_name"
        case iconURL = "symbol_icon"
        case description = "symbol_description"
        case force = "symbol_force"
        case level = "symbol_level"
        case str = "symbol_str"
        case dex = "symbol_dex"
        case int = "symbol_int"
        case luk = "symbol_luk"
        case hp = "symbol_hp"
        case dropRate = "symbol_drop_rate"
        case mesoRate = "symbol_meso_rate"
        case expRate = "symbol_exp_rate"
        case growthCount = "symbol_growth_count"
        case requireGrowthCount = "symbol_require_growth_count"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        name = try container.decodeIfPresent(String.self, forKey: .name) ?? ""
        if let rawURL = try container.decodeIfPresent(String.self, forKey: .iconURL), !rawURL.isEmpty {
            iconURL = URL(string: rawURL)
        } else {
            iconURL = nil
        }
        description = try container.decodeIfPresent(String.self, forKey: .description)
        force = try Self.decodeStatInt(container, forKey: .force)
        level = try Self.decodeStatInt(container, forKey: .level)
        str = try Self.decodeStatInt(container, forKey: .str)
        dex = try Self.decodeStatInt(container, forKey: .dex)
        int = try Self.decodeStatInt(container, forKey: .int)
        luk = try Self.decodeStatInt(container, forKey: .luk)
        hp = try Self.decodeStatInt(container, forKey: .hp)
        // 실제 응답에서 `"5%"`, `"0%"`, `""`, `null` 등으로 온다.
        dropRate = try Self.decodePercentInt(container, forKey: .dropRate)
        mesoRate = try Self.decodePercentInt(container, forKey: .mesoRate)
        expRate = try Self.decodePercentInt(container, forKey: .expRate)
        growthCount = try Self.decodeStatInt(container, forKey: .growthCount)
        requireGrowthCount = try Self.decodeStatInt(container, forKey: .requireGrowthCount)
    }

    private static func decodeStatInt(_ container: KeyedDecodingContainer<CodingKeys>, forKey key: CodingKeys) throws -> Int {
        guard container.contains(key), try !container.decodeNil(forKey: key) else { return 0 }
        if let number = try? container.decode(Int.self, forKey: key) { return number }
        if let text = try? container.decode(String.self, forKey: key) {
            let trimmed = text.trimmingCharacters(in: .whitespaces)
            if trimmed.isEmpty { return 0 }
            if let number = Int(trimmed) { return number }
        }
        return 0
    }

    private static func decodePercentInt(_ container: KeyedDecodingContainer<CodingKeys>, forKey key: CodingKeys) throws -> Int {
        guard container.contains(key), try !container.decodeNil(forKey: key) else { return 0 }
        if let number = try? container.decode(Int.self, forKey: key) { return number }
        if let number = try? container.decode(Double.self, forKey: key), number.isFinite { return Int(number.rounded()) }
        if let text = try? container.decode(String.self, forKey: key) {
            let cleaned = text.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "%", with: "")
            if cleaned.isEmpty { return 0 }
            if let number = Int(cleaned) { return number }
            if let number = Double(cleaned), number.isFinite { return Int(number.rounded()) }
        }
        return 0
    }
}
