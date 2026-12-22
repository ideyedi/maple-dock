import Foundation
import Testing
@testable import MapleModels
@testable import MapleOpenAPI

/// 응답 형식만 맞추고 값은 모두 지어냈다.
func fixture(_ name: String) throws -> Data {
    let url = try #require(Bundle.module.url(forResource: name, withExtension: "json", subdirectory: "Fixtures"))
    return try Data(contentsOf: url)
}

struct ModelTests {
    @Test func 계정_캐릭터_목록() throws {
        let list = try Endpoint.characterList.decode(fixture("character-list"))
        let character = try #require(list.accounts.first?.characters.first)
        #expect(character.ocid == "ocid-1")
        #expect(character.level == 251)
    }

    @Test func 기본_정보() throws {
        let basic = try Endpoint.character(.basic, ocid: "x").decode(fixture("basic"))
        #expect(basic.name == "시험캐릭터")
        #expect(basic.world == "스카니아")
        #expect(basic.level == 251)
        #expect(basic.experience == 1_234_567_890_123)
        #expect(basic.experienceRate == "45.678")
        #expect(basic.createdOn == GameDate("2024-02-03"))
    }

    @Test func 스탯() throws {
        let stat = try Endpoint.character(.stat, ocid: "x").decode(fixture("stat"))
        #expect(stat.stats.count == 44)
        #expect(stat.combatPower == 12_345_678)
        #expect(stat["보스 몬스터 데미지"] == "200.00")
        #expect(stat["없는 스탯"] == nil)
    }

    @Test func 장비_슬롯과_프리셋() throws {
        let equipment = try Endpoint.character(.itemEquipment, ocid: "x").decode(fixture("item-equipment"))
        #expect(equipment.activePreset == 1)
        #expect(equipment.presets.map(\.count) == [25, 25, 25])
        #expect(Set(equipment.equipped.map(\.slot)).count == 25)
    }

    @Test func 장비_옵션과_잠재능력() throws {
        let equipment = try Endpoint.character(.itemEquipment, ocid: "x").decode(fixture("item-equipment"))
        let hat = try #require(equipment.equipped.first { $0.slot == "모자" })
        #expect(hat.starforce == 11)
        #expect(hat.total[.luk] == 100)
        let sum = hat.base[.luk] + hat.additional[.luk] + hat.scroll[.luk] + hat.starforceBonus[.luk]
        #expect(sum == hat.total[.luk])
        #expect(hat.potential == .init(grade: "유니크", lines: ["LUK +5%", "공격력 +7%"]))

        #expect(hat.scrollUpgrades == 4)
        #expect(hat.expiry == .at(try Date("2030-01-02T23:59:00+09:00", strategy: .iso8601)))

        let ring = try #require(equipment.equipped.first { $0.slot == "반지1" })
        #expect(ring.potential == nil)
    }

    @Test func 유효_기간() {
        #expect(EquippedItem.Expiry("expired") == .expired)
        #expect(EquippedItem.Expiry("") == nil)
    }

    @Test(arguments: [(0, "0"), (9_999, "9999"), (12_345_678, "1234만 5678"), (100_000_000, "1억"), (-10_001, "-1만 1")])
    func 만_단위로_끊는다(number: Int, expected: String) {
        #expect(number.koreanGrouped == expected)
    }

    @Test func 숫자와_문자열_수치를_모두_받는다() throws {
        let options = try JSONDecoder().decode(ItemOptions.self, from: Data(#"{"str":"12","dex":3,"int":null}"#.utf8))
        #expect(options[.str] == 12)
        #expect(options[.dex] == 3)
        #expect(options[.int] == 0)
        #expect(throws: DecodingError.self) {
            try JSONDecoder().decode(ItemOptions.self, from: Data(#"{"str":"높음"}"#.utf8))
        }
    }
}
