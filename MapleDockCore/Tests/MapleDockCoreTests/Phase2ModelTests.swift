import Foundation
import MapleModels
import MapleOpenAPI
import Testing

struct Phase2ModelTests {
    @Test func decodesSymbolEquipment() throws {
        let json = Data("""
        {
          "symbol": [
            {
              "symbol_name": "아케인심볼 : 소멸의 여로",
              "symbol_icon": "https://example.com/a.png",
              "symbol_force": "220",
              "symbol_level": 20,
              "symbol_str": "2200",
              "symbol_dex": "0",
              "symbol_int": "0",
              "symbol_luk": "0",
              "symbol_hp": "0",
              "symbol_growth_count": 0,
              "symbol_require_growth_count": 0
            },
            {
              "symbol_name": "어센틱심볼 : 세르니움",
              "symbol_icon": "",
              "symbol_force": 60,
              "symbol_level": "6",
              "symbol_str": 1500,
              "symbol_drop_rate": "5%",
              "symbol_meso_rate": "10%",
              "symbol_exp_rate": "20%",
              "symbol_growth_count": 50,
              "symbol_require_growth_count": 100
            }
          ]
        }
        """.utf8)
        let decoded = try Endpoint.character(.symbolEquipment, ocid: "test").decode(json)
        #expect(decoded.symbols.count == 2)
        #expect(decoded.symbols[0].isAuthentic == false)
        #expect(decoded.symbols[0].force == 220)
        #expect(decoded.symbols[0].progress == 1)
        #expect(decoded.symbols[1].isAuthentic == true)
        #expect(decoded.symbols[1].level == 6)
        #expect(decoded.symbols[1].iconURL == nil)
        #expect(decoded.symbols[1].dropRate == 5)
        #expect(decoded.symbols[1].mesoRate == 10)
        #expect(decoded.symbols[1].expRate == 20)
        #expect(decoded.symbols[1].progress == 0.5)
    }

    @Test func decodesHexaMatrixAndStat() throws {
        let matrixJSON = Data("""
        {
          "character_hexa_core_equipment": [
            {
              "hexa_core_name": "오리진 스킬",
              "hexa_core_level": 10,
              "hexa_core_type": "스킬 코어",
              "linked_skill": [{"hexa_skill_id": "스킬A"}]
            },
            {
              "hexa_core_name": "강화 코어",
              "hexa_core_level": "30",
              "hexa_core_type": "강화 코어",
              "linked_skill": ["스킬B"]
            }
          ]
        }
        """.utf8)
        let matrix = try Endpoint.character(.hexaMatrix, ocid: "test").decode(matrixJSON)
        #expect(matrix.cores.count == 2)
        #expect(matrix.cores[0].linkedSkills == ["스킬A"])
        #expect(matrix.cores[1].level == 30)
        #expect(matrix.cores[1].linkedSkills == ["스킬B"])

        let statJSON = Data("""
        {
          "character_hexa_stat_core": [
            {
              "slot_id": 0,
              "main_stat_name": "공격력",
              "main_stat_level": 8,
              "sub_stat_name_1": "크리티컬 데미지",
              "sub_stat_level_1": 6,
              "sub_stat_name_2": "보스 데미지",
              "sub_stat_level_2": 6,
              "stat_grade": 20
            }
          ]
        }
        """.utf8)
        let stat = try Endpoint.character(.hexaMatrixStat, ocid: "test").decode(statJSON)
        #expect(stat.activeCores.count == 1)
        #expect(stat.activeCores[0].mainStatName == "공격력")
        #expect(stat.activeCores[0].statGrade == 20)
    }

    @Test func collectsExpirationItemsInOrder() throws {
        let petJSON = Data("""
        {
          "pet_1_name": "시험펫",
          "pet_1_nickname": "멍멍",
          "pet_1_date_expire": "2027-01-10T23:59+09:00"
        }
        """.utf8)
        let cashJSON = Data("""
        {
          "cash_item_equipment_base": [
            {
              "cash_item_equipment_part": "모자",
              "cash_item_equipment_slot": "모자",
              "cash_item_name": "만료모자",
              "date_expire": "expired"
            },
            {
              "cash_item_equipment_part": "무기",
              "cash_item_equipment_slot": "무기",
              "cash_item_name": "곧만료무기",
              "date_expire": "2026-12-25T23:59+09:00"
            }
          ]
        }
        """.utf8)
        let pets = try Endpoint.character(.petEquipment, ocid: "test").decode(petJSON)
        let cash = try Endpoint.character(.cashItemEquipment, ocid: "test").decode(cashJSON)
        let items = ExpirationItem.collect(equipment: nil, pets: pets, cash: cash)
        #expect(items.count == 3)
        #expect(items[0].name == "만료모자")
        #expect(items[1].name == "곧만료무기")
        #expect(items[2].name == "멍멍 (시험펫)")
    }

