import Foundation

public struct ItemEquipment: Sendable, Decodable {
    /// 적용 중인 프리셋 번호(1~3).
    public let activePreset: Int?
    public let equipped: [EquippedItem]
    /// 프리셋 1~3 의 장비. 순서가 번호와 같다.
    public let presets: [[EquippedItem]]

    enum CodingKeys: String, CodingKey {
        case activePreset = "preset_no"
        case equipped = "item_equipment"
        case preset1 = "item_equipment_preset_1"
        case preset2 = "item_equipment_preset_2"
        case preset3 = "item_equipment_preset_3"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        activePreset = try container.decodeIfPresent(Int.self, forKey: .activePreset)
        equipped = try container.decode([EquippedItem].self, forKey: .equipped)
        presets = try [.preset1, .preset2, .preset3].map {
            try container.decodeIfPresent([EquippedItem].self, forKey: $0) ?? []
        }
    }
}

public struct EquippedItem: Sendable, Decodable {
    public let slot: String
    public let part: String
    public let name: String
    public let iconURL: URL?
    public let starforce: Int
    public let total: ItemOptions
    public let base: ItemOptions
    /// 추가 옵션.
    public let additional: ItemOptions
    /// 주문서 등으로 오른 옵션.
    public let scroll: ItemOptions
    public let starforceBonus: ItemOptions
    public let potential: Potential?
    public let additionalPotential: Potential?

    public struct Potential: Sendable, Equatable {
        public let grade: String
        public let lines: [String]
    }

    enum CodingKeys: String, CodingKey {
        case slot = "item_equipment_slot"
        case part = "item_equipment_part"
        case name = "item_name"
        case iconURL = "item_icon"
        case starforce
        case total = "item_total_option"
        case base = "item_base_option"
        case additional = "item_add_option"
        case scroll = "item_etc_option"
        case starforceBonus = "item_starforce_option"
        case potentialGrade = "potential_option_grade"
        case potential1 = "potential_option_1"
        case potential2 = "potential_option_2"
        case potential3 = "potential_option_3"
        case additionalPotentialGrade = "additional_potential_option_grade"
        case additionalPotential1 = "additional_potential_option_1"
        case additionalPotential2 = "additional_potential_option_2"
        case additionalPotential3 = "additional_potential_option_3"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        slot = try container.decode(String.self, forKey: .slot)
        part = try container.decode(String.self, forKey: .part)
        name = try container.decode(String.self, forKey: .name)
        iconURL = try container.decodeIfPresent(URL.self, forKey: .iconURL)
        starforce = try container.decodeFlexibleInt(forKey: .starforce) ?? 0

        func options(_ key: CodingKeys) throws -> ItemOptions {
            try container.decodeIfPresent(ItemOptions.self, forKey: key) ?? ItemOptions()
        }
        total = try options(.total)
        base = try options(.base)
        additional = try options(.additional)
        scroll = try options(.scroll)
        starforceBonus = try options(.starforceBonus)

        func potential(_ grade: CodingKeys, _ lines: [CodingKeys]) throws -> Potential? {
            guard let grade = try container.decodeIfPresent(String.self, forKey: grade) else { return nil }
            return Potential(
                grade: grade,
                lines: try lines.compactMap { try container.decodeIfPresent(String.self, forKey: $0) }
            )
        }
        self.potential = try potential(.potentialGrade, [.potential1, .potential2, .potential3])
        additionalPotential = try potential(
            .additionalPotentialGrade,
            [.additionalPotential1, .additionalPotential2, .additionalPotential3]
        )
    }
}
