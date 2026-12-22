import Foundation
import MapleModels
import MapleOpenAPI
import MapleStorage

extension SnapshotLoader {
    /// 키를 발급받은 계정을 알아낸다. 계정을 구분하기 전에 받은 강화 기록이 있으면 이 계정의 것을 옮겨 온다.
    public func loadAccount() async throws -> AccountID {
        let account = try Endpoint.accountID.decode(await client.data(for: .accountID))
        if try await store.hasUnownedEnhancements() {
            let list = try Endpoint.characterList.decode(await client.data(for: .characterList))
            try await store.claimEnhancements(for: account, characters: list.accounts.flatMap(\.characters).map(\.name))
        }
        return account
    }

    /// 최근 날짜부터 채운다. 하루치를 다 받아야 저장하므로 멈춰도 다음에 남은 것부터 이어진다.
    public func loadEnhancements(_ plan: EnhancementPlan, onProgress: @Sendable (_ finished: Int) async -> Void) async throws {
        for (index, item) in plan.items.enumerated() {
            try Task.checkCancellation()
            try await store.saveEnhancements(pages(of: item.kind, on: item.date), of: item, for: plan.account)
            await onProgress(index + 1)
        }
    }

    /// 한 장이 1,000건이라 하루에 이만큼 쓸 수 없다. 넘으면 cursor 가 끝나지 않는 것이다.
    private static let maximumPages = 50

    /// 다음 장이 같은 날로 끝나는지 앞의 날로 이어지는지 문서에 없어, 다른 날이 나오면 거기서 멈춘다.
    private func pages(of kind: EnhancementKind, on date: GameDate) async throws -> [(body: Data, page: EnhancementPage)] {
        var pages: [(body: Data, page: EnhancementPage)] = []
        var cursor: String?
        var seen: Set<String> = []
        repeat {
            let endpoint = Endpoint.enhancements(kind, on: date, cursor: cursor)
            let body = try await client.data(for: endpoint, priority: .background)
            let page = try endpoint.decode(body)
            // 건수는 있는데 그날의 것이 하나도 없으면 날짜 형식이 예상과 다른 것이다. 0건으로 저장하면 안 된다.
            if pages.isEmpty, page.count > 0, !page.dates.contains(date.description) {
                throw DecodingError.dataCorrupted(.init(codingPath: [], debugDescription: "물어본 날의 이력이 없음"))
            }
            pages.append((body, page))
            let next = page.nextCursor
            guard !page.dates.isEmpty, page.dates.allSatisfy({ $0 == date.description }) else { break }
            cursor = next
            if let next, !seen.insert(next).inserted || pages.count == Self.maximumPages { throw OpenAPIError.malformedResponse }
        } while cursor != nil
        return pages
    }
}