    @Test func decodesScheduler() throws {
        let json = Data("""
        {
          "daily_contents": [
            {"content_name": "몬스터파크", "type": "contents", "registration_flag": "true", "now_count": 7, "max_count": 7},
            {"content_name": "일일 퀘스트", "type": "quest", "registration_flag": "false", "now_count": 0, "max_count": 1, "quest_state": "1"}
          ],
          "weekly_contents": [
            {"content_name": "에픽 던전", "type": "quest", "registration_flag": "true", "now_count": 1, "max_count": 1, "quest_state": "2"}
          ],
          "boss_contents": [
            {"content_name": "데미안", "difficulty": "하드", "cycle": "주간", "list_order_no": 2, "registration_flag": "true", "complete_flag": "false"},
            {"content_name": "스우", "difficulty": "하드", "cycle": "주간", "list_order_no": 1, "registration_flag": "true", "complete_flag": "true"}
          ],
          "weekly_boss_clear_count": 1,
          "weekly_boss_clear_limit_count": 12
        }
        """.utf8)
        let scheduler = try Endpoint.character(.scheduler, ocid: "test").decode(json)
        #expect(scheduler.daily.count == 2)
        #expect(scheduler.daily[0].isComplete == true)
        #expect(scheduler.daily[0].countText == "7 / 7")
        #expect(scheduler.daily[1].isComplete == false)
        #expect(scheduler.daily[1].isRegistered == false)
        #expect(scheduler.weekly.count == 1)
        #expect(scheduler.weekly[0].isComplete == true)
        #expect(scheduler.boss.count == 2)
        #expect(scheduler.boss[0].name == "스우")
        #expect(scheduler.boss[0].difficulty == "하드")
        #expect(scheduler.boss[0].isComplete == true)
        #expect(scheduler.boss[1].name == "데미안")
        #expect(scheduler.boss[1].isComplete == false)
        #expect(scheduler.weeklyBossClearCount == 1)
        #expect(scheduler.weeklyBossClearLimitCount == 12)
    }

    @Test func buildsDiagnosticsAndSummary() throws {
        let basic = try Endpoint.character(.basic, ocid: "test").decode(Data("""
        {
          "character_name": "시험캐릭",
          "world_name": "스카니아",
          "character_class": "비숍",
          "character_level": 270,
          "character_exp": 1000,
          "character_exp_rate": "50.0",
          "character_image": "https://example.com/c.png"
        }
        """.utf8))
        let stat = try Endpoint.character(.stat, ocid: "test").decode(Data("""
        {
          "final_stat": [
            {"stat_name": "전투력", "stat_value": "12345678"},
            {"stat_name": "보스 몬스터 데미지", "stat_value": "300.00"}
          ]
        }
        """.utf8))
        let items = DiagnosticItem.evaluate(
            basic: basic,
            equipment: nil,
            symbols: nil,
            hexaMatrix: nil,
            pets: nil,
            cash: nil,
            scheduler: nil
        )
        #expect(!items.isEmpty)
        let text = CharacterSummaryText.make(basic: basic, stat: stat, equipment: nil, symbols: nil, scheduler: nil)
        #expect(text.contains("시험캐릭"))
        #expect(text.contains("1234만 5678"))
        #expect(text.contains("보공 300.00%"))
    }

