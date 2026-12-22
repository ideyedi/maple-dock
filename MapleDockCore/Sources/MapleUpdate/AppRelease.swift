import Foundation

/// 내려받을 수 있는 릴리스. 이 리포의 릴리스 페이지가 아닌 주소로는 만들어지지 않는다.
public struct AppRelease: Sendable, Equatable {
    public let tag: String
    public let version: AppVersion
    public let page: URL

    private static let pages = "https://github.com/ideyedi/maple-dock/releases/"

    public init?(tag: String, page: String) {
        guard let version = AppVersion(tag: tag),
              page.hasPrefix(Self.pages),
              let url = URL(string: page),
              !url.path(percentEncoded: false).split(separator: "/").contains("..")
        else { return nil }
        self.tag = tag
        self.version = version
        self.page = url
    }
}

/// GitHub 릴리스 목록의 한 항목.
struct ReleaseEntry: Decodable {
    let tag: String
    let page: String
    let isDraft: Bool
    let isPrerelease: Bool
    let assets: [Asset]

    struct Asset: Decodable {
        let name: String
    }

    enum CodingKeys: String, CodingKey {
        case tag = "tag_name"
        case page = "html_url"
        case isDraft = "draft"
        case isPrerelease = "prerelease"
        case assets
    }
}

extension [ReleaseEntry] {
    /// 목록은 만든 순서로 오므로 버전으로 고른다.
    func latest(withAsset name: String) -> AppRelease? {
        filter { !$0.isDraft && !$0.isPrerelease && $0.assets.contains { $0.name == name } }
            .compactMap { AppRelease(tag: $0.tag, page: $0.page) }
            .max { $0.version < $1.version }
    }
}
