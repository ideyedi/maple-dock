import Foundation

/// 장착한 펫과 펫 장비 정보 (`character/pet-equipment`).
public struct PetEquipment: Sendable, Decodable {
    public let pets: [EquippedPet]

    private struct DynamicKey: CodingKey {
        let stringValue: String
        var intValue: Int? { nil }
        init?(stringValue: String) { self.stringValue = stringValue }
        init?(intValue: Int) { return nil }
    }

    private struct PetGear: Decodable {
        let item_name: String?
        let item_icon: String?
        let item_date_expire: String?

        var iconURL: URL? {
            guard let item_icon, !item_icon.isEmpty else { return nil }
            return URL(string: item_icon)
        }
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: DynamicKey.self)
        var result: [EquippedPet] = []
        for index in 1...3 {
            guard let nameKey = DynamicKey(stringValue: "pet_\(index)_name"),
                  let name = try container.decodeIfPresent(String.self, forKey: nameKey),
                  !name.isEmpty else { continue }
            let nickname = try DynamicKey(stringValue: "pet_\(index)_nickname")
                .flatMap { try container.decodeIfPresent(String.self, forKey: $0) }
            let iconText = try DynamicKey(stringValue: "pet_\(index)_icon")
                .flatMap { try container.decodeIfPresent(String.self, forKey: $0) }
            let icon = iconText.flatMap { $0.isEmpty ? nil : URL(string: $0) }
            let expiryText = try DynamicKey(stringValue: "pet_\(index)_date_expire")
                .flatMap { try container.decodeIfPresent(String.self, forKey: $0) }
            let gear = try DynamicKey(stringValue: "pet_\(index)_equipment")
                .flatMap { try container.decodeIfPresent(PetGear.self, forKey: $0) }
            result.append(EquippedPet(
                slot: "펫 \(index)",
                name: name,
                nickname: nickname,
                iconURL: icon,
                expiry: expiryText.flatMap(EquippedItem.Expiry.init),
                equipmentName: gear?.item_name,
                equipmentIconURL: gear?.iconURL,
                equipmentExpiry: gear?.item_date_expire.flatMap(EquippedItem.Expiry.init)
            ))
        }
        pets = result
    }
}

public struct EquippedPet: Sendable, Equatable, Identifiable {
    public var id: String { slot }
    public let slot: String
    public let name: String
    public let nickname: String?
    public let iconURL: URL?
    public let expiry: EquippedItem.Expiry?
    public let equipmentName: String?
    public let equipmentIconURL: URL?
    public let equipmentExpiry: EquippedItem.Expiry?
}

/// 장착한 캐시 장비 정보 (`character/cashitem-equipment`).
public struct CashItemEquipment: Sendable, Decodable {
    public let activePreset: Int?
    public let base: [CashItem]
    public let presets: [[CashItem]]

    enum CodingKeys: String, CodingKey {
        case activePreset = "preset_no"
        case base = "cash_item_equipment_base"
        case preset1 = "cash_item_equipment_preset_1"
        case preset2 = "cash_item_equipment_preset_2"
        case preset3 = "cash_item_equipment_preset_3"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        activePreset = try container.decodeIfPresent(Int.self, forKey: .activePreset)
        base = try container.decodeIfPresent([CashItem].self, forKey: .base) ?? []
        presets = try [CodingKeys.preset1, .preset2, .preset3].map {
            try container.decodeIfPresent([CashItem].self, forKey: $0) ?? []
        }
    }
}

public struct CashItem: Sendable, Equatable, Decodable, Identifiable {
    public var id: String { "\(slot):\(name)" }
    public let part: String
    public let slot: String
    public let name: String
    public let iconURL: URL?
    public let expiry: EquippedItem.Expiry?
    public let optionExpiry: EquippedItem.Expiry?
    public let label: String?

    enum CodingKeys: String, CodingKey {
        case part = "cash_item_equipment_part"
        case slot = "cash_item_equipment_slot"
        case name = "cash_item_name"
        case iconURL = "cash_item_icon"
        case expiry = "date_expire"
        case optionExpiry = "date_option_expire"
        case label = "cash_item_label"
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        part = try container.decodeIfPresent(String.self, forKey: .part) ?? ""
        slot = try container.decodeIfPresent(String.self, forKey: .slot) ?? part
        name = try container.decodeIfPresent(String.self, forKey: .name) ?? ""
        iconURL = try container.decodeOptionalURL(forKey: .iconURL)
        expiry = try container.decodeIfPresent(String.self, forKey: .expiry).flatMap(EquippedItem.Expiry.init)
        optionExpiry = try container.decodeIfPresent(String.self, forKey: .optionExpiry).flatMap(EquippedItem.Expiry.init)
        label = try container.decodeIfPresent(String.self, forKey: .label)
    }
}

