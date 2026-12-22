import Testing
@testable import MapleOpenAPI

struct APIKeyTests {
    @Test func 앞뒤_공백을_버리고_잘못된_값은_받지_않는다() {
        #expect(APIKey("  abc\n")?.value == "abc")
        #expect(APIKey(" \n") == nil)
        #expect(APIKey("a b") == nil)
        #expect(APIKey("키") == nil)
        #expect(APIKey(String(repeating: "a", count: 512)) != nil)
        #expect(APIKey(String(repeating: "a", count: 513)) == nil)
    }

    @Test func 출력해도_값이_드러나지_않는다() throws {
        let key = try #require(APIKey("super-secret"))
        var dumped = ""
        dump(key, to: &dumped)
        #expect(!"\(key) \(String(reflecting: key)) \(dumped) \(String(describing: [key]))".contains("super-secret"))
    }
}
