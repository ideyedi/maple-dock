import Foundation
import Synchronization
import Testing
@testable import MapleUpdate

private let pages = "https://github.com/ideyedi/maple-dock/releases/"

private func entry(
    _ tag: String,
    page: String? = nil,
    draft: Bool = false,
    prerelease: Bool = false,
    assets: [String] = ["MapleDock-mac.zip"]
) -> String {
    let files = assets.map { #"{"name":"\#($0)"}"# }.joined(separator: ",")
    return #"{"tag_name":"\#(tag)","html_url":"\#(page ?? pages + "tag/" + tag)","draft":\#(draft),"prerelease":\#(prerelease),"assets":[\#(files)]}"#
}

private func latest(_ entries: String...) async throws -> AppRelease? {
    try await checker(200, "[" + entries.joined(separator: ",") + "]").latest()
}

private func checker(_ status: Int, _ body: String) -> ReleaseChecker {
    ReleaseChecker(assetName: "MapleDock-mac.zip") { request in
        (Data(body.utf8), HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: nil, headerFields: nil)!)
    }
}

@Suite struct UpdateTests {
    @Test func 버전은_숫자로_비교한다() throws {
        #expect(try #require(AppVersion("1.10.0")) > #require(AppVersion("1.9.9")))
        #expect(try #require(AppVersion("2.0.0")) > #require(AppVersion("1.99.99")))
        #expect(AppVersion("1.0") == AppVersion(tag: "v1.0.0"))
    }

    @Test(arguments: ["1.2.3", "V1.2.3", "v1.2", "v1.2.3.4", "v1.2.3-beta", "v1..3", "v1.2.", "v1.+2.3", "v1.2.99999999999999999999", "v", ""])
    func 형식이_다른_태그는_무시한다(tag: String) {
        #expect(AppVersion(tag: tag) == nil)
    }

    @Test func 목록_순서와_상관없이_가장_높은_버전을_고른다() async throws {
        let release = try await latest(entry("v1.9.0"), entry("v1.10.0"), entry("v1.2.0"), entry("nightly"))
        #expect(release?.version == AppVersion("1.10.0"))
        #expect(release?.page.absoluteString == pages + "tag/v1.10.0")
    }

    @Test func 초안과_시험판과_다른_플랫폼은_뺀다() async throws {
        let release = try await latest(
            entry("v5.0.0", draft: true),
            entry("v4.0.0", prerelease: true),
            entry("v3.0.0", assets: ["MapleDock-win-x64.zip"]),
            entry("v2.0.0", assets: []),
            entry("v1.1.0", assets: ["MapleDock-win-x64.zip", "MapleDock-mac.zip"])
        )
        #expect(release?.version == AppVersion("1.1.0"))
    }

    @Test func 릴리스가_없으면_오류가_아니다() async throws {
        #expect(try await latest() == nil)
    }

    @Test(arguments: [
        "https://example.com/ideyedi/maple-dock/releases/tag/v1.1.0",
        "https://github.com.example.com/ideyedi/maple-dock/releases/tag/v1.1.0",
        "https://github.com/someone/maple-dock/releases/tag/v1.1.0",
        "https://github.com/ideyedi/maple-dock/releases/../../../someone",
        "https://github.com/ideyedi/maple-dock/releases/%2e%2e/%2E%2E/other",
        "http://github.com/ideyedi/maple-dock/releases/tag/v1.1.0",
        "file:///Applications",
    ])
    func 이_리포의_릴리스_페이지가_아니면_받지_않는다(page: String) {
        #expect(AppRelease(tag: "v1.1.0", page: page) == nil)
    }

    @Test func 앱_이름만_보낸다() async throws {
        let sent = Mutex<URLRequest?>(nil)
        let checker = ReleaseChecker(assetName: "MapleDock-mac.zip") { request in
            sent.withLock { $0 = request }
            return (Data("[]".utf8), HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!)
        }
        _ = try await checker.latest()
        let request = try #require(sent.withLock { $0 })
        #expect(request.url?.absoluteString == "https://api.github.com/repos/ideyedi/maple-dock/releases?per_page=20")
        #expect(request.allHTTPHeaderFields == ["User-Agent": "MapleDock"])
        #expect(request.httpBody == nil)
    }

    @Test func 호출_제한이나_깨진_응답은_실패다() async {
        await #expect(throws: URLError.self) { try await checker(403, "{}").latest() }
        await #expect(throws: DecodingError.self) { try await checker(200, "{}").latest() }
    }

    @Test func 자동_확인은_하루_한_번() throws {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = try #require(TimeZone(identifier: "Asia/Seoul"))
        let night = try #require(calendar.date(from: DateComponents(year: 2026, month: 12, day: 22, hour: 23, minute: 50)))
        #expect(ReleaseChecker.isAutomaticCheckDue(last: nil, now: night, calendar: calendar))
        #expect(!ReleaseChecker.isAutomaticCheckDue(last: night.addingTimeInterval(-3600), now: night, calendar: calendar))
        #expect(ReleaseChecker.isAutomaticCheckDue(last: night, now: night.addingTimeInterval(1200), calendar: calendar))
    }
}
