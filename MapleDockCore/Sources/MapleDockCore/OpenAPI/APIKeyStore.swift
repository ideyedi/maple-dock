/// 키를 기기에만 보관하는 저장소. 구현은 플랫폼별 앱 타깃에 둔다.
public protocol APIKeyStore: Sendable {
    func save(_ key: APIKey) async throws
    /// 저장된 키가 없으면 nil.
    func load() async throws -> APIKey?
    /// 저장된 키가 없어도 오류로 보지 않는다.
    func delete() async throws
}
