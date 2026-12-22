import Foundation
import MapleUpdate
import Observation

/// 새 버전 알림. 받거나 설치하지 않고 릴리스 페이지로 안내만 한다.
@Observable
final class UpdateModel {
    enum Status {
        case idle, checking, latest, failed
    }

    /// 지금 앱보다 높은 버전.
    private(set) var available: AppRelease?
    /// 직접 확인한 결과. 자동 확인은 여기에 남기지 않는다.
    private(set) var status = Status.idle
    let current: AppVersion

    private let latest: () async throws -> AppRelease?
    private let defaults: UserDefaults

    init(current: AppVersion, defaults: UserDefaults = .standard, latest: @escaping () async throws -> AppRelease?) {
        self.current = current
        self.defaults = defaults
        self.latest = latest
        // 오늘 이미 확인했어도 찾아 둔 새 버전은 계속 알린다.
        if let tag = defaults.string(forKey: Self.tagKey), let page = defaults.string(forKey: Self.pageKey) {
            available = newer(AppRelease(tag: tag, page: page))
        }
    }

    func checkAutomatically() async {
        let last = defaults.object(forKey: Self.checkedKey) as? Date
        guard ReleaseChecker.isAutomaticCheckDue(last: last, now: .now) else { return }
        try? await refresh()
    }

    func check() async {
        status = .checking
        do {
            try await refresh()
            status = available == nil ? .latest : .idle
        } catch {
            status = .failed
        }
    }

    private func refresh() async throws {
        defaults.set(Date.now, forKey: Self.checkedKey)
        let release = try await latest()
        defaults.set(release?.tag, forKey: Self.tagKey)
        defaults.set(release?.page.absoluteString, forKey: Self.pageKey)
        available = newer(release)
    }

    private func newer(_ release: AppRelease?) -> AppRelease? {
        release.flatMap { $0.version > current ? $0 : nil }
    }

    private static let checkedKey = "update.checkedAt"
    private static let tagKey = "update.tag"
    private static let pageKey = "update.page"
}
