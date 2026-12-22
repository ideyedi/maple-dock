import Foundation
import Testing
@testable import MapleModels
@testable import MapleOpenAPI

/// basic, stat, item-equipment 는 실제 응답에서 개인 정보를 지운 것이고, character-list 는 스펙을 보고 만든 것이다.
func fixture(_ name: String) throws -> Data {
    let url = try #require(Bundle.module.url(forResource: name, withExtension: "json", subdirectory: "Fixtures"))
    return try Data(contentsOf: url)
}

struct ModelTests {
    @Test func 계정_캐릭터_목록() throws {
        let list = try Endpoint.characterList.decode(fixture("character-list"))
        let character = try #require(list.accounts.first?.characters.first)
        #expect(character.ocid == "ocid-1")
        #expect(character.level == 272)
    }

    @Test func 기본_정보() throws {
        let basic = try Endpoint.character(.basic, ocid: "x").decode(fixture("basic"))
        #expect(basic.name == "시험캐릭터")
        #expect(basic.world == "챌린저스3")
        #expect(basic.level == 272)
        #expect(basic.experience == 4_932_334_471_545)
        #expect(basic.experienceRate == "89.334")
        #expect(basic.createdOn == GameDate("2026-12-17"))
    }

    @Test func 스탯() throws {
        let stat = try Endpoint.character(.stat, ocid: "x").decode(fixture("stat"))
        #expect(stat.stats.count == 44)
        #expect(stat.combatPower == 22_505_877)
        #expect(stat["보스 몬스터 데미지"] == "328.00")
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
        #expect(hat.starforce == 18)
        #expect(hat.total[.int] == 293)
        let sum = hat.base[.int] + hat.additional[.int] + hat.scroll[.int] + hat.starforceBonus[.int]
        #expect(sum == hat.total[.int])
        #expect(hat.potential == .init(grade: "레전드리", lines: ["스킬 재사용 대기시간 -2초", "INT +9%"]))

        #expect(hat.scrollUpgrades == 12)
        #expect(hat.expiry == .at(try Date("2027-05-26T23:59:00+09:00", strategy: .iso8601)))

        let ring = try #require(equipment.equipped.first { $0.slot == "반지1" })
        #expect(ring.potential == nil)
    }

    @Test func 유효_기간() {
        #expect(EquippedItem.Expiry("expired") == .expired)
        #expect(EquippedItem.Expiry("") == nil)
    }

    @Test(arguments: [(0, "0"), (9_999, "9999"), (22_505_877, "2250만 5877"), (100_000_000, "1억"), (-10_001, "-1만 1")])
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