/// 장비·펫·캐시 응답에서 모은 기간 만료 항목.
public struct ExpirationItem: Sendable, Equatable, Identifiable {
    public enum Category: String, Sendable, CaseIterable {
        case equipment = "장비"
        case pet = "펫"
        case cash = "캐시"
    }

    public let id: String
    public let category: Category
    public let slot: String
    public let name: String
    public let iconURL: URL?
    public let expiry: EquippedItem.Expiry

    public enum Urgency: Sendable, Equatable {
        case expired
        case soon(days: Int)
        case upcoming(days: Int)
        case later(days: Int)

        public static func from(_ expiry: EquippedItem.Expiry, now: Date = .now, calendar: Calendar = .current) -> Urgency {
            switch expiry {
            case .expired:
                return .expired
            case .at(let date):
                let days = calendar.dateComponents([.day], from: calendar.startOfDay(for: now), to: calendar.startOfDay(for: date)).day ?? 0
                if days < 0 { return .expired }
                if days <= 7 { return .soon(days: days) }
                if days <= 30 { return .upcoming(days: days) }
                return .later(days: days)
            }
        }
    }

    public struct Summary: Sendable, Equatable {
        public let expired: Int
        public let withinWeek: Int
        public let withinMonth: Int

        public var urgentCount: Int { expired + withinWeek }

        public init(items: [ExpirationItem], now: Date = .now) {
            var expiredCount = 0
            var weekCount = 0
            var monthCount = 0
            for item in items {
                switch Urgency.from(item.expiry, now: now) {
                case .expired: expiredCount += 1
                case .soon: weekCount += 1
                case .upcoming: monthCount += 1
                case .later: break
                }
            }
            expired = expiredCount
            withinWeek = weekCount
            withinMonth = monthCount
        }
    }

    /// 만료된 것을 앞에, 남은 기간이 짧은 순으로 정렬한다.
    public static func collect(
        equipment: ItemEquipment?,
        pets: PetEquipment?,
        cash: CashItemEquipment?
    ) -> [ExpirationItem] {
        var items: [ExpirationItem] = []

        if let equipment {
            for item in equipment.equipped {
                guard let expiry = item.expiry else { continue }
                items.append(ExpirationItem(
                    id: "eq:\(item.slot):\(item.name)",
                    category: .equipment,
                    slot: item.slot,
                    name: item.name,
                    iconURL: item.iconURL,
                    expiry: expiry
                ))
            }
        }

        if let pets {
            for pet in pets.pets {
                if let expiry = pet.expiry {
                    items.append(ExpirationItem(
                        id: "pet:\(pet.slot):\(pet.name)",
                        category: .pet,
                        slot: pet.slot,
                        name: pet.nickname.map { "\($0) (\(pet.name))" } ?? pet.name,
                        iconURL: pet.iconURL,
                        expiry: expiry
                    ))
                }
                if let gearExpiry = pet.equipmentExpiry, let gearName = pet.equipmentName, !gearName.isEmpty {
                    items.append(ExpirationItem(
                        id: "pet-eq:\(pet.slot):\(gearName)",
                        category: .pet,
                        slot: "\(pet.slot) 장비",
                        name: gearName,
                        iconURL: pet.equipmentIconURL,
                        expiry: gearExpiry
                    ))
                }
            }
        }

        if let cash {
            var seen: Set<String> = []
            let all = cash.base + cash.presets.flatMap(\.self)
            for item in all {
                let key = "\(item.slot):\(item.name)"
                guard seen.insert(key).inserted else { continue }
                if let expiry = item.expiry {
                    items.append(ExpirationItem(
                        id: "cash:\(key)",
                        category: .cash,
                        slot: item.slot,
                        name: item.name,
                        iconURL: item.iconURL,
                        expiry: expiry
                    ))
                }
                if let optionExpiry = item.optionExpiry {
                    items.append(ExpirationItem(
                        id: "cash-opt:\(key)",
                        category: .cash,
                        slot: "\(item.slot) 옵션",
                        name: item.name,
                        iconURL: item.iconURL,
                        expiry: optionExpiry
                    ))
                }
            }
        }

        return items.sorted { lhs, rhs in
            switch (lhs.expiry, rhs.expiry) {
            case (.expired, .at): true
            case (.at, .expired): false
            case (.at(let a), .at(let b)): a != b ? a < b : lhs.name < rhs.name
            case (.expired, .expired): lhs.name < rhs.name
            }
        }
    }
}
