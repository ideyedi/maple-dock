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

    /// 아케인포스와 어센틱포스는 쓰이는 곳이 달라 더하지 않는다. 장착한 쪽만 적는다.
    public var forceText: String {
        [("아케인포스", symbols.filter { !$0.isAuthentic }), ("어센틱포스", symbols.filter(\.isAuthentic))]
            .filter { !$0.1.isEmpty }
            .map { "\($0.0) +\($0.1.reduce(0) { $0 + $1.force })" }
            .joined(separator: " / ")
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
        iconURL = try container.decodeOptionalURL(forKey: .iconURL)
        description = try container.decodeIfPresent(String.self, forKey: .description)
        force = try container.decodeLenientInt(forKey: .force)
        level = try container.decodeLenientInt(forKey: .level)
        str = try container.decodeLenientInt(forKey: .str)
        dex = try container.decodeLenientInt(forKey: .dex)
        int = try container.decodeLenientInt(forKey: .int)
        luk = try container.decodeLenientInt(forKey: .luk)
        hp = try container.decodeLenientInt(forKey: .hp)
        // 실제 응답에서 `"5%"`, `"0%"`, `""`, `null` 등으로 온다.
        dropRate = try container.decodeLenientInt(forKey: .dropRate)
        mesoRate = try container.decodeLenientInt(forKey: .mesoRate)
        expRate = try container.decodeLenientInt(forKey: .expRate)
        growthCount = try container.decodeLenientInt(forKey: .growthCount)
        requireGrowthCount = try container.decodeLenientInt(forKey: .requireGrowthCount)
    }
}
