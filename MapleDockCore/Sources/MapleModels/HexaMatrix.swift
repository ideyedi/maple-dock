/// HEXA 코어 정보 (`character/hexamatrix`).
public struct HexaMatrix: Sendable, Decodable {
    public let cores: [HexaCore]

    enum CodingKeys: String, CodingKey {
        case cores = "character_hexa_core_equipment"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        cores = try container.decodeIfPresent([HexaCore].self, forKey: .cores) ?? []
    }
}

public struct HexaCore: Sendable, Equatable, Decodable, Identifiable {
    public var id: String { "\(type):\(name)" }
    public let name: String
    public let level: Int
    public let type: String
    public let linkedSkills: [String]

    enum CodingKeys: String, CodingKey {
        case name = "hexa_core_name"
        case level = "hexa_core_level"
        case type = "hexa_core_type"
        case linkedSkills = "linked_skill"
    }

    private struct LinkedSkill: Decodable {
        let hexa_skill_id: String?
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        name = try container.decodeIfPresent(String.self, forKey: .name) ?? ""
        level = try container.decodeFlexibleInt(forKey: .level) ?? 0
        type = try container.decodeIfPresent(String.self, forKey: .type) ?? ""
        if let objects = try? container.decodeIfPresent([LinkedSkill].self, forKey: .linkedSkills) {
            linkedSkills = objects.compactMap(\.hexa_skill_id)
        } else if let names = try? container.decodeIfPresent([String].self, forKey: .linkedSkills) {
            linkedSkills = names
        } else {
            linkedSkills = []
        }
    }
}

/// HEXA 매트릭스 설정 스탯 정보 (`character/hexamatrix-stat`).
public struct HexaMatrixStat: Sendable, Decodable {
    public let activeCores: [HexaStatCore]
    public let presetCores: [HexaStatCore]

    enum CodingKeys: String, CodingKey {
        case core1 = "character_hexa_stat_core"
        case core2 = "character_hexa_stat_core_2"
        case core3 = "character_hexa_stat_core_3"
        case core4 = "character_hexa_stat_core_4"
        case preset1 = "preset_hexa_stat_core"
        case preset2 = "preset_hexa_stat_core_2"
        case preset3 = "preset_hexa_stat_core_3"
        case preset4 = "preset_hexa_stat_core_4"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        activeCores = try [CodingKeys.core1, .core2, .core3, .core4].flatMap {
            try container.decodeIfPresent([HexaStatCore].self, forKey: $0) ?? []
        }
        presetCores = try [CodingKeys.preset1, .preset2, .preset3, .preset4].flatMap {
            try container.decodeIfPresent([HexaStatCore].self, forKey: $0) ?? []
        }
    }
}

public struct HexaStatCore: Sendable, Equatable, Decodable, Identifiable {
    public var id: String { slotID }
    public let slotID: String
    public let mainStatName: String
    public let mainStatLevel: Int
    public let subStatName1: String
    public let subStatLevel1: Int
    public let subStatName2: String
    public let subStatLevel2: Int
    public let statGrade: Int

    enum CodingKeys: String, CodingKey {
        case slotID = "slot_id"
        case mainStatName = "main_stat_name"
        case mainStatLevel = "main_stat_level"
        case subStatName1 = "sub_stat_name_1"
        case subStatLevel1 = "sub_stat_level_1"
        case subStatName2 = "sub_stat_name_2"
        case subStatLevel2 = "sub_stat_level_2"
        case statGrade = "stat_grade"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        if let text = try? container.decodeIfPresent(String.self, forKey: .slotID) {
            slotID = text
        } else if let number = try? container.decodeIfPresent(Int.self, forKey: .slotID) {
            slotID = String(number)
        } else {
            slotID = "0"
        }
        mainStatName = try container.decodeIfPresent(String.self, forKey: .mainStatName) ?? ""
        mainStatLevel = try container.decodeFlexibleInt(forKey: .mainStatLevel) ?? 0
        subStatName1 = try container.decodeIfPresent(String.self, forKey: .subStatName1) ?? ""
        subStatLevel1 = try container.decodeFlexibleInt(forKey: .subStatLevel1) ?? 0
        subStatName2 = try container.decodeIfPresent(String.self, forKey: .subStatName2) ?? ""
        subStatLevel2 = try container.decodeFlexibleInt(forKey: .subStatLevel2) ?? 0
        statGrade = try container.decodeFlexibleInt(forKey: .statGrade) ?? 0
    }
}