    @Test(arguments: [#"9000000000000000000"#, #""9000000000000000000""#, "1e30", #""1e30""#, "1000000001", #""-1000000001%""#])
    func rejectsImpossibleIntegers(value: String) {
        for key in ["symbol_force", "symbol_drop_rate"] {
            let json = Data("{\"symbol\":[{\"symbol_name\":\"가\",\"\(key)\":\(value)}]}".utf8)
            #expect(throws: DecodingError.self) { try Endpoint.character(.symbolEquipment, ocid: "test").decode(json) }
        }
    }

    @Test(arguments: [("1000000000", 1_000_000_000), (#""-1000000000""#, -1_000_000_000), (#"" 5.0% ""#, 5), ("12.6", 13), (#""""#, 0), (#""없음""#, 0), ("null", 0), ("{}", 0)])
    func readsLenientIntegers(value: String, expected: Int) throws {
        let json = Data("{\"symbol\":[{\"symbol_name\":\"가\",\"symbol_force\":\(value)}]}".utf8)
        #expect(try Endpoint.character(.symbolEquipment, ocid: "test").decode(json).symbols[0].force == expected)
    }

    private func symbols(_ list: [(String, Int)]) throws -> SymbolEquipment {
        let rows = list.map { "{\"symbol_name\":\"\($0.0)\",\"symbol_force\":\($0.1)}" }.joined(separator: ",")
        return try Endpoint.character(.symbolEquipment, ocid: "test").decode(Data("{\"symbol\":[\(rows)]}".utf8))
    }

    private var basic: CharacterBasic {
        get throws {
            try Endpoint.character(.basic, ocid: "test").decode(Data(
                #"{"character_name":"가","world_name":"나","character_class":"다","character_level":270,"character_exp":1,"character_exp_rate":"1"}"#.utf8))
        }
    }

    @Test func keepsArcaneAndAuthenticForceApart() throws {
        let both = try symbols([("아케인심볼 : 가", 220), ("아케인심볼 : 나", 200), ("어센틱심볼 : 다", 60), ("그랜드 어센틱심볼 : 라", 50)])
        #expect(try symbols([("아케인심볼 : 가", 220)]).forces == ["아케인포스 +220"])
        #expect(try symbols([("어센틱심볼 : 가", 60)]).forces == ["어센틱포스 +60"])
        let items = DiagnosticItem.evaluate(basic: nil, equipment: nil, symbols: both, hexaMatrix: nil, pets: nil, cash: nil, scheduler: nil)
        #expect(items.map(\.detail) == ["아케인포스 +420 · 어센틱포스 +110"])
        let stat = try Endpoint.character(.stat, ocid: "test").decode(Data(#"{"final_stat":[]}"#.utf8))
        let text = try CharacterSummaryText.make(basic: basic, stat: stat, equipment: nil, symbols: both, scheduler: nil)
        #expect(text.split(separator: "\n").last.map(String.init) == "아케인포스 +420 / 어센틱포스 +110")
    }

    @Test func doesNotClaimAllClearBeforeEverythingArrives() throws {
        func decode<R>(_ resource: CharacterResource<R>, _ json: String = "{}") throws -> R {
            try Endpoint.character(resource, ocid: "test").decode(Data(json.utf8))
        }
        let slots = ["무기", "보조무기", "엠블렘", "모자", "상의", "하의", "신발", "장갑", "망토", "어깨장식"]
        let worn = slots.map { "{\"item_equipment_slot\":\"\($0)\",\"item_equipment_part\":\"\($0)\",\"item_name\":\"가\",\"potential_option_grade\":\"레어\"}" }
        let equipment = try decode(.itemEquipment, "{\"item_equipment\":[\(worn.joined(separator: ","))]}")
        let partial = try DiagnosticItem.evaluate(
            basic: basic, equipment: equipment, symbols: decode(.symbolEquipment), hexaMatrix: nil,
            pets: decode(.petEquipment), cash: nil, scheduler: nil
        )
        #expect(partial.map(\.id) == ["partial"])
        #expect(partial[0].title == "받은 자료에서는 특이 사항 없음")
        #expect(partial[0].detail == "추가 탭을 열면 더 자세한 점검 항목이 표시됩니다.")
        let complete = try DiagnosticItem.evaluate(
            basic: basic, equipment: equipment, symbols: decode(.symbolEquipment), hexaMatrix: decode(.hexaMatrix),
            pets: decode(.petEquipment), cash: decode(.cashItemEquipment), scheduler: decode(.scheduler)
        )
        #expect(complete.map(\.title) == ["특이 사항 없음"])
        #expect(complete[0].detail == "장비·펫·캐시·심볼·HEXA·일정을 모두 살펴봤습니다.")
        for missing in 0..<6 {
            let items = try DiagnosticItem.evaluate(
                basic: basic, equipment: missing == 0 ? nil : equipment, symbols: missing == 1 ? nil : decode(.symbolEquipment),
                hexaMatrix: missing == 2 ? nil : decode(.hexaMatrix), pets: missing == 3 ? nil : decode(.petEquipment),
                cash: missing == 4 ? nil : decode(.cashItemEquipment), scheduler: missing == 5 ? nil : decode(.scheduler)
            )
            #expect(items.map(\.id) == ["partial"])
        }
    }

    @Test func findsExpiringItemsInEquipmentAlone() throws {
        let equipment = try Endpoint.character(.itemEquipment, ocid: "test").decode(Data(
            #"{"item_equipment":[{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"가","date_expire":"expired"}]}"#.utf8))
        let items = DiagnosticItem.evaluate(basic: nil, equipment: equipment, symbols: nil, hexaMatrix: nil, pets: nil, cash: nil, scheduler: nil)
        #expect(items.contains { $0.id == "expired" })
    }
}
